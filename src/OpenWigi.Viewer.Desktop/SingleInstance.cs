using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Avalonia.Threading;
using OpenWigi.Viewer.Views;

namespace OpenWigi.Viewer.Desktop;

/// <summary>
/// Só um Viewer por usuário e sessão: abrir de novo (pelo menu Iniciar, ou o Manager pedindo <c>--add</c>) entrega a
/// linha de comando ao que já está aberto, por um pipe com nome, e sai.
/// </summary>
internal static class SingleInstance
{
    private static Mutex? _mutex;

    private static string Name => $"OpenWigiDash.Viewer.{Environment.UserName}.{Process.GetCurrentProcess().SessionId}";

    /// <summary>true = este é o primeiro (segue abrindo); false = já havia um e os argumentos foram para ele.</summary>
    public static bool Claim(string[] args)
    {
        _mutex = new Mutex(initiallyOwned: true, $@"Local\{Name}", out var created);
        if (created)
            return true;
        try
        {
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            pipe.Connect(3000);
            var bytes = Encoding.UTF8.GetBytes(string.Join('\n', args));
            pipe.Write(bytes);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            // O outro está fechando ou travado: não há a quem entregar, e abrir um segundo só piora.
        }
        return false;
    }

    /// <summary>Atende quem abrir depois (no laço da UI do Avalonia).</summary>
    public static void Listen() => _ = Task.Run(async () =>
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe, Encoding.UTF8);
                var text = await reader.ReadToEndAsync();
                var args = text.Length == 0 ? [] : text.Split('\n');
                Dispatcher.UIThread.Post(() => DesktopDecks.HandleCommand(args));
            }
            catch (IOException)
            {
                await Task.Delay(500);
            }
        }
    });
}
