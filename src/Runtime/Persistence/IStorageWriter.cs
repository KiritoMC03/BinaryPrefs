#nullable enable

// ReSharper disable once CheckNamespace

namespace Appegy.Storage
{
    internal interface IStorageWriter
    {
        void Write(StorageSnapshot snapshot, bool waitForDisk);

        void FinishPending(bool publishPending);
    }
}