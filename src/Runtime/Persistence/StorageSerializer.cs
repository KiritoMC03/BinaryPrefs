using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// ReSharper disable once CheckNamespace
namespace Appegy.Storage
{
    internal sealed class StorageSerializer
    {
        private readonly IReadOnlyList<BinarySection> _sections;
        private readonly StorageSchemaHistory? _history;
        private readonly int? _legacyRevision;
        private readonly PooledMemoryStream _stream = new();
        private readonly BinaryWriter _writer;
        private readonly PayloadWriteStream _file;

        internal int BufferCapacity => _stream.Capacity;

        public StorageSerializer(
            IReadOnlyList<BinarySection> sections,
            StorageSchemaHistory? history = null,
            int? legacyRevision = null
        )
        {
            _sections = sections;
            _history = history;
            if (legacyRevision is { } revision)
                (history ?? throw new ArgumentNullException(nameof(history))).GetSchema(revision);
            _legacyRevision = legacyRevision;
            _file = new PayloadWriteStream(_stream);
            _writer = new BinaryWriter(_file, StorageFormat.Utf8);
        }

        public StorageSnapshot Serialize(Dictionary<string, Record> data)
        {
            if (data.Count == 0 && _history == null)
                return StorageSnapshot.Empty;

            _stream.Reset();
            try
            {
                _file.Budget.Reset();
                StorageFormat.Write(
                    _writer,
                    _sections,
                    data,
                    _history?.Current
                );
            }
            catch
            {
                _stream.Release();
                throw;
            }
            var buffer = _stream.Detach(out var length);
            return new StorageSnapshot(buffer, length);
        }

        public Dictionary<string, Record> Deserialize(
            string filePath,
            KeyLoadFailedBehaviour keyLoadFailedBehaviour
        )
        {
            var data = new Dictionary<string, Record>();
            using var stream = StorageFormat.OpenFile(filePath);
            try
            {
                if (_history != null)
                {
                    var source = StorageMigrationRunner.Probe(filePath, stream, _history, _legacyRevision);
                    if (source.Revision < _history.Current.Revision)
                    {
                        StorageMigrationRunner.Read(filePath, stream, _history, source, _legacyRevision, _sections, data);
                        return data;
                    }
                }

                StorageFormat.Read(
                    filePath,
                    stream,
                    _sections,
                    data,
                    keyLoadFailedBehaviour,
                    _history,
                    _legacyRevision
                );
                return data;
            }
            catch
            {
                Discard(data);
                throw;
            }
        }

        public void Discard(Dictionary<string, Record> data)
        {
            foreach (var record in data.Values.Reverse())
                MigrationCleanup.Try(() => _sections[record.TypeIndex].Discard(record));
            data.Clear();
        }
    }
}