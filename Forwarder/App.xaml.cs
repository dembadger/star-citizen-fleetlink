using System.Windows;

namespace FleetLink.Desktop;

public partial class App : Application
{
    private Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        instance = new Mutex(true, "Local\\FleetLinkForwarder.Pairing", out var first);
        if (!first)
        {
            MessageBox.Show("FleetLink is already open.");
            Shutdown();
            return;
        }
        base.OnStartup(e);
    }
}
