using System;
using System.Collections.Generic;

namespace Appegy.Storage
{
    public sealed class StorageSchemaHistory
    {
        private readonly IReadOnlyList<StorageSchema> _schemas;
        private readonly IReadOnlyList<IReadOnlyList<StorageSchemaOperation>> _transitions;

        public StorageSchema Current => _schemas[_schemas.Count - 1];
        public int MinimumSupportedRevision { get; }

        internal StorageSchemaHistory(
            IReadOnlyList<StorageSchema> schemas,
            IReadOnlyList<IReadOnlyList<StorageSchemaOperation>> transitions,
            int minimumSupportedRevision
        )
        {
            _schemas = schemas;
            _transitions = transitions;
            MinimumSupportedRevision = minimumSupportedRevision;
        }

        public StorageSchema GetSchema(int revision)
        {
            return _schemas[GetIndex(revision)];
        }

        public IReadOnlyList<StorageSchemaOperation> GetOperations(int targetRevision)
        {
            return _transitions[GetIndex(targetRevision)];
        }

        private int GetIndex(int revision)
        {
            if (revision < 1 || revision > _schemas.Count)
                throw new ArgumentOutOfRangeException(nameof(revision));

            return revision - 1;
        }
    }
}