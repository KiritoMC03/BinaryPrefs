using System;
using System.Collections.Generic;
using Appegy.Storage.Serializers;

namespace Appegy.Storage
{
    /// <summary>Connects current schema contracts to the types and adapters used by the application.</summary>
    public sealed class StorageBindings
    {
        private readonly Dictionary<string, TypeSerializer> _codecs = new(StringComparer.Ordinal);

        private readonly List<Action> _bindCollections = new();

        /// <summary>Gets the current schema for these bindings.</summary>
        public StorageSchema Schema { get; }

        internal StorageBindings(StorageSchema schema)
        {
            Schema = schema;
        }

        /// <summary>Associates a contract with its runtime codec, for example a codec returned by BindCurrent.</summary>
        public StorageBindings Bind<T>(
            string contractId,
            TypeSerializer<T> serializer
        )
        {
            if (serializer is null)
                throw new ArgumentNullException(nameof(serializer));
            if (!Schema.TryGetContract(contractId, out var contract)
             || contract == null
             || !ReferenceEquals(contract.Serializer, serializer.ContractCodec))
                throw new InvalidOperationException(
                    $"Serializer does not bind to contract '{contractId}' in schema '{Schema.Id}'."
                );
            serializer.ValidateRuntimeBinding(Schema);
            if (!_codecs.TryAdd(contractId, serializer))
                throw new InvalidOperationException($"Contract '{contractId}' already has a runtime binding.");

            return this;
        }

        /// <summary>Connects a container contract to its root adapter and section bindings.</summary>
        public StorageBindings AddContainer<TRoot, TContext, THeader>(
            string contractId,
            StorageContainer<TRoot, TContext, THeader> adapter,
            Action<StorageContainerBuilder<TRoot, TContext>> configure
        )
            where TRoot : class
            where TContext : class, IDisposable
        {
            return Bind(contractId, Schema.AddContainer(contractId, adapter, configure));
        }

        /// <summary>Binds a list contract to its current runtime element type.</summary>
        public StorageBindings BindList<T>(string contractId)
        {
            var shape = GetCollectionShape(contractId, StorageShapeKind.List);
            _bindCollections.Add(() => Bind(contractId, new CollectionTypeSerializer<T, ReactiveList<T>>(
                GetCodec<T>(shape.ValueContractId),
                Schema.GetContract(contractId).Serializer
            )));
            return this;
        }

        /// <summary>Binds a set contract to its current runtime element type.</summary>
        public StorageBindings BindSet<T>(string contractId)
        {
            var shape = GetCollectionShape(contractId, StorageShapeKind.Set);
            _bindCollections.Add(() => Bind(contractId, new CollectionTypeSerializer<T, ReactiveSet<T>>(
                GetCodec<T>(shape.ValueContractId),
                Schema.GetContract(contractId).Serializer
            )));
            return this;
        }

        /// <summary>Binds a dictionary contract to its current runtime key and value types.</summary>
        public StorageBindings BindDictionary<TKey, TValue>(string contractId)
        {
            var shape = GetCollectionShape(contractId, StorageShapeKind.Dictionary);
            var keyId = shape.KeyContractId
                     ?? throw new InvalidOperationException($"Collection '{contractId}' has no key contract.");
            _bindCollections.Add(() => Bind(contractId,
                new CollectionTypeSerializer<KeyValuePair<TKey, TValue>, ReactiveDictionary<TKey, TValue>>(
                    new KeyValueTypeSerializer<TKey, TValue>(GetCodec<TKey>(keyId), GetCodec<TValue>(shape.ValueContractId)),
                    Schema.GetContract(contractId).Serializer
                )
            ));
            return this;
        }

        internal IReadOnlyList<BinarySection> Build()
        {
            foreach (var bind in _bindCollections)
                bind();

            var sections = new List<BinarySection>();
            var types = new HashSet<Type>();
            foreach (var contract in Schema.Contracts)
            {
                var serializer = _codecs.TryGetValue(contract.Id, out var binding)
                    ? binding
                    : contract.Serializer;
                if (serializer.RequiresRuntimeBinding)
                    throw new InvalidOperationException($"Contract '{contract.Id}' requires a runtime binding.");
                if (!types.Add(serializer.ValueType))
                    throw new InvalidOperationException(
                        $"Runtime type '{serializer.ValueType}' is bound more than once in schema '{Schema.Id}'."
                    );

                sections.Add(serializer.CreateSection());
            }
            return sections;
        }

        private StorageShape GetCollectionShape(
            string id,
            StorageShapeKind kind
        )
        {
            var shape = Schema.GetShape(id);
            if (shape.Kind != kind)
                throw new InvalidOperationException($"Contract '{id}' does not describe a '{kind}'.");
            return shape;
        }

        private TypeSerializer<T> GetCodec<T>(string contractId)
        {
            var codec = _codecs.TryGetValue(contractId, out var bound)
                ? bound
                : Schema.GetContract(contractId).Serializer;
            return codec as TypeSerializer<T>
                ?? throw new InvalidOperationException($"Contract '{contractId}' has no binding for '{typeof(T)}'.");
        }
    }
}