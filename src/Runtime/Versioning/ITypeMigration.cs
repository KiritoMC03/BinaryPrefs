namespace Appegy.Storage
{
    public interface ITypeMigration<TFrom, TTo>
    {
        TTo Migrate(in TFrom previous);
    }
}