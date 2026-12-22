namespace CouchCat.Core
{
    /// <summary>Finds content by its key, for example a prefab or an item definition.</summary>
    public interface IContentResolver<T>
    {
        /// <summary>Returns false, and the default value, if there is no content with this key. Never allocates.</summary>
        bool TryResolve(ContentKey key, out T content);
    }

    /// <summary>Tells whether two machines, or a save and the running build, have the same content.</summary>
    public interface IContentCatalogInfo
    {
        /// <summary>
        /// A hash of everything in the catalog. Equal content gives an equal hash on every machine,
        /// whatever order it was loaded in.
        /// </summary>
        ulong CatalogHash { get; }
    }
}
