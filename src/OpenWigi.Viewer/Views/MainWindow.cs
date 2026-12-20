using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Windows: a janela principal, com o menu à esquerda (Decks, Ajustes, Sobre). Cada deck abre na própria janela, e
/// várias podem ficar abertas.
/// </summary>
public sealed class MainWindow : Window
{
    private readonly HomeView _home = new(desktop: true);
    private readonly SettingsView _settings;
    private readonly AboutView _about;
    private readonly ContentControl _page = new();
    private readonly List<(Button Button, Control Page)> _nav = [];

    public MainWindow()
    {
        Title = "OpenWigiDash Viewer";
        Width = 900;
        Height = 620;
        MinWidth = 640;
        MinHeight = 420;
        Background = ViewerTheme.Window;
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OpenWigi.Viewer/Assets/viewer.ico")));
        _home.Open += deck => DesktopDecks.OpenDeck(deck);
        var update = new UpdateBar();
        _settings = new SettingsView(update, update.Current);
        _about = new AboutView(update.Current);

        var nav = new DockPanel { Background = ViewerTheme.Nav, Width = 200 };
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(18, 18, 12, 18),
            Children =
            {
                new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://OpenWigi.Viewer/Assets/logo.png"))), Width = 36, Height = 36 },
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = "OpenWigiDash", FontWeight = FontWeight.SemiBold, FontSize = 14, Foreground = ViewerTheme.Text },
                        new TextBlock { Text = "Viewer", FontSize = 11.5, Foreground = ViewerTheme.Muted },
                    },
                },
            },
        };
        DockPanel.SetDock(brand, Dock.Top);
        nav.Children.Add(brand);
        var version = new TextBlock
        {
            Text = update.Current is { } v ? $"Versão {v}" : "Versão de desenvolvimento",
            FontSize = 11.5,
            Foreground = ViewerTheme.Muted,
            Margin = new Thickness(20, 10, 12, 14),
        };
        DockPanel.SetDock(version, Dock.Bottom);
        nav.Children.Add(version);
        var items = new StackPanel { Spacing = 4, Margin = new Thickness(10, 0) };
        items.Children.Add(NavItem("▦", "Decks", _home));
        items.Children.Add(NavItem("⚙", "Ajustes", _settings));
        items.Children.Add(NavItem("ⓘ", "Sobre", _about));
        nav.Children.Add(items);

        var content = new DockPanel();
        DockPanel.SetDock(update, Dock.Top);
        content.Children.Add(update);
        content.Children.Add(_page);

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(content, 1);
        root.Children.Add(nav);
        root.Children.Add(content);
        Content = root;
        Show(_home);

        // Fechar a janela só a esconde: o Viewer fica no ícone da bandeja, com os decks na tela.
        Closing += (_, e) =>
        {
            if (e.CloseReason is WindowCloseReason.WindowClosing && DesktopDecks.HomeClosing())
                e.Cancel = true;
        };
    }

    private Button NavItem(string glyph, string text, Control page)
    {
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 9),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(3, 0, 0, 0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = glyph, Width = 18, TextAlignment = TextAlignment.Center },
                    new TextBlock { Text = text, FontSize = 14 },
                },
            },
        };
        button.Click += (_, _) => Show(page);
        _nav.Add((button, page));
        return button;
    }

    private void Show(Control page)
    {
        _page.Content = page;
        foreach (var (button, target) in _nav)
        {
            var on = target == page;
            button.Background = on ? ViewerTheme.Selected : Brushes.Transparent;
            button.BorderBrush = on ? ViewerTheme.Accent : Brushes.Transparent;
            button.Foreground = on ? ViewerTheme.Text : ViewerTheme.Muted;
        }
        if (page == _settings)
            _settings.Refresh();
    }

    public void ShowError(string message)
    {
        Show(_home);
        _home.ShowError(message);
    }
}
