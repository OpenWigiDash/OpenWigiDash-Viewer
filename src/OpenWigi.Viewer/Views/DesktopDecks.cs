using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Windows: as janelas de deck abertas e a lista (a <see cref="MainWindow"/>). O Viewer pode ficar só com os decks na
/// tela, com a lista escondida (abrindo com o Windows, ou depois de fechar a lista): ele só sai pelo "Sair do Viewer"
/// ou quando não sobra janela nenhuma.
/// </summary>
public static class DesktopDecks
{
    private static readonly Dictionary<Guid, DeckWindow> Open = [];
    private static IClassicDesktopStyleApplicationLifetime? _desktop;
    private static MainWindow? _home;

    /// <summary>Quem liga e desliga "abrir com o Windows". Só o app do Windows define.</summary>
    public static IStartupSetting? Startup { get; set; }

    public static bool AnyOpen => Open.Count > 0;

    /// <summary>
    /// Começo do app: abre os decks que estavam abertos e, se não veio <c>--background</c> (ou não abriu deck nenhum),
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
        foreach (var deck in App.Decks.Load().Where(d => d.Window is { Open: true }))
            OpenDeck(deck);
        var background = args.Contains(BackgroundArgument, StringComparer.OrdinalIgnoreCase) && AnyOpen;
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
        window.Closed += (_, _) => Open.Remove(deck.Id);
        Open[deck.Id] = window;
        window.Show();
    }

    private static void OnClosedByUser(DeckWindow window)
    {
        Open.Remove(window.DeckId);
        // Sem lista na tela e sem decks: não sobra nada para fechar o Viewer depois.
        if (Open.Count == 0 && _home is { IsVisible: false })
            Quit();
    }

    // Deck removido da lista: a janela dele fecha.
    private static void CloseRemoved()
    {
        var ids = App.Decks.Load().Select(d => d.Id).ToHashSet();
        foreach (var window in Open.Values.Where(w => !ids.Contains(w.DeckId)).ToList())
        {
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

    /// <summary>A lista fechou: com decks na tela, ela só se esconde; sem nenhum, o Viewer sai.</summary>
    internal static bool HomeClosing()
    {
        if (!AnyOpen)
        {
            Quit();
            return false;
        }
        _home?.Hide();
        return true;
    }

    public static void Quit()
    {
        foreach (var window in Open.Values.ToList())
            window.CloseFromApp();
        Open.Clear();
        _desktop?.Shutdown();
    }
}

/// <summary>"Abrir com o Windows" (a entrada em Run do registro do usuário).</summary>
public interface IStartupSetting
{
    bool Enabled { get; set; }
}
