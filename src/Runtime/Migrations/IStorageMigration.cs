namespace Appegy.Storage
{
    public interface IStorageMigration
    {
        void Migrate(StorageMigrationContext storage);
    }
}