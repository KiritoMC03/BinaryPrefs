using System;
using UnityEngine;

namespace Appegy.Storage
{
    internal static class MigrationCleanup
    {
        public static void DiscardValue(
            TypeSerializer codec,
            object? value
        )
        {
            try
            {
                codec.DiscardMigrationValue(value);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Debug.LogException(exception);
            }
        }

        public static void Discard(IDisposable value)
        {
            Try(value.Dispose);
        }

        public static void Try(Action cleanup)
        {
            try
            {
                cleanup();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Debug.LogException(exception);
            }
        }
    }
}