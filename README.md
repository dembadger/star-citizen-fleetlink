# Blip by SettWorx

A Windows tray app that sends local Star Citizen or simulator telemetry to the KFSC Live board through the [shared FleetLink plugin](https://github.com/dembadger/star-citizen-fleetlink-plugin). It reads the loopback telemetry stream on port 2942. The plugin owns pairing, filtering, forwarding and reconnects.

## Get started

1. If you use the old Forwarder ZIP, choose **Quit** in its tray menu first. Download Blip's Windows x64 Setup.exe from [Releases](https://github.com/dembadger/star-citizen-fleetlink/releases) and run it. Blip uses the same Windows-user settings and pairing as the ZIP.
2. If you are already paired with the standalone app, the pairing carries over. For a new pairing, enter the KFSC address and choose **Find server**. On the KFSC site, open **Live → Connect your game** to generate a one-time pairing code, then enter it in the app.
3. Click **Start sharing**. Start the game with local telemetry enabled or start the simulator. When the app reports **Sending telemetry to FleetLink**, check that your readings appear on the KFSC Live board.
4. Close the settings window to keep Blip running in the tray. Its forward arrow is amber while sharing, grey while disconnected and red when sharing needs attention. Double-click it to reopen settings, or choose **Quit** to stop sharing and exit.

Blip can resume previously enabled sharing on startup. Use **Pause org sharing** or leave the fleet to stop the relevant stream. Azimuth has a separate pairing. Run one forwarding app per member.

## Blip updates

Installed copies check for app updates on startup and every four hours. Blip downloads available updates in the background and offers **Restart to update Blip** in the tray. A portable Actions build can still run from its extracted folder.

## Live fleet discovery

When your server has enabled fleet discovery, choose **Check for live fleets** to see the operations visible to your paired account. Select **Notify me when fleets become available** to check in the background and get tray notifications while the window is closed. Discovery works with the game closed and sharing paused.

## Plugin updates

FleetLink checks for compatible plugin releases at startup and every four hours. The tray icon announces an available update. Choose **Install plugin update**, then quit and reopen the app. The app bundles a fallback version. These checks update the shared plugin independently of the tray app.

Choose **Open fleet panel** from the FleetLink tray menu to see your joined fleet, squad, fleet, squad and individual orders, and the telemetry the server shares with you. Acknowledge orders that request it directly in the panel.

## Development and roadmap

Use .NET 10. Clone with `--recurse-submodules`, or run `git submodule update --init --recursive` from an existing checkout. Close the game and simulator before running `dotnet run --project dependencies/FleetLink/Checks -c Release` because the tests use port 2942. Run `dotnet run --project Forwarder` on Windows to open the app.

The [KFSC handoff](https://github.com/dembadger/star-citizen-fleetlink-plugin/blob/9286dacec484a7d8058f916464a97fb952225e03/docs/KFSC-HANDOFF.md) tracks fleet discovery, membership, orders, feeds and the optional Game.log input separately from the working telemetry forwarder.

The standalone app is available under the [MIT License](LICENSE). The bundled telemetry schema retains its MPL 2.0 licence.
