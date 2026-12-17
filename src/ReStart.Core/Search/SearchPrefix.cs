namespace ReStart.Core;

/// <summary>Names what a search query asks for.</summary>
public enum SearchScope
{
    /// <summary>Apps, settings, indexed files and arithmetic together.</summary>
    Everything,
    /// <summary>Session and power commands such as lock, sleep or restart.</summary>
    Commands,
    /// <summary>An explicit browser search only.</summary>
    Web,
    /// <summary>Indexed files only.</summary>
    Files
}

/// <summary>A search query split into the scope chosen by an optional leading prefix and the text that remains.</summary>
/// <param name="Scope">The scope the prefix selected, or <see cref="SearchScope.Everything"/> without one.</param>
/// <param name="Text">The query with the prefix and the whitespace after it removed; the trimmed original when there is no prefix.</param>
public readonly record struct SearchPrefix(SearchScope Scope, string Text)
{
    /// <summary>Splits a query on its first character: <c>&gt;</c> for commands, <c>?</c> for the web, <c>/</c> for files.</summary>
    /// <param name="query">Untrusted search text; null is treated as empty.</param>
    /// <returns>The scope and remaining text. Only the first non-blank character is a prefix, and nothing is executed or contacted.</returns>
    public static SearchPrefix Parse(string? query)
    {
        var text = query?.Trim() ?? "";
        if (text.Length == 0) return new(SearchScope.Everything, "");
        var scope = text[0] switch { '>' => SearchScope.Commands, '?' => SearchScope.Web, '/' => SearchScope.Files, _ => SearchScope.Everything };
        return scope == SearchScope.Everything ? new(scope, text) : new(scope, text[1..].Trim());
    }
}
