using System;

namespace Appegy.Storage
{
    internal sealed class StorageSetCollisionException : Exception
    {
        public StorageSetCollisionException() : base("Duplicate storage set element.") { }
    }
}