using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace FleetLink.Forwarder;

/// <summary>A newer Forwarder build, as the update feed describes it.</summary>
internal sealed record ForwarderRelease(string Version, Uri Url, string Sha256, long Size);

/// <summary>
/// Forwarder updates, the same way as plugin updates: the app checks a feed and says
/// when there's a newer build, and installs it only when the member asks.
/// The feed is a JSON document, <c>{ "version", "url", "sha256", "size" }</c>, set at
/// build time with <c>-p:ForwarderUpdateFeed=https://...</c>. Builds without one don't check.
/// </summary>
internal sealed class SelfUpdate : IDisposable
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(4);
    private const long MaxPackageBytes = 256L * 1024 * 1024;
    private const string OldSuffix = ".old";
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly string stagingRoot;
    /// <summary>The files the last update moved aside (exact paths, so nothing else is ever deleted).</summary>
    private readonly string movedAsideList;

    public SelfUpdate(string settingsDirectory)
    {
        stagingRoot = Path.Combine(settingsDirectory, "forwarder-update");
        movedAsideList = Path.Combine(settingsDirectory, "forwarder-update-old.txt");
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"FleetLink-Forwarder/{CurrentVersion}");
    }

    public static Uri? Feed { get; } = typeof(SelfUpdate).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "ForwarderUpdateFeed")?.Value is { Length: > 0 } feed &&
        Uri.TryCreate(feed, UriKind.Absolute, out var uri) && Allowed(uri) ? uri : null;

    /// <summary>This build's version without its commit, e.g. 0.3.0-kfsc.59.</summary>
    public static string CurrentVersion { get; } = (typeof(SelfUpdate).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+', 2)[0];

    /// <summary>HTTPS only (plain HTTP to this PC, for testing).</summary>
    private static bool Allowed(Uri uri) => uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

    public async Task<ForwarderRelease?> CheckAsync(CancellationToken token)
    {
        if (Feed is null) return null;
        var release = await http.GetFromJsonAsync<JsonElement>(Feed, token).ConfigureAwait(false);
        string? version = release.GetProperty("version").GetString();
        string? url = release.GetProperty("url").GetString();
        string? sha256 = release.GetProperty("sha256").GetString();
        long size = release.GetProperty("size").GetInt64();
        if (version is null || !SemVer.TryParse(version, out _) || url is null || !Uri.TryCreate(Feed, url, out var download) ||
            !Allowed(download) || sha256 is not { Length: 64 } || !sha256.All(Uri.IsHexDigit) || size is <= 0 or > MaxPackageBytes)
            throw new InvalidDataException("The Forwarder update feed is malformed.");
        return SemVer.Compare(version, CurrentVersion) > 0 ? new ForwarderRelease(version, download, sha256, size) : null;
    }

    /// <summary>Downloads, verifies and unpacks a release. Returns the folder holding the new files.</summary>
    public async Task<string> StageAsync(ForwarderRelease release, CancellationToken token)
    {
        if (Directory.Exists(stagingRoot)) Directory.Delete(stagingRoot, true);
        Directory.CreateDirectory(stagingRoot);
        var download = Path.Combine(stagingRoot, "package.zip");
        var files = Path.Combine(stagingRoot, "files");
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            await using var input = await http.GetStreamAsync(release.Url, timeout.Token).ConfigureAwait(false);
            await using var output = File.Create(download);
            byte[] buffer = new byte[81920];
            long remaining = release.Size;
            int count;
            while ((count = await input.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                remaining -= count;
                if (remaining < 0) throw new InvalidDataException("The Forwarder download is larger than published.");
                await output.WriteAsync(buffer.AsMemory(0, count), timeout.Token).ConfigureAwait(false);
            }
            if (remaining != 0) throw new InvalidDataException("The Forwarder download was incomplete.");
        }
        await using (var input = File.OpenRead(download))
        {
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(input, token).ConfigureAwait(false));
            if (!hash.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The Forwarder download did not match its published SHA-256.");
        }
        Extract(download, files);
        if (!File.Exists(Path.Combine(files, ExeName)))
            throw new InvalidDataException($"The Forwarder update has no {ExeName}.");
        return files;
    }

    private static string ExeName => Path.GetFileName(Environment.ProcessPath) ?? "FleetLink.exe";

    private static void Extract(string archivePath, string target)
    {
        var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(archivePath);
        if (archive.Entries.Count > 512 || archive.Entries.Sum(entry => entry.Length) > 2 * MaxPackageBytes)
            throw new InvalidDataException("The Forwarder update has an unexpected size.");
        foreach (var entry in archive.Entries)
        {
            var path = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The Forwarder update contains an invalid path.");
            if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(path); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path);
        }
    }

    /// <summary>
    /// Puts the staged files over the running app. Windows lets a running exe and loaded DLLs
    /// be renamed but not overwritten, so each one moves aside to *.old first; the next start
    /// deletes those. Any failure puts everything back.
    /// </summary>
    public void Apply(string stagedFiles)
    {
        var app = AppContext.BaseDirectory;
        var moved = new List<(string Current, string Old)>();
        var added = new List<string>();
        try
        {
            foreach (var source in Directory.EnumerateFiles(stagedFiles, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(app, Path.GetRelativePath(stagedFiles, source));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if (File.Exists(destination))
                {
                    var old = destination + OldSuffix;
                    File.Move(destination, old, overwrite: true);
                    moved.Add((destination, old));
                }
                File.Copy(source, destination);
                added.Add(destination);
            }
            File.WriteAllLines(movedAsideList, moved.Select(file => file.Old));
        }
        catch
        {
            foreach (var file in added) TryDelete(file);
            foreach (var (current, old) in moved) File.Move(old, current, overwrite: true);
            throw;
        }
    }

    /// <summary>Files an earlier update moved aside and couldn't delete yet.</summary>
    public IReadOnlyList<string> MovedAside()
    {
        try { return File.Exists(movedAsideList) ? File.ReadAllLines(movedAsideList).Where(line => line.EndsWith(OldSuffix)).ToArray() : []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>After an update: remove the files it moved aside (the old process may still hold them: retried next start) and the download.</summary>
    public void CleanUp()
    {
        try
        {
            var left = MovedAside().Where(old => { TryDelete(old); return File.Exists(old); }).ToArray();
            if (left.Length > 0) File.WriteAllLines(movedAsideList, left);
            else if (File.Exists(movedAsideList)) File.Delete(movedAsideList);
            if (Directory.Exists(stagingRoot)) Directory.Delete(stagingRoot, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose() => http.Dispose();
}

/// <summary>Just enough SemVer 2.0 precedence for update checks (0.3.0-kfsc.9 &lt; 0.3.0-kfsc.10 &lt; 0.3.0).</summary>
internal static class SemVer
{
    public static bool TryParse(string text, out (int[] Core, string[] Pre) version)
    {
        version = default;
        var main = text.Split('+', 2)[0];
        var parts = main.Split('-', 2);
        var core = parts[0].Split('.');
        if (core.Length != 3 || !core.All(part => int.TryParse(part, out var n) && n >= 0)) return false;
        var pre = parts.Length == 2 ? parts[1].Split('.') : [];
        if (pre.Any(identifier => identifier.Length == 0)) return false;
        version = (core.Select(int.Parse).ToArray(), pre);
        return true;
    }

    /// <summary>&gt; 0 when a is newer than b. Unparseable versions are never newer.</summary>
    public static int Compare(string a, string b)
    {
        if (!TryParse(a, out var x)) return -1;
        if (!TryParse(b, out var y)) return 1;
        for (int i = 0; i < 3; i++)
            if (x.Core[i] != y.Core[i]) return x.Core[i].CompareTo(y.Core[i]);
        if (x.Pre.Length == 0 || y.Pre.Length == 0) return y.Pre.Length.CompareTo(x.Pre.Length);
        for (int i = 0; i < Math.Min(x.Pre.Length, y.Pre.Length); i++)
        {
            bool xn = long.TryParse(x.Pre[i], out var xv), yn = long.TryParse(y.Pre[i], out var yv);
            int c = xn && yn ? xv.CompareTo(yv) : xn ? -1 : yn ? 1 : string.CompareOrdinal(x.Pre[i], y.Pre[i]);
            if (c != 0) return c;
        }
        return x.Pre.Length.CompareTo(y.Pre.Length);
    }
}
