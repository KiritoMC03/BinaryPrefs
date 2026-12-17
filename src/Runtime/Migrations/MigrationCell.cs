using System;

namespace Appegy.Storage
{
    internal sealed class MigrationCell : IDisposable
    {
        private bool _ownsValue = true;

        public StorageContract Contract { get; private set; }
        public object? Value { get; private set; }

        public MigrationCell(
            StorageContract contract,
            object? value
        )
        {
            Contract = contract;
            Value = value;
        }

        public void Dispose()
        {
            if (!_ownsValue)
                return;
            _ownsValue = false;
            Contract.Serializer.DiscardMigrationValue(Value);
        }

        public void Replace(object? value, bool transferOwnership)
        {
            var previous = Value;
            Value = value;
            if (!transferOwnership && !ReferenceEquals(previous, value))
                MigrationCleanup.DiscardValue(Contract.Serializer, previous);
        }

        public void Upgrade(StorageSchemaOperation step)
        {
            if (ReferenceEquals(Contract, step.Previous))
            {
                var previous = Value;
                var previousContract = Contract;
                Value = step.MigrateValue(previous);
                Contract = step.Next ?? throw new InvalidOperationException("Missing upgrade target.");
                if (!step.TransferOwnership && !ReferenceEquals(previous, Value))
                    MigrationCleanup.DiscardValue(previousContract.Serializer, previous);
            }
        }

        public object? Transfer(TypeSerializer codec)
        {
            ReleaseOwnership();
            return codec.BindMigrationValue(Value);
        }

        public void ReleaseOwnership()
        {
            _ownsValue = false;
        }
    }
}