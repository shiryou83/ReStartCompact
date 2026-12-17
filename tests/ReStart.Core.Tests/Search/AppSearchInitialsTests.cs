namespace ReStart.Core.Tests;

public class AppSearchInitialsTests
{
    private static readonly AppEntry[] Apps =
    [
        new("vscode", "Visual Studio Code", ""), new("vs", "Visual Studio 2022", ""), new("chrome", "Google Chrome", ""),
        new("ps", "Windows PowerShell", ""), new("edge", "Microsoft Edge", ""), new("notepad", "Notepad", ""),
        new("paint", "Paint", ""), new("calc", "Calculator", ""), new("word", "Microsoft Word", ""), new("files", "File Explorer", "")
    ];
    private static string[] Ids(string query) => AppSearch.Find(Apps, query).Select(a => a.Id).ToArray();

    [Theory]
    [InlineData("vsc", "vscode")]
    [InlineData("vscode", "vscode")]
    [InlineData("gc", "chrome")]
    [InlineData("mw", "word")]
    [InlineData("fe", "files")]
    public void InitialsFindAppsWithoutTheirLetters(string query, string id) => Assert.Contains(id, Ids(query));

    [Fact]
    public void CamelCaseWordsCountAsWords() => Assert.Contains("ps", Ids("wps"));

    [Fact]
    public void YearsAndVersionsAreNotPartOfAnAcronym() => Assert.Contains("vs", Ids("vs"));

    [Fact]
    public void InitialsRankBelowRealTextMatches()
    {
        var apps = new[] { new AppEntry("a", "Very Special Case", ""), new AppEntry("b", "Vscape", "") };
        Assert.Equal(new[] { "b", "a" }, AppSearch.Find(apps, "vsc").Select(a => a.Id));
    }

    [Theory]
    [InlineData("vsx")]
    [InlineData("zz")]
    [InlineData("ne")]
    [InlineData("pad")]
    public void NonMatchingInitialsFindNothingExtra(string query) => Assert.DoesNotContain("vscode", Ids(query));

    [Fact]
    public void ASingleWordNameIsNeverAnAcronym() => Assert.DoesNotContain("notepad", Ids("nt"));

    [Theory]
    [InlineData("chrmoe", "chrome")]
    [InlineData("calcualtor", "calc")]
    [InlineData("notpad", "notepad")]
    [InlineData("exlorer", "files")]
    [InlineData("pwoershell", "ps")]
    public void OneTypoStillFindsTheApp(string query, string id) => Assert.Equal(id, Assert.Single(Ids(query)));

    [Theory]
    [InlineData("xhrome")]
    [InlineData("qqqq")]
    [InlineData("chro")]
    public void TyposNeverChangeFirstLetterOrShortQueries(string query)
    {
        if (query == "chro") Assert.Equal(new[] { "chrome" }, Ids(query));
        else Assert.Empty(Ids(query));
    }

    [Fact]
    public void FuzzyMatchesAreOnlyAFallback()
    {
        // "paint" matches exactly, so the near-miss "pain" style neighbours must not be added.
        var apps = new[] { new AppEntry("p", "Paint", ""), new AppEntry("q", "Pains", "") };
        Assert.Equal(new[] { "p" }, AppSearch.Find(apps, "paint").Select(a => a.Id));
    }

    [Fact]
    public void MultipleWordQueriesNeverUseInitialsOrTypos()
    {
        Assert.Empty(Ids("visual edge"));
        Assert.Empty(Ids("vs c"));
        Assert.Empty(Ids("gogle chrome"));
    }
}
