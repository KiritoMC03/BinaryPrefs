#nullable enable

using System;
using System.IO;

namespace Appegy.Storage.Serializers
{
    public class EnumTypeSerializer<TEnum, TNumber> : TypeSerializer<TEnum>
        where TEnum : unmanaged, Enum where TNumber : unmanaged, IEquatable<TNumber>
    {
        private readonly TypeSerializer<TNumber> _numberType;

        static EnumTypeSerializer()
        {
            if (Enum.GetUnderlyingType(typeof(TEnum)) != typeof(TNumber))
                throw new InvalidOperationException($"Invalid underlying type '{typeof(TNumber)}' for '{typeof(TEnum)}'.");
        }

        public EnumTypeSerializer(TypeSerializer<TNumber> numberType, bool useFullName)
        {
            _numberType = numberType;
            TypeName = (useFullName ? typeof(TEnum).FullName : typeof(TEnum).Name)
                    ?? throw new NullReferenceException("Failed to get type name");
        }

        public override string TypeName { get; }

        public override bool Equals(TEnum value1, TEnum value2)
        {
            return ToNumber(value1).Equals(ToNumber(value2));
        }

        public override void WriteTo(BinaryWriter writer, TEnum value)
        {
            var number = ToNumber(value);
            _numberType.WriteTo(writer, number);
        }

        public override TEnum ReadFrom(BinaryReader reader)
        {
            var number = _numberType.ReadFrom(reader);
            return FromNumber(number);
        }

        public static unsafe TNumber ToNumber(TEnum enumValue)
        {
            return *(TNumber*)&enumValue;
        }

        public static unsafe TEnum FromNumber(TNumber numberValue)
        {
            return *(TEnum*)&numberValue;
        }
    }
}