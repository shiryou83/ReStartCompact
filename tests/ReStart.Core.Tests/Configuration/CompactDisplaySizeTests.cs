using System.Text.Json;

namespace ReStart.Core.Tests;

public class CompactDisplaySizeTests
{
    [Fact]
    public void AnUnseenDisplayUsesTheLastSizeChosenAnywhere()
    {
        var p = new Preferences();
        Assert.Equal(new CompactMenuSize(800, 640), p.CompactSizeFor(@"\\.\DISPLAY1"));
        p.RememberCompactSize(@"\\.\DISPLAY1", 1000, 700);
        Assert.Equal(new CompactMenuSize(1000, 700), p.CompactSizeFor(@"\\.\DISPLAY2"));
        Assert.Equal(new CompactMenuSize(1000, 700), p.CompactSizeFor(null));
    }

    [Fact]
    public void EachDisplayKeepsItsOwnSize()
    {
        var p = new Preferences();
        p.RememberCompactSize(@"\\.\DISPLAY1", 900, 600);
        p.RememberCompactSize(@"\\.\DISPLAY2", 1400, 900);
        Assert.Equal(new CompactMenuSize(900, 600), p.CompactSizeFor(@"\\.\DISPLAY1"));
        Assert.Equal(new CompactMenuSize(1400, 900), p.CompactSizeFor(@"\\.\DISPLAY2"));
        Assert.Equal((1400, 900), (p.CompactMenuWidth, p.CompactMenuHeight));
        p.RememberCompactSize(@"\\.\DISPLAY1", 950, 600);
        Assert.Equal(2, p.CompactMenuSizes.Count);
    }

    [Fact]
    public void InvalidSizesAndNamesAreIgnoredAndTheMapIsBounded()
    {
        var p = new Preferences();
        p.RememberCompactSize("a", 0, 500); p.RememberCompactSize("a", 500, -1);
        Assert.Empty(p.CompactMenuSizes); Assert.Equal(800, p.CompactMenuWidth);
        p.RememberCompactSize("", 700, 500); p.RememberCompactSize(new string('x', 65), 700, 500);
        Assert.Empty(p.CompactMenuSizes); Assert.Equal(700, p.CompactMenuWidth);
        for (var i = 0; i < 20; i++) p.RememberCompactSize("D" + i, 700 + i, 500);
        Assert.Equal(Preferences.MaximumCompactDisplays, p.CompactMenuSizes.Count);
        Assert.Equal(new CompactMenuSize(719, 500), p.CompactSizeFor("D19"));
    }

    [Fact]
    public void SizesRoundTripAndOldOrBrokenFilesNormalize()
    {
        Assert.Empty(JsonSerializer.Deserialize<Preferences>("{}")!.CompactMenuSizes);
        var document = new LayoutDocument { Preferences = new() };
        document.Preferences.RememberCompactSize("D1", 1000, 700);
        var restored = JsonSerializer.Deserialize<LayoutDocument>(JsonSerializer.Serialize(document))!;
        restored.Normalize();
        Assert.Equal(new CompactMenuSize(1000, 700), restored.Preferences.CompactSizeFor("D1"));

        var broken = JsonSerializer.Deserialize<LayoutDocument>("""{"Version":4,"Preferences":{"CompactMenuSizes":{"ok":{"Width":900,"Height":600},"zero":{"Width":0,"Height":5},"":{"Width":9,"Height":9},"nul":null}}}""")!;
        broken.Preferences.CompactMenuSizes ??= [];
        broken.Normalize();
        Assert.Equal(["ok"], broken.Preferences.CompactMenuSizes.Keys);
        var nulled = JsonSerializer.Deserialize<LayoutDocument>("""{"Version":4,"Preferences":{"CompactMenuSizes":null}}""")!;
        nulled.Normalize();
        Assert.Empty(nulled.Preferences.CompactMenuSizes);
    }
}
