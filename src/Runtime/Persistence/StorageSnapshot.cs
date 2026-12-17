#nullable enable

using System.Buffers;

// ReSharper disable once CheckNamespace
namespace Appegy.Storage
{
    internal readonly struct StorageSnapshot
    {
        public readonly byte[]? Buffer;
        public readonly int Length;
        public readonly string? DebugJson;

        public StorageSnapshot(byte[]? buffer, int length, string? debugJson = null)
        {
            Buffer = buffer;
            Length = length;
            DebugJson = debugJson;
        }

        public static StorageSnapshot Empty => default(StorageSnapshot);

        public bool IsEmpty => Buffer == null;

        public void Release()
        {
            if (Buffer != null)
                ArrayPool<byte>.Shared?.Return(Buffer);
        }
    }
}
