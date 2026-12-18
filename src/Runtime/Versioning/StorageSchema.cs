using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Appegy.Storage
{
    /// <summary>Describes the contracts and sections of one revision.</summary>
    public sealed class StorageSchema
    {
        private readonly Dictionary<string, StorageContract> _contracts;
        private readonly Dictionary<string, StorageContract?> _legacyNames;
        private readonly Dictionary<string, StorageShape> _shapes;
        private readonly Dictionary<Type, StorageContract> _types;
        private readonly string _revisionIdentity;

        public string Id { get; }
        public int Revision { get; }
        internal byte[] Fingerprint { get; }
        internal IEnumerable<StorageContract> Contracts => _contracts.Values;
        internal IEnumerable<StorageShape> Shapes => _shapes.Values;

        internal StorageSchema(
            string id,
            int revision,
            Dictionary<string, StorageContract> contracts,
            Dictionary<string, StorageShape> shapes,
            string revisionIdentity
        )
        {
            StorageFormat.ValidateMetadataString(id);
            Id = id;
            Revision = revision;
            _revisionIdentity = revisionIdentity;
            _contracts = new Dictionary<string, StorageContract>(contracts, StringComparer.Ordinal);
            _shapes = new Dictionary<string, StorageShape>(shapes, StringComparer.Ordinal);
            _legacyNames = new Dictionary<string, StorageContract?>(StringComparer.Ordinal);
            _types = new Dictionary<Type, StorageContract>(_contracts.Count);
            foreach (var contract in _contracts.Values)
            {
                StorageFormat.ValidateMetadataString(contract.Id);
                if (!_types.TryAdd(contract.ValueType, contract))
                    throw new InvalidOperationException(
                        $"Schema '{id}' revision {revision} registers '{contract.ValueType}' more than once."
                    );

                AddLegacyName(contract.Serializer.TypeName, contract);
            }

            var canonical = new HashSet<string>(_legacyNames.Keys, StringComparer.Ordinal);
            foreach (var contract in _contracts.Values)
            {
                foreach (var alias in contract.Serializer.FallbackNames)
                    if (!canonical.Contains(alias))
                        AddLegacyName(alias, contract);
            }

            foreach (var shape in _shapes.Values)
            {
                StorageFormat.ValidateMetadataString(shape.Id);
                if (shape.ContainerId != null && shape.Kind is not (StorageShapeKind.Value or StorageShapeKind.List or StorageShapeKind.Dictionary))
                    throw new InvalidOperationException($"Unsupported section kind '{shape.Kind}' for '{shape.QualifiedId}'.");

                StorageContract? key = null;
                if (!_contracts.TryGetValue(shape.ValueContractId, out var value)
                 || shape.KeyContractId is { } keyId && !_contracts.TryGetValue(keyId, out key))
                    throw new InvalidOperationException($"Shape '{shape.QualifiedId}' references an unknown contract.");
                if (value.Serializer.RequiresRuntimeBinding || key?.Serializer.RequiresRuntimeBinding == true)
                    throw new InvalidOperationException($"Shape '{shape.QualifiedId}' references a container as a payload contract.");
                if (shape.ContainerId == null
                 && shape.Kind is StorageShapeKind.List or StorageShapeKind.Set or StorageShapeKind.Dictionary
                 && _contracts.TryGetValue(shape.Id, out var collection)
                 && !collection.Serializer.MatchesCollectionCodecs(value.Serializer, key?.Serializer))
                    throw new InvalidOperationException(
                        $"Collection '{shape.Id}' requires registration for the current component codecs."
                    );
                if (shape.ContainerId is { } containerId
                 && (!_shapes.TryGetValue(containerId, out var container)
                  || container.Kind != StorageShapeKind.Container))
                    throw new InvalidOperationException(
                        $"Shape '{shape.QualifiedId}' references an unknown container."
                    );
            }

            Fingerprint = CalculateFingerprint();
        }

        private byte[] CalculateFingerprint()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, StorageFormat.Utf8, true);
            writer.Write(Id);
            writer.Write(Revision);
            writer.Write(_revisionIdentity);
            writer.Write(_contracts.Count);
            foreach (var contract in _contracts.Values.OrderBy(contract => contract.Id, StringComparer.Ordinal))
            {
                writer.Write(contract.Id);
                writer.Write(contract.Version);
            }

            writer.Write(_shapes.Count);
            foreach (var shape in _shapes.Values.OrderBy(shape => shape.QualifiedId, StringComparer.Ordinal))
            {
                writer.Write(shape.QualifiedId);
                writer.Write((int)shape.Kind);
                writer.Write(shape.ValueContractId);
                writer.Write(shape.KeyContractId ?? string.Empty);
                writer.Write(shape.Required);
            }

            writer.Flush();
            stream.Position = 0;
            using var hash = SHA256.Create();
            return hash.ComputeHash(stream);
        }

        /// <summary>Resolves a contract by ID or CLR type.</summary>
        public StorageContract GetContract(string id)
        {
            return _contracts[id];
        }

        /// <summary>Resolves a contract by ID or CLR type.</summary>
        public StorageContract GetContract<T>()
        {
            if (!_types.TryGetValue(typeof(T), out var contract))
                throw new InvalidOperationException($"Schema '{Id}' has no contract for '{typeof(T)}'.");

            return contract;
        }

        /// <summary>Gets the declared shape of a collection or container section.</summary>
        public StorageShape GetShape(
            string id,
            string? containerId = null
        )
        {
            return _shapes[StorageShape.Qualify(id, containerId)];
        }

        public TypeSerializer<TRoot> AddContainer<TRoot, TContext, THeader>(
            string id,
            StorageContainer<TRoot, TContext, THeader> adapter,
            Action<StorageContainerBuilder<TRoot, TContext>> configure
        )
            where TRoot : class
            where TContext : class, IDisposable
        {
            if (adapter is null)
                throw new ArgumentNullException(nameof(adapter));
            if (configure is null)
                throw new ArgumentNullException(nameof(configure));

            var shape = GetShape(id);
            if (shape.Kind != StorageShapeKind.Container
             || GetContract(id).Serializer is not ContainerContract<TRoot> contract)
                throw new InvalidOperationException(
                    $"Schema '{Id}' has no container contract '{id}' for '{typeof(TRoot)}'."
                );

            var builder = new StorageContainerBuilder<TRoot, TContext>(this, id);
            var header = builder.GetCodec<THeader>(shape.ValueContractId);
            configure(builder);
            return new ContainerSerializer<TRoot, TContext, THeader>(
                id,
                this,
                contract,
                adapter,
                header,
                builder.Build()
            );
        }

        public bool TryGetLegacyContract(
            string name,
            out StorageContract? contract
        )
        {
            return _legacyNames.TryGetValue(name, out contract) && contract != null;
        }

        internal bool IsAmbiguousLegacyName(string name) =>
            _legacyNames.TryGetValue(name, out var contract) && contract == null;

        internal IEnumerable<StorageShape> GetSections(string containerId)
        {
            foreach (var shape in _shapes.Values)
                if (shape.ContainerId == containerId)
                    yield return shape;
        }

        internal bool TryGetShape(
            string id,
            string? containerId,
            out StorageShape? shape
        )
        {
            if (string.IsNullOrWhiteSpace(id) || id.Contains("/"))
            {
                shape = null;
                return false;
            }

            return _shapes.TryGetValue(StorageShape.Qualify(id, containerId), out shape);
        }

        internal bool TryGetContract(
            string id,
            out StorageContract? contract
        )
        {
            return _contracts.TryGetValue(id, out contract);
        }

        internal bool TryGetContract(
            Type type,
            out StorageContract? contract
        )
        {
            return _types.TryGetValue(type, out contract);
        }

        private void AddLegacyName(
            string name,
            StorageContract contract
        )
        {
            _legacyNames[name] = _legacyNames.TryGetValue(name, out var existing) && existing != contract
                ? null
                : contract;
        }
    }
}