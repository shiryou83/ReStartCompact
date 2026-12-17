using ReStart.Core;

namespace ReStart.Core.Tests;

public class SearchPrefixTests
{
    [Theory]
    [InlineData(">lock", SearchScope.Commands, "lock")]
    [InlineData("> restart ", SearchScope.Commands, "restart")]
    [InlineData(">", SearchScope.Commands, "")]
    [InlineData("?weather madrid", SearchScope.Web, "weather madrid")]
    [InlineData("  ? how to", SearchScope.Web, "how to")]
    [InlineData("/report", SearchScope.Files, "report")]
    [InlineData("/ a b", SearchScope.Files, "a b")]
    [InlineData("chrome", SearchScope.Everything, "chrome")]
    [InlineData(" chrome ", SearchScope.Everything, "chrome")]
    [InlineData("a>b", SearchScope.Everything, "a>b")]
    [InlineData("what?", SearchScope.Everything, "what?")]
    [InlineData("", SearchScope.Everything, "")]
    [InlineData(null, SearchScope.Everything, "")]
    public void SplitsOnlyTheLeadingPrefix(string? query, SearchScope scope, string text)
        => Assert.Equal(new SearchPrefix(scope, text), SearchPrefix.Parse(query));

    [Fact]
    public void OnlyOnePrefixIsConsumed() => Assert.Equal(new SearchPrefix(SearchScope.Commands, "?x"), SearchPrefix.Parse(">?x"));
}
