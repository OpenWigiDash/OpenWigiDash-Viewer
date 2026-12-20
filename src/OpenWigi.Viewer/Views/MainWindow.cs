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
        Content = new DockPanel { Children = { update, home } };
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
