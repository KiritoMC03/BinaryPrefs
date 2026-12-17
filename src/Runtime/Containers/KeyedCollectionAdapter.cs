namespace Appegy.Storage
{
    public abstract class KeyedCollectionAdapter<TRoot, TContext, TKey, TValue>
    {
        public abstract void Write(
            TRoot root,
            KeyedCollectionWriter<TKey, TValue> writer
        );

        public abstract void Add(
            TRoot root,
            TContext context,
            TKey key,
            in TValue value
        );
    }
}