using System;

namespace Appegy.Storage
{
    public sealed class StorageCompatibilityException : Exception
    {
        public string FilePath { get; }

        public StorageCompatibilityException(
            string filePath,
            string reason,
            Exception? innerException = null
        ) : base($"Storage file '{filePath}' is incompatible. Reason: {reason}", innerException)
        {
            FilePath = filePath;
        }
    }
}