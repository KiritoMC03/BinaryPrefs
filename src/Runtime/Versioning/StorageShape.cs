using System;

namespace Appegy.Storage
{
    public sealed class StorageShape
    {
        public string Id { get; }
        public StorageShapeKind Kind { get; }
        public string ValueContractId { get; }
        public string? KeyContractId { get; }
        public string? ContainerId { get; }
        public bool Required { get; }
        internal string QualifiedId { get; }

        internal StorageShape(
            string id,
            StorageShapeKind kind,
            string valueContractId,
            string? keyContractId,
            string? containerId,
            bool required = true
        )
        {
            QualifiedId = Qualify(id, containerId);
            if (string.IsNullOrWhiteSpace(valueContractId))
                throw new ArgumentException("Expected a value contract ID.", nameof(valueContractId));
            if (kind is < StorageShapeKind.Value or > StorageShapeKind.Container)
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (kind == StorageShapeKind.Dictionary
                    ? string.IsNullOrWhiteSpace(keyContractId)
                    : keyContractId != null)
                throw new ArgumentException(
                    "Only a dictionary shape requires a key contract ID.",
                    nameof(keyContractId)
                );
            if (kind == StorageShapeKind.Container && containerId != null)
                throw new ArgumentException("Expected a root container.", nameof(containerId));

            Id = id;
            Kind = kind;
            ValueContractId = valueContractId;
            KeyContractId = keyContractId;
            ContainerId = containerId;
            Required = required;
        }

        internal static string Qualify(
            string id,
            string? containerId
        )
        {
            if (string.IsNullOrWhiteSpace(id) || id.Contains("/"))
                throw new ArgumentException("Expected an ID without a slash.", nameof(id));
            if (containerId == null)
                return id;
            if (string.IsNullOrWhiteSpace(containerId) || containerId.Contains("/"))
                throw new ArgumentException("Expected a container ID without a slash.", nameof(containerId));

            return $"{containerId}/{id}";
        }
    }
}