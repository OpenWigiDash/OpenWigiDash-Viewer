using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using OpenWigi.Viewer.Views;

namespace OpenWigi.Viewer.Desktop;

/// <summary>O aviso de versão nova do Viewer como toast do Windows, com "Atualizar" e "Agora não".</summary>
internal sealed class ToastNotifier : IUpdateNotifier
{
    /// <summary>O AppUserModelID do Viewer: o mesmo do atalho do menu Iniciar (installer/Package.wxs).</summary>
    public const string AppId = "OpenWigiDash.Viewer";
    private const string Tag = "viewer-update";

    private readonly WindowsToasts _toasts;
    private readonly string? _logo;

    public ToastNotifier()
    {
        var icon = LoadLogo();
        _toasts = new WindowsToasts(AppId, "OpenWigiDash Viewer", icon, action => Dispatcher.UIThread.Post(action));
        _logo = _toasts.SaveImage("viewer", icon);
    }

    public void Found(ViewerRelease release, ReleaseVersion current, Action install, Action dismiss) =>
        _toasts.Show(Tag, $"OpenWigiDash Viewer {release.Version} disponível",
            [$"Você tem a {current}. Os decks abertos voltam sozinhos depois de atualizar."], _logo,
            [new ToastButton("Atualizar", install, Primary: true), new ToastButton("Agora não", dismiss)], ShowMainWindow);

    public void Progress(ViewerRelease release, double value)
    {
        if (value <= 0)
            _toasts.ShowProgress(Tag, $"Baixando o OpenWigiDash Viewer {release.Version}", "Conferindo e instalando em seguida.",
                _logo, ShowMainWindow);
        else
            _toasts.UpdateProgress(Tag, value, $"{value:P0}");
    }

    public void Failed(ViewerRelease release, string message, Action retry) =>
        _toasts.Show(Tag, "Não deu para atualizar o Viewer", [message], _logo,
            [new ToastButton("Tentar de novo", retry, Primary: true)], ShowMainWindow);

    private static void ShowMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window })
        {
            window.Show();
            window.Activate();
        }
    }

    private static byte[] LoadLogo()
    {
        using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://OpenWigi.Viewer/Assets/logo.png"));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
