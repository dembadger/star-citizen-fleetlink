# Star Citizen FleetLink Forwarder

A Windows tray app that sends local Star Citizen or simulator telemetry to the KFSC Live board through the [shared FleetLink plugin](https://github.com/dembadger/star-citizen-fleetlink-plugin). It reads the loopback telemetry stream on port 2942. The plugin owns pairing, filtering, forwarding and reconnects.

## Get started

1. Download the Windows x64 ZIP from a successful **Windows FleetLink build** in [Actions](https://github.com/dembadger/star-citizen-fleetlink/actions). Extract the entire ZIP and run `FleetLink.exe` with the `FleetLink` folder beside it.
2. If you are already paired with the standalone app, the pairing carries over. For a new pairing, enter the KFSC address and choose **Find server**. On the KFSC site, open **Live → Connect your game** to generate a one-time pairing code, then enter it in the app.
3. Click **Start sharing**. Start the game with local telemetry enabled or start the simulator. When the app reports **Sending telemetry to FleetLink**, check that your readings appear on the KFSC Live board.
4. Close the settings window to keep FleetLink running in the tray. Look for the amber forward-arrow icon. Double-click it to reopen settings, or choose **Quit** from its menu to stop sharing and exit.

Sharing starts paused each time you launch the app. Use **Pause sharing** to stop forwarding during a session. The companion uses a separate pairing so the site can distinguish the two apps. KFSC accepts one active source per member. If the companion is already forwarding, the standalone waits and retries.

## Tray menu

- **Start with Windows** starts FleetLink in the tray when you sign in to Windows, without opening the window. It adds a per-user startup entry (no admin rights). If you move the FleetLink folder, the entry follows it the next time you run the app.
- **The tray icon shows sharing at a glance:** a green dot while sharing, amber while waiting for the game or connecting, red when something needs a look (for example, another app is sharing for you or the connection keeps dropping), and no dot while sharing is off. Hover over the icon to see the details.
- **Advanced → Remove from this PC** is the uninstall. It unpairs this PC from the server, turns off Start with Windows, and deletes FleetLink's settings and program files when it quits. It deletes only FleetLink's own files, so extracting the ZIP into a shared folder such as Downloads is safe. It keeps the game telemetry passphrase, because other FleetLink apps share it.

## Forwarder updates

Builds made with an update feed (`-p:ForwarderUpdateFeed=https://…`, a JSON document with `version`, `url`, `sha256` and `size`) check it at startup and every four hours. When a newer build is available, the tray announces it and the menu shows **Install update**. Nothing is installed until you choose that. FleetLink then downloads the ZIP, checks its size and SHA-256 against the feed, replaces its files, and restarts. Sharing resumes after the restart. If the files can't be replaced (for example, in a protected folder), FleetLink restarts on the current version and you can download the new one yourself. Builds without a feed don't check.

## Live fleet discovery

When your server has enabled fleet discovery, choose **Check for live fleets** to see the operations visible to your paired account. Select **Notify me when fleets become available** to check in the background and get tray notifications while the window is closed. Discovery works with the game closed and sharing paused.

## Plugin updates

FleetLink checks for compatible plugin releases at startup and every four hours. The tray icon announces an available update. Choose **Install plugin update**, then quit and reopen the app. The app bundles a fallback version. These checks update the shared plugin independently of the tray app.

Choose **Open fleet panel** from the FleetLink tray menu to see your joined fleet, squad, fleet, squad and individual orders, and the telemetry the server shares with you. Acknowledge orders that request it directly in the panel.

## Development and roadmap

Use .NET 10. Clone with `--recurse-submodules`, or run `git submodule update --init --recursive` from an existing checkout. Close the game and simulator before running `dotnet run --project dependencies/FleetLink/Checks -c Release` because the tests use port 2942. Run `dotnet run --project Forwarder` on Windows to open the app.

The [KFSC handoff](https://github.com/dembadger/star-citizen-fleetlink-plugin/blob/9286dacec484a7d8058f916464a97fb952225e03/docs/KFSC-HANDOFF.md) tracks fleet discovery, membership, orders, feeds and the optional Game.log input separately from the working telemetry forwarder.

The standalone app is available under the [MIT License](LICENSE). The bundled telemetry schema retains its MPL 2.0 licence.
