using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

// ReSharper disable once CheckNamespace
namespace Appegy.Storage
{
    internal static class StorageFormat
    {
        private const int ReadBufferSize = 16 * 1024;
        private const int MinimumRecordSize = 13;
        private const ulong Signature = 0x4253410FFFFFFFFF;
        private const int FileFormatVersion = 1;
        private const int MaxTypes = 65_536;
        private const int MaxRecords = 1_000_000;
        private const int MaxMetadataBytes = 1_048_576;
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        #region Write

        internal static void Write(
            BinaryWriter writer,
            IReadOnlyList<BinarySection> sections,
            Dictionary<string, Record> data,
            StorageSchema? schema = null
        )
        {
            ValidateCounts(data.Count, sections.Count);

            int[]? fileIndices = null;
            if (schema == null)
            {
                WriteMetadataString(writer, PackageInfo.Version);
                writer.Write(0L);
                writer.Write(sections.Count);
                for (var i = 0; i < sections.Count; i++)
                {
                    var section = sections[i];
                    WriteMetadataString(
                        writer,
                        section?.Count > 0
                            ? section.TypeName
                            : string.Empty
                    );
                }
            }
            else
            {
                fileIndices = WriteSchemaHeader(
                    writer,
                    schema,
                    sections,
                    data
                );
            }

            // #05 <---> Store amount of records in storage
            writer.Write(data.Count);
            foreach (var entry in data)
            {
                if (entry.Key == null)
                {
                    Debug.LogError(
                        $"[BinaryStorage] Null key. ({entry.Value?.Type.FullName} | {entry.Value?.TypeIndex})"
                    );
                    continue;
                }
                if (entry.Value == null)
                {
                    Debug.LogError($"Null value for {entry.Key}");
                    continue;
                }
                var section = sections[entry.Value.TypeIndex];
                if (section == null)
                {
                    Debug.LogError($"No section at index {entry.Value.TypeIndex}");
                    continue;
                }

                // #06 <---> Write key
                WriteMetadataString(writer, entry.Key);

                // #07 <---> Write type index
                writer.Write(fileIndices?[entry.Value.TypeIndex] ?? entry.Value.TypeIndex);

                // #08 <---> Keep space for size (will be calculated later)
                var sizePosition = ContainerPayload.ReserveSize(writer);

                // #09 <---> Write value itself
                if (schema == null)
                    section.WriteTo(writer, entry.Value);
                else
                {
                    using var payload = PayloadWriteStream.Open(writer);
                    section.WriteTo(payload, entry.Value, schema);
                }

                // #08 <---> Write real size of entry
                ContainerPayload.FinishSize(writer, sizePosition);
            }
        }

        private static int[] WriteSchemaHeader(
            BinaryWriter writer,
            StorageSchema schema,
            IReadOnlyList<BinarySection> sections,
            Dictionary<string, Record> data
        )
        {
            var fileIndices = new int[sections.Count];
            Array.Fill(fileIndices, -1);
            var contractIds = new List<string>();
            foreach (var record in data.Values)
            {
                var index = record.TypeIndex;
                if (fileIndices[index] >= 0)
                    continue;

                var section = sections[index];
                var codec = section.Serializer.ContractCodec;
                if (!schema.TryGetContract(codec.ValueType, out var contract)
                 || contract == null
                 || !ReferenceEquals(contract.Serializer, codec))
                    throw new InvalidOperationException(
                        $"Schema '{schema.Id}' revision {schema.Revision} has no matching codec for '{section.Type}'."
                    );

                fileIndices[index] = contractIds.Count;
                contractIds.Add(contract.Id);
            }

            writer.Write(Signature);
            writer.Write(FileFormatVersion);
            WriteMetadataString(writer, schema.Id);
            writer.Write(schema.Revision);
            writer.Write(schema.Fingerprint);
            writer.Write(contractIds.Count);
            foreach (var id in contractIds)
                WriteMetadataString(writer, id);

            return fileIndices;
        }

        #endregion

        #region Read

        internal static void ReadFile(
            string storageFilePath,
            IReadOnlyList<BinarySection> sections,
            Dictionary<string, Record> data,
            KeyLoadFailedBehaviour keyLoadFailedBehaviour
        )
        {
            using var stream = OpenFile(storageFilePath);
            Read(
                storageFilePath,
                stream,
                sections,
                data,
                keyLoadFailedBehaviour
            );
        }

        internal static FileStream OpenFile(string storageFilePath)
        {
            return new FileStream(
                storageFilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                ReadBufferSize
            );
        }

        internal static void Read(
            string storageFilePath,
            FileStream stream,
            IReadOnlyList<BinarySection> sections,
            Dictionary<string, Record> data,
            KeyLoadFailedBehaviour keyLoadFailedBehaviour,
            StorageSchemaHistory? history = null,
            int? legacyRevision = null,
            bool readHistorical = false
        )
        {
            using var reader = new BinaryReader(stream, Utf8, true);

            var fileSections = ReadHeader(
                storageFilePath,
                sections,
                reader,
                out var recordCount,
                out var sourceSchema,
                history,
                legacyRevision,
                readHistorical
            );
            var fileLength = stream.Length;
            if (recordCount > (fileLength - stream.Position) / MinimumRecordSize)
                throw new StorageFileCorruptedException(storageFilePath, $"Invalid record count {recordCount}");

            if (recordCount > MaxRecords)
                throw new StorageCompatibilityException(storageFilePath, "Too many records.");

            var budget = new StorageElementCount();
            data.EnsureCapacity(recordCount);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < recordCount; i++)
            {
                var header = ReadRecordHeader(storageFilePath, reader, fileLength);
                if (!keys.Add(header.Key))
                    throw new StorageFileCorruptedException(storageFilePath, $"Duplicate key '{header.Key}'");
                if (header.TypeIndex < 0 || header.TypeIndex >= fileSections.Length)
                    throw new StorageFileCorruptedException(
                        storageFilePath,
                        $"Invalid contract index for '{header.Key}'"
                    );

                TryReadRecord(
                    storageFilePath,
                    fileSections,
                    data,
                    reader,
                    header,
                    budget,
                    keyLoadFailedBehaviour,
                    sourceSchema
                );
                stream.Position = header.ValuePosition + header.Size;
            }

            if (stream.Position != fileLength)
                throw new StorageFileCorruptedException(storageFilePath, "Unexpected bytes after the last record.");
        }

        private static FileSection[] ReadHeader(
            string storageFilePath,
            IReadOnlyList<BinarySection> sections,
            BinaryReader reader,
            out int recordCount,
            out StorageSchema? schema,
            StorageSchemaHistory? history,
            int? legacyRevision,
            bool readHistorical
        )
        {
            var stream = reader.BaseStream;
            try
            {
                schema = ReadSourceSchema(
                    storageFilePath,
                    reader,
                    history,
                    legacyRevision,
                    out var versioned
                );
                if (!readHistorical && schema != null && schema.Revision != history?.Current.Revision)
                    throw new StorageCompatibilityException(
                        storageFilePath,
                        $"Revision {schema.Revision} requires migration."
                    );

                var typeNames = ReadTypeNames(storageFilePath, reader, versioned);
                var fileSections = new FileSection[typeNames.Length];
                for (var i = 0; i < typeNames.Length; i++)
                {
                    var typeName = typeNames[i];
                    var sectionIndex = ResolveSection(
                        storageFilePath,
                        sections,
                        schema,
                        typeName,
                        versioned
                    );
                    fileSections[i] = new FileSection(
                        typeName,
                        sectionIndex == -1
                            ? null
                            : sections[sectionIndex],
                        sectionIndex
                    );
                }

                // #05 <---> Read amount of records in storage
                recordCount = reader.ReadInt32();
                if (recordCount < 0)
                    throw new StorageFileCorruptedException(storageFilePath, $"Invalid record count {recordCount}");
                return fileSections;
            }
            catch (Exception e) when (e is EndOfStreamException or DecoderFallbackException)
            {
                throw new StorageFileCorruptedException(storageFilePath, "Invalid file header", e);
            }
        }

        private static string[] ReadTypeNames(string filePath, BinaryReader reader, bool versioned)
        {
            var count = reader.ReadInt32();
            var stream = reader.BaseStream;
            if (count < 0 || count > stream.Length - stream.Position)
                throw new StorageFileCorruptedException(filePath, $"Invalid serializer count {count}");

            if (count > MaxTypes)
                throw new StorageCompatibilityException(filePath, "Too many serializers.");

            var names = new string[count];
            var ids = versioned ? new HashSet<string>(StringComparer.Ordinal) : null;
            for (var i = 0; i < count; i++)
            {
                var name = ReadMetadataString(reader, filePath);
                if (ids != null && (string.IsNullOrWhiteSpace(name) || !ids.Add(name)))
                    throw new StorageFileCorruptedException(filePath, $"Invalid or duplicate contract ID '{name}'.");
                names[i] = name;
            }
            return names;
        }

        internal static StorageSchema? ReadSourceSchema(
            string filePath,
            BinaryReader reader,
            StorageSchemaHistory? history,
            int? legacyRevision,
            out bool versioned
        )
        {
            var stream = reader.BaseStream;
            var start = stream.Position;
            versioned = stream.Length - start >= sizeof(ulong) && reader.ReadUInt64() == Signature;
            if (!versioned)
            {
                stream.Position = start;
                ReadMetadataString(reader, filePath);
                reader.ReadInt64();
                if (history == null)
                    return null;
                if (legacyRevision is not { } revision)
                    throw new StorageCompatibilityException(
                        filePath,
                        "The legacy format requires an explicit source revision."
                    );
                if (revision < history.MinimumSupportedRevision || revision > history.Current.Revision)
                    throw new StorageCompatibilityException(filePath, $"Unsupported legacy revision {revision}.");

                return history.GetSchema(revision);
            }

            if (history == null)
                throw new StorageCompatibilityException(filePath, "The file requires a versioned storage configuration.");

            var format = reader.ReadInt32();
            if (format != FileFormatVersion)
                throw new StorageCompatibilityException(filePath, $"Unsupported file format version {format}.");

            var schemaId = ReadMetadataString(reader, filePath);
            var schemaRevision = reader.ReadInt32();
            if (history.Current.Id != schemaId)
                throw new StorageCompatibilityException(filePath, $"Unsupported schema '{schemaId}'.");
            if (schemaRevision < history.MinimumSupportedRevision || schemaRevision > history.Current.Revision)
                throw new StorageCompatibilityException(
                    filePath,
                    $"Unsupported revision {schemaRevision} of schema '{schemaId}'."
                );

            var schema = history.GetSchema(schemaRevision);
            var fingerprint = reader.ReadBytes(schema.Fingerprint.Length);
            if (fingerprint.Length != schema.Fingerprint.Length)
                throw new EndOfStreamException("Incomplete schema fingerprint.");
            if (!fingerprint.AsSpan().SequenceEqual(schema.Fingerprint))
                throw new StorageCompatibilityException(filePath, $"Fingerprint mismatch for schema '{schemaId}' revision {schemaRevision}.");

            return schema;
        }

        private static int ResolveSection(
            string filePath,
            IReadOnlyList<BinarySection> sections,
            StorageSchema? schema,
            string name,
            bool versioned
        )
        {
            if (schema == null)
                return name.Length == 0
                    ? -1
                    : IndexOfSection(filePath, sections, name);

            StorageContract? contract;
            if (versioned
                    ? !schema.TryGetContract(name, out contract)
                    : !schema.TryGetLegacyContract(name, out contract))
            {
                if (!versioned && schema.IsAmbiguousLegacyName(name))
                    throw new StorageCompatibilityException(filePath, $"Ambiguous legacy name '{name}'.");
                if (versioned)
                    throw new StorageCompatibilityException(
                        filePath,
                        $"Unknown contract '{name}' in schema '{schema.Id}'."
                    );
                return -1;
            }

            for (var i = 0; i < sections.Count; i++)
                if (contract != null && ReferenceEquals(sections[i].Serializer.ContractCodec, contract.Serializer))
                    return i;

            throw new StorageCompatibilityException(
                filePath,
                $"No codec binding for contract '{name}' in schema '{schema.Id}'."
            );
        }

        private static RecordHeader ReadRecordHeader(
            string storageFilePath,
            BinaryReader reader,
            long fileLength
        )
        {
            string key;
            int typeIndex;
            long size;
            try
            {
                // #06 <---> Read key
                key = ReadMetadataString(reader, storageFilePath);

                // #07 <---> Read type index
                typeIndex = reader.ReadInt32();

                // #08 <---> Read real size of entry
                size = reader.ReadInt64();
            }
            catch (Exception e) when (e is EndOfStreamException or DecoderFallbackException)
            {
                throw new StorageFileCorruptedException(storageFilePath, "Invalid record header", e);
            }

            var valuePosition = reader.BaseStream.Position;
            if (size < 0 || size > fileLength - valuePosition)
                throw new StorageFileCorruptedException(
                    storageFilePath,
                    $"Entry '{key}' of {size}b at {valuePosition} runs past the end of a {fileLength}b file"
                );
            return new RecordHeader(
                key,
                typeIndex,
                size,
                valuePosition
            );
        }

        internal static void ValidateCounts(int records, int types)
        {
            if (records > MaxRecords || types > MaxTypes)
                throw new InvalidDataException("Storage exceeds the record or type limit.");
        }

        internal static void ValidateMetadataString(string value)
        {
            if (Utf8.GetByteCount(value) > MaxMetadataBytes)
                throw new InvalidDataException("Storage metadata string exceeds the size limit.");
        }

        internal static void WriteMetadataString(BinaryWriter writer, string value)
        {
            ValidateMetadataString(value);
            writer.Write(value);
        }

        internal static string ReadMetadataString(BinaryReader reader, string filePath)
        {
            var length = 0;
            for (var shift = 0; shift <= 28; shift += 7)
            {
                var part = reader.ReadByte();
                if (shift == 28 && part > 7)
                    throw new StorageFileCorruptedException(filePath, "Invalid metadata string length.");

                length |= (part & 127) << shift;
                if (part >= 128)
                    continue;

                if (length > reader.BaseStream.Length - reader.BaseStream.Position)
                    throw new EndOfStreamException();
                if (length > MaxMetadataBytes)
                    throw new StorageCompatibilityException(filePath, "Storage metadata string exceeds the size limit.");
                var bytes = reader.ReadBytes(length);
                if (bytes.Length != length)
                    throw new EndOfStreamException();
                return Utf8.GetString(bytes);
            }

            throw new StorageFileCorruptedException(filePath, "Invalid metadata string length.");
        }

        private static bool TryReadRecord(
            string storageFilePath,
            FileSection[] fileSections,
            Dictionary<string, Record> data,
            BinaryReader reader,
            in RecordHeader header,
            StorageElementCount budget,
            KeyLoadFailedBehaviour keyLoadFailedBehaviour,
            StorageSchema? schema
        )
        {
            var fileSection = fileSections[header.TypeIndex];
            if (fileSection.TypeName.Length == 0)
                throw new StorageFileCorruptedException(storageFilePath, $"Empty serializer slot for '{header.Key}'.");
            if (fileSection.Section == null)
            {
                ReportFailedKey(
                    header,
                    fileSection.TypeName,
                    keyLoadFailedBehaviour,
                    "Unregistered type serializer"
                );
                return false;
            }

            // #09 <---> Read value from stream
            using var payload = new RecordReadStream(reader.BaseStream, header.Size, budget, storageFilePath);
            using var payloadReader = new BinaryReader(payload, Utf8, true);
            Record value;
            try
            {
                value = fileSection.Section.ReadFrom(payloadReader, fileSection.SectionIndex, schema);
            }
            catch (StorageBindingException exception)
            {
                var revision = schema?.Revision ?? 0;
                throw new StorageMigrationException(
                    storageFilePath,
                    revision,
                    revision,
                    $"Could not bind key '{header.Key}': {exception.Message}",
                    exception.InnerException
                );
            }
            catch (Exception exception) when (exception is DecoderFallbackException or EndOfStreamException or InvalidDataException)
            {
                throw new StorageFileCorruptedException(storageFilePath, $"Invalid payload for '{header.Key}'.", exception);
            }
            catch (NotSupportedException exception)
            {
                throw new StorageCompatibilityException(storageFilePath, $"Unsupported payload for '{header.Key}'.", exception);
            }
            catch (Exception exception) when (exception is StorageSetCollisionException or StorageDictionaryCollisionException)
            {
                throw new KeyLoadFailedException(header.Key, fileSection.TypeName, header.Size, exception.Message, exception);
            }
            catch (Exception e) when (e is not (StorageFileCorruptedException
                                          or StorageCompatibilityException
                                          or StorageMigrationException
                                          or OperationCanceledException
                                          or OutOfMemoryException
                                          or UnauthorizedAccessException)
                                   && e is not IOException)
            {
                ReportFailedKey(
                    header,
                    fileSection.TypeName,
                    keyLoadFailedBehaviour,
                    "Failed to deserialize value",
                    e
                );
                return false;
            }

            var readSize = payload.Position;
            if (readSize != header.Size)
            {
                MigrationCleanup.Try(() => fileSection.Section.Discard(value));
                throw new StorageFileCorruptedException(
                    storageFilePath,
                    $"Read {readSize} bytes for '{header.Key}', expected {header.Size}."
                );
            }

            if (!data.TryAdd(header.Key, value))
            {
                MigrationCleanup.Try(() => fileSection.Section.Discard(value));
                throw new StorageFileCorruptedException(storageFilePath, $"Duplicate key '{header.Key}'");
            }

            return true;
        }

        private static void ReportFailedKey(
            in RecordHeader header,
            string typeName,
            KeyLoadFailedBehaviour keyLoadFailedBehaviour,
            string reason,
            Exception? exception = null
        )
        {
            switch (keyLoadFailedBehaviour)
            {
                case KeyLoadFailedBehaviour.ThrowException:
                    throw new KeyLoadFailedException(
                        header.Key,
                        typeName,
                        header.Size,
                        reason,
                        exception
                    );
                case KeyLoadFailedBehaviour.Ignore:
                    break;
                case KeyLoadFailedBehaviour.IgnoreWithWarning:
                    Debug.LogWarning(
                        $"Failed to load key {header.Key} of type {typeName} with size {header.Size}b. Reason: {reason}"
                    );
                    break;
                default:
                    throw new UnexpectedEnumException(typeof(KeyLoadFailedBehaviour), keyLoadFailedBehaviour);
            }
        }

        private static int IndexOfSection(
            string filePath,
            IReadOnlyList<BinarySection> sections,
            string typeName
        )
        {
            for (var i = 0; i < sections.Count; i++)
                if (sections[i]?.TypeName == typeName)
                    return i;
            var match = -1;
            for (var i = 0; i < sections.Count; i++)
            {
                var fallbackNames = sections[i]?.FallbackNames;
                if (fallbackNames == null)
                    continue;
                for (var j = 0; j < fallbackNames.Count; j++)
                    if (fallbackNames[j] == typeName)
                    {
                        if (match >= 0)
                            throw new StorageCompatibilityException(filePath, $"Ambiguous legacy name '{typeName}'.");
                        match = i;
                        break;
                    }
            }
            return match;
        }

        private readonly struct FileSection
        {
            public readonly string TypeName;
            public readonly BinarySection? Section;
            public readonly int SectionIndex;

            public FileSection(
                string typeName,
                BinarySection? section,
                int sectionIndex
            )
            {
                TypeName = typeName;
                Section = section;
                SectionIndex = sectionIndex;
            }
        }

        private readonly struct RecordHeader
        {
            public readonly string Key;
            public readonly int TypeIndex;
            public readonly long Size;
            public readonly long ValuePosition;

            public RecordHeader(
                string key,
                int typeIndex,
                long size,
                long valuePosition
            )
            {
                Key = key;
                TypeIndex = typeIndex;
                Size = size;
                ValuePosition = valuePosition;
            }
        }

        #endregion
    }
}