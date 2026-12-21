using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace OpenWigi.Viewer.Tests;

public sealed class ViewerUpdatesTests
{
    [Theory]
    [InlineData("v1.2.3", "1.2.2", 1)]
    [InlineData("1.10.0", "1.9.9", 1)]
    [InlineData("1.0.0", "1.0.0-beta.2", 1)]
    [InlineData("1.0.0-beta.10", "1.0.0-beta.2", 1)]
    [InlineData("1.0.0-beta", "1.0.0-alpha", 1)]
    [InlineData("1.0.0", "v1.0.0", 0)]
    public void Ordena_como_SemVer(string a, string b, int sign)
    {
        Assert.True(ReleaseVersion.TryParse(a, out var x));
        Assert.True(ReleaseVersion.TryParse(b, out var y));
        Assert.Equal(sign, Math.Sign(x.CompareTo(y)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3-")]
    [InlineData("viewer-1.2.3")]
    public void Recusa_versao_invalida(string text) => Assert.False(ReleaseVersion.TryParse(text, out _));

    private const string Feed = """
        [
          { "tag_name": "v0.3.0-beta.1", "name": "", "draft": false, "prerelease": true, "html_url": "https://x/b",
            "assets": [ { "name": "OpenWigiDashViewer.msi", "browser_download_url": "https://x/b.msi" },
                        { "name": "OpenWigiDashViewer.apk", "browser_download_url": "https://x/b.apk" },
                        { "name": "SHA256SUMS.txt", "browser_download_url": "https://x/b.txt" } ] },
          { "tag_name": "v0.4.0", "name": "Rascunho", "draft": true, "prerelease": false, "assets": [] },
          { "tag_name": "v0.2.0", "name": "Viewer 0.2.0", "draft": false, "prerelease": false, "html_url": "https://x/2",
            "assets": [ { "name": "OpenWigiDashViewer.msi", "browser_download_url": "https://x/2.msi" },
                        { "name": "SHA256SUMS.txt", "browser_download_url": "https://x/2.txt" } ] },
          { "tag_name": "sdk-v9.0.0", "name": "outra coisa", "draft": false, "prerelease": false, "assets": [] }
        ]
        """;

    [Fact]
    public void Le_as_releases_e_ignora_rascunho_e_tag_estranha()
    {
        var releases = ViewerUpdates.Parse(Feed);
        Assert.Equal(["v0.3.0-beta.1", "v0.2.0"], releases.Select(r => r.Tag));
        Assert.Equal("v0.3.0-beta.1", releases[0].Name);
        Assert.True(releases.All(r => r.CanDownload));
        // O APK (celular) vem à parte: a 0.2.0 do exemplo não tem.
        Assert.Equal("https://x/b.apk", releases[0].ApkUrl);
        Assert.Null(releases[1].ApkUrl);
    }

    [Fact]
    public void Escolhe_a_mais_nova_respeitando_o_canal()
    {
        var releases = ViewerUpdates.Parse(Feed);
        Assert.True(ReleaseVersion.TryParse("0.1.0", out var current));
        Assert.Equal("v0.2.0", ViewerUpdates.PickUpdate(current, releases, includePrerelease: false)?.Tag);
        Assert.Equal("v0.3.0-beta.1", ViewerUpdates.PickUpdate(current, releases, includePrerelease: true)?.Tag);
        Assert.True(ReleaseVersion.TryParse("0.2.0", out var same));
        Assert.Null(ViewerUpdates.PickUpdate(same, releases, includePrerelease: false));
    }

    [Fact]
    public void Acha_a_soma_do_instalador()
    {
        var hash = new string('a', 64);
        var sums = $"{new string('b', 64)}  OpenWigiDashViewer.apk\r\n{hash} *OpenWigiDashViewer.msi\r\n";
        Assert.Equal(hash, ViewerUpdates.FindChecksum(sums, "OpenWigiDashViewer.msi"));
        Assert.Null(ViewerUpdates.FindChecksum(sums, "outro.msi"));
    }

    [Fact]
    public async Task Baixa_e_confere_o_instalador()
    {
        var msi = Encoding.UTF8.GetBytes("instalador de mentira");
        var dir = Path.Combine(Path.GetTempPath(), "viewer-tests", Guid.NewGuid().ToString("N"));
        var release = ViewerUpdates.Parse(Feed)[1];

        var ok = new ViewerUpdates(new HttpClient(new FakeHandler(msi, Convert.ToHexStringLower(SHA256.HashData(msi)))));
        var path = await ok.DownloadInstallerAsync(release, dir);
        Assert.Equal(msi, await File.ReadAllBytesAsync(path));

        var bad = new ViewerUpdates(new HttpClient(new FakeHandler(msi, new string('0', 64))));
        await Assert.ThrowsAsync<InvalidDataException>(() => bad.DownloadInstallerAsync(release, dir + "-ruim"));
        Assert.False(File.Exists(Path.Combine(dir + "-ruim", ViewerUpdates.InstallerAssetName)));
        Assert.False(File.Exists(Path.Combine(dir + "-ruim", ViewerUpdates.InstallerAssetName + ".part")));
    }

    private sealed class FakeHandler(byte[] msi, string hash) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpContent content = request.RequestUri!.AbsolutePath.EndsWith(".txt", StringComparison.Ordinal)
                ? new StringContent($"{hash}  {ViewerUpdates.InstallerAssetName}\n")
                : new ByteArrayContent(msi);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
