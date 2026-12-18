using System;

namespace Appegy.Storage
{
    /// <summary>Provides access to storage keys during a revision step.</summary>
    public sealed class StorageMigrationContext
    {
        private readonly MigrationState _state;

        internal StorageMigrationContext(MigrationState state)
        {
            _state = state;
        }

        /// <summary>Reads a required scalar entry.</summary>
        public T Get<T>(string key)
        {
            return _state.Get(key).Scalar is { } cell
                ? MigrationTypes.Read<T>(cell)
                : throw new InvalidOperationException($"Key '{key}' does not hold a scalar value.");
        }

        /// <summary>Reads a scalar entry if the key exists.</summary>
        public bool TryGet<T>(
            string key,
            out T value
        )
        {
            if (_state.Contains(key))
            {
                value = Get<T>(key);
                return true;
            }

            value = default(T)!;
            return false;
        }

        /// <summary>Creates a scalar entry at a new key.</summary>
        public void Create<T>(
            string key,
            string contractId,
            T value
        )
        {
            _state.Set(
                key,
                contractId,
                value,
                false
            );
        }

        /// <summary>Replaces a scalar entry at an existing key.</summary>
        public void Replace<T>(
            string key,
            string contractId,
            T value,
            bool transferOwnership = false
        )
        {
            _state.Set(
                key,
                contractId,
                value,
                true,
                transferOwnership
            );
        }

        /// <summary>Checks whether a storage key exists.</summary>
        public bool Contains(string key)
        {
            return _state.Contains(key);
        }

        /// <summary>Moves an entry to a new key.</summary>
        public void Rename(
            string key,
            string target
        )
        {
            _state.Rename(key, target);
        }

        /// <summary>Removes an entry and its data.</summary>
        public void Delete(string key)
        {
            _state.Delete(key);
        }

        /// <summary>Opens a dictionary for migration.</summary>
        public MigrationTable<TKey, TValue> GetDictionary<TKey, TValue>(string key)
        {
            return new MigrationTable<TKey, TValue>(
                _state.Get(key).Table ?? throw new InvalidOperationException($"Key '{key}' has no table.")
            );
        }

        /// <summary>Opens a list for migration.</summary>
        public MigrationSequence<T> GetListOf<T>(string key)
        {
            return GetSequence<T>(key, StorageShapeKind.List);
        }

        /// <summary>Creates an empty dictionary under a new key.</summary>
        public MigrationTable<TKey, TValue> CreateDictionary<TKey, TValue>(
            string key,
            string contractId
        )
        {
            var table = _state.CreateCollection(
                key,
                contractId,
                StorageShapeKind.Dictionary,
                typeof(TValue),
                typeof(TKey)
            );
            return new MigrationTable<TKey, TValue>(table);
        }

        /// <summary>Creates an empty list under a new key.</summary>
        public MigrationSequence<T> CreateList<T>(
            string key,
            string contractId
        )
        {
            return new MigrationSequence<T>(
                _state.CreateCollection(
                    key,
                    contractId,
                    StorageShapeKind.List,
                    typeof(T),
                    null
                )
            );
        }

        /// <summary>Opens a set for migration.</summary>
        public MigrationSequence<T> GetSetOf<T>(string key)
        {
            return GetSequence<T>(key, StorageShapeKind.Set);
        }

        /// <summary>Creates an empty set under a new key.</summary>
        public MigrationSequence<T> CreateSet<T>(
            string key,
            string contractId
        )
        {
            return new MigrationSequence<T>(
                _state.CreateCollection(
                    key,
                    contractId,
                    StorageShapeKind.Set,
                    typeof(T),
                    null
                )
            );
        }

        /// <summary>Opens an existing container for migration.</summary>
        public ContainerMigrationContext GetContainer(string key)
        {
            return _state.GetContainer(_state.Get(key));
        }

        private MigrationSequence<T> GetSequence<T>(
            string key,
            StorageShapeKind kind
        )
        {
            var table = _state.Get(key).Table;
            if (table == null || table.Shape.Kind != kind)
                throw new InvalidOperationException($"Key '{key}' does not hold a '{kind}'.");
            return new MigrationSequence<T>(table);
        }
    }
}