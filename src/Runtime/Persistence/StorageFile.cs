#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;

// ReSharper disable once CheckNamespace
namespace Appegy.Storage
{
    internal sealed class StorageFile
    {
        internal const string TempFileExtension = ".tmp";
        private const string RecoveryWriteExtension = ".tmp.publish";
        internal const string BackupFileExtension = ".bak";
        internal const string DebugJsonFileExtension = ".json";

        private const int NoBuffering = 1;

        private static readonly ConcurrentDictionary<string, StorageFile> _files = new();
        private static readonly UTF8Encoding _debugJsonEncoding = new(false);
        public readonly string Backup;
        public readonly string DebugJson;

        public readonly string Main;
        public readonly string Temp;

        private readonly object _publishGate = new();
        private bool _preserveBackup;
        private bool _recoveredFromTemp;

        private StorageFile(string mainFilePath)
        {
            Main = mainFilePath;
            Temp = mainFilePath + TempFileExtension;
            Backup = mainFilePath + BackupFileExtension;
            DebugJson = mainFilePath + DebugJsonFileExtension;
        }

        public static StorageFile Of(string filePath)
        {
            return _files.GetOrAdd(Normalize(filePath), path => new StorageFile(path))
                ?? throw new FileNotFoundException(filePath);
        }

        public static string Normalize(string filePath)
        {
            return Path.GetFullPath(filePath).TrimEnd(Path.DirectorySeparatorChar)
                ?? throw new FileNotFoundException(filePath);
        }

        public void PublishAndRelease(StorageSnapshot snapshot)
        {
            try
            {
                Publish(snapshot);
            }
            finally
            {
                snapshot.Release();
            }
        }

        public void Publish(StorageSnapshot snapshot)
        {
            lock (_publishGate)
            {
                if (snapshot.Buffer == null)
                {
                    RemoveFiles();
                    PublishDebugJson(snapshot.DebugJson);
                    return;
                }

                var pendingPath = _recoveredFromTemp ? Main + RecoveryWriteExtension : Temp;
                WriteTemp(pendingPath, snapshot.Buffer, snapshot.Length);
                if (_recoveredFromTemp)
                {
                    File.Move(Temp, Main);
                    _recoveredFromTemp = false;
                }

                if (File.Exists(Main))
                    File.Replace(pendingPath, Main, _preserveBackup ? null : Backup);
                else
                    File.Move(pendingPath, Main);
                _preserveBackup = false;
                PublishDebugJson(snapshot.DebugJson);
            }
        }

        public void Remove()
        {
            lock (_publishGate)
            {
                RemoveFiles();
            }
        }

        private void PublishDebugJson(string? json)
        {
            if (json == null)
                return;
            try
            {
                if (json.Length == 0)
                    RemoveDebugJson();
                else
                    WriteDebugJson(json);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning($"Failed to save JSON debug copy of '{Main}'. Reason: {exception.Message}");
            }
        }

        public void WriteDebugJson(string json)
        {
            EnsureDirectoryExists();
            File.WriteAllText(DebugJson, json, _debugJsonEncoding);
        }

        public void RemoveDebugJson()
        {
            DeleteFileIfExists(DebugJson);
        }

        public Dictionary<string, Record> Load(Func<string, Dictionary<string, Record>> read)
        {
            lock (_publishGate)
            {
                _preserveBackup = false;
                _recoveredFromTemp = false;
                StorageFileCorruptedException? failure = null;
                var hasMain = ExistsForRead(Main);
                var first = hasMain ? Main : Temp;
                var hasBackup = false;
                var hasFirst = hasMain;
                if (!hasMain)
                {
                    hasBackup = ExistsForRead(Backup);
                    hasFirst = hasBackup && ExistsForRead(Temp);
                }

                if (hasFirst && TryRead(first, read, ref failure) is { } primary)
                    return primary;

                if ((hasMain ? ExistsForRead(Backup) : hasBackup)
                 && TryRead(Backup, read, ref failure) is { } backup)
                    return backup;

                return failure == null
                    ? new Dictionary<string, Record>()
                    : throw failure;
            }
        }

        private Dictionary<string, Record>? TryRead(
            string path, Func<string, Dictionary<string, Record>> read, ref StorageFileCorruptedException? failure)
        {
            try
            {
                var data = read(path);
                _preserveBackup = path == Backup;
                _recoveredFromTemp = path == Temp;
                return data;
            }
            catch (StorageFileCorruptedException exception)
            {
                failure ??= exception;
                return null;
            }
        }

        private static bool ExistsForRead(string path)
        {
            try
            {
                File.GetAttributes(path);
                return true;
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }
        }

        private void WriteTemp(string path, byte[] buffer, int length)
        {
            EnsureDirectoryExists();
            using var stream = new FileStream(
                path,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                NoBuffering
            );
            stream.Write(buffer, 0, length);
            stream.Flush(true);
        }

        private void RemoveFiles()
        {
            DeleteFileIfExists(Backup);
            DeleteFileIfExists(Main);
            DeleteFileIfExists(Temp);
            DeleteFileIfExists(Main + RecoveryWriteExtension);
            _preserveBackup = false;
            _recoveredFromTemp = false;
        }

        private void EnsureDirectoryExists()
        {
            var directoryName = Path.GetDirectoryName(Main);
            if (directoryName != null && !string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
                Directory.CreateDirectory(directoryName);
        }

        private static void DeleteFileIfExists(string filePath)
        {
            if (File.Exists(filePath))
                File.Delete(filePath);
        }

    }
}
