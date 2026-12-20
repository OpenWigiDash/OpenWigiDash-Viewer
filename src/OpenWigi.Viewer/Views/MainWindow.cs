using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace OpenWigi.Viewer.Views;

/// <summary>Windows: a lista de decks. Cada deck abre na própria janela, e várias podem ficar abertas.</summary>
public sealed class MainWindow : Window
{
    private readonly HomeView _home = new();

    public MainWindow()
    {
        Title = "OpenWigiDash Viewer";
        Width = 560;
        Height = 620;
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OpenWigi.Viewer/Assets/viewer.ico")));
        _home.Open += deck => DesktopDecks.OpenDeck(deck);
        var update = new UpdateBar();
        DockPanel.SetDock(update, Dock.Top);
        var dock = new DockPanel();
        dock.Children.Add(update);
        var options = new StackPanel { Margin = new Thickness(20, 6, 20, 10), Spacing = 2 };
        if (DesktopDecks.Startup is { } startup)
        {
            var atLogon = new CheckBox
            {
                Content = "Abrir com o Windows (os decks que estavam abertos voltam sozinhos)",
                IsChecked = startup.Enabled,
            };
            atLogon.IsCheckedChanged += (_, _) => startup.Enabled = atLogon.IsChecked == true;
            options.Children.Add(atLogon);
        }
        if (update.Enabled)
        {
            // A chave "versões de teste (beta)", como a de Ajustes do Manager.
            var current = ReleaseVersion.Of(System.Reflection.Assembly.GetEntryAssembly() ?? typeof(App).Assembly);
            var beta = new CheckBox
            {
                Content = "Receber versões de teste (beta) do Viewer",
                IsChecked = App.Settings.Load(current).BetaUpdates,
            };
            ToolTip.SetTip(beta, "As versões beta trazem novidades antes, mas podem ter problemas. Ao desligar, você fica " +
                "nesta versão até sair a próxima estável.");
            beta.IsCheckedChanged += (_, _) =>
                App.Settings.Save(App.Settings.Load(current) with { BetaUpdates = beta.IsChecked == true });
            options.Children.Add(beta);
        }
        if (options.Children.Count > 0)
        {
            DockPanel.SetDock(options, Dock.Bottom);
            dock.Children.Add(options);
        }
        dock.Children.Add(_home);
        Content = dock;

        // Fechar a lista com decks na tela só esconde a lista (eles continuam); sem decks, o Viewer sai.
        Closing += (_, e) =>
        {
            if (e.CloseReason is WindowCloseReason.WindowClosing && DesktopDecks.HomeClosing())
                e.Cancel = true;
        };
    }

    public void ShowError(string message) => _home.ShowError(message);
}
