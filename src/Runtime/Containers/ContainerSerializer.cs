using System;
using System.Collections.Generic;
using System.IO;

namespace Appegy.Storage
{
    internal sealed class ContainerSerializer<TRoot, TContext, THeader> : ContextTypeSerializer<TRoot>
        where TRoot : class
        where TContext : class, IDisposable
    {
        private readonly string _id;
        private readonly StorageSchema _schema;
        private readonly ContainerContract<TRoot> _contract;
        private readonly StorageContainer<TRoot, TContext, THeader> _adapter;
        private readonly TypeSerializer<THeader> _header;
        private readonly Dictionary<string, ContainerSection<TRoot, TContext>> _sections;

        internal override TypeSerializer ContractCodec => _contract;
        internal override void ValidateRuntimeBinding(StorageSchema schema) => RequireSchema(schema);

        public ContainerSerializer(
            string id,
            StorageSchema schema,
            ContainerContract<TRoot> contract,
            StorageContainer<TRoot, TContext, THeader> adapter,
            TypeSerializer<THeader> header,
            Dictionary<string, ContainerSection<TRoot, TContext>> sections
        )
        {
            _id = id;
            _schema = schema;
            _contract = contract;
            _adapter = adapter;
            _header = header;
            _sections = sections;
        }

        public override bool Equals(
            TRoot? first,
            TRoot? second
        )
        {
            return _contract.Equals(first, second);
        }

        public override void WriteTo(
            StorageWriter writer,
            TRoot value
        )
        {
            RequireSchema(writer.Schema);
            var binary = writer.Binary;
            var size = ContainerPayload.ReserveSize(binary);
            using (var payload = PayloadWriteStream.Open(binary))
                _header.WriteTo(new StorageWriter(payload, writer.Schema), _adapter.WriteHeader(value));
            ContainerPayload.FinishSize(binary, size);
            binary.Write(_sections.Count);

            foreach (var section in _sections.Values)
            {
                StorageFormat.WriteMetadataString(binary, section.Shape.Id);
                size = ContainerPayload.ReserveSize(binary);
                using (var payload = PayloadWriteStream.Open(binary))
                    section.Write(new StorageWriter(payload, writer.Schema), value);
                ContainerPayload.FinishSize(binary, size);
            }
        }

        public override TRoot ReadFrom(StorageReader reader)
        {
            RequireSchema(reader.Schema);
            return ReadRoot(
                root => ReadHeader(reader, root),
                (root, context) => ContainerPayload.ReadSections(reader, _id,
                    (shape, payload) => _sections[shape.Id].Read(payload, root, context))
            );
        }

        public override void DiscardUnpublished(TRoot value)
        {
            _adapter.AbortRead(value);
        }

        internal override object? MaterializeMigrationEntry(MigrationEntry entry, StorageSchema schema)
        {
            RequireSchema(schema);
            var data = entry.Container ?? throw new InvalidDataException("Missing migrated container data.");
            return ReadRoot(
                root =>
                {
                    var context = _adapter.ReadHeader(root, MigrationTypes.Read<THeader>(data.Header));
                    data.Header.ReleaseOwnership();
                    return context;
                },
                (root, context) =>
                {
                    foreach (var section in data.Sections)
                        _sections[section.Key].Materialize(section.Value, root, context, schema);
                }
            );
        }

        private TRoot ReadRoot(Func<TRoot, TContext> readHeader, Action<TRoot, TContext> readSections)
        {
            var root = _adapter.Create();
            try
            {
                var context = readHeader(root);
                try
                {
                    readSections(root, context);
                    _adapter.CompleteRead(root, context);
                }
                catch
                {
                    MigrationCleanup.Discard(context);
                    throw;
                }
                context.Dispose();
                return root;
            }
            catch
            {
                MigrationCleanup.Try(() => _adapter.AbortRead(root));
                throw;
            }
        }

        private TContext ReadHeader(StorageReader reader, TRoot root)
        {
            using var payload = ContainerPayload.Open(reader.Binary);
            var header = _header.ReadFrom(new StorageReader(payload, reader.Schema));
            try
            {
                ContainerPayload.RequireEnd(payload);
                return _adapter.ReadHeader(root, header);
            }
            catch
            {
                MigrationCleanup.DiscardValue(_header, header);
                throw;
            }
        }

        private void RequireSchema(StorageSchema schema)
        {
            if (!ReferenceEquals(_schema, schema))
                throw new InvalidOperationException("The container adapter belongs to a different storage schema.");
        }
    }
}