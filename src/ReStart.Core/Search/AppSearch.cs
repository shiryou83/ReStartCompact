using System.Globalization;
using System.Text;

namespace ReStart.Core;

/// <summary>Ranks local application names and OS-supplied executable aliases after Unicode-width and kana normalization.</summary>
public static class AppSearch
{
    /// <summary>Returns up to limit matches, prioritizing exact display names and aliases before prefix, word-prefix and substring matches.</summary>
    /// <param name="apps">Flat catalog of installed app identities, display names and search-only executable aliases; entries and alias lists are not mutated.</param>
    /// <param name="query">Search text; matching normalizes case, Unicode width, and hiragana/katakana forms.</param>
    /// <param name="limit">Maximum number of ranked apps to return.</param>
    /// <param name="usage">Optional opt-in app usage snapshot; only equally strong text matches are ordered by descending usage and last launch. Null preserves name-only tie breaking. Neither observations nor apps are mutated.</param>
    /// <param name="names">Optional name comparer for final ties, such as Windows NLS collation. Null uses the current culture's case-insensitive comparer.</param>
    /// <returns>Ranked matching apps, limited to the requested count; a blank query returns name-sorted entries without usage weighting.</returns>
    public static IReadOnlyList<AppEntry> Find(IEnumerable<AppEntry> apps, string query, int limit = 80,
        IReadOnlyDictionary<string, WindowsAppUsage>? usage = null, IComparer<string>? names = null)
    {
        var words = Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = Rank(apps, words, usage, names, limit, fuzzy: false);
        // A typo only matters when nothing matched: otherwise near-misses would pad every list of real matches.
        return found.Count > 0 || words.Length != 1 || words[0].Length < MinimumFuzzyLength ? found : Rank(apps, words, usage, names, limit, fuzzy: true);
    }

    private const int MinimumFuzzyLength = 4;

    private static List<AppEntry> Rank(IEnumerable<AppEntry> apps, string[] words, IReadOnlyDictionary<string, WindowsAppUsage>? usage, IComparer<string>? names, int limit, bool fuzzy)
        => apps.Select(app => (App: app, Rank: fuzzy ? FuzzyRank(app, words[0]) : Rank(app, words)))
            .Where(x => x.Rank < int.MaxValue)
            .OrderBy(x => x.Rank)
            .ThenByDescending(x => words.Length == 0 ? 0 : Math.Clamp(usage?.GetValueOrDefault(x.App.Id)?.Launches ?? 0, 0, 1_000_000))
            .ThenByDescending(x => words.Length == 0 ? default : usage?.GetValueOrDefault(x.App.Id)?.LastLaunched ?? default)
            .ThenBy(x => x.App.Name, names ?? StringComparer.CurrentCultureIgnoreCase)
            .Take(limit).Select(x => x.App).ToList();

    private static int Rank(AppEntry app, string[] words)
    {
        if (words.Length == 0) return 0;
        var name = Fold(app.Name);
        var aliases = app.SearchAliases.Select(Fold).Where(a => a.Length > 0).ToArray();
        var secondary = app.SecondarySearchAliases.Select(Fold).Where(a => a.Length > 0).ToArray();
        var query = string.Join(' ', words);
        if (name == query) return 0;
        if (aliases.Contains(query, StringComparer.Ordinal)) return 1;
        bool Contains(string text, string word) => text.Contains(word, StringComparison.Ordinal);
        if (words.All(word => Contains(name, word)))
        {
            if (name.StartsWith(words[0], StringComparison.Ordinal)) return 2;
            if (words.All(word => name.Split([' ', '-', '.', '_'], StringSplitOptions.RemoveEmptyEntries).Any(part => part.StartsWith(word, StringComparison.Ordinal)))) return 3;
            return 5;
        }
        if (words.All(word => Contains(name, word) || aliases.Any(a => Contains(a, word))))
            return aliases.Any(a => a.StartsWith(words[0], StringComparison.Ordinal)) ? 4 : 6;
        if (!words.All(word => Contains(name, word) || aliases.Concat(secondary).Any(a => Contains(a, word))))
            return words.Length == 1 && IsAcronym(app.Name, words[0]) ? 6 : int.MaxValue;
        if (secondary.Contains(query, StringComparer.Ordinal)) return 7;
        return secondary.Any(a => a.StartsWith(words[0], StringComparison.Ordinal)) ? 8 : 9;
    }

    // Word starts of a display name, including camelCase boundaries ("PowerShell" -> Power, Shell), folded for comparison.
    private static List<string> NameWords(string name)
    {
        var parts = new List<string>(); var start = -1;
        for (var i = 0; i <= name.Length; i++)
        {
            var separator = i == name.Length || !char.IsLetterOrDigit(name[i]);
            var camel = i > 0 && i < name.Length && start >= 0 && char.IsUpper(name[i]) && char.IsLower(name[i - 1]);
            if ((separator || camel) && start >= 0) { parts.Add(Fold(name[start..i])); start = -1; }
            if (!separator && start < 0) start = i;
        }
        return parts;
    }

    /// <summary>Matches a single query word against the initials of consecutive name words ("vsc" for Visual Studio Code); each word may contribute a prefix ("vscode").</summary>
    private static bool IsAcronym(string name, string query)
    {
        if (query.Length < 2 || query.Length > 12) return false;
        var folded = Fold(name);
        // Cheap rejection before any splitting: the first word starts with the first letter.
        if (folded.Length == 0 || folded[0] != query[0]) return false;
        var parts = NameWords(name);
        return parts.Count >= 2 && Consume(parts, 0, query, 0, 0);

        static bool Consume(List<string> parts, int part, string query, int position, int used)
        {
            if (position == query.Length) return used >= 2;
            if (part == parts.Count) return false;
            var word = parts[part];
            // A purely numeric word (a version or year) is not part of an acronym.
            if (word.All(char.IsDigit) && Consume(parts, part + 1, query, position, used)) return true;
            for (var take = Math.Min(word.Length, query.Length - position); take >= 1; take--)
                if (string.CompareOrdinal(word, 0, query, position, take) == 0 && Consume(parts, part + 1, query, position + take, used + 1)) return true;
            return false;
        }
    }

    /// <summary>Accepts one typing error (substitution, omission, addition or swapped letters) in the start of any name word, keeping the first letter.</summary>
    private static int FuzzyRank(AppEntry app, string query)
    {
        var parts = NameWords(app.Name);
        for (var i = 0; i < parts.Count; i++)
        {
            // From each word start, also compare against the following words run together ("powershell" for Power + Shell).
            var tail = i == parts.Count - 1 ? parts[i] : string.Concat(parts.Skip(i));
            if (tail.Length >= 3 && tail[0] == query[0] && NearPrefix(tail, query)) return 10;
        }
        return int.MaxValue;
    }

    private static bool NearPrefix(string word, string query)
    {
        for (var length = Math.Max(1, query.Length - 1); length <= Math.Min(word.Length, query.Length + 1); length++)
            if (Distance(word.AsSpan(0, length), query) <= 1) return true;
        return false;
    }

    // Optimal string alignment distance, which counts a swap of two adjacent letters as one edit.
    private static int Distance(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return 2;
        Span<int> previous2 = stackalloc int[b.Length + 1], previous = stackalloc int[b.Length + 1], current = stackalloc int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) previous[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var value = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) value = Math.Min(value, previous2[j - 2] + 1);
                current[j] = value;
            }
            var rotate = previous2; previous2 = previous; previous = current; current = rotate;
        }
        return previous[b.Length];
    }

    private static string Fold(string text) => string.Concat((text ?? "").Normalize(NormalizationForm.FormKC)
        .ToLower(CultureInfo.InvariantCulture).Select(c => c is >= '\u30A1' and <= '\u30F6' ? (char)(c - 0x60) : c));
}
