using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenWigi.Viewer;

/// <summary>
/// Ajustes do Viewer. <see cref="BetaUpdates"/> é a chave "versões de teste (beta)", como a do Manager: ligada, o
/// aviso de versão nova também oferece as pré-lançamento (vX.Y.Z-beta.N).
/// </summary>
public sealed record ViewerSettings(bool BetaUpdates = false);

/// <summary>Os ajustes num JSON na pasta de dados do app.</summary>
public sealed class ViewerSettingsStore(string path)
{
    private readonly Lock _gate = new();

    public string Path { get; } = path;

    public event Action<ViewerSettings>? Changed;

    /// <summary>
    /// Sem arquivo (primeira vez), quem já está numa beta continua no canal beta: foi instalada de propósito.
    /// </summary>
    public ViewerSettings Load(ReleaseVersion? current = null)
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(Path))
                    return JsonSerializer.Deserialize(File.ReadAllText(Path), SettingsJson.Default.ViewerSettings) ?? new();
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
            }
            return new(BetaUpdates: current?.IsPrerelease == true);
        }
    }

    public void Save(ViewerSettings settings)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var temp = Path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, SettingsJson.Default.ViewerSettings));
            File.Move(temp, Path, overwrite: true);
        }
        Changed?.Invoke(settings);
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(ViewerSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
