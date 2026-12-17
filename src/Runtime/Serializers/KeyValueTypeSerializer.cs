#nullable enable

using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Appegy.Storage.Serializers
{
    public class KeyValueTypeSerializer<TKey, TValue> : TypeSerializer<KeyValuePair<TKey, TValue>>
    {
        private readonly TypeSerializer<TKey> _keySerializer;
        private readonly TypeSerializer<TValue> _valueSerializer;

        public KeyValueTypeSerializer(TypeSerializer<TKey> keySerializer, TypeSerializer<TValue> valueSerializer)
        {
            _keySerializer = keySerializer;
            _valueSerializer = valueSerializer;
            TypeName = $"{_keySerializer.TypeName}:{_valueSerializer.TypeName}";
            FallbackNames = new[] { $"{typeof(TKey).Name}:{typeof(TValue).Name}" }
                .Concat(
                    from key in keySerializer.FallbackNames.Prepend(keySerializer.TypeName)
                    from value in valueSerializer.FallbackNames.Prepend(valueSerializer.TypeName)
                    let name = $"{key}:{value}"
                    where name != TypeName
                    select name)
                .Distinct()
                .ToArray();
        }

        public override string TypeName { get; }
        public override IReadOnlyList<string> FallbackNames { get; }

        internal override bool MatchesCollectionCodecs(TypeSerializer value, TypeSerializer? key) =>
            ReferenceEquals(_keySerializer, key) && ReferenceEquals(_valueSerializer, value);

        internal override bool ConvertsKey => _keySerializer.ConvertsKey;
        internal override IEqualityComparer<object?> KeyComparer => _keySerializer.ContractCodec.MigrationComparer;

        internal override void WriteUnique(BinaryWriter binary, StorageWriter? context, KeyValuePair<TKey, TValue> value, HashSet<object?> seen, bool dictionary)
        {
            if (!dictionary)
            {
                base.WriteUnique(binary, context, value, seen, false);
                return;
            }
            _keySerializer.WriteUnique(binary, context, value.Key, seen, false);
            if (seen.Contains(null))
                throw new InvalidDataException("Null storage dictionary key after conversion.");
            if (context == null)
                _valueSerializer.WriteTo(binary, value.Value);
            else
                _valueSerializer.WriteTo(context, value.Value);
        }

        internal override KeyValuePair<TKey, TValue> GetMigrationItem(MigrationCell? key, MigrationCell value)
        {
            if (key == null)
                return base.GetMigrationItem(null, value);
            var actualKey = (TKey)key.Transfer(_keySerializer)!;
            try
            {
                return new KeyValuePair<TKey, TValue>(actualKey, (TValue)value.Transfer(_valueSerializer)!);
            }
            catch
            {
                MigrationCleanup.DiscardValue(_keySerializer, actualKey);
                throw;
            }
        }

        public override bool Equals(KeyValuePair<TKey, TValue> value1, KeyValuePair<TKey, TValue> value2)
        {
            return _keySerializer.Equals(value1.Key, value2.Key) && _valueSerializer.Equals(value1.Value, value2.Value);
        }

        public override void WriteTo(BinaryWriter writer, KeyValuePair<TKey, TValue> value)
        {
            _keySerializer.WriteTo(writer, value.Key);
            _valueSerializer.WriteTo(writer, value.Value);
        }

        public override KeyValuePair<TKey, TValue> ReadFrom(BinaryReader reader)
        {
            return ReadPair(reader, null);
        }

        public override void WriteTo(StorageWriter writer, KeyValuePair<TKey, TValue> value)
        {
            _keySerializer.WriteTo(writer, value.Key);
            _valueSerializer.WriteTo(writer, value.Value);
        }

        public override KeyValuePair<TKey, TValue> ReadFrom(StorageReader reader) => ReadPair(reader.Binary, reader);

        internal override KeyValuePair<TKey, TValue> ReadUnique(
            BinaryReader binary, StorageReader? context, HashSet<object?> seen, bool dictionary) =>
            dictionary ? ReadPair(binary, context, seen) : base.ReadUnique(binary, context, seen, false);

        private KeyValuePair<TKey, TValue> ReadPair(BinaryReader reader, StorageReader? context, HashSet<object?>? seen = null)
        {
            var key = seen != null
                ? _keySerializer.ReadUnique(reader, context, seen, true)
                : context == null ? _keySerializer.ReadFrom(reader) : _keySerializer.ReadFrom(context);
            try
            {
                var value = context == null ? _valueSerializer.ReadFrom(reader) : _valueSerializer.ReadFrom(context);
                return new KeyValuePair<TKey, TValue>(key, value);
            }
            catch
            {
                MigrationCleanup.DiscardValue(_keySerializer, key);
                throw;
            }
        }

        public override void DiscardUnpublished(KeyValuePair<TKey, TValue> value)
        {
            MigrationCleanup.DiscardValue(_valueSerializer, value.Value);
            MigrationCleanup.DiscardValue(_keySerializer, value.Key);
        }
    }
}