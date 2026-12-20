using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace OpenWigi.Viewer.Views;

/// <summary>
/// Windows: a faixa "versão nova" no alto da janela principal, como a do Manager. Procura ao abrir e uma vez por
/// dia; "Atualizar" baixa o instalador, confere o SHA-256 e entrega ao <see cref="Installer"/>, que fecha o Viewer,
/// instala e abre de novo.
/// </summary>
public sealed class UpdateBar : Border
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly ReleaseVersion? _current = ReleaseVersion.Of(System.Reflection.Assembly.GetEntryAssembly() ?? typeof(App).Assembly);
    private readonly HttpClient _http = ViewerUpdates.CreateHttpClient(TimeSpan.FromMinutes(5));
    private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Button _install = new() { Content = "Atualizar" };
    private readonly Button _later = new() { Content = "Agora não" };
    private readonly DispatcherTimer _timer = new() { Interval = FirstCheck };
    private ViewerRelease? _release;
    private string? _dismissed;
    private bool _busy;

    /// <summary>
    /// Quem instala: recebe o caminho do .msi já conferido e devolve true se o instalador começou (aí o Viewer fecha).
    /// Só o app do Windows define; sem ele, a faixa nunca aparece.
    /// </summary>
    public static Func<string, bool>? Installer { get; set; }

    /// <summary>Se a faixa vai funcionar neste app (Windows instalado, não build de desenvolvimento).</summary>
    public bool Enabled => Installer is not null && _current is not null;

    /// <summary>Quem avisa fora da janela (o toast do Windows). Opcional: sem ele, só a faixa.</summary>
    public static IUpdateNotifier? Notifier { get; set; }

    private static string NotifiedFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OpenWigiDash", "Viewer", "notified-update.txt");

    public UpdateBar()
    {
        IsVisible = false;
        Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x4A, 0x5C));
        Padding = new Thickness(14, 10);
        _install.Click += async (_, _) => await InstallAsync();
        _later.Click += (_, _) =>
        {
            _dismissed = _release?.Tag;
            IsVisible = false;
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(_install, 1);
        Grid.SetColumn(_later, 2);
        grid.Children.Add(_text);
        grid.Children.Add(_install);
        grid.Children.Add(_later);
        Child = grid;

        if (Installer is null || _current is null)
            return; // Build de desenvolvimento (0.0.0) ou fora do Windows: não procura.
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = Interval;
            await CheckAsync();
        };
        _timer.Start();
        App.Settings.Changed += settings => Dispatcher.UIThread.Post(() =>
        {
            // Desligou a beta com uma beta na faixa: some. Ligou: procura já, sem esperar o dia seguinte.
            if (!settings.BetaUpdates && _release is { IsPrerelease: true } && !_busy)
            {
                _release = null;
                IsVisible = false;
            }
            _ = CheckAsync();
        });
    }

    private async Task CheckAsync()
    {
        if (_busy || _current is null)
            return;
        try
        {
            var release = await new ViewerUpdates(_http).CheckAsync(_current, includePrerelease: App.Settings.Load(_current).BetaUpdates);
            if (release is null || !release.CanDownload || release.Tag == _dismissed)
                return;
            _release = release;
            _text.Text = $"O OpenWigiDash Viewer {release.Version} está disponível (você tem o {_current}).";
            _install.Content = "Atualizar";
            _install.IsEnabled = true;
            IsVisible = true;
            NotifyOnce(release);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // Sem rede ou o GitHub fora: tenta de novo amanhã, sem incomodar.
        }
    }

    // O toast sai uma vez por versão (a faixa continua aparecendo até atualizar).
    private void NotifyOnce(ViewerRelease release)
    {
        if (Notifier is not { } notifier || _current is null)
            return;
        try
        {
            if (File.Exists(NotifiedFile) && File.ReadAllText(NotifiedFile).Trim() == release.Tag)
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(NotifiedFile)!);
            File.WriteAllText(NotifiedFile, release.Tag);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        notifier.Found(release, _current, () => _ = InstallAsync(), () =>
        {
            _dismissed = release.Tag;
            IsVisible = false;
        });
    }

    private async Task InstallAsync()
    {
        if (_release is not { } release || Installer is not { } installer || _busy)
            return;
        _busy = true;
        _install.IsEnabled = false;
        _later.IsEnabled = false;
        try
        {
            var folder = Path.Combine(Path.GetTempPath(), "OpenWigiDash", "Viewer", "update", release.Tag);
            var progress = new Progress<double>(p =>
            {
                _text.Text = $"Baixando o OpenWigiDash Viewer {release.Version}… {p:P0}";
                Notifier?.Progress(release, p);
            });
            Notifier?.Progress(release, 0);
            _text.Text = $"Baixando o OpenWigiDash Viewer {release.Version}…";
            var msi = await new ViewerUpdates(_http).DownloadInstallerAsync(release, folder, progress);
            _text.Text = "Instalando. O Viewer fecha e abre de novo sozinho.";
            if (!installer(msi))
                throw new InvalidOperationException("Não deu para iniciar o instalador.");
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
        }
        catch (Exception ex)
        {
            _text.Text = $"Não deu para atualizar: {ex.Message}";
            Notifier?.Failed(release, ex.Message, () => _ = InstallAsync());
            _install.Content = "Tentar de novo";
            _install.IsEnabled = true;
            _later.IsEnabled = true;
        }
        finally
        {
            _busy = false;
        }
    }
}

/// <summary>Aviso de versão nova fora da janela (no Windows, o toast). Tudo chamado na thread da UI.</summary>
public interface IUpdateNotifier
{
    /// <summary>Achou <paramref name="release"/>; <paramref name="install"/> e <paramref name="dismiss"/> são os botões.</summary>
    void Found(ViewerRelease release, ReleaseVersion current, Action install, Action dismiss);

    /// <summary>Andamento do download (0 a 1).</summary>
    void Progress(ViewerRelease release, double value);

    void Failed(ViewerRelease release, string message, Action retry);
}
