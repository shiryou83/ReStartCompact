namespace ReStart.Core.Tests;

public sealed class CatalogSnapshotStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "restart-catalog-" + Guid.NewGuid().ToString("N"));
    private string Path_ => Path.Combine(_directory, "catalog-cache.json");
    public void Dispose() { try { Directory.Delete(_directory, true); } catch (IOException) { } }

    private static CatalogSnapshot Snapshot() => new("es-ES", 26100,
    [
        new AppEntry("a", "Alpha", "a.lnk", false, "Tools") { SearchAliases = ["alpha.exe"], ExecutablePath = @"C:\a\alpha.exe", ExcludeFromMostUsed = true },
        new AppEntry("b", "Beta", "b")
    ], new Dictionary<string, string> { ["Tools"] = @"C:\Start\Tools" });

    [Fact]
    public void RoundTripPreservesEntriesAndFolders()
    {
        var snapshot = Snapshot();
        CatalogSnapshotStore.Write(Path_, snapshot);
        var read = CatalogSnapshotStore.Read(Path_, "es-ES", 26100);
        Assert.NotNull(read);
        Assert.True(AppCatalogComparison.Same(snapshot.Apps, read.Apps));
        Assert.Equal(@"C:\Start\Tools", read.Folders["tools"]);
        Assert.True(CatalogSnapshotStore.Same(read, snapshot.Apps, snapshot.Folders));
    }

    [Fact]
    public void ForeignLanguageBuildOrMissingFileIsAMiss()
    {
        Assert.Null(CatalogSnapshotStore.Read(Path_, "es-ES", 26100));
        CatalogSnapshotStore.Write(Path_, Snapshot());
        Assert.Null(CatalogSnapshotStore.Read(Path_, "en-US", 26100));
        Assert.Null(CatalogSnapshotStore.Read(Path_, "es-ES", 22631));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"Version\":1,\"Culture\":\"es-ES\",\"OsBuild\":26100,\"Apps\":[],\"Folders\":{}}")]
    [InlineData("{\"Version\":1,\"Culture\":\"es-ES\",\"OsBuild\":26100,\"Apps\":[{\"Id\":\"\",\"Name\":\"x\",\"LaunchTarget\":\"y\"}],\"Folders\":{}}")]
    [InlineData("{\"Version\":2,\"Culture\":\"es-ES\",\"OsBuild\":26100,\"Apps\":[{\"Id\":\"a\",\"Name\":\"x\",\"LaunchTarget\":\"y\"}],\"Folders\":{}}")]
    public void DamagedOrIncompleteFilesAreIgnored(string content)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path_, content);
        Assert.Null(CatalogSnapshotStore.Read(Path_, "es-ES", 26100));
    }

    [Fact]
    public void UnchangedCatalogIsRecognizedAndAChangedOneIsNot()
    {
        var snapshot = Snapshot();
        Assert.True(CatalogSnapshotStore.Same(snapshot, Snapshot().Apps, Snapshot().Folders));
        Assert.False(CatalogSnapshotStore.Same(null, snapshot.Apps, snapshot.Folders));
        Assert.False(CatalogSnapshotStore.Same(snapshot, [snapshot.Apps[0]], snapshot.Folders));
        Assert.False(CatalogSnapshotStore.Same(snapshot, snapshot.Apps, new Dictionary<string, string>()));
    }

    [Fact]
    public void WriteLeavesNoTemporaryFile()
    {
        CatalogSnapshotStore.Write(Path_, Snapshot());
        Assert.Single(Directory.GetFiles(_directory));
    }
}
