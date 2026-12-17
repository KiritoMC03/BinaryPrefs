namespace Appegy.Storage
{
    internal sealed class StorageMigrationStep : StorageSchemaOperation
    {
        public IStorageMigration Migration { get; }

        public StorageMigrationStep(IStorageMigration migration) : base(null, null)
        {
            Migration = migration;
        }
    }
}