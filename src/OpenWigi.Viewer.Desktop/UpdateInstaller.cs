using System.Diagnostics;
using System.Globalization;

namespace OpenWigi.Viewer.Desktop;

/// <summary>
/// Instala a atualização do Viewer, como o OpenWigiDash.Updater faz para o Manager, mas sem um .exe à parte: o
/// Viewer se copia para a pasta temporária e roda a cópia com <c>--apply-update</c>. A cópia espera o Viewer fechar,
/// roda o .msi (por usuário, sem UAC) e abre o Viewer de novo. Se o msiexec falhar, o Windows desfaz a instalação e
/// a versão antiga abre.
/// </summary>
internal static class UpdateInstaller
{
    public const string ApplyArgument = "--apply-update";

    private static string Folder => Path.Combine(Path.GetTempPath(), "OpenWigiDash", "Viewer", "update");
    private static string LogPath => Path.Combine(Folder, "update.log");

    /// <summary>Começa a instalar <paramref name="msi"/> (já conferido). true = o Viewer pode fechar.</summary>
    public static bool Start(string msi)
    {
        if (Environment.ProcessPath is not { } self)
            return false;
        Directory.CreateDirectory(Folder);
        var copy = Path.Combine(Folder, $"OpenWigiDashViewer-update-{Environment.ProcessId}.exe");
        File.Copy(self, copy, overwrite: true);
        var start = new ProcessStartInfo(copy) { UseShellExecute = false, WorkingDirectory = Folder };
        foreach (var arg in new[] { ApplyArgument, msi, "--wait", Environment.ProcessId.ToString(CultureInfo.InvariantCulture), "--relaunch", self })
            start.ArgumentList.Add(arg);
        return Process.Start(start) is not null;
    }

    /// <summary>O modo <c>--apply-update &lt;msi&gt; --wait &lt;pid&gt; --relaunch &lt;exe&gt;</c>.</summary>
    public static int Apply(string[] args)
    {
        string? msi = args.Length > 1 ? args[1] : null;
        int? pid = null;
        string? relaunch = null;
        for (var i = 2; i + 1 < args.Length; i += 2)
        {
            if (args[i] == "--wait" && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var p))
                pid = p;
            else if (args[i] == "--relaunch")
                relaunch = args[i + 1];
        }
        try
        {
            Directory.CreateDirectory(Folder);
            Log($"Atualizando com {msi} (esperando o processo {pid}).");
            if (pid is { } id)
                WaitForExit(id);
            if (msi is null || !File.Exists(msi))
            {
                Log("Instalador não encontrado.");
                return 2;
            }
            var install = new ProcessStartInfo("msiexec.exe") { UseShellExecute = false };
            foreach (var arg in new[] { "/i", msi, "/qb-", "/norestart", "/l*v", Path.Combine(Folder, "msiexec.log") })
                install.ArgumentList.Add(arg);
            using var process = Process.Start(install);
            process?.WaitForExit();
            var code = process?.ExitCode ?? -1;
            // 0 = ok; 3010 = ok, pede reinício (não deve acontecer: o Viewer está fechado).
            Log($"msiexec terminou com {code}.");
            return code is 0 or 3010 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Log($"Falhou: {ex}");
            return 1;
        }
        finally
        {
            if (relaunch is not null && File.Exists(relaunch))
            {
                try
                {
                    // Pelo Explorer, para o Viewer não ficar filho desta cópia (que a próxima abertura apaga).
                    Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = false, ArgumentList = { relaunch } });
                }
                catch (Exception ex)
                {
                    Log($"Não abriu o Viewer de novo: {ex.Message}");
                }
            }
        }
    }

    /// <summary>Apaga as cópias e instaladores das atualizações anteriores. Erro (arquivo em uso) fica para a próxima.</summary>
    public static void CleanUp()
    {
        try
        {
            if (!Directory.Exists(Folder))
                return;
            foreach (var file in Directory.EnumerateFiles(Folder, "OpenWigiDashViewer-update-*.exe"))
                TryDelete(() => File.Delete(file));
            foreach (var dir in Directory.EnumerateDirectories(Folder))
                TryDelete(() => Directory.Delete(dir, recursive: true));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(Action delete)
    {
        try
        {
            delete();
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void WaitForExit(int pid)
    {
        try
        {
            using var viewer = Process.GetProcessById(pid);
            if (!viewer.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                Log("O Viewer não fechou em 30 s; fechando à força.");
                viewer.Kill();
                viewer.WaitForExit(TimeSpan.FromSeconds(5));
            }
        }
        catch (ArgumentException)
        {
            // Já fechou.
        }
    }

    private static void Log(string line)
    {
        try
        {
            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
    }
}
