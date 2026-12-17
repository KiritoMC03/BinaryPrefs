using System;
using System.Collections.Generic;

namespace Appegy.Storage
{
    internal sealed class MigrationContainerData : IDisposable
    {
        private readonly MigrationCell _header;
        private Dictionary<string, MigrationSection>? _sections = new(StringComparer.Ordinal);

        public MigrationCell Header => _sections != null ? _header : throw new ObjectDisposedException(nameof(MigrationContainerData));
        public Dictionary<string, MigrationSection> Sections =>
            _sections ?? throw new ObjectDisposedException(nameof(MigrationContainerData));

        public MigrationContainerData(MigrationCell header)
        {
            _header = header;
        }

        public void Dispose()
        {
            var sections = _sections;
            if (sections == null)
                return;
            _sections = null;
            foreach (var section in sections.Values)
                section.Dispose();
            MigrationCleanup.Discard(_header);
        }
    }
}