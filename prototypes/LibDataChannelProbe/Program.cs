using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DataChannelDotnet;
using DataChannelDotnet.Data;
using DataChannelDotnet.Impl;

internal static class Program
{
    private const int ChunkSize = 64 * 1024;
    private const int TransferSize = 5 * 1024 * 1024;

    private static async Task<int> Main()
    {
        try
        {
            using var sender = new RtcPeerConnection(new RtcPeerConfiguration());
            using var receiver = new RtcPeerConnection(new RtcPeerConfiguration());
            var receivedBytes = 0;
            var receiverOpen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var transferComplete = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var senderOpen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            sender.OnLocalDescriptionSafe += (_, description) => RelayDescription(receiver, description);
            receiver.OnLocalDescriptionSafe += (_, description) => RelayDescription(sender, description);
            sender.OnCandidateSafe += (_, candidate) => RelayCandidate(receiver, candidate);
            receiver.OnCandidateSafe += (_, candidate) => RelayCandidate(sender, candidate);
            receiver.OnDataChannel += (_, channel) =>
            {
                channel.OnBinaryReceivedSafe += (_, payload) =>
                {
                    var total = Interlocked.Add(ref receivedBytes, payload.Data.Length);
                    if (total >= TransferSize)
                    {
                        transferComplete.TrySetResult(true);
                    }
                };
                channel.OnOpen += _ => receiverOpen.TrySetResult(true);
            };

            var dataChannel = sender.CreateDataChannel(new RtcCreateDataChannelArgs { Label = "libdatachannel-probe" });
            dataChannel.OnOpen += _ => senderOpen.TrySetResult(true);
            await Task.WhenAll(senderOpen.Task, receiverOpen.Task).WaitAsync(TimeSpan.FromSeconds(30));

            var chunk = new byte[ChunkSize];
            var timer = Stopwatch.StartNew();
            for (var remaining = TransferSize; remaining > 0; remaining -= chunk.Length)
            {
                dataChannel.Send(chunk);
            }

            await transferComplete.Task.WaitAsync(TimeSpan.FromSeconds(30));
            timer.Stop();
            Console.WriteLine("libdatachannel loopback with app-format SDP/ICE signaling succeeded.");
            Console.WriteLine("received={0} bytes elapsed={1:F1}ms rate={2:F1}MiB/s",
                receivedBytes,
                timer.Elapsed.TotalMilliseconds,
                receivedBytes / 1024.0 / 1024.0 / Math.Max(timer.Elapsed.TotalSeconds, 0.001));
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static void RelayDescription(IRtcPeerConnection remote, RtcDescription description)
    {
        var payload = Serialize(new SignalDescription
        {
            Type = description.Type == RtcDescriptionType.Offer ? "offer" : "answer",
            Sdp = description.Sdp
        });
        var received = Deserialize<SignalDescription>(payload);
        remote.SetRemoteDescription(new RtcDescription
        {
            Type = received.Type == "offer" ? RtcDescriptionType.Offer : RtcDescriptionType.Answer,
            Sdp = received.Sdp
        });
    }

    private static void RelayCandidate(IRtcPeerConnection remote, RtcCandidate candidate)
    {
        var payload = Serialize(new SignalCandidate { Candidate = candidate.Content, SdpMid = candidate.Mid });
        var received = Deserialize<SignalCandidate>(payload);
        remote.AddRemoteCandidate(new RtcCandidate { Content = received.Candidate, Mid = received.SdpMid });
    }

    private static string Serialize<T>(T value)
    {
        using var stream = new MemoryStream();
        new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static T Deserialize<T>(string payload)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
        return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
    }

    [DataContract]
    private sealed class SignalDescription
    {
        [DataMember(Name = "type", IsRequired = true)]
        public string Type { get; set; }

        [DataMember(Name = "sdp", IsRequired = true)]
        public string Sdp { get; set; }
    }

    [DataContract]
    private sealed class SignalCandidate
    {
        [DataMember(Name = "candidate", IsRequired = true)]
        public string Candidate { get; set; }

        [DataMember(Name = "sdpMid", EmitDefaultValue = false)]
        public string SdpMid { get; set; }

        [DataMember(Name = "sdpMLineIndex", EmitDefaultValue = false)]
        public int? SdpMLineIndex { get; set; }
    }
}
