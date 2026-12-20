using Avalonia;
using Avalonia.iOS;
using Foundation;
using UIKit;

namespace OpenWigi.Viewer.iOS;

[Register("AppDelegate")]
#pragma warning disable CA1711 // O nome AppDelegate é o do iOS.
public partial class AppDelegate : AvaloniaAppDelegate<App>
#pragma warning restore CA1711
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        // É um painel: a tela não apaga nem bloqueia enquanto o Viewer está na frente.
        UIApplication.SharedApplication.IdleTimerDisabled = true;
        return base.CustomizeAppBuilder(builder).WithInterFont();
    }
}
