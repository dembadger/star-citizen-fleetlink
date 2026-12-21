using System.IO;

namespace FleetLink.Forwarder;

internal static class UserData
{
    private static readonly string LocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static string DirectoryPath => Path.Combine(LocalData, "SettWorx", "Blip");

    internal static void Migrate()
    {
        var legacy = Path.Combine(LocalData, "FleetLinkForwarder");
        if (Directory.Exists(DirectoryPath) || !Directory.Exists(legacy)) return;
        var staging = DirectoryPath + ".migration-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false
            };
            foreach (var file in Directory.EnumerateFiles(legacy, "*", options))
            {
                var target = Path.Combine(staging, Path.GetRelativePath(legacy, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            try { Directory.Move(staging, DirectoryPath); }
            catch (IOException) when (Directory.Exists(DirectoryPath)) { }
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }
}
