using System;
using System.Diagnostics;
using System.Threading.Tasks;
using WebRTCme;

internal static class Program
{
    private const int ChunkSize = 64 * 1024;
    private const int TransferSize = 5 * 1024 * 1024;

    private static async Task<int> Main()
    {
        try
        {
            var window = CrossWebRtc.Current.Window();
            var configuration = new RTCConfiguration
            {
                IceServers = Array.Empty<RTCIceServer>(),
                IceTransportPolicy = RTCIceTransportPolicy.All
            };

            using var caller = window.RTCPeerConnection(configuration);
            using var callee = window.RTCPeerConnection(configuration);
            caller.OnIceCandidate += async (_, e) =>
            {
                if (e.Candidate != null)
                {
                    await callee.AddIceCandidate(ToInit(e.Candidate));
                }
            };
            callee.OnIceCandidate += async (_, e) =>
            {
                if (e.Candidate != null)
                {
                    await caller.AddIceCandidate(ToInit(e.Candidate));
                }
            };

            var receivedBytes = 0;
            var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var calleeOpen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            callee.OnDataChannel += (_, e) =>
            {
                var channel = e.Channel;
                channel.OnMessage += (_, message) =>
                {
                    if (message.Data is byte[] data)
                    {
                        var total = System.Threading.Interlocked.Add(ref receivedBytes, data.Length);
                        if (total >= TransferSize)
                        {
                            completed.TrySetResult(true);
                        }
                    }
                };

                if (channel.ReadyState == RTCDataChannelState.Open)
                {
                    calleeOpen.TrySetResult(true);
                }
                else
                {
                    channel.OnOpen += (_, _) => calleeOpen.TrySetResult(true);
                }
            };

            var dataChannel = caller.CreateDataChannel("transport-probe");
            var callerOpen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            dataChannel.OnOpen += (_, _) => callerOpen.TrySetResult(true);

            var offer = await caller.CreateOffer();
            await caller.SetLocalDescription(offer);
            await callee.SetRemoteDescription(offer);
            var answer = await callee.CreateAnswer();
            await callee.SetLocalDescription(answer);
            await caller.SetRemoteDescription(answer);
            await Task.WhenAll(callerOpen.Task, calleeOpen.Task).WaitAsync(TimeSpan.FromSeconds(30));

            var buffer = new byte[ChunkSize];
            var peakBufferedAmount = 0U;
            var timer = Stopwatch.StartNew();
            var remaining = TransferSize;
            while (remaining > 0)
            {
                var count = Math.Min(remaining, buffer.Length);
                dataChannel.Send(count == buffer.Length ? buffer : new byte[count]);
                peakBufferedAmount = Math.Max(peakBufferedAmount, dataChannel.BufferedAmount);
                remaining -= count;
            }

            await completed.Task.WaitAsync(TimeSpan.FromSeconds(30));
            timer.Stop();
            Console.WriteLine("Native WebRTC loopback binary data channel succeeded.");
            Console.WriteLine("received={0} bytes elapsed={1:F1}ms rate={2:F1}MiB/s peakBuffered={3} bytes finalBuffered={4} bytes",
                receivedBytes,
                timer.Elapsed.TotalMilliseconds,
                receivedBytes / 1024.0 / 1024.0 / Math.Max(timer.Elapsed.TotalSeconds, 0.001),
                peakBufferedAmount,
                dataChannel.BufferedAmount);
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static RTCIceCandidateInit ToInit(IRTCIceCandidate candidate)
    {
        return new RTCIceCandidateInit
        {
            Candidate = candidate.Candidate,
            SdpMid = candidate.SdpMid,
            SdpMLineIndex = candidate.SdpMLineIndex
        };
    }
}
