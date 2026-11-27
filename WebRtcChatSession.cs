using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DataChannelDotnet;
using DataChannelDotnet.Bindings;
using DataChannelDotnet.Events;
using DataChannelDotnet.Data;
using DataChannelDotnet.Impl;

namespace ACQ.Rapid
{
    internal sealed class WebRtcChatSession : IDisposable
    {
        private readonly PairingClient _pairingClient;
        private readonly RtcPeerConnection _peerConnection;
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
        private readonly List<RtcCandidate> _pendingCandidates = new List<RtcCandidate>();
        private readonly CancellationTokenSource _transferCancellation = new CancellationTokenSource();
        private int _performanceLoggingEnabled;
        private int _dataChannelOpened;
        private bool _remoteDescriptionSet;
        private IRtcDataChannel _dataChannel;
        private OutgoingFileTransfer _outgoingTransfer;
        private IncomingFileTransfer _incomingTransfer;
        private volatile bool _disposed;

        public event Action<string> ChatMessageReceived;
        public event Action<bool> ChatAvailabilityChanged;
        public event Action<string> StatusChanged;
        public event Action<Exception> Faulted;
        public event EventHandler<IncomingFileOfferEventArgs> IncomingFileOffered;
        public event EventHandler<FileTransferProgressEventArgs> FileTransferProgressChanged;
        public event Action<string> PerformanceDiagnostic;

        public WebRtcChatSession(PairingClient pairingClient, bool isOfferer)
        {
            _pairingClient = pairingClient ?? throw new ArgumentNullException(nameof(pairingClient));
            _isOfferer = isOfferer;

            var configuration = new RtcPeerConfiguration
            {
                IceServers = new List<string> { "stun:stun.l.google.com:19302" }
            };
            _peerConnection = new RtcPeerConnection(configuration);
            _peerConnection.OnLocalDescriptionSafe += OnLocalDescriptionCreated;
            _peerConnection.OnCandidateSafe += OnLocalCandidateCreated;
            _peerConnection.OnDataChannel += OnRemoteDataChannelCreated;
            _peerConnection.OnConnectionStateChange += OnConnectionStateChanged;
            _peerConnection.OnIceStateChange += OnIceConnectionStateChanged;
        }

        public void SetPerformanceLogging(bool enabled)
        {
            Interlocked.Exchange(ref _performanceLoggingEnabled, enabled ? 1 : 0);
        }

        private bool IsPerformanceLoggingEnabled
        {
            get { return Volatile.Read(ref _performanceLoggingEnabled) == 1; }
        }

        private void ReportPerformance(string message)
        {
            if (IsPerformanceLoggingEnabled)
            {
                PerformanceDiagnostic?.Invoke(message);
            }
        }

        public Task StartAsync()
        {
            if (!_isOfferer)
            {
                return Task.CompletedTask;
            }

            try
            {
                ConfigureDataChannel(_peerConnection.CreateDataChannel(new RtcCreateDataChannelArgs
                {
                    Label = "chat",
                    Unordered = false,
                    Unreliable = false
                }));
                RaiseStatus("Created the libdatachannel data channel; negotiating the direct connection.");
                return Task.CompletedTask;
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
                    HandleRemoteDescription(payload, RtcDescriptionType.Offer, false);
                }
                else if (type == "answer")
                {
                    HandleRemoteDescription(payload, RtcDescriptionType.Answer, true);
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

        private void HandleRemoteDescription(string payload, RtcDescriptionType expectedType, bool requireOfferer)
        {
            if (_isOfferer != requireOfferer)
            {
                throw new InvalidOperationException(requireOfferer
                    ? "Received an unexpected WebRTC answer."
                    : "Received an offer from the joining peer; only the code creator should initiate negotiation.");
            }

            RtcSignalDescription signal;
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload ?? string.Empty)))
            {
                signal = (RtcSignalDescription)new DataContractJsonSerializer(typeof(RtcSignalDescription)).ReadObject(stream);
            }

            var expectedName = DescriptionTypeToString(expectedType);
            if (signal == null || !string.Equals(signal.Type, expectedName, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(signal.Sdp))
            {
                throw new InvalidOperationException("The peer sent an invalid WebRTC " + expectedName + ".");
            }

            _peerConnection.SetRemoteDescription(new RtcDescription { Type = expectedType, Sdp = signal.Sdp });
            lock (_candidateLock)
            {
                _remoteDescriptionSet = true;
            }

            ApplyPendingCandidates();
            RaiseStatus("WebRTC " + expectedName + " received; establishing the direct connection.");
        }

        private void HandleIceCandidate(string payload)
        {
            RtcSignalCandidate signal;
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload ?? string.Empty)))
            {
                signal = (RtcSignalCandidate)new DataContractJsonSerializer(typeof(RtcSignalCandidate)).ReadObject(stream);
            }

            if (signal == null || string.IsNullOrWhiteSpace(signal.Candidate))
            {
                throw new InvalidOperationException("The peer sent an invalid ICE candidate.");
            }

            var candidate = new RtcCandidate { Content = signal.Candidate, Mid = signal.SdpMid };
            lock (_candidateLock)
            {
                if (!_remoteDescriptionSet)
                {
                    _pendingCandidates.Add(candidate);
                    return;
                }
            }

            _peerConnection.AddRemoteCandidate(candidate);
        }

        private void ApplyPendingCandidates()
        {
            List<RtcCandidate> candidates;
            lock (_candidateLock)
            {
                candidates = new List<RtcCandidate>(_pendingCandidates);
                _pendingCandidates.Clear();
            }

            foreach (var candidate in candidates)
            {
                _peerConnection.AddRemoteCandidate(candidate);
            }
        }

        private async void OnLocalDescriptionCreated(IRtcPeerConnection peerConnection, RtcDescription description)
        {
            if (_disposed || description == null || string.IsNullOrWhiteSpace(description.Sdp))
            {
                return;
            }

            try
            {
                var type = DescriptionTypeToString(description.Type);
                var payload = SerializeSignal(new RtcSignalDescription { Type = type, Sdp = description.Sdp });
                await _pairingClient.SendWebRtcSignalAsync(type, payload, CancellationToken.None).ConfigureAwait(false);
                RaiseStatus("Sent WebRTC " + type + "; establishing the direct connection.");
            }
            catch (Exception exception)
            {
                RaiseFault(exception);
            }
        }

        private async void OnLocalCandidateCreated(IRtcPeerConnection peerConnection, RtcCandidate candidate)
        {
            if (_disposed || candidate == null || string.IsNullOrWhiteSpace(candidate.Content))
            {
                return;
            }

            try
            {
                var payload = SerializeSignal(new RtcSignalCandidate { Candidate = candidate.Content, SdpMid = candidate.Mid });
                await _pairingClient.SendWebRtcSignalAsync("ice", payload, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                RaiseFault(exception);
            }
        }

        private void OnRemoteDataChannelCreated(IRtcPeerConnection peerConnection, IRtcDataChannel dataChannel)
        {
            ConfigureDataChannel(dataChannel);
        }

        private void ConfigureDataChannel(IRtcDataChannel dataChannel)
        {
            if (_dataChannel != null || _disposed)
            {
                return;
            }

            _dataChannel = dataChannel;
            RaiseStatus("libdatachannel chat data channel received; waiting for it to open.");
            dataChannel.OnOpen += OnDataChannelOpened;
            dataChannel.OnClose += OnDataChannelClosed;
            dataChannel.OnError += OnDataChannelError;
            dataChannel.OnTextReceivedSafe += OnTextDataReceived;
            dataChannel.OnBinaryReceivedSafe += OnBinaryDataReceived;

            if (dataChannel.IsOpen)
            {
                OnDataChannelOpened(dataChannel);
            }
        }

        private void OnDataChannelOpened(IRtcDataChannel dataChannel)
        {
            if (Interlocked.Exchange(ref _dataChannelOpened, 1) != 0)
            {
                return;
            }

            ChatAvailabilityChanged?.Invoke(true);
            RaiseStatus("Direct libdatachannel connection established; messaging is enabled.");
        }

        private void OnDataChannelClosed(IRtcDataChannel dataChannel)
        {
            ChatAvailabilityChanged?.Invoke(false);
            RaiseStatus("libdatachannel chat data channel closed.");
        }

        private void OnDataChannelError(IRtcDataChannel dataChannel, string error)
        {
            RaiseFault(new InvalidOperationException("WebRTC data channel error: " + error));
        }

        private void OnTextDataReceived(IRtcDataChannel dataChannel, RtcTextReceivedEventSafe message)
        {
            if (message.Text == null)
            {
                RaiseStatus("Ignored an empty data-channel message.");
                return;
            }

            if (Encoding.UTF8.GetByteCount(message.Text) > 48 * 1024)
            {
                RaiseStatus("Ignored an oversized chat message.");
                return;
            }

            if (message.Text.StartsWith(FileControlPrefix, StringComparison.Ordinal))
            {
                try
                {
                    HandleFileControlMessage(message.Text.Substring(FileControlPrefix.Length));
                }
                catch (Exception exception)
                {
                    HandleIncomingFileFailure(exception);
                }
            }
            else
            {
                ChatMessageReceived?.Invoke(message.Text);
            }
        }

        private void OnBinaryDataReceived(IRtcDataChannel dataChannel, RtcBinaryReceivedEventSafe payload)
        {
            try
            {
                if (payload.Data.IsEmpty)
                {
                    RaiseStatus("Ignored an empty data-channel message.");
                    return;
                }

                HandleFileChunk(payload.Data.ToArray());
            }
            catch (Exception exception)
            {
                HandleIncomingFileFailure(exception);
            }
        }

        private void OnIceConnectionStateChanged(IRtcPeerConnection peerConnection, rtcIceState state)
        {
            RaiseStatus("WebRTC ICE state: " + FormatNativeState(state.ToString(), "RTC_ICE_") + ".");
            if (state == rtcIceState.RTC_ICE_CONNECTED || state == rtcIceState.RTC_ICE_COMPLETED)
            {
                RtcCandidatePair selectedPair;
                if (_peerConnection.TryGetSelectedCandidatePair(out selectedPair))
                {
                    RaiseStatus("Selected direct ICE path: local " + DescribeCandidate(selectedPair.LocalCandidate) +
                        " to remote " + DescribeCandidate(selectedPair.RemoteCandidate) + ".");
                }
                else
                {
                    RaiseStatus("ICE connected; selected candidate-pair details are not available.");
                }
            }
        }

        private void OnConnectionStateChanged(IRtcPeerConnection peerConnection, rtcState state)
        {
            RaiseStatus("WebRTC peer connection state: " + FormatNativeState(state.ToString(), "RTC_") + ".");
            if (state == rtcState.RTC_CONNECTED && _dataChannel != null && _dataChannel.IsOpen)
            {
                ChatAvailabilityChanged?.Invoke(true);
            }
            else if (state == rtcState.RTC_FAILED || state == rtcState.RTC_DISCONNECTED || state == rtcState.RTC_CLOSED)
            {
                ChatAvailabilityChanged?.Invoke(false);
            }
        }

        private static string DescriptionTypeToString(RtcDescriptionType type)
        {
            if (type == RtcDescriptionType.Offer)
            {
                return "offer";
            }

            if (type == RtcDescriptionType.Answer)
            {
                return "answer";
            }

            throw new InvalidOperationException("The WebRTC engine produced an unsupported session description type.");
        }

        private static string SerializeSignal<T>(T value)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static string FormatNativeState(string state, string prefix)
        {
            return state.StartsWith(prefix, StringComparison.Ordinal) ? state.Substring(prefix.Length).ToLowerInvariant() : state;
        }

        private static string DescribeCandidate(string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return "unknown candidate";
            }

            var fields = candidate.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length > 7 && fields[6] == "typ")
            {
                return fields[7] + "/" + fields[2];
            }

            return "candidate";
        }

        public async Task SendFileAsync(string sourcePath)
        {
            ThrowIfDisposed();
            if (_dataChannel == null || !_dataChannel.IsOpen)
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
                var transferTimer = Stopwatch.StartNew();
                var enqueueTimer = Stopwatch.StartNew();
                double enqueueMilliseconds = 0;
                double acknowledgementWaitMilliseconds = 0;
                long totalCapacityWaitTicks = 0;
                long peakUnacknowledgedBytes = 0;
                long unacknowledgedAtFinishBytes = 0;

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
                    var performanceWindow = Stopwatch.StartNew();
                    long readTicks = 0;
                    long hashTicks = 0;
                    long capacityWaitTicks = 0;
                    long sendTicks = 0;
                    long peakUnacknowledgedWindowBytes = 0;
                    int performanceChunks = 0;
                    while (sentBytes < transfer.TotalBytes)
                    {
                        _transferCancellation.Token.ThrowIfCancellationRequested();
                        var requested = (int)Math.Min(buffer.Length, transfer.TotalBytes - sentBytes);
                        var stageStarted = Stopwatch.GetTimestamp();
                        var count = await stream.ReadAsync(buffer, 0, requested, _transferCancellation.Token).ConfigureAwait(false);
                        if (IsPerformanceLoggingEnabled)
                        {
                            readTicks += Stopwatch.GetTimestamp() - stageStarted;
                        }

                        if (count == 0)
                        {
                            throw new EndOfStreamException("The selected file ended before the transfer completed.");
                        }

                        stageStarted = Stopwatch.GetTimestamp();
                        hash.AppendData(buffer, 0, count);
                        if (IsPerformanceLoggingEnabled)
                        {
                            hashTicks += Stopwatch.GetTimestamp() - stageStarted;
                            stageStarted = Stopwatch.GetTimestamp();
                        }

                        await WaitForDataChannelCapacityAsync(transfer, requested, _transferCancellation.Token).ConfigureAwait(false);
                        if (IsPerformanceLoggingEnabled)
                        {
                            var capacityWait = Stopwatch.GetTimestamp() - stageStarted;
                            capacityWaitTicks += capacityWait;
                            totalCapacityWaitTicks += capacityWait;
                        }

                        var packet = new byte[FileChunkHeaderSize + count];
                        Buffer.BlockCopy(Guid.ParseExact(transfer.Id, "N").ToByteArray(), 0, packet, 0, 16);
                        Buffer.BlockCopy(BitConverter.GetBytes(sequence++), 0, packet, 16, 4);
                        Buffer.BlockCopy(buffer, 0, packet, 20, count);
                        sentBytes += count;
                        Interlocked.Exchange(ref transfer.TransferredBytes, sentBytes);
                        stageStarted = Stopwatch.GetTimestamp();
                        lock (_dataChannelSendLock)
                        {
                            ThrowIfDataChannelUnavailable();
                            _dataChannel.Send(packet);
                        }

                        if (IsPerformanceLoggingEnabled)
                        {
                            sendTicks += Stopwatch.GetTimestamp() - stageStarted;
                            performanceChunks++;
                        }

                        var unacknowledgedBytes = sentBytes - Interlocked.Read(ref transfer.AcknowledgedBytes);
                        peakUnacknowledgedBytes = Math.Max(peakUnacknowledgedBytes, unacknowledgedBytes);
                        peakUnacknowledgedWindowBytes = Math.Max(peakUnacknowledgedWindowBytes, unacknowledgedBytes);
                        if (IsPerformanceLoggingEnabled && performanceWindow.Elapsed >= TimeSpan.FromSeconds(1))
                        {
                            ReportPerformance(string.Format(
                                "role=sender file={0} sent={1}/{2} rate={3:F1}KiB/s chunks={4} read={5:F1}ms hash={6:F1}ms backpressure={7:F1}ms sendCall={8:F1}ms peakUnacknowledged={9}KiB",
                                transfer.FileName,
                                sentBytes,
                                transfer.TotalBytes,
                                (sentBytes - transfer.LastPerformanceBytes) / Math.Max(performanceWindow.Elapsed.TotalSeconds, 0.001) / 1024.0,
                                performanceChunks,
                                TicksToMilliseconds(readTicks),
                                TicksToMilliseconds(hashTicks),
                                TicksToMilliseconds(capacityWaitTicks),
                                TicksToMilliseconds(sendTicks),
                                peakUnacknowledgedWindowBytes / 1024));
                            transfer.LastPerformanceBytes = sentBytes;
                            performanceWindow.Restart();
                            readTicks = 0;
                            hashTicks = 0;
                            capacityWaitTicks = 0;
                            sendTicks = 0;
                            peakUnacknowledgedWindowBytes = 0;
                            performanceChunks = 0;
                        }
                    }

                    if (stream.Length != transfer.TotalBytes)
                    {
                        throw new IOException("The selected file changed while it was being transferred.");
                    }

                    enqueueMilliseconds = enqueueTimer.Elapsed.TotalMilliseconds;
                    unacknowledgedAtFinishBytes = sentBytes - Interlocked.Read(ref transfer.AcknowledgedBytes);
                    var digest = BitConverter.ToString(hash.GetHashAndReset()).Replace("-", string.Empty).ToLowerInvariant();
                    SendFileControl(new FileTransferMessage { Type = "file-finish", Id = transfer.Id, Hash = digest });
                }

                var acknowledgementTimer = Stopwatch.StartNew();
                await transfer.Completed.Task.WaitAsync(_transferCancellation.Token).ConfigureAwait(false);
                acknowledgementWaitMilliseconds = acknowledgementTimer.Elapsed.TotalMilliseconds;
                ReportPerformance(string.Format(
                    "role=sender-summary file={0} bytes={1} enqueue={2:F1}ms backpressure={3:F1}ms ackWait={4:F1}ms total={5:F1}ms peakUnacknowledged={6}KiB unacknowledgedAtFinish={7}KiB unacknowledgedAfterAck={8}KiB",
                    transfer.FileName,
                    transfer.TotalBytes,
                    enqueueMilliseconds,
                    TicksToMilliseconds(totalCapacityWaitTicks),
                    acknowledgementWaitMilliseconds,
                    transferTimer.Elapsed.TotalMilliseconds,
                    peakUnacknowledgedBytes / 1024,
                    unacknowledgedAtFinishBytes / 1024,
                    Math.Max(0, (Interlocked.Read(ref transfer.TransferredBytes) - Interlocked.Read(ref transfer.AcknowledgedBytes)) / 1024)));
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

        private static double TicksToMilliseconds(long ticks)
        {
            return ticks * 1000.0 / Stopwatch.Frequency;
        }

        private async Task WaitForDataChannelCapacityAsync(OutgoingFileTransfer transfer, int nextChunkBytes, CancellationToken cancellationToken)
        {
            while (Interlocked.Read(ref transfer.TransferredBytes) - Interlocked.Read(ref transfer.AcknowledgedBytes) + nextChunkBytes > MaximumBufferedFileBytes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ThrowIfDataChannelUnavailable();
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
            else if (message.Type == "file-accept" || message.Type == "file-reject" || message.Type == "file-progress" || message.Type == "file-complete" || message.Type == "file-error")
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
                if (message.Transferred < Interlocked.Read(ref transfer.AcknowledgedBytes) ||
                    message.Transferred > Interlocked.Read(ref transfer.TransferredBytes) || message.Transferred > transfer.TotalBytes ||
                    double.IsNaN(message.Speed) || double.IsInfinity(message.Speed) || message.Speed < 0)
                {
                    throw new InvalidDataException("The peer reported invalid file-transfer progress.");
                }

                Interlocked.Exchange(ref transfer.AcknowledgedBytes, message.Transferred);
                transfer.ReportedSpeed = message.Speed;
                RaiseFileProgress(transfer.Id, transfer.FileName, true, message.Transferred, transfer.TotalBytes,
                    message.Speed, "Uploading", transfer.SourcePath);
            }
            else if (message.Type == "file-complete")
            {
                Interlocked.Exchange(ref transfer.AcknowledgedBytes, transfer.TotalBytes);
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
            var count = packet.Length - FileChunkHeaderSize;
            if (sequence != transfer.NextSequence || count > FileChunkSize || transfer.ReceivedBytes + count > transfer.TotalBytes)
            {
                throw new InvalidDataException("The peer sent an out-of-order or oversized file chunk.");
            }

            var measurePerformance = IsPerformanceLoggingEnabled;
            var stageStarted = measurePerformance ? Stopwatch.GetTimestamp() : 0;
            transfer.Stream.Write(packet, FileChunkHeaderSize, count);
            if (measurePerformance)
            {
                transfer.WriteTicks += Stopwatch.GetTimestamp() - stageStarted;
                stageStarted = Stopwatch.GetTimestamp();
            }

            transfer.Hash.AppendData(packet, FileChunkHeaderSize, count);
            if (measurePerformance)
            {
                transfer.HashTicks += Stopwatch.GetTimestamp() - stageStarted;
                transfer.PerformanceChunks++;
            }

            transfer.ReceivedBytes += count;
            transfer.NextSequence++;
            if (transfer.Timer.Elapsed - transfer.LastProgress >= TimeSpan.FromMilliseconds(500) || transfer.ReceivedBytes == transfer.TotalBytes)
            {
                var elapsed = transfer.Timer.Elapsed - transfer.LastProgress;
                var bytesSinceProgress = transfer.ReceivedBytes - transfer.LastProgressBytes;
                var speed = bytesSinceProgress / Math.Max(elapsed.TotalSeconds, 0.001);
                transfer.LastProgress = transfer.Timer.Elapsed;
                transfer.LastProgressBytes = transfer.ReceivedBytes;
                if (measurePerformance)
                {
                    ReportPerformance(string.Format(
                        "role=receiver file={0} received={1}/{2} rate={3:F1}KiB/s chunks={4} diskWrite={5:F1}ms sha256={6:F1}ms",
                        transfer.FileName,
                        transfer.ReceivedBytes,
                        transfer.TotalBytes,
                        speed / 1024.0,
                        transfer.PerformanceChunks,
                        TicksToMilliseconds(transfer.WriteTicks),
                        TicksToMilliseconds(transfer.HashTicks)));
                    transfer.PerformanceChunks = 0;
                    transfer.WriteTicks = 0;
                    transfer.HashTicks = 0;
                }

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
                    _dataChannel.Send(payload);
                }
            }
        }

        private void ThrowIfDataChannelUnavailable()
        {
            if (_disposed || _dataChannel == null || !_dataChannel.IsOpen)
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
                _dataChannel.Send(message);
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
            public long LastPerformanceBytes;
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
            public long WriteTicks;
            public long HashTicks;
            public int PerformanceChunks;
        }

        [DataContract]
        private sealed class RtcSignalDescription
        {
            [DataMember(Name = "type", IsRequired = true)]
            public string Type { get; set; }

            [DataMember(Name = "sdp", IsRequired = true)]
            public string Sdp { get; set; }
        }

        [DataContract]
        private sealed class RtcSignalCandidate
        {
            [DataMember(Name = "candidate", IsRequired = true)]
            public string Candidate { get; set; }

            [DataMember(Name = "sdpMid", EmitDefaultValue = false)]
            public string SdpMid { get; set; }

            [DataMember(Name = "sdpMLineIndex", EmitDefaultValue = false)]
            public int? SdpMLineIndex { get; set; }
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
            _peerConnection.OnLocalDescriptionSafe -= OnLocalDescriptionCreated;
            _peerConnection.OnCandidateSafe -= OnLocalCandidateCreated;
            _peerConnection.OnDataChannel -= OnRemoteDataChannelCreated;
            _peerConnection.OnConnectionStateChange -= OnConnectionStateChanged;
            _peerConnection.OnIceStateChange -= OnIceConnectionStateChanged;
            if (_dataChannel != null)
            {
                _dataChannel.OnOpen -= OnDataChannelOpened;
                _dataChannel.OnClose -= OnDataChannelClosed;
                _dataChannel.OnError -= OnDataChannelError;
                _dataChannel.OnTextReceivedSafe -= OnTextDataReceived;
                _dataChannel.OnBinaryReceivedSafe -= OnBinaryDataReceived;
            }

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
            _peerConnection.Dispose();
        }
    }
}
