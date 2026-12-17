using System;

namespace Appegy.Storage
{
    public abstract class StorageContainer<TRoot, TContext, THeader>
        where TRoot : class
        where TContext : class, IDisposable
    {
        public abstract TRoot Create();
        public abstract THeader WriteHeader(TRoot root);

        public abstract TContext ReadHeader(
            TRoot root,
            in THeader header
        );

        public virtual void CompleteRead(
            TRoot root,
            TContext context
        )
        {
        }

        public abstract void AbortRead(TRoot root);
    }
}