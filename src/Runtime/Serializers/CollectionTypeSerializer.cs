#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Appegy.Storage.Serializers
{
    internal class CollectionTypeSerializer<T, TCollection> : TypeSerializer<TCollection>
        where TCollection : class, IReactiveCollection, ICollection<T>, new()
    {
        private readonly TypeSerializer<T> _typeSerializer;
        private readonly TypeSerializer? _contractCodec;

        public CollectionTypeSerializer(TypeSerializer<T> typeSerializer, TypeSerializer? contractCodec = null)
        {
            _typeSerializer = typeSerializer;
            _contractCodec = contractCodec;
            TypeName = $"{typeof(TCollection).Name}<{typeSerializer.TypeName}>";
            FallbackNames = typeSerializer.FallbackNames.Select(fallback => $"{typeof(TCollection).Name}<{fallback}>")
                .ToArray();
        }

        public override string TypeName { get; }
        internal override TypeSerializer ContractCodec => _contractCodec ?? this;
        public override IReadOnlyList<string> FallbackNames { get; }

        internal override bool MatchesCollectionCodecs(TypeSerializer value, TypeSerializer? key) =>
            key == null ? ReferenceEquals(_typeSerializer, value) : _typeSerializer.MatchesCollectionCodecs(value, key);

        public override bool Equals(TCollection? value1, TCollection? value2)
        {
            return value1 == value2;
        }

        public override void WriteTo(BinaryWriter writer, TCollection collection)
        {
            WriteCollection(writer, null, collection);
        }

        public override TCollection ReadFrom(BinaryReader reader)
        {
            return ReadCollection(reader, null);
        }

        public override void WriteTo(StorageWriter writer, TCollection collection)
        {
            WriteCollection(writer.Binary, writer, collection);
        }

        private static readonly bool IsDictionary = typeof(TCollection) != typeof(ReactiveSet<T>)
            && typeof(TCollection) != typeof(ReactiveList<T>);

        private HashSet<object?>? CreateContractKeySet()
        {
            var check = IsDictionary ? _typeSerializer.ConvertsKey
                : typeof(TCollection) == typeof(ReactiveSet<T>) && !ReferenceEquals(_typeSerializer, _typeSerializer.ContractCodec);
            return check ? new HashSet<object?>(_typeSerializer.KeyComparer) : null;
        }

        private void WriteCollection(BinaryWriter binary, StorageWriter? context, TCollection collection)
        {
            binary.Write(StorageElementCount.Reserve(binary, collection.Count));
            var seen = CreateContractKeySet();
            foreach (var value in collection)
            {
                if (seen != null)
                    _typeSerializer.WriteUnique(binary, context, value, seen, IsDictionary);
                else if (context == null)
                    _typeSerializer.WriteTo(binary, value);
                else
                    _typeSerializer.WriteTo(context, value);
            }
        }

        public override TCollection ReadFrom(StorageReader reader) => ReadCollection(reader.Binary, reader);

        private TCollection ReadCollection(BinaryReader reader, StorageReader? context)
        {
            var count = StorageElementCount.Read(reader);

            var seen = CreateContractKeySet();
            if (seen != null)
                return ReadItems(count, _ => _typeSerializer.ReadUnique(reader, context, seen, IsDictionary));

            return ReadItems(count,
                _ => context == null ? _typeSerializer.ReadFrom(reader) : _typeSerializer.ReadFrom(context),
                validateSourceKeys: true);
        }

        internal override object MaterializeMigrationEntry(MigrationEntry entry, StorageSchema schema)
        {
            var table = entry.Table ?? throw new InvalidOperationException("The migrated collection has no table.");
            return ReadItems(table.Rows.Count, index =>
            {
                var row = table.Rows[index];
                return _typeSerializer.GetMigrationItem(row.Key, row.Value);
            });
        }

        private TCollection ReadItems(int count, Func<int, T> readItem, bool validateSourceKeys = false)
        {
            var result = new TCollection();
            try
            {
                for (var index = 0; index < count; index++)
                {
                    var item = readItem(index);
                    try
                    {
                        if (result is ReactiveSet<T> set)
                        {
                            if (!set.Add(item))
                                throw new StorageSetCollisionException();
                        }
                        else
                            result.Add(item);
                    }
                    catch (Exception exception)
                    {
                        MigrationCleanup.DiscardValue(_typeSerializer, item);
                        if (validateSourceKeys && exception is (StorageSetCollisionException or StorageDictionaryCollisionException))
                            throw new InvalidDataException(exception.Message, exception);
                        throw;
                    }
                }
                return result;
            }
            catch
            {
                DiscardUnpublished(result);
                throw;
            }
        }

        public override void DiscardUnpublished(TCollection collection)
        {
            try
            {
                foreach (var value in collection)
                    MigrationCleanup.DiscardValue(_typeSerializer, value);
            }
            finally
            {
                MigrationCleanup.Discard(collection);
            }
        }
    }
}