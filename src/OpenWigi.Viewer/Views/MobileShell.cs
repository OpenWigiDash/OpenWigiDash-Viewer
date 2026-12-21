using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Celular: as mesmas páginas do Windows (Decks, Ajustes, Sobre), com as abas embaixo no lugar do menu lateral e a
/// faixa de versão nova no alto. O deck aberto ocupa a tela toda, sem as barras do sistema (um por vez); para voltar:
/// o voltar do Android, ou um toque na faixa do alto da tela.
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
        var update = new UpdateBar(mobile: true);
        AddTab(bar, 1, "⚙", "Ajustes", new SettingsView(update, current));
        AddTab(bar, 2, "ⓘ", "Sobre", new AboutView(current, desktop: false));
        DockPanel.SetDock(bar, Dock.Bottom);
        _tabsShell.Children.Add(bar);
        DockPanel.SetDock(update, Dock.Top);
        _tabsShell.Children.Add(update);
        _tabsShell.Children.Add(_page);
        ShowTab(_home);

        _home.Open += async deck =>
        {
            if (DeckLink.Parse(deck.Link) is not { } link)
                return;
            Content = _deck;
            Background = Brushes.Black;
            SetDeckMode(true);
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
        if (page is SettingsView settings)
            settings.Refresh();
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
        // Notch, cantos e barras do Android: o app desenha a tela toda, e o conteúdo fica dentro da área segura, para
        // a câmera e as barras não cobrirem nada. Quem aplica a margem é só este controle: o Avalonia também aplica
        // sozinho (AutoSafeAreaPadding) no conteúdo do TopLevel, e as duas juntas davam margem dobrada ao abrir o app.
        if (top.InsetsManager is { } insets)
        {
            TopLevel.SetAutoSafeAreaPadding(this, false);
            if (top.Content is Control root && root != this)
                TopLevel.SetAutoSafeAreaPadding(root, false);
            insets.DisplayEdgeToEdgePreference = true;
            insets.SafeAreaChanged += (_, _) => UpdateSafeArea();
            SetDeckMode(Content == _deck);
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
        SetDeckMode(false);
    }

    // Tela cheia (sem barra de status e de navegação; um gesto da borda mostra por um instante) só com o deck aberto.
    // Nas abas, as barras ficam à vista com ícones claros, e o conteúdo fica abaixo delas pela área segura.
    private void SetDeckMode(bool deck)
    {
        if (TopLevel.GetTopLevel(this)?.InsetsManager is not { } insets)
            return;
        insets.IsSystemBarVisible = !deck;
        // As barras aparecem ou somem um pouco depois: lê a área segura agora e de novo depois do próximo layout.
        UpdateSafeArea();
        Avalonia.Threading.Dispatcher.UIThread.Post(UpdateSafeArea, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void UpdateSafeArea()
    {
        if (TopLevel.GetTopLevel(this)?.InsetsManager is { } insets)
            Padding = insets.SafeAreaPadding;
    }
}
