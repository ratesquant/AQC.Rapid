using System;
using System.Runtime.Serialization;

namespace ACQ.Rapid
{
    [DataContract]
    internal sealed class FileTransferMessage
    {
        [DataMember(Name = "type", IsRequired = true)]
        public string Type { get; set; }

        [DataMember(Name = "id", EmitDefaultValue = false)]
        public string Id { get; set; }

        [DataMember(Name = "name", EmitDefaultValue = false)]
        public string Name { get; set; }

        [DataMember(Name = "size")]
        public long Size { get; set; }

        [DataMember(Name = "hash", EmitDefaultValue = false)]
        public string Hash { get; set; }

        [DataMember(Name = "reason", EmitDefaultValue = false)]
        public string Reason { get; set; }

        [DataMember(Name = "transferred", EmitDefaultValue = false)]
        public long Transferred { get; set; }

        [DataMember(Name = "speed", EmitDefaultValue = false)]
        public double Speed { get; set; }
    }

    internal sealed class IncomingFileOfferEventArgs : EventArgs
    {
        public IncomingFileOfferEventArgs(string transferId, string fileName, long fileSize)
        {
            TransferId = transferId;
            FileName = fileName;
            FileSize = fileSize;
        }

        public string TransferId { get; private set; }
        public string FileName { get; private set; }
        public long FileSize { get; private set; }
    }

    internal sealed class FileTransferProgressEventArgs : EventArgs
    {
        public FileTransferProgressEventArgs(string transferId, string fileName, bool isUpload, long transferredBytes, long totalBytes, double bytesPerSecond, TimeSpan activeElapsed, string status, string localPath)
        {
            TransferId = transferId;
            FileName = fileName;
            IsUpload = isUpload;
            TransferredBytes = transferredBytes;
            TotalBytes = totalBytes;
            BytesPerSecond = bytesPerSecond;
            ActiveElapsed = activeElapsed;
            Status = status;
            LocalPath = localPath;
        }

        public string TransferId { get; private set; }
        public string FileName { get; private set; }
        public bool IsUpload { get; private set; }
        public long TransferredBytes { get; private set; }
        public long TotalBytes { get; private set; }
        public double BytesPerSecond { get; private set; }
        public TimeSpan ActiveElapsed { get; private set; }
        public string Status { get; private set; }
        public string LocalPath { get; private set; }
    }
}
