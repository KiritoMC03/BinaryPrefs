using System;

namespace Appegy.Storage
{
    public sealed class StorageContract
    {
        public string Id { get; }
        public int Version { get; }
        public Type ValueType { get; }
        public TypeSerializer Serializer { get; }

        internal StorageContract(
            string id,
            int version,
            Type valueType,
            TypeSerializer serializer
        )
        {
            Id = id;
            Version = version;
            ValueType = valueType;
            Serializer = serializer;
        }
    }
}