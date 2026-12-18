using System;
using System.Collections.Generic;
using Appegy.Storage.Serializers;

namespace Appegy.Storage
{
    /// <summary>Registers contracts, sections, and migration steps for one revision.</summary>
    public sealed class StorageSchemaRevisionBuilder
    {
        private delegate void ApplyOperation(
            Dictionary<string, StorageContract> contracts,
            HashSet<string> usedIds,
            Dictionary<string, StorageShape> shapes,
            List<StorageSchemaOperation> operations
        );

        private readonly List<ApplyOperation> _operations = new();

        /// <summary>Runs a migration that can access multiple storage keys at this point in the revision.</summary>
        public StorageSchemaRevisionBuilder Migrate(IStorageMigration migration)
        {
            if (migration is null)
                throw new ArgumentNullException(nameof(migration));
            _operations.Add(
                (
                    _,
                    _,
                    _,
                    operations
                ) => operations.Add(new StorageMigrationStep(migration))
            );
            return this;
        }

        /// <summary>Runs a migration for each stored instance of the selected container contract.</summary>
        public StorageSchemaRevisionBuilder MigrateContainer(
            string id,
            IContainerMigration migration
        )
        {
            if (migration is null)
                throw new ArgumentNullException(nameof(migration));
            _operations.Add(
                (
                    _,
                    _,
                    shapes,
                    operations
                ) =>
                {
                    if (!shapes.TryGetValue(id, out var shape) || shape.Kind != StorageShapeKind.Container)
                        throw new InvalidOperationException($"Unknown container '{id}'.");

                    operations.Add(new ContainerMigrationStep(id, migration));
                }
            );
            return this;
        }

        private static void RequireContractCodec(TypeSerializer serializer)
        {
            if (serializer is null)
                throw new ArgumentNullException(nameof(serializer));
            if (!ReferenceEquals(serializer, serializer.ContractCodec))
                throw new ArgumentException("Register runtime adapters through StorageBindings.", nameof(serializer));
        }

        /// <summary>Registers a codec under a stable contract ID. The short overload uses the codec name.</summary>
        public StorageSchemaRevisionBuilder AddType<T>(TypeSerializer<T> serializer)
        {
            if (serializer is null)
                throw new ArgumentNullException(nameof(serializer));

            return AddType(serializer.TypeName, serializer);
        }

        /// <summary>Registers a codec under a stable contract ID. The short overload uses the codec name.</summary>
        public StorageSchemaRevisionBuilder AddType<T>(
            string id,
            TypeSerializer<T> serializer
        )
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Expected a contract ID.", nameof(id));
            RequireContractCodec(serializer);

            _operations.Add(
                (
                    contracts,
                    usedIds,
                    _,
                    operations
                ) =>
                {
                    if (!usedIds.Add(id))
                        throw new InvalidOperationException($"Contract ID '{id}' has already been used.");

                    var contract = new StorageContract(
                        id,
                        1,
                        typeof(T),
                        serializer
                    );
                    contracts.Add(id, contract);
                    operations.Add(new StorageSchemaOperation(null, contract));
                }
            );
            return this;
        }

        /// <summary>Registers the next codec and the migration from the preceding version of that contract.</summary>
        public StorageSchemaRevisionBuilder UpgradeType<TFrom, TTo>(
            TypeSerializer<TTo> serializer,
            ITypeMigration<TFrom, TTo> migration,
            bool transferOwnership = false
        )
        {
            if (serializer is null)
                throw new ArgumentNullException(nameof(serializer));

            return UpgradeType(serializer.TypeName, serializer, migration, transferOwnership);
        }

        /// <summary>Registers the next codec and the migration from the preceding version of that contract.</summary>
        public StorageSchemaRevisionBuilder UpgradeType<TFrom, TTo>(
            string id,
            TypeSerializer<TTo> serializer,
            ITypeMigration<TFrom, TTo> migration,
            bool transferOwnership = false
        )
        {
            RequireContractCodec(serializer);
            if (migration is null)
                throw new ArgumentNullException(nameof(migration));

            _operations.Add(
                (
                    contracts,
                    _,
                    shapes,
                    operations
                ) =>
                {
                    if (!contracts.TryGetValue(id, out var previous) || previous.ValueType != typeof(TFrom))
                        throw new InvalidOperationException(
                            $"Contract '{id}' must have source type '{typeof(TFrom)}'."
                        );

                    if (shapes.ContainsKey(id))
                        throw new InvalidOperationException($"Cannot upgrade '{id}' as a scalar contract.");

                    var next = new StorageContract(
                        id,
                        checked(previous.Version + 1),
                        typeof(TTo),
                        serializer
                    );
                    contracts[id] = next;
                    operations.Add(new StorageTypeUpgrade<TFrom, TTo>(previous, next, migration) { TransferOwnership = transferOwnership });
                    foreach (var shape in shapes.Values)
                    {
                        if (shape.ContainerId != null
                         || shape.ValueContractId != id
                         || !contracts.TryGetValue(shape.Id, out var collection))
                            continue;

                        if (shape.Kind == StorageShapeKind.List)
                            ReplaceCollection(
                                contracts,
                                operations,
                                collection,
                                new CollectionTypeSerializer<TTo, ReactiveList<TTo>>(serializer)
                            );
                        else if (shape.Kind == StorageShapeKind.Set)
                            ReplaceCollection(
                                contracts,
                                operations,
                                collection,
                                new CollectionTypeSerializer<TTo, ReactiveSet<TTo>>(serializer)
                            );
                    }
                }
            );
            return this;
        }

        /// <summary>Declares a stored list using the element contract.</summary>
        public StorageSchemaRevisionBuilder SupportListsOf<T>(string? id = null) =>
            WithContracts((builder, contracts) =>
            {
                var elementId = ResolveContractId<T>(contracts);
                builder.SupportListsOf<T>(id ?? $"{elementId}.list", elementId);
            });

        /// <summary>Declares a stored list using the element contract.</summary>
        public StorageSchemaRevisionBuilder SupportListsOf<T>(
            string id,
            string elementId
        )
        {
            return AddCollection(
                id,
                StorageShapeKind.List,
                elementId,
                null,
                (value, _) => new CollectionTypeSerializer<T, ReactiveList<T>>(RequireCodec<T>(value))
            );
        }

        /// <summary>Declares a stored set using the element contract.</summary>
        public StorageSchemaRevisionBuilder SupportSetsOf<T>(string? id = null) =>
            WithContracts((builder, contracts) =>
            {
                var elementId = ResolveContractId<T>(contracts);
                builder.SupportSetsOf<T>(id ?? $"{elementId}.set", elementId);
            });

        /// <summary>Declares a stored set using the element contract.</summary>
        public StorageSchemaRevisionBuilder SupportSetsOf<T>(
            string id,
            string elementId
        )
        {
            return AddCollection(
                id,
                StorageShapeKind.Set,
                elementId,
                null,
                (value, _) => new CollectionTypeSerializer<T, ReactiveSet<T>>(RequireCodec<T>(value))
            );
        }

        /// <summary>Declares a stored dictionary using the key and value contracts.</summary>
        public StorageSchemaRevisionBuilder SupportDictionariesOf<TKey, TValue>(string? id = null) =>
            WithContracts((builder, contracts) =>
            {
                var keyId = ResolveContractId<TKey>(contracts);
                var valueId = ResolveContractId<TValue>(contracts);
                builder.SupportDictionariesOf<TKey, TValue>(id ?? $"dictionary<{keyId},{valueId}>", keyId, valueId);
            });

        /// <summary>Declares a stored dictionary using the key and value contracts.</summary>
        public StorageSchemaRevisionBuilder SupportDictionariesOf<TKey, TValue>(
            string id,
            string keyId,
            string valueId
        )
        {
            return AddCollection(
                id,
                StorageShapeKind.Dictionary,
                valueId,
                keyId,
                (
                    value,
                    key
                ) => new CollectionTypeSerializer<KeyValuePair<TKey, TValue>, ReactiveDictionary<TKey, TValue>>(
                    new KeyValueTypeSerializer<TKey, TValue>(RequireCodec<TKey>(key), RequireCodec<TValue>(value))
                )
            );
        }

        /// <summary>Removes a contract from this revision after its data and dependent sections have been handled.</summary>
        public StorageSchemaRevisionBuilder RemoveType(string id)
        {
            _operations.Add(
                (
                    contracts,
                    _,
                    shapes,
                    operations
                ) =>
                {
                    if (!contracts.Remove(id, out var previous))
                        throw new InvalidOperationException($"Contract '{id}' does not exist.");

                    operations.Add(new StorageSchemaOperation(previous, null));
                    if (shapes.Remove(id, out var shape))
                        operations.Add(new StorageShapeChange(shape, false));
                }
            );
            return this;
        }

        /// <summary>Declares a root type and its header contract.</summary>
        public StorageSchemaRevisionBuilder DeclareContainer<TRoot, THeader>(string id) where TRoot : class =>
            WithContracts((builder, contracts) =>
                builder.DeclareContainer<TRoot>(id, ResolveContractId<THeader>(contracts)));

        /// <summary>Declares a root type and its header contract.</summary>
        public StorageSchemaRevisionBuilder DeclareContainer<TRoot>(
            string id,
            string headerContractId
        ) where TRoot : class
        {
            var shape = new StorageShape(
                id,
                StorageShapeKind.Container,
                headerContractId,
                null,
                null
            );
            return AddType(id, new ContainerContract<TRoot>()).RegisterShape(shape, true);
        }

        /// <summary>Declares a section that holds one value.</summary>
        public StorageSchemaRevisionBuilder AddValueSection<T>(string id, string containerId, bool required = true) =>
            WithContracts((builder, contracts) =>
                builder.AddShape(id, StorageShapeKind.Value, ResolveContractId<T>(contracts), containerId: containerId, required: required));

        /// <summary>Declares an ordered collection section.</summary>
        public StorageSchemaRevisionBuilder AddListSection<T>(string id, string containerId, bool required = true) =>
            WithContracts((builder, contracts) =>
                builder.AddShape(id, StorageShapeKind.List, ResolveContractId<T>(contracts), containerId: containerId, required: required));

        /// <summary>Declares a section of key-value pairs.</summary>
        public StorageSchemaRevisionBuilder AddDictionarySection<TKey, TValue>(string id, string containerId, bool required = true) =>
            WithContracts((builder, contracts) =>
                builder.AddShape(id, StorageShapeKind.Dictionary, ResolveContractId<TValue>(contracts), ResolveContractId<TKey>(contracts), containerId, required));

        /// <summary>Declares a container section using explicit contract IDs.</summary>
        public StorageSchemaRevisionBuilder AddShape(
            string id,
            StorageShapeKind kind,
            string valueContractId,
            string? keyContractId = null,
            string? containerId = null,
            bool required = true
        )
        {
            if (containerId == null)
                throw new ArgumentException("A section requires a parent container.", nameof(containerId));

            var shape = new StorageShape(
                id,
                kind,
                valueContractId,
                keyContractId,
                containerId,
                required
            );
            return RegisterShape(shape, false);
        }

        /// <summary>Removes a section from this revision.</summary>
        public StorageSchemaRevisionBuilder RemoveShape(
            string id,
            string? containerId = null
        )
        {
            var qualifiedId = StorageShape.Qualify(id, containerId);
            _operations.Add(
                (
                    contracts,
                    _,
                    shapes,
                    operations
                ) =>
                {
                    if (!shapes.Remove(qualifiedId, out var shape))
                        throw new InvalidOperationException($"Shape '{qualifiedId}' does not exist.");

                    operations.Add(new StorageShapeChange(shape, false));
                    if (containerId == null && contracts.Remove(id, out var contract))
                        operations.Add(new StorageSchemaOperation(contract, null));
                }
            );
            return this;
        }

        internal void Apply(
            Dictionary<string, StorageContract> contracts,
            HashSet<string> usedIds,
            Dictionary<string, StorageShape> shapes,
            List<StorageSchemaOperation> operations
        )
        {
            foreach (var operation in _operations)
                operation(
                    contracts,
                    usedIds,
                    shapes,
                    operations
                );
        }

        private StorageSchemaRevisionBuilder WithContracts(
            Action<StorageSchemaRevisionBuilder, Dictionary<string, StorageContract>> configure
        )
        {
            _operations.Add(
                (contracts, usedIds, shapes, operations) =>
                {
                    var builder = new StorageSchemaRevisionBuilder();
                    configure(builder, contracts);
                    builder.Apply(contracts, usedIds, shapes, operations);
                }
            );
            return this;
        }

        private static string ResolveContractId<T>(Dictionary<string, StorageContract> contracts)
        {
            StorageContract? match = null;
            foreach (var contract in contracts.Values)
            {
                if (contract.ValueType != typeof(T))
                    continue;

                if (match != null)
                    throw new InvalidOperationException($"More than one contract is registered for '{typeof(T)}'.");

                match = contract;
            }

            return match?.Id ?? throw new InvalidOperationException($"No contract is registered for '{typeof(T)}'.");
        }

        private StorageSchemaRevisionBuilder AddCollection(
            string id,
            StorageShapeKind kind,
            string valueId,
            string? keyId,
            Func<StorageContract, StorageContract?, TypeSerializer> create
        )
        {
            var shape = new StorageShape(
                id,
                kind,
                valueId,
                keyId,
                null
            );
            _operations.Add(
                (
                    contracts,
                    usedIds,
                    shapes,
                    operations
                ) =>
                {
                    if (!contracts.TryGetValue(valueId, out var value))
                        throw new InvalidOperationException(
                            $"Collection '{id}' references unknown contract '{valueId}'."
                        );

                    StorageContract? key = null;
                    if (keyId != null && !contracts.TryGetValue(keyId, out key))
                        throw new InvalidOperationException(
                            $"Collection '{id}' references unknown contract '{keyId}'."
                        );

                    var codec = create(value, key);
                    if (shapes.TryGetValue(id, out var previousShape))
                    {
                        if (kind != StorageShapeKind.Dictionary
                         || previousShape.Kind != kind
                         || previousShape.KeyContractId != keyId
                         || previousShape.ValueContractId != valueId
                         || !contracts.TryGetValue(id, out var previous))
                            throw new InvalidOperationException($"Invalid collection replacement for '{id}'.");

                        ReplaceCollection(
                            contracts,
                            operations,
                            previous,
                            codec
                        );
                        return;
                    }

                    if (!usedIds.Add(id))
                        throw new InvalidOperationException($"Contract ID '{id}' has already been used.");

                    var contract = new StorageContract(
                        id,
                        1,
                        codec.ValueType,
                        codec
                    );
                    contracts.Add(id, contract);
                    shapes.Add(id, shape);
                    operations.Add(new StorageShapeChange(shape, true));
                    operations.Add(new StorageSchemaOperation(null, contract));
                }
            );
            return this;
        }

        private static TypeSerializer<T> RequireCodec<T>(StorageContract? contract)
        {
            return contract?.Serializer as TypeSerializer<T>
                ?? throw new InvalidOperationException($"Contract '{contract?.Id}' does not use '{typeof(T)}'.");
        }

        private static void ReplaceCollection(
            Dictionary<string, StorageContract> contracts,
            List<StorageSchemaOperation> operations,
            StorageContract previous,
            TypeSerializer serializer
        )
        {
            var next = new StorageContract(
                previous.Id,
                checked(previous.Version + 1),
                serializer.ValueType,
                serializer
            );
            contracts[previous.Id] = next;
            operations.Add(new StorageSchemaOperation(previous, next));
        }

        private StorageSchemaRevisionBuilder RegisterShape(
            StorageShape shape,
            bool sharesContractId
        )
        {
            _operations.Add(
                (
                    contracts,
                    usedIds,
                    shapes,
                    operations
                ) =>
                {
                    if (!contracts.ContainsKey(shape.ValueContractId)
                     || shape.KeyContractId is { } key && !contracts.ContainsKey(key)
                     || shape.ContainerId is { } id && (!shapes.TryGetValue(id, out var root) || root.Kind != StorageShapeKind.Container))
                        throw new InvalidOperationException($"Unregistered dependency of '{shape.QualifiedId}'.");

                    if (!sharesContractId && !usedIds.Add(shape.QualifiedId))
                        throw new InvalidOperationException($"Shape ID '{shape.QualifiedId}' has already been used.");

                    shapes.Add(shape.QualifiedId, shape);
                    operations.Add(new StorageShapeChange(shape, true));
                }
            );
            return this;
        }
    }
}