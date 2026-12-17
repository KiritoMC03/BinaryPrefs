using System;
using System.Collections.Generic;
using System.IO;

namespace Appegy.Storage
{
    internal sealed class StorageBindingException : Exception
    {
        public StorageBindingException(Exception cause) : base(cause.Message, cause) { }
    }

    internal sealed class BoundTypeSerializer<TContract, TRuntime> : TypeSerializer<TRuntime>
    {
        private readonly TypeSerializer<TContract> _codec;
        private readonly Func<TContract, TRuntime> _fromContract;
        private readonly Func<TRuntime, TContract> _toContract;
        private readonly IEqualityComparer<TRuntime> _comparer;
        private readonly Action<TRuntime>? _discard;

        public override string TypeName => _codec.TypeName;
        public override IReadOnlyList<string> FallbackNames => _codec.FallbackNames;
        internal override TypeSerializer ContractCodec => _codec.ContractCodec;
        internal override bool RequiresRuntimeBinding => _codec.RequiresRuntimeBinding;
        internal override void ValidateRuntimeBinding(StorageSchema schema) => _codec.ValidateRuntimeBinding(schema);
        internal override object? BindMigrationValue(object? value) =>
            Convert((TContract)_codec.BindMigrationValue(value)!);

        internal override object? MaterializeMigrationEntry(MigrationEntry entry, StorageSchema schema) =>
            Convert((TContract)_codec.MaterializeMigrationEntry(entry, schema)!);

        public BoundTypeSerializer(
            TypeSerializer<TContract> codec,
            Func<TContract, TRuntime> fromContract,
            Func<TRuntime, TContract> toContract,
            IEqualityComparer<TRuntime> comparer,
            Action<TRuntime>? discard
        )
        {
            _codec = codec;
            _fromContract = fromContract;
            _toContract = toContract;
            _comparer = comparer;
            _discard = discard;
        }

        public override void DiscardUnpublished(TRuntime value)
        {
            if (_discard != null)
                _discard(value);
            else if (value is TContract contract)
                _codec.DiscardUnpublished(contract);
            else
                base.DiscardUnpublished(value);
        }

        internal override TRuntime ReadUnique(BinaryReader binary, StorageReader? context, HashSet<object?> seen, bool dictionary) =>
            Convert(_codec.ReadUnique(binary, context, seen, dictionary));

        internal override void WriteUnique(BinaryWriter binary, StorageWriter? context, TRuntime value, HashSet<object?> seen, bool dictionary)
        {
            _codec.WriteUnique(binary, context, _toContract(value), seen, dictionary);
        }

        public override bool Equals(
            TRuntime? first,
            TRuntime? second
        )
        {
            if (first is null)
                return second is null;
            return second is not null && _comparer.Equals(first, second);
        }

        public override TRuntime ReadFrom(BinaryReader reader)
        {
            return Convert(_codec.ReadFrom(reader));
        }

        public override TRuntime ReadFrom(StorageReader reader)
        {
            return Convert(_codec.ReadFrom(reader));
        }

        public override void WriteTo(
            BinaryWriter writer,
            TRuntime value
        )
        {
            _codec.WriteTo(writer, _toContract(value));
        }

        public override void WriteTo(
            StorageWriter writer,
            TRuntime value
        )
        {
            _codec.WriteTo(writer, _toContract(value));
        }

        private TRuntime Convert(TContract value)
        {
            try
            {
                return _fromContract(value);
            }
            catch (Exception exception)
            {
                MigrationCleanup.DiscardValue(_codec, value);
                if (StorageMigrationRunner.CanWrap(exception))
                    throw new StorageBindingException(exception);
                throw;
            }
        }
    }
}