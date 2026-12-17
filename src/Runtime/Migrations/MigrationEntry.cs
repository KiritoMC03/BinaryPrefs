using System;

namespace Appegy.Storage
{
    internal sealed class MigrationEntry : IDisposable
    {
        public string Id { get; }
        public MigrationCell? Scalar { get; }
        public MigrationSection? Table { get; }
        public MigrationContainerData? Container { get; }

        public MigrationEntry(
            string id,
            MigrationCell? scalar = null,
            MigrationSection? table = null,
            MigrationContainerData? container = null
        )
        {
            Id = id;
            Scalar = scalar;
            Table = table;
            Container = container;
        }

        public void Dispose()
        {
            if (Scalar != null)
                Scalar.Dispose();
            Table?.Dispose();
            Container?.Dispose();
        }
    }
}