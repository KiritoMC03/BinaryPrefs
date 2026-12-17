#nullable enable

using System;
using System.Collections.Concurrent;
using System.Threading;
using Debug = UnityEngine.Debug;

// ReSharper disable once CheckNamespace
namespace Appegy.Storage
{
    internal sealed class BackgroundStorageWriter : IStorageWriter
    {
        private const string ThreadName = "BinaryPrefs.Writer";

        private static readonly BlockingCollection<BackgroundStorageWriter> _scheduled = new();
        private static readonly object _threadLock = new();
        private static Thread? _thread;

        private readonly StorageFile _file;
        private readonly object _lock = new();
        private bool _isPublishing;
        private bool _isScheduled;

        private StorageSnapshot? _pending;

        public BackgroundStorageWriter(StorageFile file)
        {
            _file = file;
        }

        public void Write(StorageSnapshot snapshot, bool waitForDisk)
        {
            if (!waitForDisk)
            {
                Schedule(snapshot);
                return;
            }
            TakePending()?.Release();
            _file.PublishAndRelease(snapshot);
        }

        public void FinishPending(bool publishPending)
        {
            if (TakePending() is not { } pending)
                return;
            if (publishPending)
                _file.PublishAndRelease(pending);
            else
                pending.Release();
        }

        private void PublishPending(StorageSnapshot snapshot)
        {
            try
            {
                _file.Publish(snapshot);
            }
            catch
            {
                lock (_lock)
                {
                    if (_pending == null)
                        _pending = snapshot;
                    else
                        snapshot.Release();
                }
                throw;
            }
            snapshot.Release();
        }

        private void Schedule(StorageSnapshot snapshot)
        {
            StorageSnapshot? replaced;
            lock (_lock)
            {
                if (!_isScheduled)
                {
                    try
                    {
                        EnsureThreadStarted();
                        _scheduled.Add(this);
                        _isScheduled = true;
                    }
                    catch
                    {
                        snapshot.Release();
                        throw;
                    }
                }
                replaced = _pending;
                _pending = snapshot;
            }
            replaced?.Release();
        }

        private StorageSnapshot? TakePending()
        {
            lock (_lock)
            {
                while (_isPublishing)
                    Monitor.Wait(_lock);
                var pending = _pending;
                _pending = null;
                return pending;
            }
        }

        private void PublishScheduled()
        {
            StorageSnapshot snapshot;
            lock (_lock)
            {
                _isScheduled = false;
                if (_pending == null)
                    return;
                snapshot = _pending.Value;
                _pending = null;
                _isPublishing = true;
            }

            try
            {
                PublishPending(snapshot);
            }
            catch (Exception exception)
            {
                Debug.LogError($"Failed to save storage '{_file.Main}'. Reason: {exception.Message}");
            }
            finally
            {
                lock (_lock)
                {
                    _isPublishing = false;
                    Monitor.PulseAll(_lock);
                }
            }
        }

        private static void EnsureThreadStarted()
        {
            lock (_threadLock)
            {
                if (_thread != null)
                    return;
                var thread = new Thread(WriteLoop) { Name = ThreadName, IsBackground = true };
                thread.Start();
                _thread = thread;
            }
        }

        private static void WriteLoop()
        {
            foreach (var writer in _scheduled.GetConsumingEnumerable())
                writer.PublishScheduled();
        }
    }
}
