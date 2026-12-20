using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// A lista de decks salvos e o "Adicionar deck": cola o link de pareamento que o OpenWigiDash do PC mostra em
/// Conexões (o mesmo do QR). O Viewer confere o link com o PC antes de salvar.
/// </summary>
public sealed class HomeView : UserControl
{
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly TextBox _link = new() { PlaceholderText = "http://192.168.0.10:47800/?t=…" };
    private readonly TextBox _name = new() { PlaceholderText = "Nome (opcional, ex.: Deck do escritório)" };
    private readonly Button _add = new() { Content = "Adicionar deck" };
    private readonly TextBlock _error = new() { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap, IsVisible = false };

    public HomeView()
    {
        _add.Click += async (_, _) => await AddAsync();
        var title = new TextBlock { Text = "OpenWigiDash Viewer", FontSize = 22, FontWeight = FontWeight.SemiBold };
        var hint = new TextBlock
        {
            Text = "No OpenWigiDash do PC, abra Conexões > Dispositivos na rede, pareie este aparelho e cole aqui o link " +
                "(o mesmo do QR).",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.75,
        };
        var addCard = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14),
            Child = new StackPanel { Spacing = 8, Children = { hint, _link, _name, _add, _error } },
        };
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 16,
                MaxWidth = 640,
                Children = { title, _list, addCard },
            },
        };
        App.Decks.Changed += () => Dispatcher.UIThread.Post(Refresh);
        Refresh();
    }

    /// <summary>Pediu para abrir o deck.</summary>
    public event Action<SavedDeck>? Open;

    private void Refresh()
    {
        _list.Children.Clear();
        var decks = App.Decks.Load();
        if (decks.Count == 0)
        {
            _list.Children.Add(new TextBlock { Text = "Nenhum deck ainda.", Opacity = 0.6 });
            return;
        }
        foreach (var deck in decks)
        {
            var open = new Button { Content = "Abrir" };
            open.Click += (_, _) => Open?.Invoke(deck);
            var remove = new Button { Content = "Remover" };
            remove.Click += (_, _) => App.Decks.Remove(deck.Id);
            var info = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = deck.Name, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = deck.Pc is { } pc ? $"PC: {pc}" : DeckLink.Parse(deck.Link)?.Authority ?? deck.Link, Opacity = 0.6, FontSize = 12 },
                },
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { open, remove } };
            var row = new DockPanel { Children = { buttons, info } };
            DockPanel.SetDock(buttons, Dock.Right);
            _list.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8),
                Child = row,
            });
        }
    }

    private async Task AddAsync()
    {
        ShowError(null);
        if (DeckLink.Parse(_link.Text) is not { } link)
        {
            ShowError("Isso não é um link de pareamento. Ele termina com ?t= e um código.");
            return;
        }
        _add.IsEnabled = false;
        try
        {
            var (pc, error) = await DeckClient.CheckAsync(link);
            if (error is not null)
            {
                ShowError(error);
                return;
            }
            var name = string.IsNullOrWhiteSpace(_name.Text) ? $"Deck de {pc}" : _name.Text.Trim();
            App.Decks.Save(new SavedDeck(Guid.NewGuid(), name, link.ToString(), pc));
            _link.Text = string.Empty;
            _name.Text = string.Empty;
        }
        finally
        {
            _add.IsEnabled = true;
        }
    }

    private void ShowError(string? text)
    {
        _error.Text = text;
        _error.IsVisible = text is not null;
    }
}
