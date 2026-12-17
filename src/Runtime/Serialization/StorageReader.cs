using System;
using System.IO;

namespace Appegy.Storage
{
    public sealed class StorageReader
    {
        private readonly StorageSchema _schema;

        public BinaryReader Binary { get; }
        internal StorageSchema Schema => _schema;

        internal StorageReader(
            BinaryReader binary,
            StorageSchema schema
        )
        {
            Binary = binary;
            _schema = schema;
        }

        public T Read<T>()
        {
            if (!_schema.TryGetContract(typeof(T), out var contract)
             || contract?.Serializer is not TypeSerializer<T> serializer)
                throw new InvalidOperationException(
                    $"Schema '{_schema.Id}' revision {_schema.Revision} has no codec for '{typeof(T)}'."
                );

            return serializer.ReadFrom(this);
        }
    }
}