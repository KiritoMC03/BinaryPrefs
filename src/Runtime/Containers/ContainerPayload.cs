using System;
using System.Collections.Generic;
using System.IO;

namespace Appegy.Storage
{
    internal static class ContainerPayload
    {
        public static long ReserveSize(BinaryWriter writer)
        {
            var position = writer.BaseStream.Position;
            writer.Write(0L);
            return position;
        }

        public static void FinishSize(
            BinaryWriter writer,
            long position
        )
        {
            var stream = writer.BaseStream;
            var end = stream.Length;
            stream.Position = position;
            writer.Write(end - position - sizeof(long));
            stream.Position = end;
        }

        public static void ReadSections(StorageReader reader, string containerId, Action<StorageShape, StorageReader> read)
        {
            var binary = reader.Binary;
            var path = ((RecordReadStream)binary.BaseStream).FilePath;
            var count = ReadSectionCount(binary);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < count; i++)
            {
                var id = StorageFormat.ReadMetadataString(binary, path);
                if (!reader.Schema.TryGetShape(id, containerId, out var shape) || shape == null || !seen.Add(id))
                    throw new StorageFileCorruptedException(path, $"Unknown or duplicate section '{containerId}/{id}'.");

                using var payload = Open(binary);
                read(shape, new StorageReader(payload, reader.Schema));
                RequireEnd(payload);
            }

            foreach (var shape in reader.Schema.GetSections(containerId))
                if (shape.Required && !seen.Contains(shape.Id))
                    throw new StorageFileCorruptedException(path, $"Missing required section '{shape.QualifiedId}'.");
            RequireEnd(binary);
        }

        private static int ReadSectionCount(BinaryReader reader)
        {
            var stream = (RecordReadStream)reader.BaseStream;
            if (stream.Length - stream.Position >= sizeof(int))
            {
                var count = reader.ReadInt32();
                if (count >= 0 && count <= (stream.Length - stream.Position) / (sizeof(long) + 1))
                    return count;
            }
            throw new StorageFileCorruptedException(stream.FilePath, "Invalid container section count.");
        }

        public static BinaryReader Open(BinaryReader reader)
        {
            var stream = (RecordReadStream)reader.BaseStream;
            if (stream.Length - stream.Position < sizeof(long))
                throw new StorageFileCorruptedException(stream.FilePath, "Missing container payload size.");
            var size = reader.ReadInt64();
            if (size < 0 || size > stream.Length - stream.Position)
                throw new StorageFileCorruptedException(stream.FilePath, "Invalid container payload size.");

            return new BinaryReader(new RecordReadStream(stream, size, stream.Budget, stream.FilePath), StorageFormat.Utf8);
        }

        public static void RequireEnd(BinaryReader reader)
        {
            var stream = reader.BaseStream;
            if (stream.Position == stream.Length)
                return;
            if (stream is RecordReadStream record)
                throw new StorageFileCorruptedException(record.FilePath, "Container payload was not fully consumed.");
            throw new InvalidDataException("Container payload was not fully consumed.");
        }
    }
}