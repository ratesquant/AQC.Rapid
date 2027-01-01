# ACQ.Rapid

**ACQ.Rapid 1.1** is a lightweight Windows desktop application for sending files and chat messages directly between two computers. A Cloudflare Worker is used for pairing and WebRTC signaling; file and chat data travel over a WebRTC data channel between the peers.

> **Security note:** WebRTC encrypts data-channel traffic in transit with DTLS. This does not by itself verify the other person's identity or protect files on either computer. Treat the pairing code as a secret and only connect with someone you trust. See [Security](#security) before transferring sensitive documents.

## Features

- One-to-one sessions using a randomly generated, one-time pairing code.
- Direct peer-to-peer WebRTC data channel; no TURN relay is configured.
- Text chat after the data channel is established.
- Drag and drop one or more files to send in either direction. Additional files can be added while a transfer is active; outgoing files are queued and sent one at a time in the order added.
- The receiver must approve each incoming file before it is saved to Downloads.
- SHA-256 verification after a completed transfer.
- Transfer progress, current and overall speed, active total time, and ETA in the Files tab. Overall speed and ETA use elapsed transfer time and exclude pauses.
- Pause and resume active transfers from either peer; pause/resume is available only while the same peer session remains connected.
- Configurable upload-only speed limit: unlimited (0), 10, 25, 50, 75, or 100 Mbit/s. The setting affects outgoing file data only and can be changed during a transfer.
- Optional in-memory performance diagnostics and a copyable activity log.

## Requirements

- Windows x64.
- .NET 11 SDK to build from source.
- .NET 11 Desktop Runtime x64 to run a framework-dependent published build.
- Network access to the configured HTTPS Cloudflare Worker and Google STUN server (`stun.l.google.com:19302`).

The project uses Windows Forms and the `DataChannelDotnet` 1.3.1 package, which supplies the libdatachannel WebRTC integration and native Windows dependencies.

## Build and run

From the repository root in PowerShell:

```powershell
dotnet restore .\ACQ.Rapid.csproj
dotnet build .\ACQ.Rapid.csproj --configuration Release
dotnet run --project .\ACQ.Rapid.csproj --configuration Release
```

To create a framework-dependent Windows x64 publish directory:

```powershell
dotnet publish .\ACQ.Rapid.csproj --configuration Release --runtime win-x64 --self-contained false --output .\publish
```

Run `ACQ.Rapid.exe` from the publish directory. Keep the executable and its accompanying files together; the native WebRTC and OpenSSL DLLs are required. The target computer needs the .NET 11 Desktop Runtime x64.

## Connect two computers

1. Start the app on both computers.
2. On the first computer, select **Connect**. The app creates a one-time pairing code and copies it to the clipboard.
3. Share that code privately with the intended recipient.
4. On the second computer, select **Join** and enter the code.
5. Wait for the direct WebRTC connection. Use the Log tab to see signaling and connection status. Once paired, both **Connect** and **Join** change to **Disconnect**; select either and confirm to end the session.
6. Drag one or more files into the Files tab to add them to the send queue. You can add more files while a transfer is active; queued files are sent one at a time in order. The other person must accept or reject each incoming file.
7. A received, accepted file is saved to the recipient's Downloads folder. The receiver verifies its SHA-256 hash when the transfer finishes.
8. During an active transfer, use **Pause** to pause transfers on both peers, then **Resume** to continue. Pause/resume works only for the current connected session; it does not persist across disconnection or app restart. An interrupted transfer must be sent again from the beginning.
9. Choose an upload limit from the toolbar. The selected limit applies only to files sent from that computer; it does not limit incoming downloads. **0 - Unlimited** disables pacing. You can change the selection while a file is uploading.

Either connected peer can send files.
Pairing codes are bearer secrets: anyone who obtains a valid code may attempt to join its session. Do not post or send a code in a public channel. Both computers must run the same version: builds from before signed pairing cannot pair with newer ones.

## Signaling Worker configuration

The Worker is only used to rendezvous and exchange WebRTC offer, answer, and ICE messages. It does not carry file data. It closes a pairing after 15 minutes without signaling; a direct connection that is already open continues without it. The project currently points to the deployed Worker at `https://acq-rapid-pairing.acqrapid.workers.dev` in `App.config`.

If you operate your own Worker, update the `CloudflareWorkerUrl` value in `App.config` to its HTTPS origin, then rebuild or publish the app. Do not add a pairing path, query string, or pairing code to this setting. The Worker implementation and deployment configuration are in [`cloudflare/`](cloudflare/).

To deploy the Worker, you need a Cloudflare account with Workers and Durable Objects enabled, Node.js, and Wrangler. From the `cloudflare` directory, authenticate and deploy with:

```powershell
npx.cmd wrangler@latest login
npx.cmd wrangler@latest deploy
```

Use the HTTPS URL Wrangler reports as `CloudflareWorkerUrl`. Share only pairing codes with recipients; never put live pairing codes or Cloudflare credentials in source control.

## Network limitations

The app configures STUN but not TURN. It attempts a direct WebRTC connection, which can fail behind restrictive firewalls, some NAT types, or carrier-grade NAT. In that case, the app does not silently route file contents through a relay; the peers may need a different network or firewall configuration. A successful connection on one network does not guarantee a direct connection on another.

The Log tab reports the selected ICE candidate type and protocol. A `host` path usually indicates a local-network route; `srflx` indicates a server-reflexive route. The app does not configure a TURN relay.

## Security

- **Encryption in transit:** WebRTC data channels use DTLS encryption. The current implementation sends files and chat over the WebRTC data channel, not through the signaling Worker.
- **Pairing and identity:** The pairing code is a randomly generated 128-bit bearer secret, and it is never sent to the signaling service, which sees only a room ID derived from it. Every offer, answer, and ICE message is authenticated with a key derived from the code, so the service cannot replace the DTLS fingerprints to intercept a session; the app refuses to connect if they were altered. The app does not otherwise establish who the peer is: anyone who has the code can join, so share it only with the intended person through a private channel.
- **File integrity:** SHA-256 detects accidental file corruption. It is not a digital signature and does not prove a sender's identity or make an untrusted file safe to open.
- **Device security:** Encryption in transit does not protect data on a compromised computer, in Downloads, or from someone with access to either computer. Review files with appropriate security tools before opening them.
- **Sensitive information:** Do not rely on this early-stage application as a substitute for an audited, identity-verified secure file-transfer system for highly sensitive financial, tax, health, or regulated information.

## Project status

The application has completed successful local two-instance transfer tests, including a 148 MB transfer at approximately 15 MiB/s with SHA-256 verification. Local results do not establish expected performance or connectivity between computers on different networks. Test both directions on the networks you intend to use before relying on the application.

## License

ACQ.Rapid is released under the [MIT License](LICENSE).

It uses third-party components that keep their own licenses:

- `DataChannelDotnet` 1.3.1: MIT
- libdatachannel and libjuice: Mozilla Public License 2.0
- OpenSSL: Apache License 2.0
- usrsctp and libSRTP: BSD 3-Clause
- plog: MIT

The release download includes their notices in `THIRD-PARTY-NOTICES.txt`. Include that file and `LICENSE.txt` if you redistribute the app.
