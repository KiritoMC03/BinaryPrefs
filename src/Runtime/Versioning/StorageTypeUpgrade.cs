namespace Appegy.Storage
{
    public sealed class StorageTypeUpgrade<TFrom, TTo> : StorageSchemaOperation
    {
        public ITypeMigration<TFrom, TTo> Migration { get; }
        internal override bool IsTypeMigration => true;
        internal override object? MigrateValue(object? value) => Migrate((TFrom)value!);

        internal StorageTypeUpgrade(
            StorageContract previous,
            StorageContract next,
            ITypeMigration<TFrom, TTo> migration
        ) : base(previous, next)
        {
            Migration = migration;
        }
        public TTo Migrate(in TFrom value)
        {
            return Migration.Migrate(in value);
        }
    }
}