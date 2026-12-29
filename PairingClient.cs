using System;
using System.IO;
using System.Net.WebSockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ACQ.Rapid
{
    internal sealed class PairingClient : IDisposable
    {
        private const int MaximumMessageBytes = 64 * 1024;
        private readonly ClientWebSocket _socket = new ClientWebSocket();
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private Task _receiveTask;
        private byte[] _signalKey;
        private bool _isHost;

        public event Action<PairingMessage> MessageReceived;
        public event Action<Exception> Faulted;

        public static string GeneratePairingCode()
        {
            var bytes = new byte[16];
            using (var random = RandomNumberGenerator.Create())
            {
                random.GetBytes(bytes);
            }

            return ToBase64Url(bytes);
        }

        private static string ToBase64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        public async Task ConnectAsync(string code, bool isHost, CancellationToken cancellationToken)
        {
            var uri = BuildPairingUri(code, isHost);
            _isHost = isHost;
            _signalKey = DeriveFromCode(code, "ACQ.Rapid signal authentication v2", 32);
            await _socket.ConnectAsync(uri, cancellationToken).ConfigureAwait(false);
            _receiveTask = Task.Run(() => ReceiveMessagesAsync(_cancellation.Token));
        }

        public async Task SendWebRtcSignalAsync(string type, string payload, CancellationToken cancellationToken)
        {
            if (type != "offer" && type != "answer" && type != "ice")
            {
                throw new ArgumentOutOfRangeException("type", "Only WebRTC offer, answer, and ICE messages can be sent.");
            }

            payload = payload ?? string.Empty;
            var message = new PairingMessage { Type = type, Payload = ComputeSignalTag(type, payload, _isHost) + payload };
            var serializer = new DataContractJsonSerializer(typeof(PairingMessage));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, message);
                if (stream.Length > MaximumMessageBytes)
                {
                    throw new InvalidOperationException("The signaling message exceeds the allowed size.");
                }

                await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (_socket.State != WebSocketState.Open)
                    {
                        throw new InvalidOperationException("The signaling connection is not open.");
                    }

                    await _socket.SendAsync(
                        new ArraySegment<byte>(stream.ToArray()),
                        WebSocketMessageType.Text,
                        true,
                        cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    _sendLock.Release();
                }
            }
        }

        // The signaling server must never learn the pairing code: it only sees a room id derived from the code, and
        // cannot forge the tags that protect the DTLS fingerprints. The code is 128 random bits, so neither value can
        // be used to guess it. Both peers must use the same scheme.
        private static byte[] DeriveFromCode(string code, string purpose, int length)
        {
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.ASCII.GetBytes(code), length, null, Encoding.ASCII.GetBytes(purpose));
        }

        // Covers the sender role and message type so that the server cannot reflect or relabel a message.
        private string ComputeSignalTag(string type, string payload, bool sentByHost)
        {
            var content = Encoding.UTF8.GetBytes((sentByHost ? "host" : "join") + "\n" + type + "\n" + payload);
            return Convert.ToHexString(HMACSHA256.HashData(_signalKey, content));
        }

        private void VerifySignal(PairingMessage message)
        {
            if (message == null || (message.Type != "offer" && message.Type != "answer" && message.Type != "ice"))
            {
                return;
            }

            var tagLength = HMACSHA256.HashSizeInBytes * 2;
            var signed = message.Payload ?? string.Empty;
            var payload = signed.Length < tagLength ? string.Empty : signed.Substring(tagLength);
            var expected = Encoding.UTF8.GetBytes(ComputeSignalTag(message.Type, payload, !_isHost));
            var actual = Encoding.UTF8.GetBytes(signed.Length < tagLength ? string.Empty : signed.Substring(0, tagLength));
            if (!CryptographicOperations.FixedTimeEquals(actual, expected))
            {
                throw new InvalidDataException("The connection details could not be verified with the pairing code. The pairing server may have altered them; do not continue.");
            }

            message.Payload = payload;
        }

        private static Uri BuildPairingUri(string code, bool isHost)
        {
            if (string.IsNullOrWhiteSpace(code) || code.Length != 22)
            {
                throw new ArgumentException("The pairing code is invalid.", "code");
            }

            foreach (var character in code)
            {
                if (!(character >= 'A' && character <= 'Z') &&
                    !(character >= 'a' && character <= 'z') &&
                    !(character >= '0' && character <= '9') &&
                    character != '-' && character != '_')
                {
                    throw new ArgumentException("The pairing code is invalid.", "code");
                }
            }

            var endpoint = System.Configuration.ConfigurationManager.AppSettings["CloudflareWorkerUrl"];
            Uri workerUri;
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out workerUri) ||
                (workerUri.Scheme != Uri.UriSchemeHttps && workerUri.Scheme != Uri.UriSchemeHttp) ||
                !string.IsNullOrEmpty(workerUri.Query) || !string.IsNullOrEmpty(workerUri.Fragment))
            {
                throw new InvalidOperationException("Set CloudflareWorkerUrl in App.config to the HTTPS URL of your deployed Cloudflare Worker.");
            }

            var scheme = workerUri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws";
            if (scheme == "ws" && !workerUri.IsLoopback)
            {
                throw new InvalidOperationException("The Cloudflare Worker URL must use HTTPS.");
            }

            var roomId = ToBase64Url(DeriveFromCode(code, "ACQ.Rapid room id v2", 16));
            var builder = new UriBuilder(workerUri)
            {
                Scheme = scheme,
                Port = workerUri.IsDefaultPort ? -1 : workerUri.Port,
                Path = workerUri.AbsolutePath.TrimEnd('/') + "/pair/" + roomId,
                Query = "role=" + (isHost ? "host" : "join")
            };
            return builder.Uri;
        }

        private async Task ReceiveMessagesAsync(CancellationToken cancellationToken)
        {
            try
            {
                var buffer = new byte[8192];
                while (!cancellationToken.IsCancellationRequested && _socket.State == WebSocketState.Open)
                {
                    using (var message = new MemoryStream())
                    {
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken).ConfigureAwait(false);
                            if (result.MessageType == WebSocketMessageType.Close)
                            {
                                var closeHandler = MessageReceived;
                                if (closeHandler != null)
                                {
                                    closeHandler(new PairingMessage { Type = "closed", Payload = result.CloseStatusDescription });
                                }

                                return;
                            }

                            if (result.MessageType != WebSocketMessageType.Text)
                            {
                                throw new InvalidDataException("The signaling server sent a non-text message.");
                            }

                            if (message.Length + result.Count > MaximumMessageBytes)
                            {
                                throw new InvalidDataException("The signaling server sent an oversized message.");
                            }

                            message.Write(buffer, 0, result.Count);
                        }
                        while (!result.EndOfMessage);

                        message.Position = 0;
                        var serializer = new DataContractJsonSerializer(typeof(PairingMessage));
                        var received = (PairingMessage)serializer.ReadObject(message);
                        VerifySignal(received);
                        var handler = MessageReceived;
                        if (handler != null)
                        {
                            handler(received);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (WebSocketException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                var handler = Faulted;
                if (handler != null)
                {
                    handler(exception);
                }
            }
        }

        public void Dispose()
        {
            _cancellation.Cancel();
            _socket.Abort();
            _socket.Dispose();
            _cancellation.Dispose();
        }
    }

    [DataContract]
    internal sealed class PairingMessage
    {
        [DataMember(Name = "type", IsRequired = true)]
        public string Type { get; set; }

        [DataMember(Name = "payload", EmitDefaultValue = false)]
        public string Payload { get; set; }
    }
}
