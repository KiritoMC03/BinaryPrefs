using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Appegy.Storage
{
    internal sealed class MigrationState : IDisposable
    {
        private readonly Dictionary<string, MigrationEntry> _entries = new(StringComparer.Ordinal);
        private readonly Dictionary<string, StorageContract> _contracts;
        private readonly Dictionary<string, StorageShape> _shapes;

        public IEnumerable<KeyValuePair<string, MigrationEntry>> Entries => _entries;

        public MigrationState(StorageSchema schema)
        {
            _contracts = schema.Contracts.ToDictionary(contract => contract.Id, StringComparer.Ordinal);
            _shapes = schema.Shapes.ToDictionary(shape => shape.QualifiedId, StringComparer.Ordinal);
        }

        public void Dispose()
        {
            foreach (var entry in _entries.Values.Reverse())
                MigrationCleanup.Discard(entry);
            _entries.Clear();
        }

        public bool Contains(string key)
        {
            return _entries.ContainsKey(key);
        }

        public MigrationEntry Get(string key)
        {
            return _entries[key];
        }

        public ContainerMigrationContext GetContainer(MigrationEntry entry)
        {
            var data = entry.Container ?? throw new InvalidOperationException($"Contract '{entry.Id}' is not a container.");
            return new ContainerMigrationContext(data, id => CreateSection(_shapes[StorageShape.Qualify(id, entry.Id)]));
        }

        public void Add(
            string key,
            MigrationEntry entry
        )
        {
            _entries.Add(key, entry);
        }

        public void Set<T>(
            string key,
            string contractId,
            T value,
            bool replace,
            bool transferOwnership = false
        )
        {
            if (replace != _entries.ContainsKey(key))
                throw new InvalidOperationException($"Unexpected presence of key '{key}'.");
            if (_shapes.ContainsKey(contractId))
                throw new InvalidOperationException($"Contract '{contractId}' has a container shape.");

            var contract = _contracts[contractId];
            MigrationTypes.Require<T>(contract);
            if (replace && _entries[key].Scalar is { } current && ReferenceEquals(current.Contract, contract))
            {
                current.Replace(value, transferOwnership);
                return;
            }

            if (transferOwnership)
                throw new InvalidOperationException("Ownership transfer requires the same scalar contract.");
            var entry = new MigrationEntry(contractId, new MigrationCell(contract, value));
            if (replace)
            {
                var old = _entries[key];
                _entries[key] = entry;
                MigrationCleanup.Discard(old);
            }
            else
            {
                Add(key, entry);
            }
        }

        public void Delete(string key)
        {
            if (!_entries.Remove(key, out var entry))
                throw new KeyNotFoundException(key);
            MigrationCleanup.Discard(entry);
        }

        public void Rename(
            string key,
            string target
        )
        {
            var entry = Get(key);
            _entries.Add(target, entry);
            _entries.Remove(key);
        }

        public MigrationSection CreateCollection(
            string key,
            string contractId,
            StorageShapeKind kind,
            Type valueType,
            Type? keyType
        )
        {
            var shape = _shapes[contractId];
            if (!_contracts.ContainsKey(contractId) || shape.Kind != kind)
                throw new InvalidOperationException($"Contract '{contractId}' is not a registered '{kind}'.");

            var section = CreateSection(shape);
            if (section.ValueContract.ValueType != valueType || section.KeyContract?.ValueType != keyType)
                throw new InvalidOperationException($"Collection '{contractId}' has incompatible element types.");
            Add(key, new MigrationEntry(contractId, table: section));
            return section;
        }

        public void Apply(StorageSchemaOperation step)
        {
            switch (step)
            {
                case StorageMigrationStep storage:
                    storage.Migration.Migrate(new StorageMigrationContext(this));
                    return;
                case ContainerMigrationStep container:
                    foreach (var entry in _entries.Values)
                        if (entry.Id == container.Id && entry.Container != null)
                            container.Migration.Migrate(GetContainer(entry));
                    return;
                case StorageShapeChange shape:
                    ApplyShape(shape);
                    return;
            }

            if (step.IsTypeMigration)
                foreach (var entry in _entries.Values)
                {
                    entry.Scalar?.Upgrade(step);
                    entry.Table?.Upgrade(step);
                    if (entry.Container is { } data)
                    {
                        data.Header.Upgrade(step);
                        foreach (var section in data.Sections.Values)
                            section.Upgrade(step);
                    }
                }

            if (step.Next is { } next)
                _contracts[next.Id] = next;
            else if (step.Previous is { } previous)
                _contracts.Remove(previous.Id);
        }

        public void Validate(StorageSchema schema)
        {
            StorageFormat.ValidateCounts(_entries.Count, _contracts.Count);
            var budget = new StorageElementCount();
            foreach (var pair in _entries)
            {
                StorageFormat.ValidateMetadataString(pair.Key);
                var entry = pair.Value;
                if (!schema.TryGetContract(entry.Id, out var contract) || contract == null)
                    throw new InvalidDataException($"Key '{pair.Key}' references removed contract '{entry.Id}'.");
                if (entry.Scalar is { } cell && !ReferenceEquals(cell.Contract, contract))
                    throw new InvalidDataException($"Key '{pair.Key}' has an outdated value.");
                if (entry.Table is { } table)
                    ValidateSection(schema.GetShape(entry.Id), table, budget);
                if (entry.Container is not { } container)
                    continue;

                var root = schema.GetShape(entry.Id);
                if (!ReferenceEquals(container.Header.Contract, schema.GetContract(root.ValueContractId)))
                    throw new InvalidDataException($"Container '{pair.Key}' has an outdated header.");

                foreach (var shape in schema.GetSections(entry.Id))
                    if (container.Sections.TryGetValue(shape.Id, out var section))
                    {
                        if (!shape.Required && shape.Kind == StorageShapeKind.Value && section.Rows.Count == 0)
                        {
                            container.Sections.Remove(shape.Id);
                            section.Dispose();
                        }
                        else
                            ValidateSection(shape, section, budget);
                    }
                    else if (shape.Required)
                    {
                        throw new InvalidDataException($"Container '{pair.Key}' is missing section '{shape.Id}'.");
                    }

                foreach (var id in container.Sections.Keys)
                    schema.GetShape(id, entry.Id);
            }
        }

        private MigrationSection CreateSection(StorageShape shape)
        {
            return new MigrationSection(
                shape,
                _contracts[shape.ValueContractId],
                shape.KeyContractId is { } key
                    ? _contracts[key]
                    : null
            );
        }

        private void ApplyShape(StorageShapeChange change)
        {
            var shape = change.Shape;
            if (change.Added)
                _shapes.Add(shape.QualifiedId, shape);
            else
                _shapes.Remove(shape.QualifiedId);

            if (shape.ContainerId == null)
                return;

            foreach (var entry in _entries.Values)
            {
                if (entry.Id != shape.ContainerId || entry.Container is not { } data)
                    continue;
                if (change.Added)
                    data.Sections.Add(shape.Id, CreateSection(shape));
                else if (data.Sections.Remove(shape.Id, out var section))
                    section.Dispose();
            }
        }

        private void ValidateSection(
            StorageShape shape,
            MigrationSection section,
            StorageElementCount budget
        )
        {
            if (shape.Kind != StorageShapeKind.Value)
                budget.Reserve(section.Rows.Count);
            if (shape.Kind != section.Shape.Kind
             || !ReferenceEquals(section.ValueContract, _contracts[shape.ValueContractId])
             || !ReferenceEquals(
                    section.KeyContract,
                    shape.KeyContractId is { } key
                        ? _contracts[key]
                        : null
                ))
                throw new InvalidDataException($"Section '{shape.QualifiedId}' has outdated contracts.");
            if (shape.Kind == StorageShapeKind.Value && section.Rows.Count != 1)
                throw new InvalidDataException($"Section '{shape.QualifiedId}' needs exactly one value.");
        }
    }
}