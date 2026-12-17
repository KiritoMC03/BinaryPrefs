using System;

namespace Appegy.Storage
{
    public sealed class ContainerMigrationContext
    {
        private readonly MigrationContainerData _container;
        private readonly Func<string, MigrationSection> _createSection;

        internal ContainerMigrationContext(MigrationContainerData container, Func<string, MigrationSection> createSection)
        {
            _container = container;
            _createSection = createSection;
        }

        public void EnsureSection(string id)
        {
            if (!_container.Sections.ContainsKey(id))
                _container.Sections.Add(id, _createSection(id));
        }

        public T GetHeader<T>()
        {
            return MigrationTypes.Read<T>(_container.Header);
        }

        public void SetHeader<T>(T value, bool transferOwnership = false)
        {
            MigrationTypes.Require<T>(_container.Header.Contract);
            _container.Header.Replace(value, transferOwnership);
        }

        public bool ContainsSection(string id)
        {
            return _container.Sections.ContainsKey(id);
        }

        public MigrationTable<TKey, TValue> GetTable<TKey, TValue>(string id)
        {
            return new MigrationTable<TKey, TValue>(_container.Sections[id]);
        }

        public MigrationSequence<T> GetSequence<T>(string id)
        {
            return new MigrationSequence<T>(_container.Sections[id]);
        }

        public T GetValue<T>(string id)
        {
            var section = GetValueSection(id);
            if (section.Rows.Count == 0)
                throw new InvalidOperationException($"Section '{id}' has no value.");

            return MigrationTypes.Read<T>(section.Rows[0].Value);
        }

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