# ACQ.Rapid — Project Handoff

## Goal

Build a lightweight Windows-only file-transfer application for two people. A user creates a one-time pairing code and shares it out of band (for example, by email). The other person enters the code, chooses files by drag-and-drop, and the receiver explicitly approves each incoming transfer. Accepted files are saved in the receiver's Downloads folder. Either peer can send files. Transfers are one-to-one and encrypted; each completed file is verified with SHA-256.

## Decisions made

- **UI/platform:** Windows Forms on .NET; keep the existing `ACQ.Rapid` project and GUI placeholder.
- **Integrity:** SHA-256 (not MD5) to detect transfer corruption. A hash alone does not authenticate the sender or encrypt a file; it must be exchanged over an authenticated, encrypted session.
- **Relay:** The user does **not** want a TURN server. Prefer a direct peer connection and clearly report when direct connectivity cannot be established; do not silently relay file contents.
- **Cloudflare:** Cloudflare Workers plus Durable Objects are a candidate for pairing/signaling, not a way to guarantee a direct connection.

## Cloudflare Workers + Durable Objects assessment

A Worker can expose an HTTPS/WebSocket signaling endpoint, and a Durable Object can keep short-lived state for one pairing and exchange connection setup messages (for example, WebRTC offer/answer and ICE candidates). This is a reasonable lightweight rendezvous design. The signaling service should only see pairing/session metadata and setup messages, not file contents.

Workers/Durable Objects do not themselves punch through every router/NAT or provide a direct peer transport. A WebRTC implementation can attempt a direct connection, typically using ICE and a STUN service to discover candidate addresses, but direct connectivity is not guaranteed. Some NAT/firewall combinations (including some symmetric NATs, carrier-grade NATs, and restrictive networks) require a TURN relay. Since TURN is intentionally excluded, those connections must fail with a useful message rather than fall back to a relay. Users may need router/firewall changes, and connectivity will vary by network.

The current app targets .NET Framework 4.8, which does not include a built-in .NET WebRTC API. Before implementing transport, choose and validate a maintained WebRTC integration usable from this WinForms app (or explicitly choose another direct-transport approach). Cloudflare signaling compatibility and packaging on supported Windows versions should be tested in a small proof of concept before building the full UI around it.

## Security and transfer requirements

- Generate pairing credentials with a cryptographically secure random source; make them short-lived, single-use, and rate-limit guesses. Treat the code as a secret and do not log it.
- Bind the pairing code to the intended one-to-one session. Authenticate the peer/session before accepting connection details; signaling alone is not proof of identity.
- Encrypt peer traffic end to end. Show the peer identity/session details and require explicit approval for each incoming file, including its name and size.
- Compute SHA-256 while sending and receiving, compare values through the authenticated encrypted session, and only publish a completed file after verification. Save to a temporary file first; clean up on rejection, cancellation, or failure.
- Prevent path traversal and filename collisions. Never let a sender choose an arbitrary destination path; use a safe filename under the receiver's Downloads directory.
- Handle cancellation, disconnects, duplicate names, large files, and hash mismatches explicitly. Do not claim a hash check protects against malicious content.
- Do not use a relay for file data. If a future design changes this constraint, get explicit approval and disclose the relay behavior.

## Repository and progress so far

- Solution: `ACQ.Rapid.sln`; project: `ACQ.Rapid.csproj`.
- The project is now an SDK-style C# Windows Forms application targeting **.NET 11 (`net11.0-windows`)**. SIPSorcery 10.0.17 publishes a `net10.0` asset, which restores and builds successfully when consumed by the .NET 11 Windows app.
- The GUI has a toolbar/status strip, a Files tab with a `ListView`, a Chat tab with a read-only conversation view and disabled-until-connected message input, and a Log tab.
- The toolbar now has **Connect** and **Join** actions. Connect generates a 128-bit cryptographically random Base64URL code, opens a signaling WebSocket, and displays/copies the code. The other peer can enter the code to open its WebSocket.
- `PairingClient.cs` validates the code and configured HTTPS Worker URL, connects to the Worker WebSocket, receives signaling messages, and exposes a method for relaying WebRTC offer/answer/ICE payloads.
- `cloudflare/worker.js` and `cloudflare/wrangler.toml` define the Worker and Durable Object rendezvous. The room allows only one host and one joiner, forwards bounded offer/answer/ICE messages, and expires after 15 minutes of inactivity. The code is a bearer secret; share it only with the intended peer.
- `App.config` contains the deployed `CloudflareWorkerUrl`. See **Deploying the signaling Worker** below for operator steps and the current endpoint.
- `WebRtcChatSession.cs` uses libdatachannel through the `DataChannelDotnet` wrapper to establish a direct, STUN-only WebRTC peer connection and reliable text/binary data channel. The code creator's data channel triggers an offer, the joiner applies it and returns an answer, and ICE candidates are relayed through `PairingClient`. Both peers can chat and send files once the data channel is open. No TURN relay is configured or used.
- File sharing is implemented over the encrypted WebRTC data channel: file offers require explicit receiver approval, accepted files are saved in Downloads under a safe non-overwriting name, chunks are tracked in the Files list, and the receiver verifies SHA-256 before publishing the completed file. Users can add multiple outgoing files at any time; files are queued in submission order and sent one at a time, with per-file receiver approval. Binary data chunks remain 64 KiB for interoperability; sender data in flight is bounded to 16 MiB of receiver-unacknowledged content, and file streams use 1 MiB sequential buffers. Either peer can pause or resume active transfers; pause state is coordinated over the data channel and held at chunk boundaries, with in-flight chunks drained before the sender stops. Paused transfers can resume only while the same session remains connected; disconnection removes partial files and interrupts queued items. Both peers display receiver-acknowledged progress/rate and periodic transfer log entries. ICE logs show selected candidate types/protocols without logging addresses. Double-clicking a completed row opens Explorer with that local file selected.
- The project uses SDK-style Windows Forms and pins `DataChannelDotnet` 1.3.1, with x64 selected to match the native Windows runtime. The app targets `net11.0-windows`; NuGet resolves the wrapper's `net9.0` asset and places the native libdatachannel/OpenSSL DLLs beside the app. The legacy .NET Framework startup declaration was removed from `App.config`.
- Historical SIPSorcery baseline: direct host/UDP transfers measured about 190-316 KiB/s. A local two-instance libdatachannel test on the same computer transferred a 148 MB file in about 9.5 seconds (~15 MiB/s); sender and receiver progress agreed, SHA-256 verification succeeded, receiver disk/hash timings were low, and sender in-flight data stayed below the 16 MiB bound. This confirms substantial local improvement, but is not a two-computer internet/NAT measurement. The framework-dependent x64 app output includes libdatachannel/OpenSSL native DLLs and requires .NET 11 Desktop Runtime x64. Data-channel open notifications are guarded against duplicate events.
- `prototypes\LibDataChannelProbe` uses `DataChannelDotnet` 1.3.1 and transfers 5 MiB over a same-process data channel using the app's SDP/ICE signaling JSON; recent runs measured 12.4-14.5 MiB/s. This is not a real-network throughput result. Its framework-dependent x64 output is about 10.1 MiB total, including `datachannel.dll` and bundled OpenSSL DLLs, and requires the .NET runtime. The wrapper targets .NET 9 and builds under this app's .NET 11 SDK. The native libdatachannel is MPL-2.0; the wrapper declares MIT. The production session preserves the existing pairing, file protocol, approval, and SHA-256 verification. Since the wrapper does not expose native send-queue metrics, sender in-flight data is bounded by receiver acknowledgements (maximum 16 MiB). Investigate wrapper provenance, native version, and redistribution notices before public distribution.
- The Log tab uses a read-only `richTextBox_log` and appends timestamped messages in memory through a UI-thread-safe helper; no log files are created. Connection attempts, signaling connections, peer joins/leaves, errors, local disconnects, and completed/failed transfers are logged. The toolbar's opt-in **Perf: Off/On** toggle adds per-second sender/receiver pipeline measurements only while enabled; **Copy Log** copies the in-memory log to the clipboard.
- Drag-and-drop file sending is enabled on the Files list while connected; the drop target highlights. One or more files can be added while transfers are active; outgoing transfers are queued in submission order, run one at a time, and each requires peer approval. Transfer rows show direction, size, bytes/percentage, current speed, overall speed, active total time, ETA, and state. Overall speed and ETA use total transferred bytes divided by elapsed active time; sender and receiver clocks stop during pauses. The toolbar pause/resume button is enabled while a transfer is uploading or downloading, pauses/resumes active transfers on both peers, and switches between stop and play icons. The upload-limit combo offers unlimited (0) or 10/25/50/75/100 Mbit/s; it paces outgoing file chunks only and can be changed during an upload. Incoming offers are confirmed with a Yes/No prompt. The app does not create log files.

## Deploying the signaling Worker

A Cloudflare account is required for the person who deploys/owns the Worker, but app users do not need Cloudflare accounts. I can prepare and change the code, but you must sign in to your Cloudflare account and authorize deployment yourself. Never send account passwords, API tokens, or pairing codes to anyone.

1. Install Node.js LTS if it is not already installed. Open PowerShell and verify `node --version` works. On Windows, PowerShell may block the `npm.ps1` script due to its execution policy; use `npm.cmd --version` and `npx.cmd` for the commands below rather than weakening the machine's script policy.
2. Sign up for or sign in to your Cloudflare account in a browser.
3. In PowerShell, run `npx.cmd wrangler@latest login` and approve the authorization in the browser. Confirm with `npx.cmd wrangler@latest whoami`.
4. From the repository, run `cd D:\\Github\\AQC.Rapid\\cloudflare`.
5. Deploy the Worker and Durable Object by running `npx.cmd wrangler@latest deploy`. Wrangler reads `wrangler.toml` in this directory. Follow any prompts to enable the `workers.dev` subdomain.
6. Copy the HTTPS URL printed by Wrangler. The deployed Worker URL for this project is `https://acq-rapid-pairing.acqrapid.workers.dev`.
7. The repository's `App.config` is now set to that URL in `CloudflareWorkerUrl`. If the Worker URL changes, update it there and rebuild the app. Keep it as the HTTPS origin only—do not append `/pair`, a code, or a query string.
8. The other computer must also use the same Worker URL in its own `App.config`, and both computers must run builds containing that setting. Share the application build securely; never include a live pairing code in config or source files.
9. On your computer, click **Connect** and share the displayed one-time code privately. On the other computer, click **Join** and enter it. Check the Log tab for signaling and peer-connection status. The app enables chat only when the direct WebRTC data channel is ready.

The Worker is only for pairing/signaling; it does not relay chat/file data. This app is configured with STUN and no TURN, so restrictive NAT/firewall combinations may prevent a direct peer connection. Live end-to-end testing requires two running app instances and a deployed Worker.

## Suggested next steps

1. Run the application on both Windows x64 computers, connect through the pairing Worker, and test chat plus small and large files in both directions. The local-loopback benchmark does not predict real network throughput.
2. Enable **Perf: On** on both peers, transfer a large file, then use **Copy Log** on each. Compare sender `backpressure`/`peakUnacknowledged` with receiver `diskWrite`/`sha256`; report the logs and whether ICE selected a direct host, srflx, or relay candidate. TURN is not configured.
3. Review the `DataChannelDotnet` package source/provenance, bundled libdatachannel/OpenSSL versions, and redistribution notices before public distribution.
4. Add tests for pairing expiry/replay, malformed signaling, chat lifecycle, file-name/path safety, acceptance/rejection, interrupted transfers, and hash mismatch.
