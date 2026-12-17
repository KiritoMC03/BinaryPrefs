using System;

namespace Appegy.Storage
{
    internal sealed class StorageDictionaryCollisionException : ArgumentException
    {
        public StorageDictionaryCollisionException(string message = "Duplicate storage dictionary key.") : base(message)
        {
        }
    }
}