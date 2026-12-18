namespace Appegy.Storage
{
    /// <summary>Converts one value from its previous contract to the next version.</summary>
    public interface ITypeMigration<TFrom, TTo>
    {
        /// <summary>Returns the upgraded value for the supplied historical value.</summary>
        TTo Migrate(in TFrom previous);
    }
}