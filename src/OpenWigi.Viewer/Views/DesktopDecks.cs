using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Windows: as janelas de deck abertas, a janela principal (<see cref="MainWindow"/>) e o ícone na bandeja. Fechar a
/// janela principal só a esconde: o Viewer fica na bandeja (com ou sem decks na tela) e só sai pelo "Sair do Viewer".
/// </summary>
public static class DesktopDecks
{
    private static readonly Dictionary<Guid, DeckWindow> Open = [];
    private static IClassicDesktopStyleApplicationLifetime? _desktop;
    private static MainWindow? _home;

    /// <summary>Quem liga e desliga "abrir com o Windows". Só o app do Windows define.</summary>
    public static IStartupSetting? Startup { get; set; }

    public static bool AnyOpen => Open.Count > 0;

    /// <summary>Abriu, fechou ou o deck ficou esperando o monitor: a lista atualiza o estado dos cards.</summary>
    public static event Action? Changed;

    /// <summary>Como o deck está agora neste PC.</summary>
    public static DeckStatus StatusOf(Guid id) =>
        !Open.TryGetValue(id, out var window) ? DeckStatus.Closed
        : window.WaitingMonitor ? DeckStatus.WaitingMonitor
        : DeckStatus.OnScreen;

    /// <summary>"Mover e ajustar" do card.</summary>
    public static void Edit(Guid id)
    {
        if (Open.TryGetValue(id, out var window))
            window.StartEditing();
    }

    /// <summary>"Fechar" do card: igual ao X da janela (o deck não volta sozinho na próxima vez).</summary>
    public static void CloseDeck(Guid id)
    {
        if (Open.TryGetValue(id, out var window))
            window.Close();
    }

    private static void RaiseChanged() => Dispatcher.UIThread.Post(() => Changed?.Invoke());

    /// <summary>
    /// Começo do app: abre os decks marcados para abrir ao iniciar (ou, sem escolha, os que estavam abertos) e, se não veio <c>--background</c> (ou não abriu deck nenhum),
    /// a lista. Depois trata o resto da linha de comando (<c>--add</c>).
    /// </summary>
    public static void Start(IClassicDesktopStyleApplicationLifetime desktop, string[] args)
    {
        _desktop = desktop;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DeckWindow.ShowHome = ShowHome;
        DeckWindow.Quit = Quit;
        App.Decks.Changed += () => Dispatcher.UIThread.Post(CloseRemoved);
        _home = new MainWindow();
        CreateTray();
        foreach (var deck in App.Decks.Load().Where(d => d.Window is { OpensAtStart: true }))
            OpenDeck(deck);
        // Abrindo com o Windows: só os decks e o ícone da bandeja.
        var background = args.Contains(BackgroundArgument, StringComparer.OrdinalIgnoreCase);
        if (!background)
            ShowHome();
        if (AddArgument(args) is not null)
            HandleCommand(args);
    }

    /// <summary>Abre a lista em silêncio no Windows: só os decks que estavam abertos.</summary>
    public const string BackgroundArgument = "--background";

    /// <summary><c>--add &lt;link&gt; [--name &lt;nome&gt;]</c>: o Manager pedindo para mostrar um deck neste PC.</summary>
    public const string AddFlag = "--add";

    private static string? AddArgument(string[] args)
    {
        var index = Array.FindIndex(args, a => a.Equals(AddFlag, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    /// <summary>
    /// O que outra cópia do Viewer recebeu na linha de comando (só uma fica aberta): <c>--add</c> mostra o deck, e
    /// sem nada a lista aparece.
    /// </summary>
    public static void HandleCommand(string[] args)
    {
        if (AddArgument(args) is not { } text)
        {
            if (!args.Contains(BackgroundArgument, StringComparer.OrdinalIgnoreCase))
                ShowHome();
            return;
        }
        var index = Array.FindIndex(args, a => a.Equals("--name", StringComparison.OrdinalIgnoreCase));
        var name = index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        _ = AddAsync(text, name);
    }

    private static async Task AddAsync(string text, string? name)
    {
        if (DeckLink.Parse(text) is not { } link)
        {
            ShowHome("O link recebido não é um link de pareamento.");
            return;
        }
        if (App.Decks.FindByLink(link) is { } existing)
        {
            OpenDeck(existing, editing: existing.Window?.Placement is null);
            return;
        }
        var (pc, error) = await DeckClient.CheckAsync(link);
        if (error is not null)
        {
            ShowHome(error);
            return;
        }
        var deck = new SavedDeck(Guid.NewGuid(), string.IsNullOrWhiteSpace(name) ? $"Deck de {pc}" : name.Trim(), link.ToString(), pc);
        App.Decks.Save(deck);
        OpenDeck(deck, editing: true);
    }

    /// <summary>Abre o deck na janela dele (ou traz a que já está aberta).</summary>
    public static void OpenDeck(SavedDeck deck, bool editing = false)
    {
        if (Open.TryGetValue(deck.Id, out var existing))
        {
            if (editing)
                existing.StartEditing();
            return;
        }
        if (DeckLink.Parse(deck.Link) is not { } link)
            return;
        var updated = App.Decks.Update(deck.Id, d => d with { Window = (d.Window ?? new DeckWindowState()) with { Open = true } }) ?? deck;
        var window = new DeckWindow(updated, link, editing);
        window.ClosedByUser += OnClosedByUser;
        window.Closed += (_, _) =>
        {
            Open.Remove(deck.Id);
            RaiseChanged();
        };
        window.StateChanged += RaiseChanged;
        Open[deck.Id] = window;
        window.Show();
        RaiseChanged();
    }

    private static void OnClosedByUser(DeckWindow window)
    {
        Open.Remove(window.DeckId);
        RaiseChanged();
    }

    // Deck removido da lista: a janela dele fecha.
    private static void CloseRemoved()
    {
        var decks = App.Decks.Load().ToDictionary(d => d.Id);
        foreach (var window in Open.Values.ToList())
        {
            if (decks.TryGetValue(window.DeckId, out var deck))
            {
                window.Rename(deck.Name);
                continue;
            }
            Open.Remove(window.DeckId);
            window.CloseFromApp();
        }
    }

    public static void ShowHome() => ShowHome(null);

    private static void ShowHome(string? error)
    {
        _home ??= new MainWindow();
        if (error is not null)
            _home.ShowError(error);
        if (!_home.IsVisible)
            _home.Show();
        _home.Activate();
    }

    /// <summary>A janela principal fechou: ela só se esconde, e o Viewer continua na bandeja.</summary>
    internal static bool HomeClosing()
    {
        if (_tray is null)
        {
            // Sem bandeja (não deveria acontecer no Windows): com decks na tela esconde, sem nenhum sai.
            if (!AnyOpen)
            {
                Quit();
                return false;
            }
        }
        _home?.Hide();
        return true;
    }

    private static TrayIcon? _tray;
    private static bool? _trayLight;

    /// <summary>Se a barra de tarefas está clara (o ícone da bandeja tem uma versão para cada). Só o app do Windows define.</summary>
    public static Func<bool>? TaskbarIsLight { get; set; }

    // O desenho da bandeja é próprio (assets/branding/tray): o ícone do app reduzido a 16 px some na barra.
    private static void UpdateTrayIcon()
    {
        if (_tray is null)
            return;
        var light = TaskbarIsLight?.Invoke() ?? false;
        if (light == _trayLight)
            return;
        _trayLight = light;
        _tray.Icon = new WindowIcon(AssetLoader.Open(new Uri($"avares://OpenWigi.Viewer/Assets/tray-{(light ? "light" : "dark")}.ico")));
    }

    // O ícone da bandeja: clique abre a janela; o menu abre e fecha cada deck e tem o "Sair".
    private static void CreateTray()
    {
        if (Application.Current is not { } app)
            return;
        _tray = new TrayIcon
        {
            ToolTipText = "OpenWigiDash Viewer",
            Menu = new NativeMenu(),
        };
        UpdateTrayIcon();
        // Trocou o tema do Windows: o ícone acompanha a barra de tarefas.
        if (app.PlatformSettings is { } platform)
            platform.ColorValuesChanged += (_, _) => Dispatcher.UIThread.Post(UpdateTrayIcon);
        _tray.Clicked += (_, _) => ShowHome();
        TrayIcon.SetIcons(app, [_tray]);
        UpdateTrayMenu();
        Changed += UpdateTrayMenu;
        App.Decks.Changed += () => Dispatcher.UIThread.Post(UpdateTrayMenu);
    }

    private static void UpdateTrayMenu()
    {
        if (_tray?.Menu is not { } menu)
            return;
        menu.Items.Clear();
        var open = new NativeMenuItem("Abrir o Viewer");
        open.Click += (_, _) => ShowHome();
        menu.Items.Add(open);
        var decks = App.Decks.Load();
        if (decks.Count > 0)
        {
            menu.Items.Add(new NativeMenuItemSeparator());
            foreach (var deck in decks)
            {
                var status = StatusOf(deck.Id);
                var item = new NativeMenuItem(status == DeckStatus.WaitingMonitor ? $"{deck.Name} (esperando o monitor)" : deck.Name)
                {
                    ToggleType = MenuItemToggleType.CheckBox,
                    IsChecked = status != DeckStatus.Closed,
                };
                var id = deck.Id;
                item.Click += (_, _) =>
                {
                    if (StatusOf(id) != DeckStatus.Closed)
                        CloseDeck(id);
                    else if (App.Decks.Load().FirstOrDefault(d => d.Id == id) is { } current)
                        OpenDeck(current);
                };
                menu.Items.Add(item);
            }
        }
        menu.Items.Add(new NativeMenuItemSeparator());
        var quit = new NativeMenuItem("Sair do Viewer");
        quit.Click += (_, _) => Quit();
        menu.Items.Add(quit);
    }

    public static void Quit()
    {
        if (_tray is not null)
            _tray.IsVisible = false;
        foreach (var window in Open.Values.ToList())
            window.CloseFromApp();
        Open.Clear();
        _desktop?.Shutdown();
    }
}

/// <summary>O estado de um deck salvo neste PC, para o card da lista.</summary>
public enum DeckStatus
{
    Closed,
    OnScreen,
    WaitingMonitor,
}

/// <summary>"Abrir com o Windows" (a entrada em Run do registro do usuário).</summary>
public interface IStartupSetting
{
    bool Enabled { get; set; }
}
