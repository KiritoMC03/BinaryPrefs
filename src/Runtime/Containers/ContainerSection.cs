using System;

namespace Appegy.Storage
{
    internal sealed class ContainerSection<TRoot, TContext>
    {
        public StorageShape Shape { get; }
        public Action<StorageWriter, TRoot> Write { get; }
        public Action<StorageReader, TRoot, TContext> Read { get; }
        public Action<MigrationSection, TRoot, TContext, StorageSchema> Materialize { get; }

        public ContainerSection(
            StorageShape shape,
            Action<StorageWriter, TRoot> write,
            Action<StorageReader, TRoot, TContext> read,
            Action<MigrationSection, TRoot, TContext, StorageSchema> materialize
        )
        {
            Shape = shape;
            Write = write;
            Read = read;
            Materialize = materialize;
        }
    }
}