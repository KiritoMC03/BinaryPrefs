namespace Appegy.Storage
{
    /// <summary>Defines a migration that can change multiple storage entries.</summary>
    public interface IStorageMigration
    {
        /// <summary>Applies the changes to the storage at the current revision step.</summary>
        void Migrate(StorageMigrationContext storage);
    }
}