using System;
using System.Collections.Generic;
using System.IO;

namespace Appegy.Storage
{
    internal sealed class MigrationSection : IDisposable
    {
        private HashSet<object?>? _index;

        public StorageShape Shape { get; }
        public StorageContract ValueContract { get; private set; }
        public StorageContract? KeyContract { get; private set; }
        private List<(MigrationCell? Key, MigrationCell Value)>? _rows = new();
        public List<(MigrationCell? Key, MigrationCell Value)> Rows =>
            _rows ?? throw new ObjectDisposedException(nameof(MigrationSection));

        public MigrationSection(
            StorageShape shape,
            StorageContract value,
            StorageContract? key
        )
        {
            Shape = shape;
            ValueContract = value;
            KeyContract = key;
            _index = CreateIndex();
        }

        public void Dispose()
        {
            var rows = _rows;
            if (rows == null)
                return;
            _rows = null;
            for (var i = rows.Count - 1; i >= 0; i--)
            {
                var row = rows[i];
                MigrationCleanup.Discard(row.Value);
                if (row.Key != null)
                    MigrationCleanup.Discard(row.Key);
            }
            rows.Clear();
            _index?.Clear();
        }

        public void Add(
            object? key,
            object? value
        )
        {
            StorageElementCount.Validate(Rows.Count + 1);
            Index(key, value);
            Rows.Add(
                (KeyContract is { } contract
                    ? new MigrationCell(contract, key)
                    : null, new MigrationCell(ValueContract, value))
            );
        }

        public bool Remove(object? key)
        {
            var rows = Rows;
            if (KeyContract == null || _index == null || !_index.Remove(key))
                return false;

            var comparer = _index.Comparer;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (!comparer.Equals(row.Key?.Value, key))
                    continue;

                rows.RemoveAt(i);
                MigrationCleanup.Discard(row.Value);
                if (row.Key != null)
                    MigrationCleanup.Discard(row.Key);
                return true;
            }

            throw new InvalidOperationException($"Inconsistent row index for section '{Shape.QualifiedId}'.");
        }

        public void Read(StorageReader reader)
        {
            var count = Shape.Kind == StorageShapeKind.Value
                ? 1
                : StorageElementCount.Read(reader.Binary);

            for (var i = 0; i < count; i++)
            {
                var key = KeyContract?.Serializer.ReadMigrationValue(reader);
                object? value = null;
                var hasValue = false;
                try
                {
                    value = ValueContract.Serializer.ReadMigrationValue(reader);
                    hasValue = true;
                    Add(key, value);
                }
                catch
                {
                    if (hasValue)
                        MigrationCleanup.DiscardValue(ValueContract.Serializer, value);
                    if (KeyContract is { } contract)
                        MigrationCleanup.DiscardValue(contract.Serializer, key);
                    throw;
                }
            }
        }

        public void Upgrade(StorageSchemaOperation step)
        {
            if (!ReferenceEquals(KeyContract, step.Previous) && !ReferenceEquals(ValueContract, step.Previous))
                return;

            foreach (var row in Rows)
            {
                row.Key?.Upgrade(step);
                row.Value.Upgrade(step);
            }

            if (ReferenceEquals(KeyContract, step.Previous))
                KeyContract = step.Next;
            if (ReferenceEquals(ValueContract, step.Previous))
                ValueContract = step.Next ?? throw new InvalidOperationException("Missing upgrade target.");

            _index = CreateIndex();
            foreach (var row in Rows)
                Index(row.Key?.Value, row.Value.Value);
        }

        private void Index(
            object? key,
            object? value
        )
        {
            if (KeyContract != null && key == null)
                throw new InvalidDataException($"Null key in section '{Shape.QualifiedId}'.");
            if (_index != null
             && !_index.Add(
                    KeyContract != null
                        ? key
                        : value
                ))
                throw new InvalidDataException($"Duplicate key or element in section '{Shape.QualifiedId}'.");
        }

        private HashSet<object?>? CreateIndex()
        {
            var codec = (KeyContract
                      ?? (Shape.Kind == StorageShapeKind.Set
                             ? ValueContract
                             : null))?.Serializer;
            return codec == null
                ? null
                : new HashSet<object?>(codec.MigrationComparer);
        }
    }
}