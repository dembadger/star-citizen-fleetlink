# Star Citizen FleetLink

The standalone Windows forwarder and shared FleetLink client for the MFD companion.

## Test the Live board

Download **FleetLink-forwarder-win-x64** from the Windows workflow artifacts, extract it and run FleetLink.exe. A saved pairing from the first test build carries over. To pair a new PC, enter your KFSC website or API address, choose **Find server**, then get a one-time code from **Live → Connect your game**.

1. While the simulator and game are closed, click **Start sharing**. FleetLink waits for local telemetry.
2. Start the Star Citizen Telemetry Simulator and choose a scenario with player vitals. FleetLink shows **Sharing telemetry** once it sends a frame. Open the KFSC Live board and change health in the simulator.
3. Choose **Pause sharing** and check the member stops updating. Start sharing again and verify the current health comes through.
4. With sharing enabled, stop the simulator long enough for the server's idle timeout. Start the simulator again and confirm FleetLink reconnects.
5. Choose **Unpair this PC** to remove the pairing. When KFSC revokes the device while streaming, FleetLink prompts for a fresh pairing.

The app connects to game telemetry on this PC at 127.0.0.1:2942. Sharing starts paused each time you open the window. The forwarder sends actor, vehicle, weapons and event frame data after applying the FleetLink privacy rules and server exclusions. Game logs and wallet reporting are separate features.

## Development

With the simulator and game closed, run `dotnet run --project Checks` using .NET 10. The loopback fixture uses the simulator's gRPC port and an ephemeral FleetLink WebSocket port. The Windows run also tests encrypted credential storage. Use `dotnet run --project Forwarder` on Windows to open the app.

The read-only protobuf schema in Core/Telemetry is adapted from [Sokren's community-extracted schema](https://github.com/Sokren/sc-telemetry-deck/blob/6c368513b751c2a2a1a779c9b256dd7648db85a4/schema/sc_extrait.proto) under the included MPL 2.0 licence.
