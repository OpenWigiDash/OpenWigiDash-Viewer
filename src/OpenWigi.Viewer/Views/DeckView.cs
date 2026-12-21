using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Mostra um deck: a imagem que o PC manda, do tamanho desta área (o PC refaz a grade), e o toque de volta. Sem
/// imagem (conectando, caiu, aberto em outro lugar), a tela escurece e um cartão diz o porquê.
/// </summary>
public sealed class DeckView : Grid
{
    // Como a página do navegador: no máximo 1,5 pixel por ponto, senão a tela do celular pede imagem grande demais.
    private const double MaxScale = 1.5;
    private static readonly TimeSpan ResizeDelay = TimeSpan.FromMilliseconds(800);

    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly Border _card;
    private readonly TextBlock _title = new() { FontSize = 17, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _detail = new() { FontSize = 13, Opacity = 0.75, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Button _retry = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _back = new() { HorizontalAlignment = HorizontalAlignment.Center, Content = "Voltar à lista", IsVisible = false };
    private readonly DispatcherTimer _resize;
    private DeckClient? _client;
    private WriteableBitmap? _bitmap;
    private bool _framePending;
    private bool _down;

    public DeckView()
    {
        Background = Brushes.Black;
        ClipToBounds = true;
        // Segurar o dedo é o long-press do painel (no PC): não pode virar o "segurar = botão direito" que abre o menu
        // da janela numa tela de toque.
        InputElement.SetIsHoldingEnabled(this, false);
        Children.Add(_image);

        _retry.Click += (_, _) => _client?.Retry();
        _back.Click += (_, _) => BackRequested?.Invoke();
        var stack = new StackPanel { Spacing = 10, Children = { _title, _detail, _retry, _back } };
        _card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x16, 0x17, 0x1D)),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(24, 20),
            MaxWidth = 380,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = stack,
        };
        Children.Add(_card);

        _resize = new DispatcherTimer { Interval = ResizeDelay };
        _resize.Tick += (_, _) =>
        {
            _resize.Stop();
            if (_client is not null && RequestSize() is var (w, h))
                _client.Resize(w, h);
        };

        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        PointerCaptureLost += (_, _) => _down = false;
        UpdateCard();
    }

    /// <summary>Toque fora da imagem nos 32 pontos do alto (só no celular, onde não há janela para fechar).</summary>
    public event Action? TopEdgeTapped;

    public DeckClient? Client => _client;

    /// <summary>No celular: mostra o botão de voltar à lista no cartão (sem imagem, não há outro jeito de sair).</summary>
    public event Action? BackRequested;

    public bool ShowBackButton
    {
        get => _back.IsVisible;
        set => _back.IsVisible = value;
    }

    /// <summary>Começa a mostrar o deck do <paramref name="link"/> (e para o anterior).</summary>
    public async Task ShowAsync(DeckLink link)
    {
        await StopAsync();
        var (w, h) = RequestSize() ?? (1016, 592);
        var client = new DeckClient(link, w, h);
        client.StateChanged += () => Dispatcher.UIThread.Post(UpdateCard);
        client.FrameChanged += OnFrame;
        // O PC ganhou outro IP e foi achado de novo: o deck guardado passa a usar o endereço novo.
        client.LinkChanged += (old, moved) => App.Decks.ReplaceLink(old.ToString(), moved.ToString());
        _client = client;
        UpdateCard();
        client.Start();
    }

    public async Task StopAsync()
    {
        if (_client is not { } client)
            return;
        _client = null;
        client.FrameChanged -= OnFrame;
        await client.DisposeAsync();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // Girou o celular ou mudou a janela: espera parar de mexer e pede a tela nova.
        _resize.Stop();
        _resize.Start();
    }

    private (int Width, int Height)? RequestSize()
    {
        if (Bounds.Width < 16 || Bounds.Height < 16)
            return null;
        var scale = Math.Min(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, MaxScale);
        return ((int)Math.Round(Bounds.Width * scale), (int)Math.Round(Bounds.Height * scale));
    }

    private void OnFrame()
    {
        // As faixas chegam a 30 por segundo: junta tudo numa cópia por quadro desenhado.
        if (_framePending)
            return;
        _framePending = true;
        Dispatcher.UIThread.Post(CopyFrame, DispatcherPriority.Render);
    }

    private void CopyFrame()
    {
        _framePending = false;
        _client?.ReadFrame((bgra, width, height) =>
        {
            if (_bitmap is null || _bitmap.PixelSize.Width != width || _bitmap.PixelSize.Height != height)
            {
                _bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                _image.Source = _bitmap;
            }
            using var target = _bitmap.Lock();
            var row = width * 4;
            unsafe
            {
                for (var y = 0; y < height; y++)
                    bgra.Slice(y * row, row).CopyTo(new Span<byte>((byte*)target.Address + y * target.RowBytes, row));
            }
        });
        _image.InvalidateVisual();
        UpdateCard();
    }

    private void UpdateCard()
    {
        var client = _client;
        var live = client is { State: DeckState.Live } && client.HasFrame;
        _card.IsVisible = !live;
        _image.Opacity = live ? 1 : 0.3;
        if (live || client is null)
        {
            _title.Text = client is null ? "Nenhum deck" : string.Empty;
            _detail.Text = string.Empty;
            _retry.IsVisible = false;
            return;
        }
        _title.Text = client.State switch
        {
            DeckState.Taken => "Aberto em outro lugar",
            DeckState.Retrying => "Sem conexão com o PC",
            _ => "Conectando ao PC…",
        };
        _detail.Text = client.Message;
        _retry.IsVisible = client.State is DeckState.Retrying or DeckState.Taken;
        _retry.Content = client.State == DeckState.Taken ? "Mostrar aqui" : "Tentar agora";
    }

    // Do ponto na tela para o pixel do PC (a imagem fica centralizada, sem esticar).
    private (int X, int Y)? ToDeck(Point p)
    {
        if (_bitmap is not { } bitmap)
            return null;
        var size = bitmap.PixelSize;
        var bounds = _image.Bounds.Size;
        var scale = Math.Min(bounds.Width / size.Width, bounds.Height / size.Height);
        if (scale <= 0)
            return null;
        var ox = (bounds.Width - size.Width * scale) / 2;
        var oy = (bounds.Height - size.Height * scale) / 2;
        var x = (int)Math.Round((p.X - ox) / scale);
        var y = (int)Math.Round((p.Y - oy) / scale);
        return (Math.Clamp(x, 0, size.Width - 1), Math.Clamp(y, 0, size.Height - 1));
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        // Só o botão esquerdo (ou o dedo) toca: o direito abre o menu da janela no Windows.
        if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        var p = e.GetPosition(_image);
        if (p.Y < 32 && TopEdgeTapped is { } edge)
        {
            edge();
            e.Handled = true;
            return;
        }
        if (ToDeck(p) is not { } point)
            return;
        _down = true;
        e.Pointer.Capture(this);
        _ = _client?.TouchAsync(true, point.X, point.Y);
        e.Handled = true;
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_down && ToDeck(e.GetPosition(_image)) is { } point)
            _ = _client?.TouchAsync(true, point.X, point.Y);
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_down)
            return;
        _down = false;
        if (ToDeck(e.GetPosition(_image)) is { } point)
            _ = _client?.TouchAsync(false, point.X, point.Y);
        e.Pointer.Capture(null);
    }
}
