using System;

namespace Appegy.Storage
{
    public class StorageSchemaOperation
    {
        internal bool TransferOwnership { get; set; }
        internal virtual bool IsTypeMigration => false;
        public StorageContract? Previous { get; }
        public StorageContract? Next { get; }

        internal StorageSchemaOperation(
            StorageContract? previous,
            StorageContract? next
        )
        {
            Previous = previous;
            Next = next;
        }

        internal virtual object? MigrateValue(object? value)
        {
            throw new NotSupportedException();
        }
    }
}