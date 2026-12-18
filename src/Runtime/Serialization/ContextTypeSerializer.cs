using System;
using System.IO;

namespace Appegy.Storage
{
    /// <summary>Defines a codec for a type that reads or writes nested schema contracts.</summary>
    public abstract class ContextTypeSerializer<T> : TypeSerializer<T>
    {
        public sealed override T ReadFrom(BinaryReader reader)
        {
            throw new InvalidOperationException("This serializer requires a storage schema.");
        }

        public sealed override void WriteTo(
            BinaryWriter writer,
            T value
        )
        {
            throw new InvalidOperationException("This serializer requires a storage schema.");
        }

        public abstract override T ReadFrom(StorageReader reader);

        public abstract override void WriteTo(
            StorageWriter writer,
            T value
        );
    }
}