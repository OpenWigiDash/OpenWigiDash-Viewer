namespace OpenWigi.Viewer.Tests;

public sealed class DeckWindowStateTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "viewer-decks-" + Guid.NewGuid().ToString("N"));

    private DeckStore Store => new(Path.Combine(_folder, "decks.json"));

    [Fact]
    public void Acha_o_monitor_pelo_nome_e_lugar()
    {
        var placement = new DeckPlacement("DELL", 1920, 0, 10, 20, 800, 200);
        Assert.Equal(1, placement.Find([("DELL", 0, 0), ("DELL", 1920, 0)]));
        // O monitor mudou de lugar na área de trabalho: vale o primeiro de mesmo nome.
        Assert.Equal(0, placement.Find([("DELL", -1920, 0), ("LG", 0, 0)]));
        // Desligado: nenhum (a janela espera ele voltar).
        Assert.Equal(-1, placement.Find([("LG", 0, 0)]));
    }

    [Fact]
    public void Abrir_ao_iniciar_vale_a_escolha_e_sem_ela_o_ultimo_estado()
    {
        Assert.True(new DeckWindowState(Open: true).OpensAtStart);
        Assert.False(new DeckWindowState(Open: false).OpensAtStart);
        Assert.False(new DeckWindowState(Open: true, OpenAtStart: false).OpensAtStart);
        Assert.True(new DeckWindowState(Open: false, OpenAtStart: true).OpensAtStart);

        var store = Store;
        var deck = new SavedDeck(Guid.NewGuid(), "Deck", "http://10.0.0.2:47800/?t=abc", "PC", new DeckWindowState(Open: true));
        store.Save(deck);
        store.Update(deck.Id, d => d with { Window = d.Window! with { OpenAtStart = false } });
        Assert.False(Assert.Single(Store.Load()).Window?.OpensAtStart);
    }

    [Fact]
    public void Troca_o_endereco_do_PC_nos_decks_dele()
    {
        var store = Store;
        store.Save(new SavedDeck(Guid.NewGuid(), "A", "http://10.0.0.2:47800/?t=abc", "PC"));
        store.Save(new SavedDeck(Guid.NewGuid(), "B", "http://10.0.0.9:47800/?t=xyz", "Outro"));
        store.ReplaceLink("http://10.0.0.2:47800/?t=abc", "http://10.0.0.7:47800/?t=abc");

        var decks = Store.Load();
        Assert.Equal("http://10.0.0.7:47800/?t=abc", decks.Single(d => d.Name == "A").Link);
        Assert.Equal("http://10.0.0.9:47800/?t=xyz", decks.Single(d => d.Name == "B").Link);
    }

    [Fact]
    public void Guarda_a_janela_do_deck()
    {
        var store = Store;
        var deck = new SavedDeck(Guid.NewGuid(), "Deck", "http://10.0.0.2:47800/?t=abc", "PC");
        store.Save(deck);
        var placement = new DeckPlacement("\\\\.\\DISPLAY2", 1920, 1080, 0, 0, 1280, 400);
        store.Update(deck.Id, d => d with { Window = new DeckWindowState(Open: true, Placement: placement, Layer: DeckLayer.Bottom) });

        var saved = Assert.Single(Store.Load());
        Assert.True(saved.Window?.Open);
        Assert.Equal(placement, saved.Window?.Placement);
        Assert.Equal(DeckLayer.Bottom, saved.Window?.Layer);
        Assert.Null(store.Update(Guid.NewGuid(), d => d));
    }

    [Fact]
    public void Tela_cheia_fica_salva_com_o_lugar_de_antes()
    {
        var store = Store;
        var deck = new SavedDeck(Guid.NewGuid(), "Deck", "http://10.0.0.2:47800/?t=abc", "PC");
        store.Save(deck);
        var placement = new DeckPlacement("\\\\.\\DISPLAY2", 1920, 0, 40, 30, 800, 200);
        store.Update(deck.Id, d => d with { Window = new DeckWindowState(Open: true, Placement: placement, FullScreen: true) });

        var saved = Assert.Single(Store.Load());
        Assert.True(saved.Window?.FullScreen);
        Assert.Equal(placement, saved.Window?.Placement);
    }

    [Fact]
    public void Deck_antigo_sem_janela_continua_lendo()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "decks.json"),
            """[ { "id": "6d3f2c1e-0000-4000-8000-000000000001", "name": "Velho", "link": "http://10.0.0.2:47800/?t=x" } ]""");
        var deck = Assert.Single(Store.Load());
        Assert.Null(deck.Window);
    }

    [Fact]
    public void Acha_o_deck_pelo_link()
    {
        var store = Store;
        var deck = new SavedDeck(Guid.NewGuid(), "Deck", "http://127.0.0.1:47800/?t=abc");
        store.Save(deck);
        Assert.Equal(deck.Id, store.FindByLink(DeckLink.Parse("127.0.0.1:47800/?t=abc")!)?.Id);
        Assert.Null(store.FindByLink(DeckLink.Parse("http://127.0.0.1:47800/?t=outro")!));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }
}
