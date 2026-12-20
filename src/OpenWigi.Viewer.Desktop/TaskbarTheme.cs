using Microsoft.Win32;

namespace OpenWigi.Viewer.Desktop;

/// <summary>
/// Se a barra de tarefas está clara. É outra chave que a dos apps (o Windows pode ter apps claros e barra escura), e é
/// a que decide o ícone da bandeja, como no Manager.
/// </summary>
internal static class TaskbarTheme
{
    public static bool IsLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int value && value == 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
