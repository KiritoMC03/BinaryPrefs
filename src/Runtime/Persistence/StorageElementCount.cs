using System.IO;

namespace Appegy.Storage
{
    internal sealed class StorageElementCount
    {
        private const int Maximum = 1_000_000;
        private const int FileMaximum = 4_000_000;
        private int _remaining = FileMaximum;

        public void Reset() => _remaining = FileMaximum;

        public static int Read(BinaryReader reader)
        {
            var count = reader.ReadInt32();
            if (reader.BaseStream is not RecordReadStream stream)
                return Validate(count);
            if (count < 0)
                throw new StorageFileCorruptedException(stream.FilePath, $"Invalid element count {count}.");
            if (count > Maximum)
                throw new StorageCompatibilityException(stream.FilePath, $"Collection exceeds the limit of {Maximum} elements.");
            if (count > stream.Budget._remaining)
                throw new StorageCompatibilityException(stream.FilePath, "File exceeds the total element limit.");
            stream.Budget._remaining -= count;
            return count;
        }

        public static int Reserve(BinaryWriter writer, int count)
        {
            Validate(count);
            if (writer.BaseStream is PayloadWriteStream stream)
                stream.Budget.Reserve(count);
            return count;
        }

        public void Reserve(int count)
        {
            if (count > _remaining)
                throw new InvalidDataException("File exceeds the total element limit.");
            _remaining -= count;
        }

        public static int Validate(int count)
        {
            return count is < 0 or > Maximum
                ? throw new InvalidDataException($"Invalid storage element count {count}. Expected 0 to {Maximum}.")
                : count;
        }
    }
}