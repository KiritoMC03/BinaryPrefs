#nullable enable

using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

// ReSharper disable once CheckNamespace
namespace Appegy.Storage
{
    internal class ReactiveDictionary<TKey, TValue> : ReactiveCollection, IDictionary<TKey, TValue>, IReadOnlyDictionary<TKey, TValue>
    {
        private readonly Dictionary<TKey, TValue> _dictionary = new();

        protected override string ObjectName => nameof(ReactiveDictionary<TKey, TValue>);

        #region Mutable functionallity

        public TValue this[TKey key]
        {
            get
            {
                ThrowIfDisposed();
                return _dictionary[key];
            }
            set
            {
                ThrowIfDisposed();
                _dictionary[key] = value;
                SetDirty();
            }
        }

        public void Add(KeyValuePair<TKey, TValue> item)
        {
            ThrowIfDisposed();
            if (item.Key is null)
                throw new StorageDictionaryCollisionException("Null storage dictionary key.");
            Add(item.Key, item.Value);
        }

        public override void Clear()
        {
            ThrowIfDisposed();
            _dictionary.Clear();
            SetDirty();
        }

        public bool Remove(KeyValuePair<TKey, TValue> item)
        {
            ThrowIfDisposed();
            var removed = ((ICollection<KeyValuePair<TKey, TValue>>)_dictionary).Remove(item);
            if (removed)
                SetDirty();
            return removed;
        }

        public void Add(TKey key, TValue value)
        {
            ThrowIfDisposed();
            if (!_dictionary.TryAdd(key, value))
                throw new StorageDictionaryCollisionException();
            SetDirty();
        }

        public bool Remove(TKey key)
        {
            ThrowIfDisposed();
            var removed = _dictionary.Remove(key);
            if (removed)
                SetDirty();
            return removed;
        }

        #endregion

        #region Immutable functionallity

        public int Count => _dictionary.Count;

        public bool IsReadOnly => ((IDictionary<TKey, TValue>)_dictionary).IsReadOnly;

        public ICollection<TKey> Keys => _dictionary.Keys;

        public ICollection<TValue> Values => _dictionary.Values;

        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
        {
            return _dictionary.GetEnumerator();
        }

        IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => Keys;

        IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => Values;

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public bool Contains(KeyValuePair<TKey, TValue> item)
        {
            return ((ICollection<KeyValuePair<TKey, TValue>>)_dictionary).Contains(item);
        }

        public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex)
        {
            ((ICollection<KeyValuePair<TKey, TValue>>)_dictionary).CopyTo(array, arrayIndex);
        }

        public bool ContainsKey(TKey key)
        {
            return _dictionary.ContainsKey(key);
        }

#pragma warning disable CS8767
        public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
        {
            return _dictionary.TryGetValue(key, out value);
        }
#pragma warning restore CS8767

        #endregion
    }
}
