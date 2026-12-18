namespace Appegy.Storage
{
    /// <summary>Defines a migration that can change multiple sections of a container.</summary>
    public interface IContainerMigration
    {
        /// <summary>Applies the changes to one stored container.</summary>
        void Migrate(ContainerMigrationContext container);
    }
}