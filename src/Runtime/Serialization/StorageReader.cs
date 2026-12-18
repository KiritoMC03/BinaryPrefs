using System;
using System.IO;

namespace Appegy.Storage
{
    /// <summary>Reads nested values using the source schema.</summary>
    public sealed class StorageReader
    {
        private readonly StorageSchema _schema;

        /// <summary>Provides binary access for primitive fields.</summary>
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

        /// <summary>Reads a nested value using its registered codec.</summary>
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