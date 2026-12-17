using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Appegy.Storage
{
    internal static class StorageMigrationRunner
    {
        public static StorageSchema Probe(
            string filePath,
            FileStream stream,
            StorageSchemaHistory history,
            int? legacyRevision
        )
        {
            var start = stream.Position;
            using var reader = new BinaryReader(stream, StorageFormat.Utf8, true);
            try
            {
                return StorageFormat.ReadSourceSchema(
                           filePath,
                           reader,
                           history,
                           legacyRevision,
                           out _
                       )
                    ?? throw new InvalidOperationException("The file has no source schema.");
            }
            catch (Exception exception) when (exception is EndOfStreamException or DecoderFallbackException)
            {
                throw new StorageFileCorruptedException(filePath, "Invalid file header.", exception);
            }
            finally
            {
                stream.Position = start;
            }
        }

        public static void Read(
            string filePath,
            FileStream stream,
            StorageSchemaHistory history,
            StorageSchema source,
            int? legacyRevision,
            IReadOnlyList<BinarySection> targetSections,
            Dictionary<string, Record> result
        )
        {
            using var state = new MigrationState(source);
            var records = new Dictionary<string, Record>();
            var historical = new List<BinarySection>();
            foreach (var contract in source.Contracts)
            {
                source.TryGetShape(contract.Id, null, out var shape);
                historical.Add(new TypedBinarySection<MigrationEntry>(new HistoricalEntrySerializer(contract, shape)));
            }

            try
            {
                StorageFormat.Read(
                    filePath,
                    stream,
                    historical,
                    records,
                    KeyLoadFailedBehaviour.ThrowException,
                    history,
                    legacyRevision,
                    true
                );
                foreach (var pair in records)
                    state.Add(pair.Key, ((Record<MigrationEntry>)pair.Value).Value);
            }
            catch
            {
                foreach (var pair in records)
                    if (!state.Contains(pair.Key))
                        MigrationCleanup.Discard(((Record<MigrationEntry>)pair.Value).Value);
                throw;
            }

            for (var revision = source.Revision + 1; revision <= history.Current.Revision; revision++)
            {
                var operationIndex = 0;
                try
                {
                    foreach (var step in history.GetOperations(revision))
                    {
                        operationIndex++;
                        state.Apply(step);
                    }
                    state.Validate(history.GetSchema(revision));
                }
                catch (Exception exception) when (CanWrap(exception))
                {
                    throw new StorageMigrationException(
                        filePath,
                        revision - 1,
                        revision,
                        $"Operation {operationIndex}: {exception.Message}",
                        exception
                    );
                }
            }

            var bindings = new Dictionary<TypeSerializer, int>();
            for (var i = 0; i < targetSections.Count; i++)
                bindings.Add(targetSections[i].Serializer.ContractCodec, i);

            foreach (var pair in state.Entries)
                try
                {
                    var contract = history.Current.GetContract(pair.Value.Id);
                    if (!bindings.TryGetValue(contract.Serializer, out var index))
                        throw new InvalidOperationException($"Missing binding for contract '{contract.Id}'.");

                    var section = targetSections[index];
                    result.Add(
                        pair.Key,
                        Materialize(
                            pair.Value,
                            section,
                            index,
                            history.Current
                        )
                    );
                }
                catch (Exception exception) when (CanWrap(exception))
                {
                    throw new StorageMigrationException(
                        filePath,
                        source.Revision,
                        history.Current.Revision,
                        $"Could not materialize key '{pair.Key}': {exception.Message}",
                        exception is StorageBindingException ? exception.InnerException : exception
                    );
                }
        }

        internal static bool CanWrap(Exception exception)
        {
            return exception is not (OperationCanceledException
                       or OutOfMemoryException
                       or UnauthorizedAccessException
                       or StorageCompatibilityException
                       or StorageMigrationException)
                && (exception is not IOException || exception is EndOfStreamException);
        }

        private static Record Materialize(
            MigrationEntry entry,
            BinarySection section,
            int index,
            StorageSchema schema
        )
        {
            if (entry.Scalar is { } scalar)
                return section.CreateRecord(scalar.Transfer(section.Serializer)!, index);

            return section.CreateRecord(section.Serializer.MaterializeMigrationEntry(entry, schema)!, index);
        }
    }
}