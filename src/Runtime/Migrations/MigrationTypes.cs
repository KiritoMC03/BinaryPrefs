using System;

namespace Appegy.Storage
{
    internal static class MigrationTypes
    {
        public static void Require<T>(StorageContract? contract)
        {
            if (contract?.ValueType != typeof(T))
                throw new InvalidOperationException($"Expected '{typeof(T)}' for contract '{contract?.Id}'.");
        }

        public static T Read<T>(MigrationCell cell)
        {
            Require<T>(cell.Contract);
            return (T)cell.Value!;
        }
    }
}