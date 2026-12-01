namespace ACQ.Rapid
{
    internal static class ConnectionParameters
    {
        public const int MaximumBufferedFileMiB = 16;
        public const long MaximumBufferedFileBytes = (long)MaximumBufferedFileMiB * 1024 * 1024;
    }
}
