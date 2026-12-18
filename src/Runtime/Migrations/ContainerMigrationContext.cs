using System;

namespace Appegy.Storage
{
    /// <summary>Provides access to the header and sections of one container during migration.</summary>
    public sealed class ContainerMigrationContext
    {
        private readonly MigrationContainerData _container;
        private readonly Func<string, MigrationSection> _createSection;

        internal ContainerMigrationContext(MigrationContainerData container, Func<string, MigrationSection> createSection)
        {
            _container = container;
            _createSection = createSection;
        }

        /// <summary>Creates an empty declared collection section if it is absent.</summary>
        public void EnsureSection(string id)
        {
            if (!_container.Sections.ContainsKey(id))
                _container.Sections.Add(id, _createSection(id));
        }

        /// <summary>Reads the current header value.</summary>
        public T GetHeader<T>()
        {
            return MigrationTypes.Read<T>(_container.Header);
        }

        /// <summary>Replaces the current header value.</summary>
        public void SetHeader<T>(T value, bool transferOwnership = false)
        {
            MigrationTypes.Require<T>(_container.Header.Contract);
            _container.Header.Replace(value, transferOwnership);
        }

        /// <summary>Checks whether a section is present in this container.</summary>
        public bool ContainsSection(string id)
        {
            return _container.Sections.ContainsKey(id);
        }

        /// <summary>Opens a keyed section for migration.</summary>
        public MigrationTable<TKey, TValue> GetTable<TKey, TValue>(string id)
        {
            return new MigrationTable<TKey, TValue>(_container.Sections[id]);
        }

        /// <summary>Opens an ordered section for migration.</summary>
        public MigrationSequence<T> GetSequence<T>(string id)
        {
            return new MigrationSequence<T>(_container.Sections[id]);
        }

        /// <summary>Reads a required scalar section.</summary>
        public T GetValue<T>(string id)
        {
            var section = GetValueSection(id);
            if (section.Rows.Count == 0)
                throw new InvalidOperationException($"Section '{id}' has no value.");

            return MigrationTypes.Read<T>(section.Rows[0].Value);
        }

        /// <summary>Creates or replaces a scalar section.</summary>
        public void SetValue<T>(
            string id,
            T value,
            bool transferOwnership = false
        )
        {
            var exists = _container.Sections.TryGetValue(id, out var section);
            section ??= _createSection(id);
            if (section.Shape.Kind != StorageShapeKind.Value)
                throw new InvalidOperationException($"Section '{id}' is not a scalar value.");

            MigrationTypes.Require<T>(section.ValueContract);
            if (section.Rows.Count == 0)
                section.Add(null, value);
            else
                section.Rows[0].Value.Replace(value, transferOwnership);
            if (!exists)
                _container.Sections.Add(id, section);
        }

        private MigrationSection GetValueSection(string id)
        {
            var section = _container.Sections[id];
            if (section.Shape.Kind != StorageShapeKind.Value)
                throw new InvalidOperationException($"Section '{id}' is not a scalar value.");

            return section;
        }
    }
}