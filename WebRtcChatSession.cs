using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SIPSorcery.Net;

namespace ACQ.Rapid
{
    internal sealed class WebRtcChatSession : IDisposable
    {
        private readonly PairingClient _pairingClient;
        private readonly RTCPeerConnection _peerConnection;
        private readonly bool _isOfferer;
        private readonly SemaphoreSlim _incomingSignalLock = new SemaphoreSlim(1, 1);
        private const int FilePacketMaximumSize = 64 * 1024;
        private const int FileChunkHeaderSize = 20;
        private const int FileChunkSize = FilePacketMaximumSize - FileChunkHeaderSize;
        private const long MaximumBufferedFileBytes = 16 * 1024 * 1024;
        private const int FileStreamBufferSize = 1024 * 1024;
        private const string FileControlPrefix = "ACQ_RAPID_FILE_V1:";
        private readonly object _candidateLock = new object();
        private readonly object _transferLock = new object();
        private readonly object _dataChannelSendLock = new object();
        private readonly List<RTCIceCandidateInit> _pendingCandidates = new List<RTCIceCandidateInit>();
        private readonly CancellationTokenSource _transferCancellation = new CancellationTokenSource();
        private RTCDataChannel _dataChannel;
        private OutgoingFileTransfer _outgoingTransfer;
        private IncomingFileTransfer _incomingTransfer;
        private volatile bool _disposed;

        public event Action<string> ChatMessageReceived;
        public event Action<bool> ChatAvailabilityChanged;
        public event Action<string> StatusChanged;
        public event Action<Exception> Faulted;
        public event EventHandler<IncomingFileOfferEventArgs> IncomingFileOffered;
        public event EventHandler<FileTransferProgressEventArgs> FileTransferProgressChanged;

        public WebRtcChatSession(PairingClient pairingClient, bool isOfferer)
        {
            _pairingClient = pairingClient ?? throw new ArgumentNullException(nameof(pairingClient));
            _isOfferer = isOfferer;

            var configuration = new RTCConfiguration
            {
                iceServers = new List<RTCIceServer>
                {
                    new RTCIceServer { urls = "stun:stun.l.google.com:19302" }
                }
            };
            _peerConnection = new RTCPeerConnection(configuration);
            _peerConnection.onicecandidate += OnIceCandidate;
            _peerConnection.ondatachannel += ConfigureDataChannel;
            _peerConnection.onconnectionstatechange += OnConnectionStateChanged;
            _peerConnection.oniceconnectionstatechange += OnIceConnectionStateChanged;
        }

        public async Task StartAsync()
        {
            if (!_isOfferer)
            {
                return;
            }

            try
            {
                ConfigureDataChannel(await _peerConnection.createDataChannel("chat"));
                var offer = _peerConnection.createOffer();
                await _peerConnection.setLocalDescription(offer);
                await _pairingClient.SendWebRtcSignalAsync("offer", offer.toJSON(), CancellationToken.None);
                RaiseStatus("Sent WebRTC offer; establishing direct connection.");
            }
            catch (Exception exception)
            {
                RaiseFault(exception);
                throw;
            }
        }

        public async Task HandleSignalAsync(string type, string payload)
        {
            await _incomingSignalLock.WaitAsync().ConfigureAwait(false);
            try
            {
                ThrowIfDisposed();
                if (type == "offer")
                {
                    await HandleOfferAsync(payload).ConfigureAwait(false);
                }
                else if (type == "answer")
                {
                    await HandleAnswerAsync(payload).ConfigureAwait(false);
                }
                else if (type == "ice")
                {
                    HandleIceCandidate(payload);
                }
            }
            catch (Exception exception)
            {
                RaiseFault(exception);
                throw;
            }
            finally
            {
                _incomingSignalLock.Release();
            }
        }

        private async Task HandleOfferAsync(string payload)
        {
            if (_isOfferer)
            {
                throw new InvalidOperationException("Received an offer from the joining peer; only the code creator should initiate negotiation.");
            }

            RTCSessionDescriptionInit offer;
            if (!RTCSessionDescriptionInit.TryParse(payload, out offer) || offer.type != RTCSdpType.offer)
            {
                throw new InvalidOperationException("The peer sent an invalid WebRTC offer.");
            }

            var result = _peerConnection.setRemoteDescription(offer);
            if (result != SetDescriptionResultEnum.OK)
            {
                throw new InvalidOperationException("Could not apply the WebRTC offer: " + result + ".");
            }

            ApplyPendingCandidates();
            var answer = _peerConnection.createAnswer();
            await _peerConnection.setLocalDescription(answer).ConfigureAwait(false);
            await _pairingClient.SendWebRtcSignalAsync("answer", answer.toJSON(), CancellationToken.None).ConfigureAwait(false);
            RaiseStatus("Sent WebRTC answer; establishing direct connection.");
        }

        private async Task HandleAnswerAsync(string payload)
        {
            if (!_isOfferer)
            {
                throw new InvalidOperationException("Received an unexpected WebRTC answer.");
            }

            RTCSessionDescriptionInit answer;
            if (!RTCSessionDescriptionInit.TryParse(payload, out answer) || answer.type != RTCSdpType.answer)
            {
                throw new InvalidOperationException("The peer sent an invalid WebRTC answer.");
            }

            var result = _peerConnection.setRemoteDescription(answer);
            if (result != SetDescriptionResultEnum.OK)
            {
                throw new InvalidOperationException("Could not apply the WebRTC answer: " + result + ".");
            }

            ApplyPendingCandidates();
            RaiseStatus("WebRTC answer received; establishing direct connection.");
        }

        private void HandleIceCandidate(string payload)
        {
            RTCIceCandidateInit candidate;
            if (!RTCIceCandidateInit.TryParse(payload, out candidate))
            {
                throw new InvalidOperationException("The peer sent an invalid ICE candidate.");
            }

            if (_peerConnection.remoteDescription == null)
            {
                lock (_candidateLock)
                {
                    _pendingCandidates.Add(candidate);
                }
                return;
            }

            _peerConnection.addIceCandidate(candidate);
        }

        private void ApplyPendingCandidates()
        {
            List<RTCIceCandidateInit> candidates;
            lock (_candidateLock)
            {
                candidates = new List<RTCIceCandidateInit>(_pendingCandidates);
                _pendingCandidates.Clear();
            }

            foreach (var candidate in candidates)
            {
                _peerConnection.addIceCandidate(candidate);
            }
        }

        private async void OnIceCandidate(RTCIceCandidate candidate)
        {
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.candidate) || _disposed)
            {
                return;
            }

            try
            {
                await _pairingClient.SendWebRtcSignalAsync("ice", candidate.toJSON(), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                RaiseFault(exception);
            }
        }

        private void ConfigureDataChannel(RTCDataChannel dataChannel)
        {
            if (_dataChannel != null || _disposed)
            {
                return;
            }

            _dataChannel = dataChannel;
            RaiseStatus("WebRTC chat data channel received; waiting for it to open.");
            _dataChannel.onopen += OnDataChannelOpened;
            _dataChannel.onclose += () =>
            {
                ChatAvailabilityChanged?.Invoke(false);
                RaiseStatus("WebRTC chat data channel closed.");
            };
            _dataChannel.onerror += error => RaiseFault(new InvalidOperationException("WebRTC data channel error: " + error));
            _dataChannel.onmessage += OnDataChannelMessage;

            if (_dataChannel.IsOpened)
            {
                OnDataChannelOpened();
            }
        }

        private void OnDataChannelOpened()
        {
            ChatAvailabilityChanged?.Invoke(true);
            RaiseStatus("Direct WebRTC chat connection established; messaging is enabled.");
        }

        private void OnDataChannelMessage(RTCDataChannel channel, DataChannelPayloadProtocols protocol, byte[] data)
        {
            if (data == null)
            {
                RaiseStatus("Ignored an empty data-channel message.");
                return;
            }

            if (protocol == DataChannelPayloadProtocols.WebRTC_Binary)
            {
                try
                {
                    HandleFileChunk(data);
                }
                catch (Exception exception)
                {
                    HandleIncomingFileFailure(exception);
                }

                return;
            }

            if (protocol != DataChannelPayloadProtocols.WebRTC_String)
            {
                RaiseStatus("Ignored an unsupported data-channel message type.");
                return;
            }

            if (data.Length > 48 * 1024)
            {
                RaiseStatus("Ignored an oversized chat message.");
                return;
            }

            var text = Encoding.UTF8.GetString(data);
            if (text.StartsWith(FileControlPrefix, StringComparison.Ordinal))
            {
                try
                {
                    HandleFileControlMessage(text.Substring(FileControlPrefix.Length));
                }
                catch (Exception exception)
                {
                    HandleIncomingFileFailure(exception);
                }
            }
            else
            {
                ChatMessageReceived?.Invoke(text);
            }
        }

        private void OnIceConnectionStateChanged(RTCIceConnectionState state)
        {
            RaiseStatus("WebRTC ICE state: " + state + ".");
            if (state == RTCIceConnectionState.connected)
            {
                var iceChannel = _peerConnection.GetRtpChannel() as RtpIceChannel;
                var selectedPair = iceChannel == null ? null : iceChannel.NominatedEntry;
                if (selectedPair != null)
                {
                    RaiseStatus("Selected direct ICE path: local " + selectedPair.LocalCandidate.type + "/" + selectedPair.LocalCandidate.protocol +
                        " to remote " + selectedPair.RemoteCandidate.type + "/" + selectedPair.RemoteCandidate.protocol + ".");
                }
                else
                {
                    RaiseStatus("ICE connected; selected candidate-pair details are not available.");
                }
            }
        }

        private void OnConnectionStateChanged(RTCPeerConnectionState state)
        {
            RaiseStatus("WebRTC peer connection state: " + state + ".");
            if (state == RTCPeerConnectionState.connected && _dataChannel != null && _dataChannel.IsOpened)
            {
                ChatAvailabilityChanged?.Invoke(true);
            }
            else if (state == RTCPeerConnectionState.failed || state == RTCPeerConnectionState.disconnected || state == RTCPeerConnectionState.closed)
            {
                ChatAvailabilityChanged?.Invoke(false);
            }
        }

        public async Task SendFileAsync(string sourcePath)
        {
            ThrowIfDisposed();
            if (_dataChannel == null || !_dataChannel.IsOpened)
            {
                throw new InvalidOperationException("The direct chat connection is not open.");
            }

            var fileInfo = new FileInfo(sourcePath);
            if (!fileInfo.Exists)
            {
                throw new FileNotFoundException("The selected file could not be found.", sourcePath);
            }

            if (string.IsNullOrWhiteSpace(fileInfo.Name) || fileInfo.Name.Length > 255)
            {
                throw new InvalidOperationException("The selected file name is not supported.");
            }

            var transfer = new OutgoingFileTransfer(Guid.NewGuid().ToString("N"), fileInfo.FullName, fileInfo.Name, fileInfo.Length);
            lock (_transferLock)
            {
                if (_outgoingTransfer != null)
                {
                    throw new InvalidOperationException("A file is already being sent. Wait for it to finish before sending another.");
                }

                _outgoingTransfer = transfer;
            }

            try
            {
                SendFileControl(new FileTransferMessage
                {
                    Type = "file-offer",
                    Id = transfer.Id,
                    Name = transfer.FileName,
                    Size = transfer.TotalBytes
                });
                RaiseFileProgress(transfer.Id, transfer.FileName, true, 0, transfer.TotalBytes, 0, "Waiting for approval", transfer.SourcePath);
                await transfer.Accepted.Task.WaitAsync(_transferCancellation.Token).ConfigureAwait(false);
                RaiseStatus("Peer accepted " + transfer.FileName + "; upload started.");

                using (var stream = new FileStream(transfer.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, FileStreamBufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
                using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                {
                    if (stream.Length != transfer.TotalBytes)
                    {
                        throw new IOException("The selected file changed before the transfer started.");
                    }

                    var buffer = new byte[FileChunkSize];
                    var sentBytes = 0L;
                    var sequence = 0;
                    while (sentBytes < transfer.TotalBytes)
                    {
                        _transferCancellation.Token.ThrowIfCancellationRequested();
                        var requested = (int)Math.Min(buffer.Length, transfer.TotalBytes - sentBytes);
                        var count = await stream.ReadAsync(buffer, 0, requested, _transferCancellation.Token).ConfigureAwait(false);
                        if (count == 0)
                        {
                            throw new EndOfStreamException("The selected file ended before the transfer completed.");
                        }

                        hash.AppendData(buffer, 0, count);
                        await WaitForDataChannelCapacityAsync(_transferCancellation.Token).ConfigureAwait(false);
                        var packet = new byte[20 + count];
                        Buffer.BlockCopy(Guid.ParseExact(transfer.Id, "N").ToByteArray(), 0, packet, 0, 16);
                        Buffer.BlockCopy(BitConverter.GetBytes(sequence++), 0, packet, 16, 4);
                        Buffer.BlockCopy(buffer, 0, packet, 20, count);
                        lock (_dataChannelSendLock)
                        {
                            ThrowIfDataChannelUnavailable();
                            _dataChannel.send(packet, 0, packet.Length);
                        }

                        sentBytes += count;
                        transfer.TransferredBytes = sentBytes;
                    }

                    if (stream.Length != transfer.TotalBytes)
                    {
                        throw new IOException("The selected file changed while it was being transferred.");
                    }

                    var digest = BitConverter.ToString(hash.GetHashAndReset()).Replace("-", string.Empty).ToLowerInvariant();
                    SendFileControl(new FileTransferMessage { Type = "file-finish", Id = transfer.Id, Hash = digest });
                }

                await transfer.Completed.Task.WaitAsync(_transferCancellation.Token).ConfigureAwait(false);
                RaiseFileProgress(transfer.Id, transfer.FileName, true, transfer.TotalBytes, transfer.TotalBytes,
                    transfer.ReportedSpeed, "Complete", transfer.SourcePath);
                RaiseStatus("File sent and verified by the peer: " + transfer.FileName);
            }
            catch (Exception exception)
            {
                if (!transfer.Rejected)
                {
                    try
                    {
                        SendFileControl(new FileTransferMessage { Type = "file-error", Id = transfer.Id, Reason = "The sender could not complete the transfer." });
                    }
                    catch (Exception notificationException)
                    {
                        RaiseStatus("Could not notify the peer that the file transfer failed: " + notificationException.Message);
                    }
                }

                transfer.Accepted.TrySetException(exception);
                transfer.Completed.TrySetException(exception);
                var status = transfer.Rejected ? "Rejected" :
                    exception is TaskCanceledException || exception is OperationCanceledException ? "Cancelled" : "Failed";
                RaiseFileProgress(transfer.Id, transfer.FileName, true, transfer.TransferredBytes, transfer.TotalBytes, 0, status, transfer.SourcePath);
                throw;
            }
            finally
            {
                lock (_transferLock)
                {
                    if (ReferenceEquals(_outgoingTransfer, transfer))
                    {
                        _outgoingTransfer = null;
                    }
                }
            }
        }

        public void AcceptIncomingFile(string transferId, string downloadsDirectory)
        {
            IncomingFileTransfer transfer;
            lock (_transferLock)
            {
                transfer = _incomingTransfer;
                if (transfer == null || transfer.Id != transferId || transfer.Stream != null)
                {
                    throw new InvalidOperationException("That incoming file offer is no longer waiting for approval.");
                }
            }

            try
            {
                Directory.CreateDirectory(downloadsDirectory);
                transfer.LocalPath = GetAvailableDownloadPath(downloadsDirectory, transfer.FileName);
                transfer.TemporaryPath = Path.Combine(downloadsDirectory, ".acqrapid-" + transfer.Id + ".part");
                transfer.Stream = new FileStream(transfer.TemporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, FileStreamBufferSize, FileOptions.SequentialScan);
                transfer.Hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                transfer.Timer.Restart();
                SendFileControl(new FileTransferMessage { Type = "file-accept", Id = transfer.Id });
                RaiseStatus("Accepted incoming file: " + transfer.FileName + "; receiving to Downloads.");
                RaiseFileProgress(transfer.Id, transfer.FileName, false, 0, transfer.TotalBytes, 0, "Downloading", transfer.LocalPath);
            }
            catch
            {
                CleanupIncomingTransfer(transfer);
                lock (_transferLock)
                {
                    if (ReferenceEquals(_incomingTransfer, transfer))
                    {
                        _incomingTransfer = null;
                    }
                }

                try
                {
                    SendFileControl(new FileTransferMessage { Type = "file-reject", Id = transfer.Id, Reason = "The receiver could not prepare the Downloads folder." });
                }
                catch (Exception notificationException)
                {
                    RaiseStatus("Could not notify the peer that the Downloads folder could not be prepared: " + notificationException.Message);
                }

                throw;
            }
        }

        public void RejectIncomingFile(string transferId)
        {
            IncomingFileTransfer transfer;
            lock (_transferLock)
            {
                transfer = _incomingTransfer;
                if (transfer == null || transfer.Id != transferId || transfer.Stream != null)
                {
                    return;
                }

                _incomingTransfer = null;
            }

            SendFileControl(new FileTransferMessage { Type = "file-reject", Id = transfer.Id, Reason = "The receiver declined the file." });
            RaiseFileProgress(transfer.Id, transfer.FileName, false, 0, transfer.TotalBytes, 0, "Rejected", null);
        }

        private async Task WaitForDataChannelCapacityAsync(CancellationToken cancellationToken)
        {
            while (_dataChannel != null && _dataChannel.bufferedAmount > MaximumBufferedFileBytes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
            }
        }

        private void HandleFileControlMessage(string json)
        {
            var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(FileTransferMessage));
            FileTransferMessage message;
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                message = (FileTransferMessage)serializer.ReadObject(stream);
            }

            if (message == null || string.IsNullOrWhiteSpace(message.Type) || string.IsNullOrWhiteSpace(message.Id))
            {
                throw new InvalidDataException("The peer sent an invalid file-transfer control message.");
            }

            if (message.Type == "file-offer")
            {
                HandleIncomingFileOffer(message);
            }
            else if (message.Type == "file-accept" || message.Type == "file-reject" || message.Type == "file-complete" || message.Type == "file-error")
            {
                HandleOutgoingFileControl(message);
            }
            else if (message.Type == "file-finish")
            {
                HandleIncomingFileFinish(message);
            }
            else
            {
                throw new InvalidDataException("The peer sent an unsupported file-transfer message.");
            }
        }

        private void HandleIncomingFileOffer(FileTransferMessage message)
        {
            if (!Guid.TryParseExact(message.Id, "N", out _) || message.Size < 0 || !IsSafeFileName(message.Name))
            {
                SendFileControl(new FileTransferMessage { Type = "file-reject", Id = message.Id, Reason = "The file offer was invalid." });
                return;
            }

            var transfer = new IncomingFileTransfer(message.Id, message.Name, message.Size);
            lock (_transferLock)
            {
                if (_incomingTransfer != null)
                {
                    SendFileControl(new FileTransferMessage { Type = "file-reject", Id = message.Id, Reason = "Another incoming file is already active." });
                    return;
                }

                _incomingTransfer = transfer;
            }

            RaiseStatus("Incoming file offer: " + transfer.FileName + " (" + transfer.TotalBytes.ToString("N0") + " bytes).");
            IncomingFileOffered?.Invoke(this, new IncomingFileOfferEventArgs(transfer.Id, transfer.FileName, transfer.TotalBytes));
        }

        private void HandleOutgoingFileControl(FileTransferMessage message)
        {
            OutgoingFileTransfer transfer;
            lock (_transferLock)
            {
                transfer = _outgoingTransfer;
            }

            if (transfer == null || transfer.Id != message.Id)
            {
                return;
            }

            if (message.Type == "file-accept")
            {
                transfer.Accepted.TrySetResult(true);
            }
            else if (message.Type == "file-reject")
            {
                transfer.Rejected = true;
                var exception = new InvalidOperationException("The peer declined the file offer.");
                transfer.Accepted.TrySetException(exception);
                transfer.Completed.TrySetException(exception);
            }
            else if (message.Type == "file-progress")
            {
                if (message.Transferred < transfer.AcknowledgedBytes || message.Transferred > transfer.TotalBytes ||
                    double.IsNaN(message.Speed) || double.IsInfinity(message.Speed) || message.Speed < 0)
                {
                    throw new InvalidDataException("The peer reported invalid file-transfer progress.");
                }

                transfer.AcknowledgedBytes = message.Transferred;
                transfer.ReportedSpeed = message.Speed;
                RaiseFileProgress(transfer.Id, transfer.FileName, true, message.Transferred, transfer.TotalBytes,
                    message.Speed, "Uploading", transfer.SourcePath);
            }
            else if (message.Type == "file-complete")
            {
                transfer.AcknowledgedBytes = transfer.TotalBytes;
                transfer.ReportedSpeed = message.Speed;
                transfer.Completed.TrySetResult(true);
            }
            else
            {
                var exception = new IOException("The peer could not complete the file transfer.");
                transfer.Accepted.TrySetException(exception);
                transfer.Completed.TrySetException(exception);
            }
        }

        private void HandleFileChunk(byte[] packet)
        {
            if (packet.Length < 20)
            {
                throw new InvalidDataException("The peer sent an invalid file chunk.");
            }

            IncomingFileTransfer transfer;
            lock (_transferLock)
            {
                transfer = _incomingTransfer;
            }

            var idBytes = new byte[16];
            Buffer.BlockCopy(packet, 0, idBytes, 0, idBytes.Length);
            if (transfer == null || transfer.Stream == null || !Guid.TryParseExact(transfer.Id, "N", out var transferGuid) || new Guid(idBytes) != transferGuid)
            {
                throw new InvalidDataException("Received file data without an accepted file offer.");
            }

            var sequence = BitConverter.ToInt32(packet, 16);
            var count = packet.Length - 20;
            if (sequence != transfer.NextSequence || count > FileChunkSize || transfer.ReceivedBytes + count > transfer.TotalBytes)
            {
                throw new InvalidDataException("The peer sent an out-of-order or oversized file chunk.");
            }

            transfer.Stream.Write(packet, FileChunkHeaderSize, count);
            transfer.Hash.AppendData(packet, FileChunkHeaderSize, count);
            transfer.ReceivedBytes += count;
            transfer.NextSequence++;
            if (transfer.Timer.Elapsed - transfer.LastProgress >= TimeSpan.FromMilliseconds(500) || transfer.ReceivedBytes == transfer.TotalBytes)
            {
                var elapsed = transfer.Timer.Elapsed - transfer.LastProgress;
                var bytesSinceProgress = transfer.ReceivedBytes - transfer.LastProgressBytes;
                var speed = bytesSinceProgress / Math.Max(elapsed.TotalSeconds, 0.001);
                transfer.LastProgress = transfer.Timer.Elapsed;
                transfer.LastProgressBytes = transfer.ReceivedBytes;
                SendFileControl(new FileTransferMessage
                {
                    Type = "file-progress",
                    Id = transfer.Id,
                    Transferred = transfer.ReceivedBytes,
                    Speed = speed
                });
                RaiseFileProgress(transfer.Id, transfer.FileName, false, transfer.ReceivedBytes, transfer.TotalBytes,
                    speed, "Downloading", transfer.LocalPath);
            }
        }

        private void HandleIncomingFileFailure(Exception exception)
        {
            IncomingFileTransfer transfer;
            lock (_transferLock)
            {
                transfer = _incomingTransfer;
                _incomingTransfer = null;
            }

            if (transfer != null)
            {
                CleanupIncomingTransfer(transfer);
                try
                {
                    SendFileControl(new FileTransferMessage { Type = "file-error", Id = transfer.Id, Reason = "The receiver could not process the file data." });
                }
                catch (Exception notificationException)
                {
                    RaiseStatus("Could not notify the peer that received file data was invalid: " + notificationException.Message);
                }

                RaiseFileProgress(transfer.Id, transfer.FileName, false, transfer.ReceivedBytes, transfer.TotalBytes, 0, "Failed", null);
            }

            RaiseFault(exception);
        }

        private void HandleIncomingFileFinish(FileTransferMessage message)
        {
            IncomingFileTransfer transfer;
            lock (_transferLock)
            {
                transfer = _incomingTransfer;
            }

            if (transfer == null || transfer.Id != message.Id || transfer.Stream == null)
            {
                throw new InvalidDataException("Received a file completion without an accepted offer.");
            }

            try
            {
                if (transfer.ReceivedBytes != transfer.TotalBytes || !IsValidSha256(message.Hash))
                {
                    throw new InvalidDataException("The received file size or SHA-256 value is invalid.");
                }

                var actualHash = transfer.Hash.GetHashAndReset();
                var expectedHash = Convert.FromHexString(message.Hash);
                if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
                {
                    throw new InvalidDataException("The received file failed SHA-256 verification.");
                }

                transfer.Stream.Flush();
                transfer.Stream.Dispose();
                transfer.Hash.Dispose();
                transfer.Stream = null;
                transfer.Hash = null;
                File.Move(transfer.TemporaryPath, transfer.LocalPath);
                lock (_transferLock)
                {
                    if (ReferenceEquals(_incomingTransfer, transfer))
                    {
                        _incomingTransfer = null;
                    }
                }

                var finalSpeed = transfer.TotalBytes / Math.Max(transfer.Timer.Elapsed.TotalSeconds, 0.001);
                SendFileControl(new FileTransferMessage
                {
                    Type = "file-complete",
                    Id = transfer.Id,
                    Transferred = transfer.TotalBytes,
                    Speed = finalSpeed
                });
                RaiseFileProgress(transfer.Id, transfer.FileName, false, transfer.TotalBytes, transfer.TotalBytes,
                    finalSpeed, "Complete", transfer.LocalPath);
                RaiseStatus("Received file and verified SHA-256: " + transfer.FileName);
            }
            catch (Exception exception)
            {
                CleanupIncomingTransfer(transfer);
                lock (_transferLock)
                {
                    if (ReferenceEquals(_incomingTransfer, transfer))
                    {
                        _incomingTransfer = null;
                    }
                }

                try
                {
                    SendFileControl(new FileTransferMessage { Type = "file-error", Id = transfer.Id, Reason = "The received file failed verification or could not be saved." });
                }
                catch (Exception notificationException)
                {
                    RaiseStatus("Could not notify the peer that file verification failed: " + notificationException.Message);
                }

                RaiseFileProgress(transfer.Id, transfer.FileName, false, transfer.ReceivedBytes, transfer.TotalBytes, 0, "Failed", null);
                RaiseFault(exception);
            }
        }

        private void SendFileControl(FileTransferMessage message)
        {
            ThrowIfDataChannelUnavailable();
            var serializer = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(FileTransferMessage));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, message);
                var payload = FileControlPrefix + Encoding.UTF8.GetString(stream.ToArray());
                lock (_dataChannelSendLock)
                {
                    ThrowIfDataChannelUnavailable();
                    _dataChannel.send(payload);
                }
            }
        }

        private void ThrowIfDataChannelUnavailable()
        {
            if (_disposed || _dataChannel == null || !_dataChannel.IsOpened)
            {
                throw new InvalidOperationException("The direct data channel is not open.");
            }
        }

        private void RaiseFileProgress(string id, string name, bool isUpload, long transferred, long total, double speed, string status, string localPath)
        {
            FileTransferProgressChanged?.Invoke(this, new FileTransferProgressEventArgs(id, name, isUpload, transferred, total, speed, status, localPath));
        }

        private static bool IsSafeFileName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && name != "." && name != ".." &&
                Path.GetFileName(name) == name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                name.IndexOfAny(new[] { '\\', '/' }) < 0;
        }

        private static bool IsValidSha256(string hash)
        {
            if (hash == null || hash.Length != 64)
            {
                return false;
            }

            foreach (var character in hash)
            {
                if (!((character >= '0' && character <= '9') || (character >= 'a' && character <= 'f') || (character >= 'A' && character <= 'F')))
                {
                    return false;
                }
            }

            return true;
        }

        private static string GetAvailableDownloadPath(string directory, string fileName)
        {
            var candidate = Path.Combine(directory, fileName);
            var name = Path.GetFileNameWithoutExtension(fileName);
            var extension = Path.GetExtension(fileName);
            var index = 1;
            while (File.Exists(candidate) || Directory.Exists(candidate))
            {
                candidate = Path.Combine(directory, name + " (" + index++ + ")" + extension);
            }

            return candidate;
        }

        private static void CleanupIncomingTransfer(IncomingFileTransfer transfer)
        {
            if (transfer.Stream != null)
            {
                transfer.Stream.Dispose();
                transfer.Stream = null;
            }

            if (transfer.Hash != null)
            {
                transfer.Hash.Dispose();
                transfer.Hash = null;
            }

            if (!string.IsNullOrEmpty(transfer.TemporaryPath) && File.Exists(transfer.TemporaryPath))
            {
                File.Delete(transfer.TemporaryPath);
            }
        }

        public void SendChatMessage(string message)
        {
            ThrowIfDisposed();
            ThrowIfDataChannelUnavailable();
            lock (_dataChannelSendLock)
            {
                ThrowIfDataChannelUnavailable();
                _dataChannel.send(message);
            }
        }

        private sealed class OutgoingFileTransfer
        {
            public OutgoingFileTransfer(string id, string sourcePath, string fileName, long totalBytes)
            {
                Id = id;
                SourcePath = sourcePath;
                FileName = fileName;
                TotalBytes = totalBytes;
                Accepted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            public string Id;
            public string SourcePath;
            public string FileName;
            public long TotalBytes;
            public long TransferredBytes;
            public long AcknowledgedBytes;
            public double ReportedSpeed;
            public bool Rejected;
            public TaskCompletionSource<bool> Accepted;
            public TaskCompletionSource<bool> Completed;
        }

        private sealed class IncomingFileTransfer
        {
            public IncomingFileTransfer(string id, string fileName, long totalBytes)
            {
                Id = id;
                FileName = fileName;
                TotalBytes = totalBytes;
                Timer = new Stopwatch();
            }

            public string Id;
            public string FileName;
            public long TotalBytes;
            public long ReceivedBytes;
            public int NextSequence;
            public string LocalPath;
            public string TemporaryPath;
            public FileStream Stream;
            public IncrementalHash Hash;
            public Stopwatch Timer;
            public TimeSpan LastProgress;
            public long LastProgressBytes;
        }

        private void RaiseStatus(string message)
        {
            StatusChanged?.Invoke(message);
        }

        private void RaiseFault(Exception exception)
        {
            Faulted?.Invoke(exception);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(WebRtcChatSession));
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _transferCancellation.Cancel();
            ChatAvailabilityChanged?.Invoke(false);
            _peerConnection.onicecandidate -= OnIceCandidate;
            _peerConnection.ondatachannel -= ConfigureDataChannel;
            _peerConnection.onconnectionstatechange -= OnConnectionStateChanged;
            _peerConnection.oniceconnectionstatechange -= OnIceConnectionStateChanged;
            OutgoingFileTransfer outgoing;
            IncomingFileTransfer incoming;
            lock (_transferLock)
            {
                outgoing = _outgoingTransfer;
                incoming = _incomingTransfer;
                _outgoingTransfer = null;
                _incomingTransfer = null;
            }

            if (outgoing != null)
            {
                outgoing.Accepted.TrySetCanceled();
                outgoing.Completed.TrySetCanceled();
                RaiseFileProgress(outgoing.Id, outgoing.FileName, true, outgoing.TransferredBytes, outgoing.TotalBytes, 0, "Interrupted", outgoing.SourcePath);
            }

            if (incoming != null)
            {
                CleanupIncomingTransfer(incoming);
                RaiseFileProgress(incoming.Id, incoming.FileName, false, incoming.ReceivedBytes, incoming.TotalBytes, 0, "Interrupted", null);
            }

            _transferCancellation.Dispose();
            _peerConnection.Close("chat session ended");
        }
    }
}
