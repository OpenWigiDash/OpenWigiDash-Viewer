using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using OpenWigi.Viewer.Views;

namespace OpenWigi.Viewer;

public partial class App : Application
{
    /// <summary>Os decks salvos, na pasta de dados do app (no celular, a pasta privada dele).</summary>
    public static DeckStore Decks { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenWigiDash", "Viewer", "decks.json"));

    /// <summary>Os ajustes do Viewer (hoje, só a chave das versões beta).</summary>
    public static ViewerSettingsStore Settings { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenWigiDash", "Viewer", "settings.json"));

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Windows: a janela principal com a lista, e cada deck na própria janela.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            DesktopDecks.Start(desktop, desktop.Args ?? []);
        // Android.
        else if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MobileShell();
        // iOS: um deck por vez, em tela cheia.
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
            single.MainView = new MobileShell();

        base.OnFrameworkInitializationCompleted();
    }
}
