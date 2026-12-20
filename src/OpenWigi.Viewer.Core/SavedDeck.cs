using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenWigi.Viewer;

/// <summary>Um deck que o Viewer guarda: o nome, o link de pareamento e o nome do PC que respondeu.</summary>
public sealed record SavedDeck(Guid Id, string Name, string Link, string? Pc = null);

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
