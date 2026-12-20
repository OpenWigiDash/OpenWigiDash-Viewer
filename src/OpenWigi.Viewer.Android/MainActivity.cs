using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia.Android;

namespace OpenWigi.Viewer.Android;

[Activity(
    Label = "OpenWigi Viewer",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // "Ler QR" no Adicionar deck (antes do base.OnCreate, que monta as telas).
        Views.HomeView.ScanQr = () => QrScanner.ScanAsync(this);
        base.OnCreate(savedInstanceState);
        // É um painel: a tela não apaga nem bloqueia enquanto o Viewer está na frente.
        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        // O tema deixa a janela sem fundo; o que o app não desenha (a faixa da câmera) ficava cinza. Preto, como o deck.
        Window?.SetBackgroundDrawable(new global::Android.Graphics.Drawables.ColorDrawable(global::Android.Graphics.Color.Black));
        HideSystemBars();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
            HideSystemBars();
    }

    // Tela cheia de verdade: sem barra de status e de navegação (um gesto da borda mostra de novo por um instante).
    private void HideSystemBars()
    {
        if (Window is not { } window)
            return;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
#pragma warning disable CA1422 // Obsoleto no 35 (lá a tela já vai de borda a borda), mas é o que vale do 30 ao 34.
            window.SetDecorFitsSystemWindows(false);
#pragma warning restore CA1422
            if (window.InsetsController is { } insets)
            {
                insets.Hide(WindowInsets.Type.StatusBars() | WindowInsets.Type.NavigationBars());
                insets.SystemBarsBehavior = 2; // BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            }
        }
        else
        {
#pragma warning disable CA1422, CS0618 // Caminho do Android 7 a 10.
            window.DecorView.SystemUiVisibility = (StatusBarVisibility)(SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation
                | SystemUiFlags.ImmersiveSticky | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation);
#pragma warning restore CA1422, CS0618
        }
    }
}
