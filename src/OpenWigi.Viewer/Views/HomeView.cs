using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// A página Decks: os decks salvos em cards e o "Adicionar deck", que pede o link de pareamento que o OpenWigiDash do
/// PC mostra em Conexões (o mesmo do QR). O Viewer confere o link com o PC antes de salvar. No Windows cada card
/// mostra se o deck está na tela e tem "Mover e ajustar" e "Fechar".
/// </summary>
public sealed class HomeView : UserControl
{
    private readonly bool _desktop;
    private readonly UniformGrid _list;
    private readonly TextBlock _empty = new()
    {
        Text = "Nenhum deck ainda. Toque em \"Adicionar deck\" e digite o código (ou cole o link) que o OpenWigiDash do PC mostra.",
        Foreground = ViewerTheme.Muted,
        TextWrapping = TextWrapping.Wrap,
    };
    private readonly TextBox _link = new() { PlaceholderText = "Código (ex.: 482 913) ou link http://…/?t=…" };
    private readonly Button _scan = ViewerTheme.Secondary("Ler QR");
    private readonly TextBox _name = new() { PlaceholderText = "Nome (opcional, ex.: Deck do escritório)" };
    private readonly Button _add = ViewerTheme.Primary("Adicionar");
    private readonly Button _cancel = ViewerTheme.Secondary("Cancelar");
    private readonly Button _showAdd = ViewerTheme.Primary("+ Adicionar deck");
    private readonly Border _addCard;
    private readonly TextBlock _error = new() { Foreground = ViewerTheme.Error, TextWrapping = TextWrapping.Wrap, IsVisible = false };

    /// <summary>
    /// Lê um QR com a câmera e devolve o texto dele (null = cancelou). Só existe onde há câmera: o Android põe o leitor
    /// do Google Play Services aqui; sem ele, o botão "Ler QR" não aparece.
    /// </summary>
    public static Func<Task<string?>>? ScanQr { get; set; }

    public HomeView(bool desktop = false)
    {
        _desktop = desktop;
        _list = new UniformGrid { Columns = desktop ? 2 : 1, ColumnSpacing = 14, RowSpacing = 14 };
        _add.Click += async (_, _) => await AddAsync();
        _cancel.Click += (_, _) => ShowAddForm(false);
        _showAdd.Click += (_, _) => ShowAddForm(true);
        _scan.IsVisible = ScanQr is not null;
        _scan.Click += async (_, _) => await ScanAsync();
        var hint = new TextBlock
        {
            Text = "No OpenWigiDash do PC, abra Conexões > Dispositivos na rede e pareie este aparelho. Digite aqui o código " +
                "de 6 dígitos que aparece lá" + (ScanQr is null ? " ou cole o link." : ", leia o QR ou cole o link."),
            TextWrapping = TextWrapping.Wrap,
            Foreground = ViewerTheme.Muted,
        };
        _addCard = ViewerTheme.CardOf(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Adicionar deck", FontWeight = FontWeight.SemiBold, FontSize = 15, Foreground = ViewerTheme.Text },
                hint,
                _link,
                _name,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _add, _scan, _cancel } },
                _error,
            },
        });
        _addCard.IsVisible = false;

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        header.Children.Add(ViewerTheme.PageTitle("Decks", "Painéis que o OpenWigiDash de outros PCs (ou deste) mostra aqui."));
        _showAdd.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(_showAdd, 1);
        header.Children.Add(_showAdd);

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = desktop ? new Thickness(26, 22) : new Thickness(16),
                Spacing = 16,
                Children = { header, _addCard, _empty, _list },
            },
        };
        App.Decks.Changed += () => Dispatcher.UIThread.Post(Refresh);
        if (desktop)
            DesktopDecks.Changed += Refresh;
        Refresh();
    }

    /// <summary>Pediu para abrir o deck.</summary>
    public event Action<SavedDeck>? Open;

    private void ShowAddForm(bool show)
    {
        _addCard.IsVisible = show;
        _showAdd.IsVisible = !show;
        if (show)
            _link.Focus();
        else
            ShowError(null);
    }

    private void Refresh()
    {
        _list.Children.Clear();
        var decks = App.Decks.Load();
        _empty.IsVisible = decks.Count == 0;
        // Sem deck nenhum, o formulário já vem aberto (no celular é a primeira coisa a fazer).
        if (decks.Count == 0 && !_addCard.IsVisible)
            ShowAddForm(true);
        foreach (var deck in decks)
            _list.Children.Add(CardFor(deck));
    }

    private Control CardFor(SavedDeck deck)
    {
        var status = _desktop ? DesktopDecks.StatusOf(deck.Id) : DeckStatus.Closed;
        var name = new TextBlock
        {
            Text = deck.Name,
            FontWeight = FontWeight.SemiBold,
            FontSize = 15,
            Foreground = ViewerTheme.Text,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var pc = new TextBlock
        {
            Text = PcLine(deck),
            FontSize = 12,
            Foreground = ViewerTheme.Muted,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        var nameArea = new Panel();
        top.Children.Add(new StackPanel { Spacing = 1, Children = { nameArea, pc } });
        if (_desktop)
        {
            var chip = status switch
            {
                DeckStatus.OnScreen => ViewerTheme.Chip(MonitorName(deck) is { } m ? $"Na tela · {m}" : "Na tela", "#0F3B2E", "#5BE3A8"),
                DeckStatus.WaitingMonitor => ViewerTheme.Chip("Esperando o monitor", "#4A3A10", "#FFC53D"),
                _ => ViewerTheme.Chip("Fechado", "#2A2F45", "#9AA7C7"),
            };
            ToolTip.SetTip(chip, status switch
            {
                DeckStatus.WaitingMonitor => "O monitor onde este deck fica não está ligado. Ele aparece sozinho quando o monitor voltar.",
                DeckStatus.OnScreen => "Aberto na própria janela.",
                _ => "Não está na tela.",
            });
            chip.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(chip, 1);
            top.Children.Add(chip);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (status == DeckStatus.Closed)
        {
            var open = ViewerTheme.Primary("Abrir");
            open.Click += (_, _) => Open?.Invoke(deck);
            buttons.Children.Add(open);
        }
        else
        {
            var edit = ViewerTheme.Secondary("Mover e ajustar");
            edit.Click += (_, _) => DesktopDecks.Edit(deck.Id);
            edit.IsEnabled = status == DeckStatus.OnScreen;
            var close = ViewerTheme.Secondary("Fechar");
            close.Click += (_, _) => DesktopDecks.CloseDeck(deck.Id);
            buttons.Children.Add(edit);
            buttons.Children.Add(close);
        }

        var more = new Button
        {
            Content = "⋯",
            FontSize = 16,
            Padding = new Thickness(10, 2),
            Background = Brushes.Transparent,
            Foreground = ViewerTheme.Muted,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        ToolTip.SetTip(more, "Mais opções");
        var remove = new MenuItem { Header = "Remover deck" };
        remove.Click += (_, _) => App.Decks.Remove(deck.Id);

        // Renomear: o nome vira uma caixa de texto no próprio cartão. Enter (ou sair da caixa) grava; Esc desiste.
        // O nome é só deste aparelho (o Manager continua com o dele).
        var nameBox = new TextBox
        {
            Text = deck.Name,
            FontSize = 15,
            MaxLength = 60,
            IsVisible = false,
        };
        var renaming = false;
        void FinishRename(bool save)
        {
            if (!renaming)
                return;
            renaming = false;
            var text = nameBox.Text?.Trim();
            nameBox.IsVisible = false;
            name.IsVisible = true;
            if (save && !string.IsNullOrEmpty(text) && text != deck.Name)
                App.Decks.Update(deck.Id, d => d with { Name = text });
        }
        nameBox.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Escape)
            {
                e.Handled = true;
                FinishRename(save: e.Key == Key.Enter);
            }
        };
        nameBox.LostFocus += (_, _) => FinishRename(save: true);
        var rename = new MenuItem { Header = "Renomear" };
        rename.Click += (_, _) =>
        {
            renaming = true;
            nameBox.Text = deck.Name;
            name.IsVisible = false;
            nameBox.IsVisible = true;
            Dispatcher.UIThread.Post(() =>
            {
                nameBox.Focus();
                nameBox.SelectAll();
            }, DispatcherPriority.Input);
        };
        more.Flyout = new MenuFlyout { Items = { rename, remove } };
        nameArea.Children.Add(name);
        nameArea.Children.Add(nameBox);

        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(more, 1);
        bottom.Children.Add(buttons);
        bottom.Children.Add(more);

        var card = new StackPanel { Spacing = 12, Children = { top, bottom } };
        if (_desktop)
        {
            // Quais decks abrem sozinhos quando o Viewer inicia (também com o Windows). Sem escolha ainda: os que
            // estavam abertos quando ele fechou.
            var atStart = new CheckBox
            {
                Content = "Abrir quando o Viewer iniciar",
                IsChecked = deck.Window?.OpensAtStart ?? false,
                Foreground = ViewerTheme.Muted,
                FontSize = 13,
            };
            atStart.IsCheckedChanged += (_, _) => App.Decks.Update(deck.Id,
                d => d with { Window = (d.Window ?? new DeckWindowState()) with { OpenAtStart = atStart.IsChecked == true } });
            card.Children.Insert(1, atStart);
        }
        return ViewerTheme.CardOf(card);
    }

    private static string PcLine(SavedDeck deck)
    {
        var address = DeckLink.Parse(deck.Link)?.Authority;
        if (deck.Pc is not { } pc)
            return address ?? deck.Link;
        if (address is not null && (address.StartsWith("127.", StringComparison.Ordinal) || address.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)))
            return $"Este PC ({pc})";
        return address is null ? pc : $"{pc} · {address}";
    }

    // "\\.\DISPLAY2" vira "Monitor 2"; um nome de verdade (ex.: "DELL U2720Q") fica como está.
    private static string? MonitorName(SavedDeck deck)
    {
        if (deck.Window?.Placement?.Monitor is not { Length: > 0 } monitor)
            return null;
        const string prefix = @"\\.\DISPLAY";
        return monitor.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? $"Monitor {monitor[prefix.Length..]}" : monitor;
    }

    private async Task ScanAsync()
    {
        if (ScanQr is null)
            return;
        ShowError(null);
        try
        {
            if (await ScanQr() is not { Length: > 0 } text)
                return;
            if (DeckLink.Parse(text) is null)
            {
                ShowError("Esse QR não é de pareamento do OpenWigiDash.");
                return;
            }
            _link.Text = text;
            await AddAsync();
        }
        catch (Exception ex)
        {
            ShowError($"Não deu para abrir o leitor de QR: {ex.Message}. Digite o código ou cole o link.");
        }
    }

    private async Task AddAsync()
    {
        ShowError(null);
        var code = PairingCode.Normalize(_link.Text);
        var parsed = code is null ? DeckLink.Parse(_link.Text) : null;
        if (code is null && parsed is null)
        {
            ShowError("Digite o código de 6 dígitos que o OpenWigiDash mostra, ou cole o link de pareamento (ele termina com ?t= e um código).");
            return;
        }
        _add.IsEnabled = false;
        _scan.IsEnabled = false;
        try
        {
            DeckLink link;
            string? pc;
            if (code is not null)
            {
                _add.Content = "Procurando o PC…";
                var (found, foundPc, codeError) = await PairingCode.ResolveAsync(code);
                if (found is null)
                {
                    ShowError(codeError);
                    return;
                }
                (link, pc) = (found, foundPc);
            }
            else
            {
                link = parsed!;
                var (checkedPc, error) = await DeckClient.CheckAsync(link);
                if (error is not null)
                {
                    ShowError(error);
                    return;
                }
                pc = checkedPc;
            }
            var name = string.IsNullOrWhiteSpace(_name.Text) ? $"Deck de {pc}" : _name.Text.Trim();
            App.Decks.Save(new SavedDeck(Guid.NewGuid(), name, link.ToString(), pc));
            _link.Text = string.Empty;
            _name.Text = string.Empty;
            ShowAddForm(false);
        }
        finally
        {
            _add.IsEnabled = true;
            _scan.IsEnabled = true;
            _add.Content = "Adicionar";
        }
    }

    public void ShowError(string? text)
    {
        if (text is not null && !_addCard.IsVisible)
            ShowAddForm(true);
        _error.Text = text;
        _error.IsVisible = text is not null;
    }
}
