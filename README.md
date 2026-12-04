# Star Citizen FleetLink Forwarder

Run FleetLink.exe from the extracted Windows ZIP and leave the FleetLink folder beside it. The standalone app uses the shared [FleetLink plugin](https://github.com/dembadger/star-citizen-fleetlink-plugin) and the local game or simulator feed on port 2942. Existing standalone pairings carry over.

Close the settings window to keep FleetLink running in the tray. Double-click the tray icon to reopen it, or use the tray menu to quit. Sharing starts paused at launch. Enable it in the settings window to connect when game telemetry is available.

FleetLink checks for plugin updates on launch and every four hours. The tray icon announces available updates. Choose **Install plugin update** in the window, then quit and reopen the app to apply it. The app bundles a fallback version.

Use .NET 10 and initialise the shared project with `git submodule update --init --recursive` for source builds.
