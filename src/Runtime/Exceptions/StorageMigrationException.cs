using System;

namespace Appegy.Storage
{
    public sealed class StorageMigrationException : Exception
    {
        public string FilePath { get; }
        public int SourceRevision { get; }
        public int TargetRevision { get; }

        public StorageMigrationException(
            string filePath,
            int sourceRevision,
            int targetRevision,
            string reason,
            Exception? innerException = null
        ) : base(
            $"Migration of storage file '{filePath}' from revision {sourceRevision} to {targetRevision} failed. Reason: {reason}",
            innerException
        )
        {
            FilePath = filePath;
            SourceRevision = sourceRevision;
            TargetRevision = targetRevision;
        }
    }
}