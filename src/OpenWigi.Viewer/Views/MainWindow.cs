using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace OpenWigi.Viewer.Views;

/// <summary>Windows: a lista de decks. Cada deck abre na própria janela, e várias podem ficar abertas.</summary>
public sealed class MainWindow : Window
{
    private readonly Dictionary<Guid, DeckWindow> _open = [];

    public MainWindow()
    {
        Title = "OpenWigiDash Viewer";
        Width = 560;
        Height = 620;
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OpenWigi.Viewer/Assets/viewer.ico")));
        var home = new HomeView();
        home.Open += OpenDeck;
        var update = new UpdateBar();
        DockPanel.SetDock(update, Dock.Top);
        var dock = new DockPanel();
        dock.Children.Add(update);
        if (update.Enabled)
        {
            // A chave "versões de teste (beta)", como a de Ajustes do Manager.
            var current = ReleaseVersion.Of(System.Reflection.Assembly.GetEntryAssembly() ?? typeof(App).Assembly);
            var beta = new CheckBox
            {
                Content = "Receber versões de teste (beta) do Viewer",
                IsChecked = App.Settings.Load(current).BetaUpdates,
                Margin = new Thickness(20, 6, 20, 10),
            };
            ToolTip.SetTip(beta, "As versões beta trazem novidades antes, mas podem ter problemas. Ao desligar, você fica " +
                "nesta versão até sair a próxima estável.");
            beta.IsCheckedChanged += (_, _) =>
                App.Settings.Save(App.Settings.Load(current) with { BetaUpdates = beta.IsChecked == true });
            DockPanel.SetDock(beta, Dock.Bottom);
            dock.Children.Add(beta);
        }
        dock.Children.Add(home);
        Content = dock;
    }

    private void OpenDeck(SavedDeck deck)
    {
        if (_open.TryGetValue(deck.Id, out var existing))
        {
            existing.Activate();
            return;
        }
        if (DeckLink.Parse(deck.Link) is not { } link)
            return;
        var window = new DeckWindow(deck, link) { Icon = Icon };
        window.Closed += (_, _) => _open.Remove(deck.Id);
        _open[deck.Id] = window;
        window.Show();
    }
}
