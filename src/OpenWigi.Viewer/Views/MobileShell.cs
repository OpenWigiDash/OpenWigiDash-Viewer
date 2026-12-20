using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Celular: as mesmas páginas do Windows (Decks, Ajustes, Sobre), com as abas embaixo no lugar do menu lateral. O deck
/// aberto ocupa a tela toda (um por vez); para voltar: o voltar do Android, ou um toque na faixa do alto da tela.
/// </summary>
public sealed class MobileShell : UserControl
{
    private readonly HomeView _home = new(desktop: false);
    private readonly DeckView _deck = new() { ShowBackButton = true };
    private readonly ContentControl _page = new();
    private readonly DockPanel _tabsShell = new() { Background = ViewerTheme.Window };
    private readonly List<(Button Button, Control Page)> _tabs = [];

    public MobileShell()
    {
        var current = ReleaseVersion.Of(System.Reflection.Assembly.GetEntryAssembly() ?? typeof(App).Assembly);
        var bar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            Background = ViewerTheme.Nav,
        };
        AddTab(bar, 0, "▦", "Decks", _home);
        AddTab(bar, 1, "⚙", "Ajustes", new SettingsView(null, current));
        AddTab(bar, 2, "ⓘ", "Sobre", new AboutView(current, desktop: false));
        DockPanel.SetDock(bar, Dock.Bottom);
        _tabsShell.Children.Add(bar);
        _tabsShell.Children.Add(_page);
        ShowTab(_home);

        _home.Open += async deck =>
        {
            if (DeckLink.Parse(deck.Link) is not { } link)
                return;
            Content = _deck;
            Background = Brushes.Black;
            await _deck.ShowAsync(link);
        };
        _deck.BackRequested += async () => await BackAsync();
        _deck.TopEdgeTapped += async () => await BackAsync();
        Content = _tabsShell;
        Background = ViewerTheme.Window;
    }

    private void AddTab(Grid bar, int column, string glyph, string text, Control page)
    {
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0, 3, 0, 0),
            CornerRadius = new CornerRadius(0),
            Padding = new Thickness(0, 8),
            Content = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = glyph, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = text, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center },
                },
            },
        };
        button.Click += (_, _) => ShowTab(page);
        Grid.SetColumn(button, column);
        bar.Children.Add(button);
        _tabs.Add((button, page));
    }

    private void ShowTab(Control page)
    {
        _page.Content = page;
        foreach (var (button, target) in _tabs)
        {
            var on = target == page;
            button.BorderBrush = on ? ViewerTheme.Accent : Brushes.Transparent;
            button.Foreground = on ? ViewerTheme.Accent : ViewerTheme.Muted;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is not { } top)
            return;
        // Notch e cantos: o app desenha a tela toda (preto atrás), e o conteúdo fica dentro da área segura, para a
        // câmera não cobrir tile nenhum.
        if (top.InsetsManager is { } insets)
        {
            insets.DisplayEdgeToEdgePreference = true;
            Padding = insets.SafeAreaPadding;
            insets.SafeAreaChanged += (_, args) => Padding = args.SafeAreaPadding;
        }
        top.BackRequested += async (_, args) =>
            {
                if (Content == _deck)
                {
                    args.Handled = true;
                    await BackAsync();
                }
                else if (_page.Content != _home)
                {
                    args.Handled = true;
                    ShowTab(_home);
                }
            };
    }

    private async Task BackAsync()
    {
        await _deck.StopAsync();
        Content = _tabsShell;
        Background = ViewerTheme.Window;
    }
}
