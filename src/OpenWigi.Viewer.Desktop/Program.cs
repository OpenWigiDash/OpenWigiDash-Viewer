using Avalonia;
using OpenWigi.Viewer.Views;

namespace OpenWigi.Viewer.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // A cópia temporária que instala a atualização: não abre janela nenhuma.
        if (args is [UpdateInstaller.ApplyArgument, ..])
            return UpdateInstaller.Apply(args);

        UpdateInstaller.CleanUp();
        if (OperatingSystem.IsWindows())
            UpdateBar.Installer = UpdateInstaller.Start;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Também usado pelo designer do Avalonia.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
