using System;

namespace Appegy.Storage
{
    internal sealed class HistoricalEntrySerializer : ContextTypeSerializer<MigrationEntry>
    {
        private readonly StorageContract _contract;
        private readonly StorageShape? _shape;
        internal override TypeSerializer ContractCodec => _contract.Serializer;

        public HistoricalEntrySerializer(
            StorageContract contract,
            StorageShape? shape
        )
        {
            _contract = contract;
            _shape = shape;
        }

        public override bool Equals(
            MigrationEntry? first,
            MigrationEntry? second
        )
        {
            return ReferenceEquals(first, second);
        }

        public override void WriteTo(
            StorageWriter writer,
            MigrationEntry value
        )
        {
            throw new NotSupportedException();
        }

        public override MigrationEntry ReadFrom(StorageReader reader)
        {
            if (_shape == null)
                return new MigrationEntry(_contract.Id, ReadCell(_contract, reader));

            if (_shape.Kind == StorageShapeKind.Container)
                return new MigrationEntry(_contract.Id, container: ReadContainer(reader));

            var table = CreateSection(reader.Schema, _shape);
            try
            {
                table.Read(reader);
                return new MigrationEntry(_contract.Id, table: table);
            }
            catch
            {
                table.Dispose();
                throw;
            }
        }

        private MigrationContainerData ReadContainer(StorageReader reader)
        {
            var schema = reader.Schema;
            var binary = reader.Binary;
            MigrationCell header;
            using (var payload = ContainerPayload.Open(binary))
            {
                header = ReadCell(schema.GetContract(_shape!.ValueContractId), new StorageReader(payload, schema));
                try
                {
                    ContainerPayload.RequireEnd(payload);
                }
                catch
                {
                    MigrationCleanup.Discard(header);
                    throw;
                }
            }

            var container = new MigrationContainerData(header);
            try
            {
                ContainerPayload.ReadSections(reader, _contract.Id, (shape, payload) =>
                {
                    var section = CreateSection(schema, shape);
                    container.Sections.Add(shape.Id, section);
                    section.Read(payload);
                });
                return container;
            }
            catch
            {
                container.Dispose();
                throw;
            }
        }

        private static MigrationCell ReadCell(
            StorageContract contract,
            StorageReader reader
        )
        {
            return new MigrationCell(contract, contract.Serializer.ReadMigrationValue(reader));
        }

        private static MigrationSection CreateSection(
            StorageSchema schema,
            StorageShape shape
        )
        {
            return new MigrationSection(
                shape,
                schema.GetContract(shape.ValueContractId),
                shape.KeyContractId is { } key
                    ? schema.GetContract(key)
                    : null
            );
        }
    }
}