using Avalonia.Controls;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Celular: a lista de decks, e o deck aberto ocupando a tela toda (um por vez). Para voltar à lista: o voltar do
/// Android, ou um toque na faixa do alto da tela.
/// </summary>
public sealed class MobileShell : UserControl
{
    private readonly HomeView _home = new();
    private readonly DeckView _deck = new() { ShowBackButton = true };

    public MobileShell()
    {
        _home.Open += async deck =>
        {
            if (DeckLink.Parse(deck.Link) is not { } link)
                return;
            Content = _deck;
            await _deck.ShowAsync(link);
        };
        _deck.BackRequested += async () => await BackAsync();
        _deck.TopEdgeTapped += async () => await BackAsync();
        Content = _home;
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } top)
            top.BackRequested += async (_, args) =>
            {
                if (Content == _deck)
                {
                    args.Handled = true;
                    await BackAsync();
                }
            };
    }

    private async Task BackAsync()
    {
        await _deck.StopAsync();
        Content = _home;
    }
}
