using System.Collections;
using System.Collections.Generic;

namespace Appegy.Storage
{
    public sealed class MigrationTable<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>>
    {
        private readonly MigrationSection _section;

        public int Count => _section.Rows.Count;

        internal MigrationTable(MigrationSection section)
        {
            MigrationTypes.Require<TKey>(section.KeyContract);
            MigrationTypes.Require<TValue>(section.ValueContract);
            _section = section;
        }

        public void Add(
            TKey key,
            TValue value
        )
        {
            MigrationTypes.Require<TKey>(_section.KeyContract);
            MigrationTypes.Require<TValue>(_section.ValueContract);
            _section.Add(key, value);
        }

        public bool Remove(TKey key)
        {
            MigrationTypes.Require<TKey>(_section.KeyContract);
            return _section.Remove(key);
        }

        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
        {
            foreach (var row in _section.Rows)
                yield return new KeyValuePair<TKey, TValue>(
                    (TKey)row.Key!.Value!,
                    MigrationTypes.Read<TValue>(row.Value)
                );
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}