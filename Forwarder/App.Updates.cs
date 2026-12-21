using System.Diagnostics;
using System.IO;
using System.Windows;
using Velopack;
using Velopack.Sources;
using Forms = System.Windows.Forms;

namespace FleetLink.Forwarder;

public partial class App
{
    private readonly CancellationTokenSource updateLifetime = new();
    private UpdateManager? updates;
    private VelopackAsset? readyUpdate;
    private Forms.ToolStripMenuItem? updateItem;

    private void InitializeUpdates(Forms.ContextMenuStrip menu)
    {
        var testDirectory = Environment.GetEnvironmentVariable("BLIP_UPDATE_TEST_DIRECTORY");
        IUpdateSource source = string.IsNullOrWhiteSpace(testDirectory)
            ? new GithubSource("https://github.com/dembadger/star-citizen-fleetlink", null, true)
            : new SimpleFileSource(new DirectoryInfo(testDirectory));
        updates = new UpdateManager(source);
        if (!updates.IsInstalled) return;

        updateItem = new Forms.ToolStripMenuItem("Restart to update Blip", null, async (_, _) => await RestartToUpdateAsync())
        {
            Visible = false
        };
        menu.Items.Insert(menu.Items.Count - 1, updateItem);
        _ = CheckForUpdatesAsync(updates, updateItem, updateLifetime.Token);
    }

    private async Task CheckForUpdatesAsync(UpdateManager manager, Forms.ToolStripMenuItem item, CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(4));
        try
        {
            do
            {
                try
                {
                    var asset = manager.UpdatePendingRestart;
                    if (asset is null && await manager.CheckForUpdatesAsync() is { } update)
                    {
                        token.ThrowIfCancellationRequested();
                        await manager.DownloadUpdatesAsync(update, cancelToken: token);
                        asset = update.TargetFullRelease;
                    }

                    token.ThrowIfCancellationRequested();
                    if (asset is null) continue;
                    readyUpdate = asset;
                    item.Text = $"Restart to update Blip to {asset.Version}";
                    item.Visible = true;
                    tray?.ShowBalloonTip(5000, "Blip update ready", "Use the tray menu to restart and apply it.", Forms.ToolTipIcon.Info);
                    return;
                }
                catch (Exception error) when (!token.IsCancellationRequested)
                {
                    Trace.TraceWarning("Blip update check failed: {0}", error.Message);
                }
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (Exception) when (token.IsCancellationRequested) { }
    }

    private async Task RestartToUpdateAsync()
    {
        if (exiting || updates is null || readyUpdate is null) return;
        try
        {
            updates.WaitExitThenApplyUpdates(readyUpdate, silent: true, restart: true);
        }
        catch (Exception error)
        {
            System.Windows.MessageBox.Show(error.Message, "Could not restart Blip to update");
            return;
        }
        await QuitAsync();
    }
}
