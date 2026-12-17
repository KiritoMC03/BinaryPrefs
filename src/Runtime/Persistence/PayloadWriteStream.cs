using System;
using System.IO;

namespace Appegy.Storage
{
    internal sealed class PayloadWriteStream : Stream
    {
        private readonly Stream _target;
        private readonly long _start;

        public StorageElementCount Budget { get; }

        public override bool CanRead => false;
        public override bool CanSeek => true;
        public override bool CanWrite => true;
        public override long Length => _target.Length - _start;

        public override long Position
        {
            get => _target.Position - _start;
            set
            {
                if (value < 0 || value > Length)
                    throw new ArgumentOutOfRangeException(nameof(value));
                _target.Position = _start + value;
            }
        }

        public PayloadWriteStream(Stream target)
        {
            Budget = (target as PayloadWriteStream)?.Budget ?? new StorageElementCount();
            _target = target;
            _start = target.Position;
        }

        public static BinaryWriter Open(BinaryWriter writer)
        {
            return new BinaryWriter(new PayloadWriteStream(writer.BaseStream), StorageFormat.Utf8);
        }

        public override long Seek(
            long offset,
            SeekOrigin origin
        )
        {
            Position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => checked(Position + offset),
                SeekOrigin.End => checked(Length + offset),
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            return Position;
        }

        public override void Flush()
        {
            _target.Flush();
        }

        public override void Write(
            byte[] buffer,
            int offset,
            int count
        )
        {
            _target.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _target.Write(buffer);
        }

        public override void WriteByte(byte value)
        {
            _target.WriteByte(value);
        }

        public override int Read(
            byte[] buffer,
            int offset,
            int count
        )
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }
}