using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Text;

namespace OpenWigi.Viewer;

public enum DeckState
{
    /// <summary>Abrindo a conexão (ou esperando a primeira imagem).</summary>
    Connecting,
    /// <summary>Recebendo imagem; o toque vai para o PC.</summary>
    Live,
    /// <summary>Caiu; tenta de novo sozinho depois de uma espera.</summary>
    Retrying,
    /// <summary>Outro aparelho ou janela abriu o mesmo link. Não reconecta sozinho (senão os dois se derrubam sem fim).</summary>
    Taken,
    Stopped,
}

/// <summary>Lê os pixels do quadro atual (BGRA, <paramref name="width"/> x <paramref name="height"/>).</summary>
public delegate void FrameReader(ReadOnlySpan<byte> bgra, int width, int height);

/// <summary>
/// Um deck do OpenWigiDash Manager pela rede: o mesmo WebSocket da página do navegador. O PC desenha; daqui só sai o
/// toque. Pede a tela do tamanho de quem mostra (o PC refaz a grade), cai e volta sozinho.
/// <para>Protocolo: cada mensagem binária tem 8 bytes (topo, linhas, largura e altura da tela, u16 little-endian) e as
/// linhas em RGB565. O toque vai em texto: <c>d x y</c> enquanto o dedo está na tela, <c>u x y</c> ao soltar. Fechamento
/// 4000 = o link foi aberto em outro lugar; 1011 = o PC recusou, com o motivo.</para>
/// </summary>
public sealed class DeckClient : IAsyncDisposable
{
    public const int ReplacedStatus = 4000;

    private DeckLink _link;
    private DateTime _lastRelocate = DateTime.MinValue;
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _send = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private ClientWebSocket? _socket;
    private CancellationTokenSource? _wait;
    private byte[] _frame = [];
    private int _frameWidth, _frameHeight;
    private int _width, _height;
    private bool _resizing;
    private int _tries;

    public DeckClient(DeckLink link, int width, int height)
    {
        _link = link;
        (_width, _height) = Clamp(width, height);
        Message = $"Conectando a {link.Authority}…";
    }

    public DeckLink Link => _link;

    /// <summary>
    /// O PC mudou de endereço na rede (o roteador deu outro IP) e o Viewer o achou de novo pela busca: o link novo, para
    /// guardar no lugar do antigo. Vem de outra thread.
    /// </summary>
    public event Action<DeckLink, DeckLink>? LinkChanged;

    // Quanto esperar entre duas buscas pelo PC em outro endereço, enquanto ele não responde.
    private static readonly TimeSpan RelocateEvery = TimeSpan.FromSeconds(30);
    public DeckState State { get; private set; } = DeckState.Connecting;

    /// <summary>O que dizer na tela enquanto não há imagem.</summary>
    public string Message { get; private set; }

    /// <summary>Quantas tentativas seguidas sem imagem.</summary>
    public int Tries => _tries;

    public bool HasFrame
    {
        get
        {
            lock (_gate)
                return _frameWidth > 0;
        }
    }

    /// <summary>Mudou o estado ou a mensagem. Vem de outra thread.</summary>
    public event Action? StateChanged;

    /// <summary>Chegou parte do quadro. Vem de outra thread; leia com <see cref="ReadFrame"/>.</summary>
    public event Action? FrameChanged;

    /// <summary>Espera entre tentativas: 1, 2, 4, 8 e depois 10 s (como a página do navegador).</summary>
    public static TimeSpan RetryDelay(int tries) => TimeSpan.FromSeconds(Math.Min(10, 1 << Math.Min(Math.Max(tries - 1, 0), 4)));

    public void Start() => _loop ??= Task.Run(() => RunAsync(_stop.Token));

    /// <summary>A tela de quem mostra mudou de tamanho: reconecta pedindo o tamanho novo (o PC refaz a grade).</summary>
    public void Resize(int width, int height)
    {
        (width, height) = Clamp(width, height);
        if (width == _width && height == _height)
            return;
        _width = width;
        _height = height;
        _resizing = true;
        _ = CloseCurrentAsync();
        WakeUp();
    }

    /// <summary>Tenta agora, sem esperar; depois de <see cref="DeckState.Taken"/>, pega o link de volta.</summary>
    public void Retry()
    {
        if (State == DeckState.Taken)
        {
            State = DeckState.Connecting;
            Start();
        }
        WakeUp();
    }

    public void ReadFrame(FrameReader reader)
    {
        lock (_gate)
            if (_frameWidth > 0)
                reader(_frame, _frameWidth, _frameHeight);
    }

    /// <summary>Toque em pixels da tela do PC. Só vai com o deck ao vivo.</summary>
    public async Task TouchAsync(bool down, int x, int y)
    {
        if (_socket is not { State: WebSocketState.Open } socket || State != DeckState.Live)
            return;
        var text = Encoding.ASCII.GetBytes($"{(down ? 'd' : 'u')} {x} {y}");
        await _send.WaitAsync();
        try
        {
            await socket.SendAsync(text, WebSocketMessageType.Text, true, _stop.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException)
        {
        }
        finally
        {
            _send.Release();
        }
    }

    /// <summary>
    /// Confere o link antes de salvar: o PC responde e aceita o código? Devolve o nome do PC, ou o motivo de não dar.
    /// </summary>
    public static async Task<(string? Pc, string? Error)> CheckAsync(DeckLink link, CancellationToken cancellationToken = default)
    {
        try
        {
            using var handler = new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(4) };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
            using var response = await http.GetAsync(link.CheckUri, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return (null, "O PC recusou o código. Este aparelho foi esquecido lá? Pareie de novo em Conexões e use o link novo.");
            if ((int)response.StatusCode == 503)
                return (null, "O PC respondeu, mas o OpenWigiDash de quem pareou este link está fechado (ou o aparelho foi esquecido).");
            if (!response.IsSuccessStatusCode)
                return (null, $"O PC respondeu, mas não como esperado ({(int)response.StatusCode}). Ele está com o OpenWigiDash atualizado?");
            var name = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
            return (name.Length is > 0 and <= 64 ? name : link.Host, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (null, $"{link.Authority} não respondeu. O PC está ligado, na mesma rede, e com \"Dispositivos na rede\" " +
                "ligado em Conexões?");
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            string? refused = null;
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                socket.Options.Proxy = null;
                Set(DeckState.Connecting, _resizing ? "Ajustando a tela…"
                    : _tries == 0 ? $"Conectando a {_link.Authority}…" : $"Reconectando a {_link.Authority}… (tentativa {_tries + 1})");
                var (width, height) = (_width, _height);
                using (var connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    connect.CancelAfter(TimeSpan.FromSeconds(8));
                    await socket.ConnectAsync(_link.SocketUri(width, height), connect.Token);
                }
                _socket = socket;
                // Mudou de tamanho enquanto conectava: fecha e pede o tamanho novo.
                if ((width, height) != (_width, _height))
                    await CloseCurrentAsync();
                else
                    _resizing = false;
                await ReceiveAsync(socket, cancellationToken);
                if ((int?)socket.CloseStatus == ReplacedStatus)
                {
                    _socket = null;
                    _tries = 0;
                    Set(DeckState.Taken, "Este deck foi aberto em outro aparelho ou janela. Ele só aparece num lugar por vez.");
                    _loop = null;
                    return;
                }
                if (socket.CloseStatus == WebSocketCloseStatus.InternalServerError && socket.CloseStatusDescription is { Length: > 0 } reason)
                    refused = reason;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is WebSocketException or IOException or OperationCanceledException or HttpRequestException)
            {
            }
            _socket = null;
            if (_resizing)
                continue;

            _tries++;
            // Não respondeu no endereço guardado: talvez o PC tenha ganho outro IP. Procura na rede quem tem este link.
            if (refused is null && _tries >= 2 && DateTime.UtcNow - _lastRelocate >= RelocateEvery)
            {
                _lastRelocate = DateTime.UtcNow;
                Set(DeckState.Retrying, "Procurando o PC na rede…");
                if (await RelocateAsync(cancellationToken) is { } moved)
                {
                    var old = _link;
                    _link = moved;
                    _tries = 0;
                    LinkChanged?.Invoke(old, moved);
                    continue;
                }
            }
            var delay = RetryDelay(_tries) * (refused is null ? 1 : 3);
            Set(DeckState.Retrying, refused is not null
                ? $"O PC recusou a conexão: {refused}"
                : _tries >= 4
                    ? "Sem conexão com o PC. Ele está ligado, com o OpenWigiDash aberto e na mesma rede? Se ele esqueceu este aparelho, pareie de novo."
                    : "Sem conexão com o PC. Ele pode estar reiniciando ou fora da rede.");
            if (!await WaitAsync(delay, cancellationToken))
                break;
        }
        Set(DeckState.Stopped, "Parado.");
    }

    /// <summary>
    /// Acha o PC deste link em outro endereço: pergunta na rede quem tem OpenWigiDash (<see cref="PairingCode.DiscoverAsync"/>)
    /// e confere o código em cada um (<c>/check</c>). O link é a chave do aparelho, não o IP; só o PC que pareou
    /// responde 200 a ele. null = não achou.
    /// </summary>
    internal async Task<DeckLink?> RelocateAsync(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var pc in await PairingCode.DiscoverAsync(TimeSpan.FromSeconds(1.5), cancellationToken))
            {
                var candidate = _link with { Scheme = "http", Authority = $"{pc.Address}:{pc.Port}" };
                if (candidate.Authority == _link.Authority)
                    continue;
                var (_, error) = await CheckAsync(candidate, cancellationToken);
                if (error is null)
                    return candidate;
            }
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or OperationCanceledException)
        {
        }
        return null;
    }

    // false = parou de vez.
    private async Task<bool> WaitAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _wait = wait;
        try
        {
            await Task.Delay(delay, wait.Token);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _wait = null;
        }
        return !cancellationToken.IsCancellationRequested;
    }

    private void WakeUp()
    {
        try
        {
            _wait?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var chunk = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(chunk, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                if (socket.State == WebSocketState.CloseReceived)
                {
                    try
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                    }
                    catch (Exception ex) when (ex is WebSocketException or IOException)
                    {
                    }
                }
                return;
            }
            message.Write(chunk, 0, result.Count);
            if (!result.EndOfMessage)
                continue;
            if (result.MessageType == WebSocketMessageType.Binary && Apply(message.GetBuffer().AsSpan(0, (int)message.Length)))
            {
                if (State != DeckState.Live)
                {
                    _tries = 0;
                    Set(DeckState.Live, string.Empty);
                }
                FrameChanged?.Invoke();
            }
            message.SetLength(0);
        }
    }

    /// <summary>Aplica uma faixa ao quadro. false = mensagem que não dá para usar.</summary>
    internal bool Apply(ReadOnlySpan<byte> message)
    {
        if (message.Length < 8)
            return false;
        int top = BinaryPrimitives.ReadUInt16LittleEndian(message);
        int rows = BinaryPrimitives.ReadUInt16LittleEndian(message[2..]);
        int width = BinaryPrimitives.ReadUInt16LittleEndian(message[4..]);
        int height = BinaryPrimitives.ReadUInt16LittleEndian(message[6..]);
        if (width == 0 || height == 0 || top + rows > height || message.Length - 8 < rows * width * 2)
            return false;
        lock (_gate)
        {
            // A tela do PC pode ter outro tamanho que o pedido (grade escolhida lá): vale o que vem.
            if (width != _frameWidth || height != _frameHeight)
            {
                _frame = new byte[width * height * 4];
                _frameWidth = width;
                _frameHeight = height;
            }
            Rgb565.ToBgra(message.Slice(8, rows * width * 2), _frame.AsSpan(top * width * 4, rows * width * 4));
        }
        return true;
    }

    private async Task CloseCurrentAsync()
    {
        if (_socket is not { State: WebSocketState.Open } socket)
            return;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "resize", timeout.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private void Set(DeckState state, string message)
    {
        if (State == state && Message == message)
            return;
        State = state;
        Message = message;
        StateChanged?.Invoke();
    }

    private static (int, int) Clamp(int width, int height) => (Math.Clamp(width, 64, 4096), Math.Clamp(height, 64, 4096));

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        WakeUp();
        await CloseCurrentAsync();
        if (_loop is { } loop)
        {
            try
            {
                await loop;
            }
            catch (OperationCanceledException)
            {
            }
        }
        _send.Dispose();
    }
}
