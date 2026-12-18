#nullable enable

using System;
using System.Collections.Generic;
using System.IO;

namespace Appegy.Storage
{
    public abstract class TypeSerializer
    {
        public abstract string TypeName { get; }
        public virtual IReadOnlyList<string> FallbackNames => Array.Empty<string>();
        internal virtual TypeSerializer ContractCodec => this;
        internal virtual Type ValueType => typeof(void);
        internal virtual BinarySection CreateSection() => throw new NotSupportedException();
        internal virtual bool RequiresRuntimeBinding => false;
        internal virtual void ValidateRuntimeBinding(StorageSchema schema) { }
        internal virtual object? ReadMigrationValue(StorageReader reader) => throw new NotSupportedException();
        internal virtual void DiscardMigrationValue(object? value) => throw new NotSupportedException();
        internal virtual object? BindMigrationValue(object? value) => value;
        internal virtual IEqualityComparer<object?> MigrationComparer => EqualityComparer<object?>.Default;
        internal virtual object? MaterializeMigrationEntry(MigrationEntry entry, StorageSchema schema) =>
            throw new NotSupportedException($"Codec '{TypeName}' cannot materialize a migration table.");
        internal virtual bool MatchesCollectionCodecs(TypeSerializer value, TypeSerializer? key) => false;
    }

    public abstract class TypeSerializer<T> : TypeSerializer
    {
        public override string TypeName { get; } = typeof(T).FullName ?? throw new InvalidOperationException();
        public abstract bool Equals(T? value1, T? value2);
        public abstract void WriteTo(BinaryWriter writer, T value);
        public abstract T ReadFrom(BinaryReader reader);
        internal sealed override Type ValueType => typeof(T);
        internal sealed override BinarySection CreateSection() => new TypedBinarySection<T>(this);
        internal sealed override object? ReadMigrationValue(StorageReader reader) => ReadFrom(reader);
        internal sealed override void DiscardMigrationValue(object? value) => DiscardUnpublished((T)value!);
        internal virtual bool ConvertsKey => !ReferenceEquals(this, ContractCodec);
        internal virtual T ReadUnique(BinaryReader binary, StorageReader? context, HashSet<object?> seen, bool dictionary)
        {
            var value = context == null ? ReadFrom(binary) : ReadFrom(context);
            try
            {
                if ((dictionary && value is null) || !seen.Add(value))
                    throw new InvalidDataException("Null dictionary key or duplicate key or set element.");
                return value;
            }
            catch
            {
                MigrationCleanup.DiscardValue(this, value);
                throw;
            }
        }

        internal virtual void WriteUnique(BinaryWriter binary, StorageWriter? context, T value, HashSet<object?> seen, bool dictionary)
        {
            if (!seen.Add(value))
                throw new InvalidDataException("Duplicate storage key or set element after conversion.");
            if (context == null)
                WriteTo(binary, value);
            else
                WriteTo(context, value);
        }

        internal virtual IEqualityComparer<object?> KeyComparer => ContractCodec.MigrationComparer;

        internal virtual T GetMigrationItem(MigrationCell? key, MigrationCell value) => (T)value.Transfer(this)!;
        internal sealed override IEqualityComparer<object?> MigrationComparer => BoxedComparer.Instance;

        private sealed class BoxedComparer : IEqualityComparer<object?>
        {
            public static readonly BoxedComparer Instance = new();

            bool IEqualityComparer<object?>.Equals(object? first, object? second) =>
                first is null ? second is null : second is not null && EqualityComparer<T>.Default.Equals((T)first, (T)second);

            public int GetHashCode(object? value) => value is null ? 0 : EqualityComparer<T>.Default.GetHashCode((T)value);
        }

        public virtual T ReadFrom(StorageReader reader) => ReadFrom(reader.Binary);
        public virtual void WriteTo(StorageWriter writer, T value) => WriteTo(writer.Binary, value);

        /// <summary>Creates a runtime codec using conversions between the stored model and a separate application type.</summary>
        public TypeSerializer<TRuntime> BindCurrent<TRuntime>(
            Func<T, TRuntime> fromContract,
            Func<TRuntime, T> toContract,
            IEqualityComparer<TRuntime>? comparer = null,
            Action<TRuntime>? discardUnpublished = null)
        {
            return new BoundTypeSerializer<T, TRuntime>(
                this,
                fromContract ?? throw new ArgumentNullException(nameof(fromContract)),
                toContract ?? throw new ArgumentNullException(nameof(toContract)),
                comparer ?? EqualityComparer<TRuntime>.Default,
                discardUnpublished
            );
        }

        public virtual void DiscardUnpublished(T value)
        {
            if (value is IDisposable disposable)
                disposable.Dispose();
        }
    }

    public abstract class EquatableTypeSerializer<T> : TypeSerializer<T>
        where T : struct, IEquatable<T>
    {
        public sealed override bool Equals(T value1, T value2)
        {
            return value1.Equals(value2);
        }
    }

    public abstract class EquatableTypeSerializerRef<T> : TypeSerializer<T>
        where T : class?, IEquatable<T>?
    {
        public sealed override bool Equals(T? value1, T? value2)
        {
            if (value1 == value2)
                return true;
            if (value1 == null || value2 == null)
                return false;
            return value1.Equals(value2);
        }
    }
}