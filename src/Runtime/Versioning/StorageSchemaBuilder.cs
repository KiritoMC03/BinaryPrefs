using System;
using System.Collections.Generic;

namespace Appegy.Storage
{
    /// <summary>Defines the initial schema and its revision history.</summary>
    public sealed class StorageSchemaBuilder
    {
        private readonly string _id;
        private readonly List<Action<StorageSchemaRevisionBuilder>> _revisions = new();
        private readonly Dictionary<int, string> _revisionIdentities = new();
        private int _minimumRevision = 1;

        /// <summary>Starts a history with a stable schema ID and a revision-one configuration.</summary>
        public StorageSchemaBuilder(
            string id,
            Action<StorageSchemaRevisionBuilder> configure
        )
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Expected a schema ID.", nameof(id));

            _id = id;
            _revisions.Add(configure ?? throw new ArgumentNullException(nameof(configure)));
        }

        /// <summary>Sets the oldest revision that can be opened.</summary>
        public StorageSchemaBuilder MinimumSupportedRevision(int revision)
        {
            if (revision < 1)
                throw new ArgumentOutOfRangeException(nameof(revision));

            _minimumRevision = revision;
            return this;
        }

        /// <summary>Adds the next consecutive revision and its ordered changes.</summary>
        public StorageSchemaBuilder UpgradeSchema(
            int revision,
            Action<StorageSchemaRevisionBuilder> configure
        )
        {
            if (revision != _revisions.Count + 1)
                throw new ArgumentOutOfRangeException(
                    nameof(revision),
                    "Expected the next consecutive schema revision."
                );

            _revisions.Add(configure ?? throw new ArgumentNullException(nameof(configure)));
            return this;
        }

        /// <summary>Distinguishes a revision from one with the same number in another history.</summary>
        public StorageSchemaBuilder WithRevisionIdentity(int revision, string identity)
        {
            if (revision < 1 || revision > _revisions.Count)
                throw new ArgumentOutOfRangeException(nameof(revision));
            if (string.IsNullOrWhiteSpace(identity))
                throw new ArgumentException("Expected a revision identity.", nameof(identity));

            if (!_revisionIdentities.TryAdd(revision, identity))
                throw new InvalidOperationException($"Schema revision {revision} already has an identity.");

            return this;
        }

        /// <summary>Validates the registrations and returns the schema history.</summary>
        public StorageSchemaHistory Build()
        {
            if (_minimumRevision > _revisions.Count)
                throw new InvalidOperationException("The minimum supported revision exceeds the latest revision.");

            var schemas = new List<StorageSchema>(_revisions.Count);
            var transitions = new List<IReadOnlyList<StorageSchemaOperation>>(_revisions.Count);
            var contracts = new Dictionary<string, StorageContract>(StringComparer.Ordinal);
            var usedIds = new HashSet<string>(StringComparer.Ordinal);
            var shapes = new Dictionary<string, StorageShape>(StringComparer.Ordinal);
            for (var index = 0; index < _revisions.Count; index++)
            {
                var operations = new List<StorageSchemaOperation>();
                var builder = new StorageSchemaRevisionBuilder();
                _revisions[index](builder);
                try
                {
                    builder.Apply(
                        contracts,
                        usedIds,
                        shapes,
                        operations
                    );
                    if (index == 0 && operations.Exists(step => step.IsTypeMigration || step is StorageMigrationStep or ContainerMigrationStep))
                        throw new InvalidOperationException("Migrations require an earlier revision. Register them in UpgradeSchema.");

                    schemas.Add(
                        new StorageSchema(
                            _id,
                            index + 1,
                            contracts,
                            shapes,
                            _revisionIdentities.TryGetValue(index + 1, out var identity) ? identity : string.Empty
                        )
                    );
                    transitions.Add(operations.AsReadOnly());
                }
                catch (InvalidOperationException exception)
                {
                    throw new InvalidOperationException(
                        $"Invalid schema '{_id}' revision {index + 1}: {exception.Message}",
                        exception
                    );
                }
            }

            return new StorageSchemaHistory(schemas.AsReadOnly(), transitions.AsReadOnly(), _minimumRevision);
        }
    }
}
