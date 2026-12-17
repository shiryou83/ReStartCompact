namespace ReStart.Core;

/// <summary>Compares two catalog snapshots field by field so an unchanged re-enumeration need not rebuild views.</summary>
public static class AppCatalogComparison
{
    /// <summary>Returns whether both snapshots contain the same entries, in the same order, with identical identities, names, targets, folders, flags and search aliases.</summary>
    /// <param name="current">The catalog currently displayed.</param>
    /// <param name="candidate">A freshly enumerated catalog.</param>
    /// <returns>True only when no entry was added, removed, reordered or altered; neither list is mutated.</returns>
    public static bool Same(IReadOnlyList<AppEntry> current, IReadOnlyList<AppEntry> candidate)
    {
        if (ReferenceEquals(current, candidate)) return true;
        if (current.Count != candidate.Count) return false;
        for (var i = 0; i < current.Count; i++)
        {
            var a = current[i]; var b = candidate[i];
            if (a.IsShellApp != b.IsShellApp || a.ExcludeFromRecentlyAdded != b.ExcludeFromRecentlyAdded || a.ExcludeFromMostUsed != b.ExcludeFromMostUsed
                || !string.Equals(a.Id, b.Id, StringComparison.Ordinal) || !string.Equals(a.Name, b.Name, StringComparison.Ordinal)
                || !string.Equals(a.LaunchTarget, b.LaunchTarget, StringComparison.Ordinal) || !string.Equals(a.FolderPath, b.FolderPath, StringComparison.Ordinal)
                || !string.Equals(a.ShortcutPath, b.ShortcutPath, StringComparison.Ordinal) || !string.Equals(a.ExecutablePath, b.ExecutablePath, StringComparison.Ordinal)
                || !a.SearchAliases.SequenceEqual(b.SearchAliases, StringComparer.Ordinal) || !a.SecondarySearchAliases.SequenceEqual(b.SecondarySearchAliases, StringComparer.Ordinal))
                return false;
        }
        return true;
    }
}
