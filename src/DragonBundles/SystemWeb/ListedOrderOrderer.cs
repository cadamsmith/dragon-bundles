namespace DragonBundles;

/// <summary>
/// Keeps a bundle's files in the order they were listed. System.Web.Optimization's default orderer applies
/// <c>BundleCollection.FileSetOrderList</c> (jquery, reset, normalize... first); this one doesn't, so classic ASP.NET
/// bundles the same way ASP.NET Core does (#93).
/// </summary>
sealed class ListedOrderOrderer : IBundleOrderer
{
    public static ListedOrderOrderer Instance { get; } = new();

    public IEnumerable<BundleFile> OrderFiles(BundleContext context, IEnumerable<BundleFile> files) => files;
}
