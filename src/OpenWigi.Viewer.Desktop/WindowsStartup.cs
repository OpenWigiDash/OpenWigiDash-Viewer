using Microsoft.Win32;
using OpenWigi.Viewer.Views;

namespace OpenWigi.Viewer.Desktop;

/// <summary>
/// "Abrir com o Windows": a entrada no Run do usuário, com <c>--background</c> (só os decks, sem a lista). Também
/// grava onde o Viewer está instalado, para o Manager achar e pedir um deck (<c>--add</c>).
/// </summary>
internal sealed class WindowsStartup : IStartupSetting
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "OpenWigiDash Viewer";
    private const string ViewerKey = @"Software\OpenWigiDash\Viewer";

    private static string Exe => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "OpenWigiDashViewer.exe");

    public bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value)
                key.SetValue(RunValue, $"\"{Exe}\" {DesktopDecks.BackgroundArgument}");
            else
                key.DeleteValue(RunValue, throwOnMissingValue: false);
        }
    }

    /// <summary>
    /// O caminho do exe em HKCU\Software\OpenWigiDash\Viewer\ExePath. Só a versão instalada grava (a de
    /// desenvolvimento, 0.0.0, não sobrescreve), e o Run acompanha se o Viewer mudou de lugar.
    /// </summary>
    public void Register()
    {
        if (ReleaseVersion.Of(typeof(WindowsStartup).Assembly) is null)
            return;
        using (var key = Registry.CurrentUser.CreateSubKey(ViewerKey))
            key.SetValue("ExePath", Exe);
        if (Enabled)
            Enabled = true;
    }
}
