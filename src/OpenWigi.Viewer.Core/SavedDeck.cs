using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenWigi.Viewer;

/// <summary>Um deck que o Viewer guarda: o nome, o link de pareamento e o nome do PC que respondeu.</summary>
/// <param name="Window">No Windows: a janela do deck (lugar, borda, camada e se estava aberta).</param>
public sealed record SavedDeck(Guid Id, string Name, string Link, string? Pc = null, DeckWindowState? Window = null);

/// <summary>Camada da janela do deck no Windows, como a do Dispositivo virtual do Manager.</summary>
public enum DeckLayer
{
    Topmost,
    Normal,
    Bottom,
}

/// <summary>
/// A janela de um deck no Windows. Sem borda por padrão, presa a um ponto de um monitor e sempre por cima.
/// </summary>
/// <param name="Open">Estava aberta quando o Viewer fechou: abre de novo sozinha.</param>
/// <param name="Placement">Onde fica; null = ainda não foi posta em lugar nenhum (abre no modo de mover).</param>
/// <param name="Framed">Com a borda do Windows (barra de título, bordas de redimensionar e o X).</param>
/// <param name="FullScreen">Tela cheia no monitor de <paramref name="Placement"/> (que guarda o tamanho de antes).</param>
/// <param name="OpenAtStart">
/// Abre quando o Viewer inicia (escolha do usuário no card); null = ninguém escolheu ainda, e vale <paramref name="Open"/>
/// (abre se estava aberta quando o Viewer fechou).
/// </param>
public sealed record DeckWindowState(bool Open = false, DeckPlacement? Placement = null, bool Framed = false,
    DeckLayer Layer = DeckLayer.Topmost, bool Rounded = false, bool FullScreen = false, bool? OpenAtStart = null)
{
    /// <summary>Se o deck abre sozinho quando o Viewer inicia.</summary>
    public bool OpensAtStart => OpenAtStart ?? Open;
}

/// <summary>
/// O lugar da janela, em pixels, relativo ao canto do monitor. Guardado pelo monitor (o nome que o Windows dá a ele e
/// onde ele começa na área de trabalho), não pela área de trabalho: se o monitor sair, a janela espera ele voltar.
/// </summary>
public sealed record DeckPlacement(string Monitor, int MonitorX, int MonitorY, int X, int Y, int Width, int Height)
{
    /// <summary>
    /// Qual dos monitores ligados é o desta janela: o de mesmo nome no mesmo lugar; senão, o primeiro de mesmo nome
    /// (o monitor mudou de lugar na área de trabalho); senão, nenhum (a janela espera).
    /// </summary>
    public int Find(IReadOnlyList<(string Name, int X, int Y)> monitors)
    {
        var byName = -1;
        for (var i = 0; i < monitors.Count; i++)
        {
            if (!string.Equals(monitors[i].Name, Monitor, StringComparison.Ordinal))
                continue;
            if (monitors[i].X == MonitorX && monitors[i].Y == MonitorY)
                return i;
            if (byName < 0)
                byName = i;
        }
        return byName;
    }
}

/// <summary>A lista de decks salvos, num JSON na pasta de dados do app.</summary>
public sealed class DeckStore(string path)
{
    private readonly Lock _gate = new();

    public string Path { get; } = path;

    public event Action? Changed;

    public IReadOnlyList<SavedDeck> Load()
    {
        lock (_gate)
        {
            try
            {
                return File.Exists(Path) ? JsonSerializer.Deserialize(File.ReadAllText(Path), DeckJson.Default.ListSavedDeck) ?? [] : [];
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                return [];
            }
        }
    }

    public void Save(SavedDeck deck)
    {
        lock (_gate)
        {
            var decks = Load().ToList();
            var index = decks.FindIndex(d => d.Id == deck.Id);
            if (index < 0)
                decks.Add(deck);
            else
                decks[index] = deck;
            Write(decks);
        }
        Changed?.Invoke();
    }

    /// <summary>Muda um deck salvo; não faz nada se ele foi removido.</summary>
    /// <summary>O PC mudou de endereço: troca o link antigo pelo novo em todo deck que usava o antigo.</summary>
    public void ReplaceLink(string oldLink, string newLink)
    {
        lock (_gate)
        {
            var decks = Load().ToList();
            var changed = false;
            for (var i = 0; i < decks.Count; i++)
            {
                if (decks[i].Link != oldLink && DeckLink.Parse(decks[i].Link)?.ToString() != oldLink)
                    continue;
                decks[i] = decks[i] with { Link = newLink };
                changed = true;
            }
            if (!changed)
                return;
            Write(decks);
        }
        Changed?.Invoke();
    }

    public SavedDeck? Update(Guid id, Func<SavedDeck, SavedDeck> change)
    {
        SavedDeck? updated;
        lock (_gate)
        {
            var decks = Load().ToList();
            var index = decks.FindIndex(d => d.Id == id);
            if (index < 0)
                return null;
            updated = decks[index] = change(decks[index]);
            Write(decks);
        }
        Changed?.Invoke();
        return updated;
    }

    /// <summary>O deck salvo com este link (o mesmo PC e o mesmo código), se houver.</summary>
    public SavedDeck? FindByLink(DeckLink link) =>
        Load().FirstOrDefault(d => DeckLink.Parse(d.Link) is { } saved && saved.Token == link.Token
            && string.Equals(saved.Authority, link.Authority, StringComparison.OrdinalIgnoreCase));

    public void Remove(Guid id)
    {
        lock (_gate)
            Write(Load().Where(d => d.Id != id).ToList());
        Changed?.Invoke();
    }

    private void Write(List<SavedDeck> decks)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temp = Path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(decks, DeckJson.Default.ListSavedDeck));
        File.Move(temp, Path, overwrite: true);
    }
}

// JSON gerado na compilação: o iOS e o Android cortam o código não usado (trimming), e a reflexão do
// JsonSerializer quebraria lá.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(List<SavedDeck>))]
internal sealed partial class DeckJson : JsonSerializerContext;
