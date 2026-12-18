using System;
using System.Collections.Generic;
using System.IO;
using Appegy.Storage.Serializers;

namespace Appegy.Storage
{
    /// <summary>Binds the sections of a container to its runtime data.</summary>
    public sealed class StorageContainerBuilder<TRoot, TContext>
    {
        private sealed class DictionaryAdapter<TKey, TValue> : KeyedCollectionAdapter<TRoot, TContext, TKey, TValue>
        {
            private readonly Func<TRoot, IDictionary<TKey, TValue>> _get;

            public DictionaryAdapter(Func<TRoot, IDictionary<TKey, TValue>> get)
            {
                _get = get ?? throw new ArgumentNullException(nameof(get));
            }

            public IDictionary<TKey, TValue> GetDictionary(TRoot root)
            {
                var dictionary = _get(root);
                if (dictionary is not Dictionary<TKey, TValue> concrete
                 || !Equals(concrete.Comparer, EqualityComparer<TKey>.Default))
                    throw new InvalidOperationException(
                        "AddDictionary requires Dictionary with default key equality. Use AddKeyedCollection for custom implementations."
                    );
                return dictionary;
            }

            public override void Write(
                TRoot root,
                KeyedCollectionWriter<TKey, TValue> writer
            )
            {
                foreach (var pair in GetDictionary(root))
                    writer.Add(pair.Key, pair.Value);
            }

            public override void Add(
                TRoot root,
                TContext context,
                TKey key,
                in TValue value
            )
            {
                var dictionary = GetDictionary(root);
                if (dictionary.ContainsKey(key))
                    throw new StorageDictionaryCollisionException();

                dictionary.Add(key, value);
            }
        }

        private readonly StorageSchema _schema;
        private readonly string _containerId;
        private readonly Dictionary<string, ContainerSection<TRoot, TContext>> _sections = new(StringComparer.Ordinal);

        internal StorageContainerBuilder(
            StorageSchema schema,
            string containerId
        )
        {
            _schema = schema;
            _containerId = containerId;
        }

        /// <summary>Binds a section through a getter and a setter.</summary>
        public StorageContainerBuilder<TRoot, TContext> AddValue<T>(
            string id,
            Func<TRoot, T> get,
            Action<TRoot, T> set
        )
        {
            if (get is null)
                throw new ArgumentNullException(nameof(get));
            if (set is null)
                throw new ArgumentNullException(nameof(set));

            var shape = GetShape(id, StorageShapeKind.Value);
            var codec = GetCodec<T>(shape.ValueContractId);
            return AddItems(
                shape,
                codec,
                (writer, root) => codec.WriteTo(writer, get(root)),
                (root, _) => value => set(root, value)
            );
        }

        /// <summary>Loads a section into an existing object owned by the root.</summary>
        public StorageContainerBuilder<TRoot, TContext> AddValueInto<T>(
            string id,
            Func<TRoot, T> get,
            Action<StorageReader, T> readInto,
            Action<T, T>? migrateInto = null
        )
            where T : class
        {
            if (get is null)
                throw new ArgumentNullException(nameof(get));
            if (readInto is null)
                throw new ArgumentNullException(nameof(readInto));

            var shape = GetShape(id, StorageShapeKind.Value);
            var codec = GetCodec<T>(shape.ValueContractId);
            return Add(
                new ContainerSection<TRoot, TContext>(
                    shape,
                    (writer, root) => codec.WriteTo(writer, get(root)),
                    (reader, root, _) => readInto(reader, get(root)),
                    (
                        section,
                        root,
                        _,
                        schema
                    ) =>
                    {
                        var target = get(root);
                        var source = MigrationTypes.Read<T>(section.Rows[0].Value);
                        if (migrateInto != null)
                        {
                            migrateInto(target, source);
                            return;
                        }

                        using var buffer = new MemoryStream();
                        using var writer = new BinaryWriter(buffer, StorageFormat.Utf8, true);
                        codec.WriteTo(new StorageWriter(writer, schema), source);
                        writer.Flush();
                        buffer.Position = 0;
                        using var reader = new BinaryReader(buffer, StorageFormat.Utf8);
                        readInto(new StorageReader(reader, schema), target);
                        ContainerPayload.RequireEnd(reader);
                    }
                )
            );
        }

        /// <summary>Binds a section to a list owned by the root.</summary>
        public StorageContainerBuilder<TRoot, TContext> AddList<T>(
            string id,
            Func<TRoot, IList<T>> get
        )
        {
            if (get is null)
                throw new ArgumentNullException(nameof(get));

            var shape = GetShape(id, StorageShapeKind.List);
            var codec = GetCodec<T>(shape.ValueContractId);
            return AddItems(
                shape,
                codec,
                (writer, root) =>
                {
                    var list = get(root);
                    writer.Binary.Write(StorageElementCount.Reserve(writer.Binary, list.Count));
                    foreach (var item in list)
                        codec.WriteTo(writer, item);
                },
                (root, _) =>
                {
                    var list = get(root);
                    list.Clear();
                    return list.Add;
                }
            );
        }

        /// <summary>Binds a section to a dictionary with default key equality.</summary>
        public StorageContainerBuilder<TRoot, TContext> AddDictionary<TKey, TValue>(
            string id,
            Func<TRoot, IDictionary<TKey, TValue>> get
        )
        {
            return AddKeyedCollection(id, new DictionaryAdapter<TKey, TValue>(get));
        }

        /// <summary>Binds a custom keyed collection. Supply a section ID when the key and value types match multiple sections.</summary>
        public StorageContainerBuilder<TRoot, TContext> AddKeyedCollection<TKey, TValue>(
            KeyedCollectionAdapter<TRoot, TContext, TKey, TValue> adapter
        )
        {
            var keyId = _schema.GetContract<TKey>().Id;
            var valueId = _schema.GetContract<TValue>().Id;
            StorageShape? match = null;
            foreach (var shape in _schema.GetSections(_containerId))
            {
                if (shape.Kind != StorageShapeKind.Dictionary
                 || shape.KeyContractId != keyId
                 || shape.ValueContractId != valueId)
                    continue;

                if (match != null)
                    throw new InvalidOperationException(
                        $"Container '{_containerId}' has more than one dictionary section for '{keyId}' and '{valueId}'. Specify the section ID."
                    );

                match = shape;
            }

            if (match == null)
                throw new InvalidOperationException(
                    $"Container '{_containerId}' has no dictionary section for '{keyId}' and '{valueId}'."
                );

            return AddKeyedCollection(match.Id, adapter);
        }

        /// <summary>Binds a custom keyed collection. Supply a section ID when the key and value types match multiple sections.</summary>
        public StorageContainerBuilder<TRoot, TContext> AddKeyedCollection<TKey, TValue>(
            string id,
            KeyedCollectionAdapter<TRoot, TContext, TKey, TValue> adapter
        )
        {
            if (adapter is null)
                throw new ArgumentNullException(nameof(adapter));

            var shape = GetShape(id, StorageShapeKind.Dictionary);
            var keys = GetCodec<TKey>(
                shape.KeyContractId ?? throw new InvalidOperationException($"Section '{id}' has no key codec.")
            );
            var values = GetCodec<TValue>(shape.ValueContractId);
            var pairs = new KeyValueTypeSerializer<TKey, TValue>(keys, values);
            return AddItems(
                shape,
                pairs,
                Write,
                CreateReceiver
            );

            void Write(
                StorageWriter writer,
                TRoot root
            )
            {
                var binary = writer.Binary;
                var position = binary.BaseStream.Position;
                binary.Write(0);
                var collection = new KeyedCollectionWriter<TKey, TValue>(writer, keys, values);
                try
                {
                    adapter.Write(root, collection);
                }
                finally
                {
                    collection.Close();
                }

                var end = binary.BaseStream.Length;
                binary.BaseStream.Position = position;
                binary.Write(collection.Count);
                binary.BaseStream.Position = end;
            }

            Action<KeyValuePair<TKey, TValue>> CreateReceiver(
                TRoot root,
                TContext context
            )
            {
                if (adapter is DictionaryAdapter<TKey, TValue> dictionary)
                    dictionary.GetDictionary(root).Clear();
                var seen = new HashSet<TKey>();
                return pair =>
                {
                    if (pair.Key is null)
                        throw new InvalidDataException("Null storage dictionary key.");
                    if (!seen.Add(pair.Key))
                        throw new InvalidDataException("Duplicate storage dictionary key.");

                    adapter.Add(
                        root,
                        context,
                        pair.Key,
                        pair.Value
                    );
                };
            }
        }

        internal Dictionary<string, ContainerSection<TRoot, TContext>> Build()
        {
            foreach (var shape in _schema.GetSections(_containerId))
                if (!_sections.ContainsKey(shape.Id))
                    throw new InvalidOperationException(
                        $"Container '{_containerId}' has no adapter for section '{shape.Id}'."
                    );

            return new Dictionary<string, ContainerSection<TRoot, TContext>>(_sections, StringComparer.Ordinal);
        }

        internal TypeSerializer<T> GetCodec<T>(string id)
        {
            if (_schema.TryGetContract(id, out var contract) && contract?.Serializer is TypeSerializer<T> codec)
                return codec;

            throw new InvalidOperationException(
                $"Container '{_containerId}' needs a codec for '{id}' and type '{typeof(T)}'."
            );
        }

        private StorageShape GetShape(
            string id,
            StorageShapeKind kind
        )
        {
            var shape = _schema.GetShape(id, _containerId);
            if (shape.Kind != kind)
                throw new InvalidOperationException($"Section '{shape.QualifiedId}' expects '{shape.Kind}'.");

            return shape;
        }

        private StorageContainerBuilder<TRoot, TContext> AddItems<T>(
            StorageShape shape,
            TypeSerializer<T> codec,
            Action<StorageWriter, TRoot> write,
            Func<TRoot, TContext, Action<T>> createReceiver
        )
        {
            return Add(
                new ContainerSection<TRoot, TContext>(
                    shape,
                    write,
                    Read,
                    Materialize
                )
            );

            void Read(
                StorageReader reader,
                TRoot root,
                TContext context
            )
            {
                var count = shape.Kind == StorageShapeKind.Value
                    ? 1
                    : StorageElementCount.Read(reader.Binary);

                Fill(count, _ => codec.ReadFrom(reader), createReceiver(root, context));
            }

            void Materialize(
                MigrationSection section,
                TRoot root,
                TContext context,
                StorageSchema schema
            )
            {
                Fill(
                    section.Rows.Count,
                    index =>
                    {
                        var row = section.Rows[index];
                        return codec.GetMigrationItem(row.Key, row.Value);
                    },
                    createReceiver(root, context)
                );
            }

            void Fill(
                int count,
                Func<int, T> read,
                Action<T> add
            )
            {
                for (var index = 0; index < count; index++)
                {
                    var value = read(index);
                    try
                    {
                        add(value);
                    }
                    catch
                    {
                        MigrationCleanup.DiscardValue(codec, value);
                        throw;
                    }
                }
            }
        }

        private StorageContainerBuilder<TRoot, TContext> Add(ContainerSection<TRoot, TContext> section)
        {
            if (!_sections.TryAdd(section.Shape.Id, section))
                throw new InvalidOperationException($"Duplicate adapter for section '{section.Shape.QualifiedId}'.");

            return this;
        }
    }
}