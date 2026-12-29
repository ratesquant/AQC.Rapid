namespace ACQ.Rapid
{
    internal static class ConnectionParameters
    {
        public const int MaximumBufferedFileMiB = 16;
        public const long MaximumBufferedFileBytes = (long)MaximumBufferedFileMiB * 1024 * 1024;

        // The receiver acknowledges after either limit. The byte limit must stay well below
        // MaximumBufferedFileBytes: with a time limit alone, a fast sender fills its window, stops,
        // and the receiver never gets another chunk on which to acknowledge.
        public const int AcknowledgementIntervalMilliseconds = 50;
        public const long AcknowledgementIntervalBytes = MaximumBufferedFileBytes / 8;

        // The libdatachannel default of 1 MiB limits throughput on high-latency paths. Do not raise this
        // without testing: transfers stalled inside the native library when both peers used 3 MiB or more.
        public const int SctpBufferBytes = 2 * 1024 * 1024;

        // Larger packets cost less CPU per byte than the default of 1280. The native library forbids IP
        // fragmentation, so this stays below the 1420-byte MTU that is common on VPN links.
        public const int Mtu = 1400;
    }
}
