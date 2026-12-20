using Android.App;
using Android.Gms.Tasks;
using Android.Runtime;
using Xamarin.Google.MLKit.Vision.Barcode.Common;
using Xamarin.Google.MLKit.Vision.CodeScanner;

namespace OpenWigi.Viewer.Android;

/// <summary>
/// O leitor de QR do Google Play Services (Google code scanner): a tela da câmera é do próprio Play Services, então o
/// app não pede permissão de câmera. Na primeira vez o Android baixa o módulo do leitor, o que pode levar um instante.
/// </summary>
internal static class QrScanner
{
    public static Task<string?> ScanAsync(Activity activity)
    {
        var done = new TaskCompletionSource<string?>();
        var listener = new Listener(done);
        GmsBarcodeScanning.GetClient(activity).StartScan()
            .AddOnSuccessListener(listener)
            .AddOnFailureListener(listener)
            .AddOnCanceledListener(listener);
        return done.Task;
    }

    private sealed class Listener(TaskCompletionSource<string?> done)
        : Java.Lang.Object, IOnSuccessListener, IOnFailureListener, IOnCanceledListener
    {
        public void OnSuccess(Java.Lang.Object? result) => done.TrySetResult(result?.JavaCast<Barcode>()?.RawValue);

        public void OnFailure(Java.Lang.Exception e) => done.TrySetException(new InvalidOperationException(e.Message, e));

        public void OnCanceled() => done.TrySetResult(null);
    }
}
