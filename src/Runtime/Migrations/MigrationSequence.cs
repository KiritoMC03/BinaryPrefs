using System;
using System.Collections;
using System.Collections.Generic;

namespace Appegy.Storage
{
    /// <summary>Provides access to elements while migrating a list, set, or container section.</summary>
    public sealed class MigrationSequence<T> : IEnumerable<T>
    {
        private readonly MigrationSection _section;

        public int Count => _section.Rows.Count;

        internal MigrationSequence(MigrationSection section)
        {
            if (section.Shape.Kind is not (StorageShapeKind.List or StorageShapeKind.Set))
                throw new InvalidOperationException($"Section '{section.Shape.Id}' is not a sequence.");
            MigrationTypes.Require<T>(section.ValueContract);
            _section = section;
        }

        /// <summary>Adds an element to the sequence.</summary>
        public void Add(T value)
        {
            MigrationTypes.Require<T>(_section.ValueContract);
            _section.Add(null, value);
        }

        public IEnumerator<T> GetEnumerator()
        {
            foreach (var row in _section.Rows)
                yield return MigrationTypes.Read<T>(row.Value);
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}