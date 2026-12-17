namespace ReStart.Core.Tests;

public class AppCatalogComparisonTests
{
    private static AppEntry[] Catalog() =>
    [
        new("a", "Alpha", "a.exe", false, "Tools") { SearchAliases = ["alpha.exe"], ExecutablePath = @"C:\a\alpha.exe" },
        new("b", "Beta", "b", true) { SecondarySearchAliases = ["cmd.exe"] }
    ];

    [Fact]
    public void IdenticalSnapshotsFromSeparateEnumerationsAreTheSame()
        => Assert.True(AppCatalogComparison.Same(Catalog(), Catalog()));

    [Fact]
    public void AddedRemovedReorderedOrAlteredEntriesAreDetected()
    {
        var baseline = Catalog();
        Assert.False(AppCatalogComparison.Same(baseline, [baseline[0]]));
        Assert.False(AppCatalogComparison.Same(baseline, [baseline[1], baseline[0]]));
        Assert.False(AppCatalogComparison.Same(baseline, [baseline[0] with { Name = "Alpha 2" }, baseline[1]]));
        Assert.False(AppCatalogComparison.Same(baseline, [baseline[0] with { FolderPath = "Other" }, baseline[1]]));
        Assert.False(AppCatalogComparison.Same(baseline, [baseline[0] with { SearchAliases = ["other.exe"] }, baseline[1]]));
        Assert.False(AppCatalogComparison.Same(baseline, [baseline[0], baseline[1] with { ExcludeFromMostUsed = true }]));
        Assert.False(AppCatalogComparison.Same(baseline, [baseline[0], baseline[1] with { SecondarySearchAliases = [] }]));
    }
}
