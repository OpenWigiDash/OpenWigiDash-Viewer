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

        // Já aberto: entrega a linha de comando (o --add do Manager, ou só "mostra a lista") e sai.
        if (!SingleInstance.Claim(args))
            return 0;
        var startup = new WindowsStartup();
        try
        {
            startup.Register();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }
        DesktopDecks.Startup = startup;
        DesktopDecks.TaskbarIsLight = TaskbarTheme.IsLight;

        UpdateInstaller.CleanUp();
        UpdateBar.Installer = UpdateInstaller.Start;
        var app = BuildAvaloniaApp();
        // O toast precisa do Avalonia já de pé (lê o logo dos assets): monta no primeiro passo do laço.
        app.AfterSetup(_ =>
        {
            UpdateBar.Notifier = new UpdateToasts();
            SingleInstance.Listen();
        });
        return app.StartWithClassicDesktopLifetime(args);
    }

    // Também usado pelo designer do Avalonia.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
