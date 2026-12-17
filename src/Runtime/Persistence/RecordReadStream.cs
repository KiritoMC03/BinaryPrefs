#nullable enable

using System;
using System.IO;

namespace Appegy.Storage
{
    internal sealed class RecordReadStream : Stream
    {
        private readonly Stream _source;
        private readonly long _start;
        private readonly long _length;

        public StorageElementCount Budget { get; }
        public string FilePath { get; }

        public RecordReadStream(Stream source, long length, StorageElementCount budget, string filePath)
        {
            Budget = budget;
            FilePath = filePath;
            _source = source;
            _start = source.Position;
            _length = length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;
        public override long Position
        {
            get => _source.Position - _start;
            set
            {
                if (value < 0 || value > _length)
                    throw new EndOfStreamException("Seek outside the storage record.");

                _source.Position = _start + value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer) =>
            _source.Read(buffer.Slice(0, (int)Math.Min(buffer.Length, _length - Position)));

        public override int ReadByte() => Position == _length ? -1 : _source.ReadByte();

        public override long Seek(long offset, SeekOrigin origin)
        {
            var start = origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => Position,
                SeekOrigin.End => _length,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            if (offset < -start || offset > _length - start)
                throw new EndOfStreamException("Seek outside the storage record.");

            Position = start + offset;
            return Position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
