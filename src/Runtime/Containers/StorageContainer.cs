using System;

namespace Appegy.Storage
{
    /// <summary>Adapts a runtime root with a typed header and named sections.</summary>
    public abstract class StorageContainer<TRoot, TContext, THeader>
        where TRoot : class
        where TContext : class, IDisposable
    {
        /// <summary>Creates the root that the reader will populate.</summary>
        public abstract TRoot Create();
        /// <summary>Provides the header data to serialize before the sections.</summary>
        public abstract THeader WriteHeader(TRoot root);

        /// <summary>Applies the header and returns a context for reading sections. The package disposes the returned context.</summary>
        public abstract TContext ReadHeader(
            TRoot root,
            in THeader header
        );

        /// <summary>Checks or finishes bindings that require all sections to be populated.</summary>
        public virtual void CompleteRead(
            TRoot root,
            TContext context
        )
        {
        }

        /// <summary>Releases a root that could not be published after loading.</summary>
        public abstract void AbortRead(TRoot root);
    }
}