using System;
using System.IO;

namespace Appegy.Storage
{
    /// <summary>Writes nested values using the active schema.</summary>
    public sealed class StorageWriter
    {
        private readonly StorageSchema _schema;

        /// <summary>Provides binary access for primitive fields.</summary>
        public BinaryWriter Binary { get; }
        internal StorageSchema Schema => _schema;

        internal StorageWriter(
            BinaryWriter binary,
            StorageSchema schema
        )
        {
            Binary = binary;
            _schema = schema;
        }

        /// <summary>Writes a nested value using its registered codec.</summary>
        public void Write<T>(T value)
        {
            if (!_schema.TryGetContract(typeof(T), out var contract)
             || contract?.Serializer is not TypeSerializer<T> serializer)
                throw new InvalidOperationException(
                    $"Schema '{_schema.Id}' revision {_schema.Revision} has no codec for '{typeof(T)}'."
                );

            serializer.WriteTo(this, value);
        }
    }
}