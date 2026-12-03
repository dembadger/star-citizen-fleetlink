# Star Citizen FleetLink

The standalone Windows forwarder and the shared pairing client for the MFD companion.

## Try pairing

Download the Windows x64 artifact from the pull request's Windows pairing build. Extract it and run FleetLink.exe. Enter your KFSC website address or API host and choose **Find server**. Check the displayed service and API host. In the website, open **Live → Connect your game** and generate a code. Enter it in FleetLink and choose **Pair this PC**.

Close and reopen the app to check the saved member name. Use **Unpair this PC** to revoke the credential and remove the local copy. If the server is unavailable, the pairing is retained so you can retry. The credential is encrypted for the current Windows user.

This build handles pairing only. A saved pairing identifies the last paired account. KFSC v1 documents remote revocation on authenticated operations and the telemetry connection. Idle discovery is public and cannot verify a token. If you revoke on the website, use **Unpair this PC** to clear the saved pairing before generating another code.

## Development

Use .NET 10 on Windows. Run `dotnet run --project Checks` for the pairing contract and Windows credential-storage checks, and `dotnet run --project Forwarder` to launch the settings window. The shared client is in Core. Use HTTPS for remote servers, or an explicit loopback HTTP address for local KFSC development.

Windows test builds appear under **Actions → Windows pairing build → Artifacts → FleetLink-pairing-win-x64**.

For the live acceptance test, pair with a fresh code, restart FleetLink, then revoke the device under Live on the website. Choose **Unpair this PC** in FleetLink to clear the saved pairing and confirm you can pair again with a new code.
