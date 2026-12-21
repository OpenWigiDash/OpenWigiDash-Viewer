using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Windows: um deck numa janela sem borda, presa a um ponto de um monitor, como o Dispositivo virtual do Manager. A
/// tela pedida ao PC é a área da janela.
/// </summary>
/// <remarks>
/// Não rouba o foco: a janela tem <c>WS_EX_NOACTIVATE</c> e responde <c>MA_NOACTIVATE</c> ao clique, então quem estava
/// digitando em outra janela continua nela. Fica fora da barra de tarefas e do Alt+Tab (<c>WS_EX_TOOLWINDOW</c>).
/// Mover e mudar o tamanho: no modo "Mover e ajustar" (menu do botão direito) ou com o Ctrl apertado (arrastar e roda do
/// mouse), para um toque nunca virar arrasto. O lugar é guardado pelo monitor: se ele sair, a janela some e volta com ele.
/// </remarks>
public sealed class DeckWindow : Window
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(600);

    private readonly Guid _id;
    private readonly DeckLink _link;
    private readonly DeckView _view = new();
    private readonly Border _editFrame;
    private readonly Border _ctrlFrame;
    private readonly DispatcherTimer _save = new() { Interval = SaveDelay };
    private readonly DispatcherTimer _ctrlWatch = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly MenuItem _move = new() { Header = "Mover e ajustar" };
    private readonly MenuItem _frame = new() { Header = "Mostrar a borda da janela", ToggleType = MenuItemToggleType.CheckBox };
    private readonly MenuItem _rounded = new() { Header = "Cantos arredondados", ToggleType = MenuItemToggleType.CheckBox };
    private readonly MenuItem[] _layers;
    private DeckWindowState _state;
    private bool _editing;
    private bool _placing;
    private bool _waitingMonitor;
    private bool _ctrlMode;
    private readonly Grid _handles;
    private readonly MenuItem _fullScreen = new() { Header = "Tela cheia", ToggleType = MenuItemToggleType.CheckBox };
    private readonly Border _notice;
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private Point? _fullScreenPress;
    private const double EdgeSize = 10;
    private bool _closingByApp;
    private bool _started;
    private readonly MenuItem _nameItem = new() { IsEnabled = false, FontWeight = FontWeight.SemiBold };

    /// <param name="editing">Abre já no modo de mover (deck novo, ainda sem lugar).</param>
    public DeckWindow(SavedDeck deck, DeckLink link, bool editing = false)
    {
        _id = deck.Id;
        _link = link;
        _state = deck.Window ?? new DeckWindowState();
        _editing = editing || _state.Placement is null;
        Title = $"{deck.Name} · OpenWigiDash Viewer";
        Width = 508;
        Height = 296;
        ShowInTaskbar = false;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Brushes.Black;

        _editFrame = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x5B, 0x8D, 0xEF)),
            BorderThickness = new Thickness(2),
            Background = Brushes.Transparent,
            IsVisible = false,
            Child = Overlay("Arraste para mover. Puxe os cantos ou as bordas para mudar o tamanho.", done: true),
        };
        var accent = Color.FromRgb(0x5B, 0x8D, 0xEF);
        _ctrlFrame = new Border
        {
            BorderBrush = new SolidColorBrush(accent),
            BorderThickness = new Thickness(3),
            Background = new SolidColorBrush(Color.FromArgb(0x30, accent.R, accent.G, accent.B)),
            IsHitTestVisible = false,
            IsVisible = false,
            Child = Overlay("Arraste para mover · cantos e bordas: tamanho · roda do mouse: tamanho", done: false),
        };
        // As alças nos cantos: mostram onde puxar para mudar o tamanho (no modo de mover ou com o Ctrl).
        _handles = new Grid { IsHitTestVisible = false, IsVisible = false };
        foreach (var (h, v) in new[] { (HorizontalAlignment.Left, VerticalAlignment.Top), (HorizontalAlignment.Right, VerticalAlignment.Top),
                     (HorizontalAlignment.Left, VerticalAlignment.Bottom), (HorizontalAlignment.Right, VerticalAlignment.Bottom) })
            _handles.Children.Add(new Border
            {
                Width = 12,
                Height = 12,
                Background = new SolidColorBrush(accent),
                HorizontalAlignment = h,
                VerticalAlignment = v,
            });
        // O aviso curto "Saiu da tela cheia" (Ctrl + arrastar tirou o deck da tela cheia).
        _notice = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x12, 0x13, 0x18)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 8),
            Margin = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            IsVisible = false,
            Child = new TextBlock { Text = "Saiu da tela cheia", Foreground = Brushes.White },
        };
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            _notice.IsVisible = false;
        };
        var root = new Grid { Children = { _view, _editFrame, _ctrlFrame, _handles, _notice } };
        InputElement.SetIsHoldingEnabled(root, false);
        root.ContextMenu = BuildMenu(deck.Name, out _layers);
        Content = root;

        // Antes do DeckView: no modo de mover (ou com o Ctrl), o clique arrasta a janela e não vira toque.
        root.AddHandler(PointerPressedEvent, OnPressTunnel, RoutingStrategies.Tunnel);
        root.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        root.AddHandler(PointerMovedEvent, (_, e) =>
        {
            OnFullScreenDrag(e);
            UpdateCursor(e.GetPosition(this));
        }, RoutingStrategies.Tunnel);
        root.AddHandler(PointerReleasedEvent, (_, _) => _fullScreenPress = null, RoutingStrategies.Tunnel);
        // O Ctrl é lido do Windows e o mouse também (a janela não pega foco, então o Avalonia só fica sabendo do
        // mouse em cima dela depois de um clique): a moldura do Ctrl aparece assim que a tecla desce com o mouse aqui.
        _ctrlWatch.Tick += (_, _) => UpdateCtrlMode();

        // Mexeu (arrastando, pela borda ou pela roda): grava quando para.
        _save.Tick += (_, _) =>
        {
            _save.Stop();
            SavePlacement();
        };
        PositionChanged += (_, _) => QueueSave();
        Resized += (_, _) => QueueSave();

        if (OperatingSystem.IsWindows())
        {
            Win32Properties.AddWindowStylesCallback(this, (style, ex) =>
                (style, (ex | WsExNoActivate | WsExToolWindow) & ~WsExAppWindow));
            Win32Properties.AddWndProcHookCallback(this, WndProc);
        }

        Opened += async (_, _) =>
        {
            _ctrlWatch.Start();
            Apply();
            if (!_started)
            {
                _started = true;
                await _view.ShowAsync(_link);
            }
        };
        Closing += OnClosing;
        Closed += async (_, _) =>
        {
            _ctrlWatch.Stop();
            _save.Stop();
            await _view.StopAsync();
        };
        if (Screens is { } screens)
            screens.Changed += (_, _) => Dispatcher.UIThread.Post(Reposition);
    }

    public Guid DeckId => _id;

    /// <summary>O monitor guardado não está ligado: a janela está escondida esperando por ele.</summary>
    public bool WaitingMonitor => _waitingMonitor;

    /// <summary>Mudou algo que a lista mostra (escondida esperando o monitor, ou de volta à tela).</summary>
    public event Action? StateChanged;

    private void SetWaiting(bool waiting)
    {
        if (_waitingMonitor == waiting)
            return;
        _waitingMonitor = waiting;
        StateChanged?.Invoke();
    }

    /// <summary>A pessoa fechou esta janela (o X da borda ou "Fechar" no menu), não o Viewer que está saindo.</summary>
    public event Action<DeckWindow>? ClosedByUser;

    /// <summary>"Abrir a lista de decks" do menu.</summary>
    public static Action? ShowHome { get; set; }

    /// <summary>"Sair do Viewer" do menu.</summary>
    public static Action? Quit { get; set; }

    /// <summary>Entra no modo de mover (o deck já aberto que alguém pediu de novo, ou "Mover e ajustar").</summary>
    public void StartEditing()
    {
        if (_state.FullScreen)
            SetFullScreen(false);
        _editing = true;
        Apply();
    }

    /// <summary>Fecha sem marcar o deck como fechado (o Viewer está saindo, ou o deck foi removido).</summary>
    public void CloseFromApp()
    {
        _closingByApp = true;
        Close();
    }

    private static Control Overlay(string text, bool done)
    {
        var panel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 8,
            Children =
            {
                new TextBlock
                {
                    Text = text,
                    Foreground = Brushes.White,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                },
            },
        };
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xC0, 0x12, 0x13, 0x18)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 12),
            Margin = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = panel,
            Tag = done,
        };
    }

    /// <summary>O deck foi renomeado na lista: o título e o nome no alto do menu acompanham.</summary>
    public void Rename(string name)
    {
        Title = $"{name} · OpenWigiDash Viewer";
        _nameItem.Header = name;
    }

    private ContextMenu BuildMenu(string name, out MenuItem[] layers)
    {
        // O "Concluir" do modo de mover fica no próprio cartão (o painel de dentro da moldura).
        if (_editFrame.Child is Border { Child: StackPanel panel })
        {
            var done = new Button { Content = "Concluir", HorizontalAlignment = HorizontalAlignment.Center };
            done.Click += (_, _) => FinishEditing();
            panel.Children.Add(done);
        }

        var menu = new ContextMenu();
        _nameItem.Header = name;
        menu.Items.Add(_nameItem);
        menu.Items.Add(new Separator());
        _move.Click += (_, _) =>
        {
            if (_editing)
                FinishEditing();
            else
                StartEditing();
        };
        menu.Items.Add(_move);
        _fullScreen.Click += (_, _) => SetFullScreen(!_state.FullScreen);
        menu.Items.Add(_fullScreen);
        _frame.Click += (_, _) => Change(s => s with { Framed = !s.Framed });
        menu.Items.Add(_frame);
        _rounded.Click += (_, _) => Change(s => s with { Rounded = !s.Rounded });
        menu.Items.Add(_rounded);
        var layer = new MenuItem { Header = "Camada" };
        layers =
        [
            LayerItem("Sempre por cima", DeckLayer.Topmost),
            LayerItem("Como uma janela comum", DeckLayer.Normal),
            LayerItem("Atrás de todas", DeckLayer.Bottom),
        ];
        foreach (var item in layers)
            layer.Items.Add(item);
        menu.Items.Add(layer);
        var retry = new MenuItem { Header = "Reconectar" };
        retry.Click += (_, _) => _view.Client?.Retry();
        menu.Items.Add(retry);
        menu.Items.Add(new Separator());
        var home = new MenuItem { Header = "Abrir a lista de decks" };
        home.Click += (_, _) => ShowHome?.Invoke();
        menu.Items.Add(home);
        var close = new MenuItem { Header = "Fechar esta janela" };
        close.Click += (_, _) => Close();
        menu.Items.Add(close);
        var quit = new MenuItem { Header = "Sair do Viewer" };
        quit.Click += (_, _) => Quit?.Invoke();
        menu.Items.Add(quit);
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Ctrl + arrastar: mover (e sai da tela cheia) · Ctrl + cantos ou roda: tamanho", IsEnabled = false });
        menu.Opening += (_, _) =>
        {
            _move.Header = _editing ? "Concluir mover e ajustar" : "Mover e ajustar";
            _frame.IsChecked = _state.Framed;
            _fullScreen.IsChecked = _state.FullScreen;
            _rounded.IsChecked = _state.Rounded;
            foreach (var item in _layers)
                item.IsChecked = (DeckLayer)item.Tag! == _state.Layer;
        };
        return menu;
    }

    private MenuItem LayerItem(string header, DeckLayer layer)
    {
        var item = new MenuItem { Header = header, Tag = layer, ToggleType = MenuItemToggleType.Radio };
        item.Click += (_, _) => Change(s => s with { Layer = layer });
        return item;
    }

    private void Change(Func<DeckWindowState, DeckWindowState> change)
    {
        _state = change(_state);
        App.Decks.Update(_id, d => d with { Window = change(d.Window ?? new DeckWindowState()) });
        Apply();
    }

    private void FinishEditing()
    {
        _editing = false;
        SavePlacement();
        Apply();
    }

    // Borda, camada, cantos, modo de mover e o lugar guardado.
    private void Apply()
    {
        _placing = true;
        try
        {
            // O modo de mover não põe a moldura do Windows: o tamanho muda pelos cantos e bordas da própria janela.
            var framed = _state.Framed && !_state.FullScreen;
            WindowDecorations = framed ? WindowDecorations.Full : WindowDecorations.None;
            // Redimensionável só com a moldura, no modo de mover ou com o Ctrl: no uso normal, um toque perto da borda é toque.
            CanResize = framed || _editing || _ctrlMode;
            Topmost = _state.Layer == DeckLayer.Topmost;
            Win32Properties.SetWindowCornerPreference(this, _state.Rounded
                ? Win32Properties.WindowCornerPreference.Round
                : Win32Properties.WindowCornerPreference.DoNotRound);
            _editFrame.IsVisible = _editing;
            _handles.IsVisible = _editing || _ctrlMode;
            Cursor = _editing ? new Cursor(StandardCursorType.SizeAll) : Cursor.Default;
            // Tela cheia: primeiro volta ao lugar guardado (o monitor certo), depois o Windows cobre o monitor inteiro.
            // (Sempre volta ao normal antes: o monitor pode ter mudado.)
            if (WindowState == WindowState.FullScreen)
                WindowState = WindowState.Normal;
            Place();
            if (_state.FullScreen && !_waitingMonitor && WindowState != WindowState.FullScreen)
                WindowState = WindowState.FullScreen;
            if (_state.Layer == DeckLayer.Bottom)
                SendToBottom();
        }
        finally
        {
            _placing = false;
        }
    }

    /// <summary>Os monitores mudaram (ligou, desligou, mudou a resolução): volta para o lugar guardado.</summary>
    private void Reposition()
    {
        if (_waitingMonitor || _state.Placement is not null)
            Apply();
    }

    private void Place()
    {
        if (_state.Placement is not { } placement)
        {
            // Primeira vez: no canto do monitor principal, já no modo de mover, para levar até onde quiser.
            if (Screens?.Primary is { } primary && Position == default)
                Position = new PixelPoint(primary.WorkingArea.X + 48, primary.WorkingArea.Y + 48);
            SetWaiting(false);
            return;
        }
        var screens = Screens?.All ?? [];
        var index = placement.Find(screens.Select(s => (s.DisplayName ?? string.Empty, s.Bounds.X, s.Bounds.Y)).ToList());
        if (index < 0)
        {
            // O monitor não está ligado: some até ele voltar, em vez de cair no meio de outro monitor.
            SetWaiting(true);
            if (IsVisible)
                Hide();
            return;
        }
        SetWaiting(false);
        var screen = screens[index];
        var w = Math.Clamp(placement.Width, 64, screen.Bounds.Width);
        var h = Math.Clamp(placement.Height, 40, screen.Bounds.Height);
        var x = screen.Bounds.X + Math.Clamp(placement.X, 0, screen.Bounds.Width - w);
        var y = screen.Bounds.Y + Math.Clamp(placement.Y, 0, screen.Bounds.Height - h);
        Position = new PixelPoint(x, y);
        Width = w / screen.Scaling;
        Height = h / screen.Scaling;
        if (!IsVisible)
            Show();
        // Com a borda do Windows, Position é o canto da moldura: empurra para a área de dentro cair no lugar guardado.
        if (WindowDecorations != WindowDecorations.None)
            Dispatcher.UIThread.Post(() =>
            {
                var inside = this.PointToScreen(new Point(0, 0));
                var target = new PixelPoint(x, y);
                if (inside != target)
                    Position = new PixelPoint(Position.X + target.X - inside.X, Position.Y + target.Y - inside.Y);
            }, DispatcherPriority.Background);
    }

    private void QueueSave()
    {
        if (_placing || !IsVisible || _waitingMonitor)
            return;
        _save.Stop();
        _save.Start();
    }

    // O lugar guardado é o da área de dentro (sem a borda do Windows): ligar ou desligar a borda não mexe no deck.
    private DeckPlacement? CurrentPlacement()
    {
        if (!IsVisible || _waitingMonitor || Screens?.ScreenFromWindow(this) is not { } screen)
            return null;
        var origin = this.PointToScreen(new Point(0, 0));
        var w = (int)Math.Round(ClientSize.Width * RenderScaling);
        var h = (int)Math.Round(ClientSize.Height * RenderScaling);
        if (w < 16 || h < 16)
            return null;
        return new DeckPlacement(screen.DisplayName ?? string.Empty, screen.Bounds.X, screen.Bounds.Y,
            origin.X - screen.Bounds.X, origin.Y - screen.Bounds.Y, w, h);
    }

    private void SavePlacement()
    {
        // Em tela cheia o lugar guardado é o de antes dela (para onde a janela volta ao sair).
        if (_state.FullScreen || WindowState == WindowState.FullScreen)
            return;
        if (CurrentPlacement() is not { } placement || placement == _state.Placement)
            return;
        _state = _state with { Placement = placement };
        App.Decks.Update(_id, d => d with { Window = (d.Window ?? new DeckWindowState()) with { Placement = placement } });
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closingByApp || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
            return; // Saindo do Viewer ou do Windows: continua "aberta" para voltar na próxima vez.
        SavePlacement();
        App.Decks.Update(_id, d => d with { Window = (d.Window ?? new DeckWindowState()) with { Open = false } });
        ClosedByUser?.Invoke(this);
    }

    // A janela não pega o foco, então o Ctrl é lido do Windows, não do teclado do Avalonia.
    private static bool LeftButtonDown() => OperatingSystem.IsWindows() && (GetAsyncKeyState(0x01) & 0x8000) != 0;

    private static bool CtrlDown() => OperatingSystem.IsWindows() && (GetAsyncKeyState(VkControl) & 0x8000) != 0;

    // Liga e desliga a borda acesa do Ctrl. O Ctrl é lido a cada 60 ms enquanto o mouse está em cima; fora, o relógio para.
    private void UpdateCtrlMode()
    {
        var on = !_editing && IsVisible && CtrlDown() && CursorInside();
        // Arrastando (mover ou tamanho): fica no modo até soltar o botão, mesmo que o Ctrl ou o mouse saiam antes.
        if (!on && _ctrlMode && LeftButtonDown())
            return;
        if (on == _ctrlMode)
            return;
        _ctrlMode = on;
        _ctrlFrame.IsVisible = on;
        _handles.IsVisible = on || _editing;
        CanResize = _state.Framed || _editing || on;
        Cursor = on || _editing ? new Cursor(StandardCursorType.SizeAll) : Cursor.Default;
    }

    // O mouse está em cima da janela? Pelo Windows, sem depender do Avalonia (ver o _ctrlWatch).
    private bool CursorInside()
    {
        if (!OperatingSystem.IsWindows() || !GetCursorPos(out var p))
            return IsPointerOver;
        var x = Position.X;
        var y = Position.Y;
        var w = (int)Math.Round(Bounds.Width * RenderScaling);
        var h = (int)Math.Round(Bounds.Height * RenderScaling);
        return p.X >= x && p.Y >= y && p.X < x + w && p.Y < y + h;
    }

    // Ctrl + arrastar em tela cheia: passou de alguns pixels, sai da tela cheia (com o aviso) e segue arrastando a
    // janela no tamanho de antes, com o mouse no mesmo ponto relativo dela.
    private void OnFullScreenDrag(PointerEventArgs e)
    {
        if (_fullScreenPress is not { } start || !_state.FullScreen)
            return;
        var point = e.GetPosition(this);
        if (Math.Abs(point.X - start.X) < 6 && Math.Abs(point.Y - start.Y) < 6)
            return;
        _fullScreenPress = null;
        var rx = Bounds.Width > 0 ? start.X / Bounds.Width : 0.5;
        var ry = Bounds.Height > 0 ? start.Y / Bounds.Height : 0.5;
        SetFullScreen(false, notice: true);
        if (!OperatingSystem.IsWindows() || !GetCursorPos(out var cursor) || TryGetPlatformHandle()?.Handle is not { } hwnd)
            return;
        // O tamanho de antes da tela cheia (a janela ainda pode estar no tamanho do monitor neste instante).
        var w = _state.Placement?.Width ?? Bounds.Width * RenderScaling;
        var h = _state.Placement?.Height ?? Bounds.Height * RenderScaling;
        Position = new PixelPoint((int)(cursor.X - rx * w), (int)(cursor.Y - ry * h));
        // O mesmo que o BeginMoveDrag faz, sem precisar do clique: o Windows segue arrastando até soltar o botão.
        ReleaseCapture();
        SendMessage(hwnd, WmNcLButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
    }

    // Perto de um canto ou borda (no modo de mover ou com o Ctrl): puxa o tamanho em vez de mover.
    private WindowEdge? EdgeAt(Point point)
    {
        if (_state.FullScreen)
            return null;
        var w = Bounds.Width;
        var h = Bounds.Height;
        var left = point.X < EdgeSize;
        var right = point.X > w - EdgeSize;
        var top = point.Y < EdgeSize;
        var bottom = point.Y > h - EdgeSize;
        return (left, right, top, bottom) switch
        {
            (true, _, true, _) => WindowEdge.NorthWest,
            (_, true, true, _) => WindowEdge.NorthEast,
            (true, _, _, true) => WindowEdge.SouthWest,
            (_, true, _, true) => WindowEdge.SouthEast,
            (true, _, _, _) => WindowEdge.West,
            (_, true, _, _) => WindowEdge.East,
            (_, _, true, _) => WindowEdge.North,
            (_, _, _, true) => WindowEdge.South,
            _ => null,
        };
    }

    private void UpdateCursor(Point point)
    {
        if (!_editing && !_ctrlMode)
            return;
        Cursor = new Cursor(EdgeAt(point) switch
        {
            WindowEdge.NorthWest => StandardCursorType.TopLeftCorner,
            WindowEdge.SouthEast => StandardCursorType.BottomRightCorner,
            WindowEdge.NorthEast => StandardCursorType.TopRightCorner,
            WindowEdge.SouthWest => StandardCursorType.BottomLeftCorner,
            WindowEdge.West => StandardCursorType.LeftSide,
            WindowEdge.East => StandardCursorType.RightSide,
            WindowEdge.North => StandardCursorType.TopSide,
            WindowEdge.South => StandardCursorType.BottomSide,
            _ => StandardCursorType.SizeAll,
        });
    }

    /// <summary>
    /// "Tela cheia": o Windows cobre o monitor inteiro (sem borda, por cima da barra de tarefas). Fica salva com o
    /// deck e volta assim na próxima vez.
    /// </summary>
    private void SetFullScreen(bool on, bool notice = false)
    {
        if (on == _state.FullScreen)
            return;
        if (on)
        {
            _editing = false;
            SavePlacement(); // O lugar de agora é para onde ela volta ao sair.
        }
        Change(s => s with { FullScreen = on });
        if (notice)
        {
            _notice.IsVisible = true;
            _noticeTimer.Stop();
            _noticeTimer.Start();
        }
    }

    private void OnPressTunnel(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        // O "Concluir" do modo de mover é clicável: só o resto da janela arrasta.
        if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is not null)
            return;
        if (_state.FullScreen && CtrlDown())
        {
            // Só sai da tela cheia se arrastar de verdade (ver OnFullScreenDrag).
            e.Handled = true;
            _fullScreenPress = e.GetPosition(this);
            return;
        }
        if (_editing || CtrlDown())
        {
            e.Handled = true;
            if (EdgeAt(e.GetPosition(this)) is { } edge)
                BeginResizeDrag(edge, e);
            else
                BeginMoveDrag(e);
            UpdateCtrlMode();
        }
    }

    // Ctrl + roda do mouse (ou a roda no modo de mover): muda o tamanho em volta do centro.
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!_editing && !CtrlDown())
            return;
        e.Handled = true;
        if (_state.FullScreen)
            return;
        var factor = e.Delta.Y > 0 ? 1.05 : 1 / 1.05;
        var width = Math.Max(64 / RenderScaling, Width * factor);
        var height = Math.Max(40 / RenderScaling, Height * factor);
        var dx = (int)Math.Round((Width - width) * RenderScaling / 2);
        var dy = (int)Math.Round((Height - height) * RenderScaling / 2);
        Width = width;
        Height = height;
        Position = new PixelPoint(Position.X + dx, Position.Y + dy);
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmMouseActivate)
        {
            handled = true;
            return new IntPtr(MaNoActivate);
        }
        if (msg == WmWindowPosChanging && _state.Layer == DeckLayer.Bottom)
        {
            // "Atrás de todas": qualquer tentativa de subir na pilha volta para o fundo.
            var pos = Marshal.PtrToStructure<WindowPos>(lParam);
            if ((pos.Flags & SwpNoZOrder) == 0)
            {
                pos.InsertAfter = HwndBottom;
                Marshal.StructureToPtr(pos, lParam, false);
            }
        }
        return IntPtr.Zero;
    }

    private void SendToBottom()
    {
        if (OperatingSystem.IsWindows() && TryGetPlatformHandle() is { } handle)
            SetWindowPos(handle.Handle, HwndBottom, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    private const uint WsExToolWindow = 0x00000080;
    private const uint WsExAppWindow = 0x00040000;
    private const uint WsExNoActivate = 0x08000000;
    private const uint WmMouseActivate = 0x0021;
    private const uint WmWindowPosChanging = 0x0046;
    private const int MaNoActivate = 3;
    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;
    private const int VkControl = 0x11;
    private static readonly IntPtr HwndBottom = new(1);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr Hwnd;
        public IntPtr InsertAfter;
        public int X, Y, Cx, Cy;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorPoint
    {
        public int X, Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out CursorPoint point);

    private const uint WmNcLButtonDown = 0x00A1;
    private const int HtCaption = 2;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
