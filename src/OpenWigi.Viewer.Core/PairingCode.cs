using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace OpenWigi.Viewer;

/// <summary>
/// Parear digitando o código de 6 dígitos que o OpenWigiDash do PC mostra junto do QR. O Viewer acha os PCs da rede
/// por broadcast (UDP na porta 47800: pergunta <c>OWD?</c>, resposta <c>OWD1|nome|porta</c>) e troca o código pelo
/// link em <c>/pair?t=código</c>. O código vale 10 minutos e uma vez só; o PC limita as tentativas erradas.
/// </summary>
public static class PairingCode
{
    public const int DiscoveryPort = 47800;
    private static readonly byte[] Question = "OWD?"u8.ToArray();

    /// <summary>Um PC que respondeu à busca.</summary>
    public sealed record FoundPc(string Name, IPAddress Address, int Port);

    /// <summary>Os 6 dígitos do texto (aceita espaço e traço no meio, como o PC mostra: "482 913"); senão null.</summary>
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var digits = new StringBuilder();
        foreach (var c in text.Trim())
        {
            if (char.IsAsciiDigit(c))
                digits.Append(c);
            else if (c is not (' ' or '-' or '.'))
                return null;
        }
        return digits.Length == 6 ? digits.ToString() : null;
    }

    /// <summary>Lê a resposta da busca; null se não é de um OpenWigiDash.</summary>
    public static FoundPc? ParseAnswer(ReadOnlySpan<byte> data, IPAddress from)
    {
        var parts = Encoding.UTF8.GetString(data).Split('|');
        if (parts.Length != 3 || parts[0] != "OWD1" || !int.TryParse(parts[2], out var port) || port is <= 0 or > 65535)
            return null;
        var name = parts[1].Trim();
        return new FoundPc(name.Length is > 0 and <= 64 ? name : from.ToString(), from, port);
    }

    /// <summary>Pergunta na rede quem tem OpenWigiDash e junta as respostas por <paramref name="wait"/>.</summary>
    public static async Task<IReadOnlyList<FoundPc>> DiscoverAsync(TimeSpan wait, CancellationToken cancellationToken = default)
    {
        var found = new List<FoundPc>();
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        foreach (var target in Targets())
        {
            try
            {
                await udp.SendAsync(Question, new IPEndPoint(target, DiscoveryPort), cancellationToken);
            }
            catch (SocketException)
            {
                // Uma placa sem rota não impede as outras.
            }
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(wait);
        try
        {
            while (true)
            {
                var received = await udp.ReceiveAsync(timeout.Token);
                if (ParseAnswer(received.Buffer, received.RemoteEndPoint.Address) is not { } pc)
                    continue;
                // O mesmo PC responde pelo loopback e pela placa de rede: fica uma vez só (o nome e a porta são os
                // mesmos), de preferência pelo endereço da rede.
                var same = found.FindIndex(f => f.Name == pc.Name && f.Port == pc.Port);
                if (same < 0)
                    found.Add(pc);
                else if (IPAddress.IsLoopback(found[same].Address) && !IPAddress.IsLoopback(pc.Address))
                    found[same] = pc;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
        catch (SocketException)
        {
        }
        return found;
    }

    // 255.255.255.255, o broadcast de cada rede deste aparelho (alguns roteadores e o Android só passam esse) e o
    // loopback (o Manager deste mesmo PC).
    private static IEnumerable<IPAddress> Targets()
    {
        var targets = new List<IPAddress> { IPAddress.Broadcast, IPAddress.Loopback };
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask is not { } mask)
                        continue;
                    var address = unicast.Address.GetAddressBytes();
                    var bits = mask.GetAddressBytes();
                    for (var i = 0; i < 4; i++)
                        address[i] |= (byte)~bits[i];
                    var broadcast = new IPAddress(address);
                    if (!targets.Contains(broadcast))
                        targets.Add(broadcast);
                }
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or NotImplementedException)
        {
        }
        return targets;
    }

    /// <summary>Acha o PC que mostra esse código e devolve o link do deck (e o nome do PC), ou o porquê de não dar.</summary>
    public static async Task<(DeckLink? Link, string? Pc, string? Error)> ResolveAsync(string code, CancellationToken cancellationToken = default)
    {
        var pcs = await DiscoverAsync(TimeSpan.FromSeconds(1.5), cancellationToken);
        if (pcs.Count == 0)
            return (null, null, "Nenhum PC com OpenWigiDash respondeu nesta rede. O PC está ligado, na mesma rede Wi-Fi, " +
                "e com \"Dispositivos na rede\" ligado em Conexões? Se não der, use o link ou o QR.");

        string? error = null;
        using var handler = new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(4) };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
        foreach (var pc in pcs)
        {
            var authority = $"{pc.Address}:{pc.Port}";
            try
            {
                using var response = await http.GetAsync($"http://{authority}/pair?t={code}", cancellationToken);
                if ((int)response.StatusCode == 429)
                    return (null, null, await response.Content.ReadAsStringAsync(cancellationToken));
                if (!response.IsSuccessStatusCode)
                {
                    error ??= "Código errado ou vencido. Confira o código na tela do OpenWigiDash (ele vale 10 minutos e " +
                        "uma vez só) ou gere outro.";
                    continue;
                }
                if (PairAnswer.Parse(await response.Content.ReadAsStringAsync(cancellationToken)) is not { Token.Length: > 0 } answer)
                    continue;
                // O endereço que respondeu vale para o deck (o PC pode ter várias placas); a porta é a que ele diz.
                var port = answer.Port is > 0 and <= 65535 ? answer.Port : pc.Port;
                return (new DeckLink("http", $"{pc.Address}:{port}", answer.Token), answer.Pc ?? pc.Name, null);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                error ??= $"{pc.Name} respondeu à busca, mas não ao pedido do código. Tente de novo.";
            }
        }
        return (null, null, error);
    }

    /// <summary>Resposta do <c>/pair</c> do Manager: <c>{"token","name","pc","port"}</c>.</summary>
    internal sealed record PairAnswer(string? Token, string? Name, string? Pc, int Port)
    {
        public static PairAnswer? Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;
            string? Text(string key) =>
                doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var port = doc.RootElement.TryGetProperty("port", out var p) && p.TryGetInt32(out var n) ? n : 0;
            return new PairAnswer(Text("token"), Text("name"), Text("pc"), port);
        }
    }
}
