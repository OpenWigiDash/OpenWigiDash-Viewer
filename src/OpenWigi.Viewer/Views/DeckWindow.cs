using Avalonia.Controls;

namespace OpenWigi.Viewer.Views;

/// <summary>Windows: um deck numa janela. A tela pedida ao PC é a área da janela.</summary>
public sealed class DeckWindow : Window
{
    private readonly DeckView _view = new();

    public DeckWindow(SavedDeck deck, DeckLink link)
    {
        Title = $"{deck.Name} · OpenWigiDash Viewer";
        Width = 800;
        Height = 480;
        Background = Avalonia.Media.Brushes.Black;
        Content = _view;
        Opened += async (_, _) => await _view.ShowAsync(link);
        Closing += async (_, _) => await _view.StopAsync();
    }
}
