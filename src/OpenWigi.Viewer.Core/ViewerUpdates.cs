using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace OpenWigi.Viewer;

/// <summary>
/// Uma release do Viewer no GitHub: a versão, a página e os downloads do instalador e das somas, e o APK do Android
/// (que a pessoa baixa e instala à mão).
/// </summary>
public sealed record ViewerRelease(ReleaseVersion Version, string Tag, string Name, bool IsPrerelease, string PageUrl,
    string? InstallerUrl, string? ChecksumsUrl, string? ApkUrl = null)
{
    /// <summary>Dá para baixar e conferir o instalador desta release.</summary>
    public bool CanDownload => InstallerUrl is not null && ChecksumsUrl is not null;
}

/// <summary>
/// Versão nova do Viewer, pelas releases do GitHub (tag <c>vX.Y.Z</c>), como o Manager faz com as dele. Só lê: o
/// pedido vai sem token e sem nada do usuário. O instalador baixado é conferido com o SHA256SUMS.txt da release.
/// </summary>
public sealed class ViewerUpdates(HttpClient http, string releasesUrl = ViewerUpdates.ReleasesUrl)
{
    public const string Repository = "OpenWigiDash/OpenWigiDash-Viewer";
    public const string ReleasesUrl = $"https://api.github.com/repos/{Repository}/releases?per_page=20";
    public const string InstallerAssetName = "OpenWigiDashViewer.msi";
    public const string ChecksumsAssetName = "SHA256SUMS.txt";
    public const string ApkAssetName = "OpenWigiDashViewer.apk";

    /// <summary>Um HttpClient com o User-Agent que a API do GitHub exige.</summary>
    public static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OpenWigiDash-Viewer", "1"));
        return client;
    }

    /// <summary>A release mais nova que <paramref name="current"/>, ou null. Sem rede, a exceção sobe.</summary>
    public async Task<ViewerRelease?> CheckAsync(ReleaseVersion current, bool includePrerelease, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, releasesUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return PickUpdate(current, Parse(await response.Content.ReadAsStringAsync(cancellationToken)), includePrerelease);
    }

    public static ViewerRelease? PickUpdate(ReleaseVersion current, IEnumerable<ViewerRelease> releases, bool includePrerelease) =>
        releases.Where(r => r.Version > current && (includePrerelease || !r.IsPrerelease)).MaxBy(r => r.Version);

    internal static IReadOnlyList<ViewerRelease> Parse(string json)
    {
        var releases = new List<ViewerRelease>();
        if (JsonNode.Parse(json) is not JsonArray array)
            return releases;
        foreach (var node in array.OfType<JsonObject>())
        {
            if (Bool(node, "draft") || !ReleaseVersion.TryParse(Text(node, "tag_name"), out var version))
                continue;
            var assets = (node["assets"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
            string? Asset(string name) =>
                assets.FirstOrDefault(a => string.Equals(Text(a, "name"), name, StringComparison.OrdinalIgnoreCase)) is { } asset
                && Text(asset, "browser_download_url") is { Length: > 0 } url ? url : null;
            var tag = Text(node, "tag_name");
            var name = Text(node, "name");
            releases.Add(new ViewerRelease(version, tag, string.IsNullOrWhiteSpace(name) ? tag : name,
                Bool(node, "prerelease") || version.IsPrerelease, Text(node, "html_url"),
                Asset(InstallerAssetName), Asset(ChecksumsAssetName), Asset(ApkAssetName)));
        }
        return releases;
    }

    /// <summary>
    /// Baixa o instalador da release para <paramref name="directory"/> e confere o SHA-256. Arquivo que não bate é
    /// apagado e a exceção sobe.
    /// </summary>
    public async Task<string> DownloadInstallerAsync(ViewerRelease release, string directory, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (release.InstallerUrl is not { } installerUrl || release.ChecksumsUrl is not { } checksumsUrl)
            throw new InvalidOperationException($"A release {release.Tag} não tem o instalador e as somas para baixar.");
        var expected = FindChecksum(await http.GetStringAsync(checksumsUrl, cancellationToken), InstallerAssetName)
            ?? throw new InvalidDataException($"O {ChecksumsAssetName} da release {release.Tag} não tem a soma do {InstallerAssetName}.");

        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, InstallerAssetName);
        var partial = target + ".part";
        using (var response = await http.GetAsync(installerUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var file = File.Create(partial))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    hash.AppendData(buffer, 0, read);
                    done += read;
                    if (total > 0)
                        progress?.Report((double)done / total.Value);
                }
            }
            var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(partial);
                throw new InvalidDataException($"O instalador baixado não bate com o SHA-256 da release (veio {actual}, esperado {expected}).");
            }
        }
        File.Move(partial, target, overwrite: true);
        return target;
    }

    internal static string? FindChecksum(string sums, string fileName)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0].Length == 64 && parts[0].All(Uri.IsHexDigit)
                && string.Equals(parts[1].Trim().TrimStart('*'), fileName, StringComparison.OrdinalIgnoreCase))
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    private static string Text(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : "";

    private static bool Bool(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;
}
