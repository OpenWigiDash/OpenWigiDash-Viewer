namespace OpenWigi.Viewer.Tests;

public sealed class ViewerSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "viewer-settings-" + Guid.NewGuid().ToString("N"));

    private ViewerSettingsStore Store => new(Path.Combine(_folder, "settings.json"));

    [Fact]
    public void Sem_arquivo_estavel_fica_fora_da_beta()
    {
        Assert.True(ReleaseVersion.TryParse("0.1.0", out var current));
        Assert.False(Store.Load(current).BetaUpdates);
    }

    [Fact]
    public void Sem_arquivo_quem_esta_numa_beta_continua_na_beta()
    {
        Assert.True(ReleaseVersion.TryParse("0.2.0-beta.1", out var current));
        Assert.True(Store.Load(current).BetaUpdates);
    }

    [Fact]
    public void Guarda_a_escolha_e_avisa()
    {
        var store = Store;
        ViewerSettings? seen = null;
        store.Changed += s => seen = s;
        store.Save(new ViewerSettings(BetaUpdates: true));
        Assert.True(seen?.BetaUpdates);
        Assert.True(Store.Load().BetaUpdates);

        // A escolha salva vale mais que a versão instalada.
        Assert.True(ReleaseVersion.TryParse("0.2.0-beta.1", out var beta));
        store.Save(new ViewerSettings(BetaUpdates: false));
        Assert.False(Store.Load(beta).BetaUpdates);
    }

    [Fact]
    public void Arquivo_estragado_volta_ao_padrao()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{ isso não é json");
        Assert.False(Store.Load().BetaUpdates);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }
}
