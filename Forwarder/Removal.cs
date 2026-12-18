using System.Diagnostics;
using System.IO;
using System.Text;

namespace FleetLink.Forwarder;

/// <summary>
/// "Remove from this PC": the Forwarder has no installer, so this is its uninstall.
/// The caller unpairs first and turns off Start with Windows; this deletes the settings
/// folder and the program files once the app has exited (they're in use until then).
/// Only the Forwarder's own files go: the zip may have been extracted into a shared
/// folder such as Downloads, so the folder itself is removed only if that leaves it empty.
/// The game passphrase (%LOCALAPPDATA%\FleetLink) stays: other FleetLink apps share it.
/// </summary>
internal static class Removal
{
    public static void DeleteAfterExit(string settingsDirectory, IEnumerable<string> movedAside)
    {
        var app = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var exe = Environment.ProcessPath ?? Path.Combine(app, "FleetLink.exe");
        var bundle = Path.Combine(app, "FleetLink");
        static string Quote(string path) => "'" + path.Replace("'", "''") + "'";

        var script = new StringBuilder()
            .AppendLine($"Wait-Process -Id {Environment.ProcessId} -Timeout 60 -ErrorAction SilentlyContinue")
            .AppendLine("Start-Sleep -Milliseconds 500")
            .AppendLine($"Remove-Item -LiteralPath {Quote(settingsDirectory)} -Recurse -Force -ErrorAction SilentlyContinue")
            .AppendLine($"Remove-Item -LiteralPath {Quote(exe)} -Force -ErrorAction SilentlyContinue")
            // The bundled plugin folder, only if it really is ours.
            .AppendLine($"if (Test-Path -LiteralPath {Quote(Path.Combine(bundle, "FleetLink.Core.dll"))}) {{ Remove-Item -LiteralPath {Quote(bundle)} -Recurse -Force -ErrorAction SilentlyContinue }}")
            .AppendJoin("", movedAside.Select(old => $"Remove-Item -LiteralPath {Quote(old)} -Force -ErrorAction SilentlyContinue\n"))
            .AppendLine($"if (-not (Get-ChildItem -LiteralPath {Quote(app)} -Force -ErrorAction SilentlyContinue)) {{ Remove-Item -LiteralPath {Quote(app)} -Force -ErrorAction SilentlyContinue }}")
            .ToString();

        Process.Start(new ProcessStartInfo("powershell.exe")
        {
            ArgumentList = { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand",
                Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) },
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath()
        });
    }
}
