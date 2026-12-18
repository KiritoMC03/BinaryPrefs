using System;
using System.Collections.Generic;

namespace Appegy.Storage
{
    /// <summary>Accepts entries from a keyed collection adapter during serialization.</summary>
    public sealed class KeyedCollectionWriter<TKey, TValue>
    {
        private readonly StorageWriter _writer;
        private readonly TypeSerializer<TKey> _keys;
        private readonly TypeSerializer<TValue> _values;
        private readonly HashSet<TKey> _seen = new();
        private bool _closed;

        internal int Count { get; private set; }

        internal KeyedCollectionWriter(
            StorageWriter writer,
            TypeSerializer<TKey> keys,
            TypeSerializer<TValue> values
        )
        {
            _writer = writer;
            _keys = keys;
            _values = values;
        }

        /// <summary>Writes one entry with a unique key.</summary>
        public void Add(
            TKey key,
            in TValue value
        )
        {
            if (_closed)
                throw new InvalidOperationException("The section writer has already closed.");

            if (key is null)
                throw new ArgumentNullException(nameof(key));
            if (!_seen.Add(key))
                throw new StorageDictionaryCollisionException();

            StorageElementCount.Validate(Count + 1);
            StorageElementCount.Reserve(_writer.Binary, 1);
            _keys.WriteTo(_writer, key);
            _values.WriteTo(_writer, value);
            Count++;
        }

        internal void Close()
        {
            _closed = true;
        }
    }
}