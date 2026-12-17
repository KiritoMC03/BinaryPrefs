namespace Appegy.Storage
{
    internal sealed class ContainerMigrationStep : StorageSchemaOperation
    {
        public string Id { get; }
        public IContainerMigration Migration { get; }

        public ContainerMigrationStep(
            string id,
            IContainerMigration migration
        ) : base(null, null)
        {
            Id = id;
            Migration = migration;
        }
    }
}