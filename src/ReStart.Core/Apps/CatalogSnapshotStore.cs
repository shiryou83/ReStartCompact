using System.Text.Json;

namespace ReStart.Core;

/// <summary>Holds the last enumerated app catalog so the next start can show it before Windows has been enumerated again.</summary>
/// <param name="Culture">UI culture name the display names were produced under.</param>
/// <param name="OsBuild">Windows build the catalog was produced on.</param>
/// <param name="Apps">Catalog entries in enumeration order.</param>
/// <param name="Folders">Start-menu display folder paths mapped to their physical directories, used for folder icons.</param>
public sealed record CatalogSnapshot(string Culture, int OsBuild, IReadOnlyList<AppEntry> Apps, IReadOnlyDictionary<string, string> Folders);

/// <summary>Reads and writes one small local snapshot file. A snapshot is only a head start: it is discarded when unreadable, foreign or outdated, and the live enumeration always replaces it.</summary>
public static class CatalogSnapshotStore
{
    private const int FormatVersion = 1;
    private const long MaxBytes = 8L * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    private sealed record Document(int Version, string Culture, int OsBuild, List<AppEntry> Apps, Dictionary<string, string> Folders);

    /// <summary>Reads a snapshot made for the same language and Windows build.</summary>
    /// <param name="path">Snapshot file; a missing file is an ordinary miss.</param>
    /// <param name="culture">Current UI culture name; entries made under another language are ignored.</param>
    /// <param name="osBuild">Current Windows build; entries made on another build are ignored.</param>
    /// <returns>The validated snapshot, or null when the file is absent, oversized, malformed, incomplete or produced elsewhere.</returns>
    public static CatalogSnapshot? Read(string path, string culture, int osBuild)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxBytes) return null;
            using var stream = File.OpenRead(path);
            var document = JsonSerializer.Deserialize<Document>(stream, Options);
            if (document is not { Apps: { Count: > 0 } apps, Folders: { } folders } || document.Version != FormatVersion
                || !string.Equals(document.Culture, culture, StringComparison.Ordinal) || document.OsBuild != osBuild) return null;
            foreach (var app in apps)
                if (app is null || string.IsNullOrWhiteSpace(app.Id) || string.IsNullOrWhiteSpace(app.Name) || app.LaunchTarget is null || app.FolderPath is null
                    || app.ShortcutPath is null || app.ExecutablePath is null || app.SearchAliases is null || app.SecondarySearchAliases is null
                    || app.SearchAliases.Any(a => a is null) || app.SecondarySearchAliases.Any(a => a is null)) return null;
            if (folders.Any(f => string.IsNullOrEmpty(f.Key) || string.IsNullOrEmpty(f.Value))) return null;
            return new(document.Culture, document.OsBuild, apps, new Dictionary<string, string>(folders, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { return null; }
    }

    /// <summary>Replaces the snapshot atomically so an interrupted write can never leave a partial file behind.</summary>
    /// <param name="path">Destination file; its directory is created when missing.</param>
    /// <param name="snapshot">Catalog to store.</param>
    /// <exception cref="IOException">The temporary file could not be written or moved into place.</exception>
    /// <exception cref="UnauthorizedAccessException">The destination is not writable.</exception>
    public static void Write(string path, CatalogSnapshot snapshot)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var document = new Document(FormatVersion, snapshot.Culture, snapshot.OsBuild, snapshot.Apps.ToList(), new Dictionary<string, string>(snapshot.Folders));
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, document, Options);
            File.Move(temporary, path, overwrite: true);
        }
        finally { try { File.Delete(temporary); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }

    /// <summary>Returns whether a freshly enumerated catalog would produce the same snapshot, so an unchanged catalog is never rewritten.</summary>
    /// <param name="stored">The snapshot last read or written, or null when none exists.</param>
    /// <param name="apps">Freshly enumerated entries.</param>
    /// <param name="folders">Freshly enumerated display folders.</param>
    /// <returns>True when entries and folders are identical.</returns>
    public static bool Same(CatalogSnapshot? stored, IReadOnlyList<AppEntry> apps, IReadOnlyDictionary<string, string> folders)
        => stored != null && AppCatalogComparison.Same(stored.Apps, apps) && stored.Folders.Count == folders.Count
           && folders.All(f => stored.Folders.TryGetValue(f.Key, out var value) && string.Equals(value, f.Value, StringComparison.OrdinalIgnoreCase));
}
