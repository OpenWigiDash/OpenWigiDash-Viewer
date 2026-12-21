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
        // As barras do sistema: o MobileShell esconde só com o deck aberto (o resto do app tem barra de status).
    }
}
