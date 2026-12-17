namespace Appegy.Storage
{
    public sealed class StorageShapeChange : StorageSchemaOperation
    {
        public StorageShape Shape { get; }
        public bool Added { get; }

        internal StorageShapeChange(
            StorageShape shape,
            bool added
        ) : base(null, null)
        {
            Shape = shape;
            Added = added;
        }
    }
}