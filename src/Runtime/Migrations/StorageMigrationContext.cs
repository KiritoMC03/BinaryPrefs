using System;

namespace Appegy.Storage
{
    public sealed class StorageMigrationContext
    {
        private readonly MigrationState _state;

        internal StorageMigrationContext(MigrationState state)
        {
            _state = state;
        }

        public T Get<T>(string key)
        {
            return _state.Get(key).Scalar is { } cell
                ? MigrationTypes.Read<T>(cell)
                : throw new InvalidOperationException($"Key '{key}' does not hold a scalar value.");
        }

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

        public bool Contains(string key)
        {
            return _state.Contains(key);
        }

        public void Rename(
            string key,
            string target
        )
        {
            _state.Rename(key, target);
        }

        public void Delete(string key)
        {
            _state.Delete(key);
        }

        public MigrationTable<TKey, TValue> GetDictionary<TKey, TValue>(string key)
        {
            return new MigrationTable<TKey, TValue>(
                _state.Get(key).Table ?? throw new InvalidOperationException($"Key '{key}' has no table.")
            );
        }

        public MigrationSequence<T> GetListOf<T>(string key)
        {
            return GetSequence<T>(key, StorageShapeKind.List);
        }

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

        public MigrationSequence<T> GetSetOf<T>(string key)
        {
            return GetSequence<T>(key, StorageShapeKind.Set);
        }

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