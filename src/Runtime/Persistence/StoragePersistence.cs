#nullable enable

using System;
using System.Collections.Generic;
using Debug = UnityEngine.Debug;

// ReSharper disable once CheckNamespace
namespace Appegy.Storage
{
    internal sealed class StoragePersistence
    {
        private readonly StorageFile _file;
        private readonly StorageSerializer _serializer;
        private readonly IStorageWriter _writer;

        public StoragePersistence(
            string filePath, IReadOnlyList<BinarySection> sections, bool saveOnBackgroundThread,
            StorageSchemaHistory? history = null, int? legacyRevision = null)
        {
            _file = StorageFile.Of(filePath);
            _serializer = new StorageSerializer(sections, history, legacyRevision);
            _writer = saveOnBackgroundThread ? new BackgroundStorageWriter(_file) : new ImmediateStorageWriter(_file);
        }

        public bool SaveJsonCopyForDebug { get; set; }

        public Dictionary<string, Record> Load(KeyLoadFailedBehaviour keyLoadFailedBehaviour, CorruptedFileBehaviour corruptedFileBehaviour)
        {
            try
            {
                return _file.Load(path => _serializer.Deserialize(path, keyLoadFailedBehaviour));
            }
            catch (StorageFileCorruptedException exception)
            {
                switch (corruptedFileBehaviour)
                {
                    case CorruptedFileBehaviour.ThrowException:
                        throw;
                    case CorruptedFileBehaviour.ResetToEmpty:
                        break;
                    case CorruptedFileBehaviour.ResetToEmptyWithError:
                        Debug.LogException(exception);
                        break;
                    default:
                        throw new UnexpectedEnumException(typeof(CorruptedFileBehaviour), corruptedFileBehaviour);
                }
            }

            return new Dictionary<string, Record>();
        }

        public void Discard(Dictionary<string, Record> data) => _serializer.Discard(data);

        public void Save(Dictionary<string, Record> data, bool waitForDisk)
        {
            var json = SaveJsonCopyForDebug ? CreateJsonCopy(data) : null;
            var snapshot = _serializer.Serialize(data);
            _writer.Write(new StorageSnapshot(snapshot.Buffer, snapshot.Length, json), waitForDisk);
        }

        public void FinishPending(bool publishPending)
        {
            _writer.FinishPending(publishPending);
        }

        private string? CreateJsonCopy(IReadOnlyDictionary<string, Record> data)
        {
            try
            {
                return data.Count == 0 ? string.Empty : DebugJsonWriter.ToJson(data);
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
            {
                Debug.LogWarning($"Failed to save JSON debug copy of '{_file.Main}'. Reason: {exception.Message}");
                return null;
            }
        }
    }
}
