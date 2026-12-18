namespace Appegy.Storage
{
    /// <summary>Reads and writes a keyed section backed by a custom collection or an ECS pool.</summary>
    public abstract class KeyedCollectionAdapter<TRoot, TContext, TKey, TValue>
    {
        /// <summary>Enumerates the current entries and passes them to the section writer.</summary>
        public abstract void Write(
            TRoot root,
            KeyedCollectionWriter<TKey, TValue> writer
        );

        /// <summary>Inserts a loaded entry into the runtime collection.</summary>
        public abstract void Add(
            TRoot root,
            TContext context,
            TKey key,
            in TValue value
        );
    }
}