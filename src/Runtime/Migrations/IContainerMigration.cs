namespace Appegy.Storage
{
    public interface IContainerMigration
    {
        void Migrate(ContainerMigrationContext container);
    }
}