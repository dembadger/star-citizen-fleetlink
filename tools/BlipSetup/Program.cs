using System.Diagnostics;
using System.Reflection;

internal static class Program
{
    private const string AppName = "Blip";

    [STAThread]
    private static int Main(string[] args)
    {
        var quiet = args.Length > 0 && args[0] == "--silent";
        try
        {
            var defaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SettWorx", AppName);
            string? location = args is ["--silent", "--installto", var customPath]
                ? customPath
                : quiet ? defaultPath : ChooseFolder(defaultPath);
            if (location is null) return 0;
            if (!Path.IsPathFullyQualified(location)) throw new IOException("Choose an absolute installation folder.");
            location = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
            if (location.Contains('"') || location == Path.GetPathRoot(location)) throw new IOException("Choose a folder within the drive.");
            if (Directory.Exists(location) && Directory.EnumerateFileSystemEntries(location).Any() &&
                !(File.Exists(Path.Combine(location, "Update.exe")) && File.Exists(Path.Combine(location, "current", "FleetLink.exe"))))
                throw new IOException("Choose an empty folder or an existing Blip installation.");
            FleetLink.Desktop.PairingProfile.ImportFromInstaller(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FleetLinkForwarder"));

            var package = Path.Combine(Path.GetTempPath(), $"{AppName}-{Guid.NewGuid():N}.msi");
            try
            {
                using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("App.msi")!)
                using (var output = new FileStream(package, FileMode.CreateNew))
                    source.CopyTo(output);

                var log = Path.Combine(Path.GetTempPath(), $"{AppName}-installer.log");
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
                {
                    UseShellExecute = false,
                    Arguments = $"/i \"{package}\" VELOPACK_INSTALLDIR=\"{location}\" /norestart /l*v \"{log}\""
                        + (quiet ? " /quiet" : "")
                };
                using var installer = Process.Start(start) ?? throw new IOException("Windows Installer could not start.");
                installer.WaitForExit();
                return installer.ExitCode;
            }
            finally
            {
                try { File.Delete(package); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            if (!quiet) MessageBox.Show(error.Message, $"{AppName} Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static string? ChooseFolder(string defaultPath)
    {
        using var dialog = new Form
        {
            Text = $"{AppName} Setup",
            StartPosition = FormStartPosition.CenterScreen,
            ClientSize = new System.Drawing.Size(530, 118),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        using var label = new Label { Text = "Choose the installation folder", Left = 12, Top = 12, AutoSize = true };
        using var folder = new TextBox { Text = defaultPath, Left = 12, Top = 37, Width = 412 };
        using var browse = new Button { Text = "Browse…", Left = 436, Top = 35, Width = 82 };
        using var install = new Button { Text = "Next", DialogResult = DialogResult.OK, Left = 349, Top = 79, Width = 82 };
        using var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 436, Top = 79, Width = 82 };
        browse.Click += (_, _) =>
        {
            using var picker = new FolderBrowserDialog
            {
                Description = $"Choose a parent folder for {AppName}",
                UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(folder.Text) ? folder.Text : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            };
            if (picker.ShowDialog(dialog) == DialogResult.OK)
                folder.Text = string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(picker.SelectedPath)), AppName, StringComparison.OrdinalIgnoreCase)
                    ? picker.SelectedPath
                    : Path.Combine(picker.SelectedPath, AppName);
        };
        dialog.Controls.AddRange([label, folder, browse, install, cancel]);
        dialog.AcceptButton = install;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog() == DialogResult.OK ? folder.Text.Trim() : null;
    }
}
