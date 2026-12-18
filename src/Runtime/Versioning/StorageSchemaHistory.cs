using System;
using System.Collections.Generic;

namespace Appegy.Storage
{
    /// <summary>Contains the supported schema revisions and their migration steps.</summary>
    public sealed class StorageSchemaHistory
    {
        private readonly IReadOnlyList<StorageSchema> _schemas;
        private readonly IReadOnlyList<IReadOnlyList<StorageSchemaOperation>> _transitions;

        /// <summary>Gets the latest schema used when saving.</summary>
        public StorageSchema Current => _schemas[_schemas.Count - 1];
        /// <summary>Gets the oldest revision accepted when opening a file.</summary>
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

        /// <summary>Gets the schema for a revision declared in this history.</summary>
        public StorageSchema GetSchema(int revision)
        {
            return _schemas[GetIndex(revision)];
        }

        /// <summary>Gets the ordered transition steps for the target revision.</summary>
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
