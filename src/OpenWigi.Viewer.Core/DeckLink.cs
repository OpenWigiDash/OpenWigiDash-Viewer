namespace OpenWigi.Viewer;

/// <summary>
/// O link de pareamento que o OpenWigiDash Manager mostra em Conexões (e no QR): <c>http://ip:47800/?t=código</c>.
/// Dele saem o WebSocket do deck e o endereço de conferência.
/// </summary>
public sealed record DeckLink(string Scheme, string Authority, string Token)
{
    /// <summary>Lê o link; null se não é um link de pareamento (sem o código, ou não é http/https).</summary>
    public static DeckLink? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        text = text.Trim();
        // Quem digita o endereço à mão costuma esquecer o http://.
        if (!text.Contains("://", StringComparison.Ordinal))
            text = "http://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var page) || page.Scheme is not ("http" or "https"))
            return null;
        string? token = null;
        foreach (var pair in page.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            if (pair.StartsWith("t=", StringComparison.Ordinal))
                token = Uri.UnescapeDataString(pair[2..].Replace('+', ' '));
        return string.IsNullOrEmpty(token) ? null : new DeckLink(page.Scheme, page.Authority, token);
    }

    /// <summary>O host (ip ou nome) do PC, sem a porta.</summary>
    public string Host => new Uri($"{Scheme}://{Authority}").Host;

    /// <summary>O WebSocket do deck pedindo uma tela de <paramref name="width"/> x <paramref name="height"/> pixels.</summary>
    public Uri SocketUri(int width, int height) =>
        new($"{(Scheme == "https" ? "wss" : "ws")}://{Authority}/ws?t={Uri.EscapeDataString(Token)}&w={width}&h={height}");

    /// <summary>Onde o PC confere o código e responde o próprio nome.</summary>
    public Uri CheckUri => new($"{Scheme}://{Authority}/check?t={Uri.EscapeDataString(Token)}");

    public override string ToString() => $"{Scheme}://{Authority}/?t={Uri.EscapeDataString(Token)}";
}
