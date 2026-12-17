using System.Windows.Threading;
using ReStart.Core;

namespace ReStart.App;

public partial class MainWindow
{
    private long _catalogRefreshedAt;
    private Task? _catalogRefresh;

    private void RequestCatalogRefresh(bool opening = false)
    {
        if (_preview || !_ready || !IconsReady || _exit || _catalogRefresh != null) return;
        if (Environment.TickCount64 - _catalogRefreshedAt < (opening ? 5000 : 30000)) return;
        _ = RefreshCatalogAsync();
    }

    private Task RefreshCatalogAsync() => _catalogRefresh ??= RefreshCatalogCoreAsync();

    // The last enumerated catalog is kept in one small file so a start can show it at once while Windows is enumerated
    // again in parallel. It is rewritten only when the catalog actually changed (an install or removal), never on a timer.
    private CatalogSnapshot? _catalogSnapshot;
    private readonly object _catalogSnapshotWrite = new();
    private bool UsesCatalogSnapshot => !_preview && !_catalogFixture;
    private string CatalogSnapshotPath => Path.Combine(Path.GetDirectoryName(_store.FilePath)!, "catalog-cache.json");

    private CatalogSnapshot? ReadCatalogSnapshot()
        => UsesCatalogSnapshot ? CatalogSnapshotStore.Read(CatalogSnapshotPath, System.Globalization.CultureInfo.CurrentUICulture.Name, Environment.OSVersion.Version.Build) : null;

    private void SaveCatalogSnapshotIfChanged(IReadOnlyList<AppEntry> apps)
    {
        if (!UsesCatalogSnapshot || apps.Count == 0) return;
        var folders = _catalog.FolderPaths;
        if (CatalogSnapshotStore.Same(_catalogSnapshot, apps, folders)) return;
        var snapshot = new CatalogSnapshot(System.Globalization.CultureInfo.CurrentUICulture.Name, Environment.OSVersion.Version.Build, apps.ToArray(), folders);
        _catalogSnapshot = snapshot;
        var path = CatalogSnapshotPath;
        _ = Task.Run(() =>
        {
            try { lock (_catalogSnapshotWrite) CatalogSnapshotStore.Write(path, snapshot); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        });
    }

    private async Task RefreshCatalogCoreAsync(Task<List<AppEntry>>? pending = null)
    {
        await Dispatcher.Yield(DispatcherPriority.Background);
        try
        {
            var apps = await (pending ?? _loadCatalog());
            SaveCatalogSnapshotIfChanged(apps);
            await WaitForCatalogViewsAsync();
            if (_exit) return;
            // Opening Start re-enumerates the shell. Rebuilding several hundred rows for an identical catalog
            // only stalls the interface right as the menu appears.
            var unchanged = AppCatalogComparison.Same(_apps, apps);
            var iconsPending = apps.Any(a => !_catalog.Icons.ContainsKey(a.Id));
            if (!unchanged)
            {
                _apps = apps;
                _artworkRequested = "";
                RenderApps(); RefreshSearchResults();
            }
            await _catalog.LoadIconsAsync(apps);
            await WaitForCatalogViewsAsync();
            if (_exit) return;
            var retained = apps.Select(a => a.Id).Concat(Document.Groups.SelectMany(g => g.Tiles)
                .SelectMany(t => new[] { t }.Concat(t.Children)).Select(t => t.AppId)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var stale = _catalog.Icons.Keys.Where(id => !retained.Contains(id)).ToArray();
            foreach (var id in stale) _catalog.Icons.TryRemove(id, out _);
            if (!unchanged || iconsPending || stale.Length > 0) { RenderApps(); RefreshSearchResults(); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        { if (!_exit && IsVisible) SetStatus(L.T(K.ErrorCatalogLoad)); }
        finally { _catalogRefreshedAt = Environment.TickCount64; _catalogRefresh = null; }
    }

    private async Task WaitForCatalogViewsAsync()
    {
        while (!_exit && (_dragging || _editingGroupHeader?.IsEditing == true || _dialogDepth > 0)) await Task.Delay(100);
    }
}
