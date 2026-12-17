using System.Globalization;
using ReStart.Core;

namespace ReStart.Core.Tests;

public class SearchCalculatorTests
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    [Theory]
    [InlineData("2+3", "5")]
    [InlineData("2 + 3 * 4", "14")]
    [InlineData("(2+3)*4", "20")]
    [InlineData("10/4", "2.5")]
    [InlineData("2^10", "1024")]
    [InlineData("2^3^2", "512")]
    [InlineData("-3+5", "2")]
    [InlineData("--3+1", "4")]
    [InlineData("2*-3", "-6")]
    [InlineData("0.1+0.2", "0.3")]
    [InlineData("1,5*2", "3")]
    [InlineData("6×7", "42")]
    [InlineData("84÷2", "42")]
    [InlineData("sqrt(16)+1", "5")]
    [InlineData("abs(-4.5)", "4.5")]
    [InlineData("round(2.5)", "3")]
    [InlineData("floor(2.9)+ceil(2.1)", "5")]
    [InlineData("2*pi", "6.28318530718")]
    [InlineData("ln(e)", "1")]
    [InlineData("log(1000)", "3")]
    [InlineData("SQRT(9)", "3")]
    [InlineData("123456789*1000", "123456789000")]
    [InlineData("1-1", "0")]
    [InlineData("0*-1", "0")]
    public void EvaluatesEnglishFormattedResults(string query, string expected)
    {
        Assert.True(SearchCalculator.TryEvaluate(query, En, out var result), query);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void FormatsWithTheCultureDecimalSeparator()
    {
        Assert.True(SearchCalculator.TryEvaluate("10/4", Es, out var result));
        Assert.Equal("2,5", result);
        Assert.True(SearchCalculator.TryEvaluate("1/3", null, out result));
        Assert.Equal("0.333333333333", result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("42")]
    [InlineData("pi")]
    [InlineData("e")]
    [InlineData("-5")]
    [InlineData("7zip")]
    [InlineData("7-zip")]
    [InlineData("3d")]
    [InlineData("2e3")]
    [InlineData("e2")]
    [InlineData("2+")]
    [InlineData("+")]
    [InlineData("(2+3")]
    [InlineData("2+3)")]
    [InlineData("()")]
    [InlineData("2 3")]
    [InlineData("3(4)")]
    [InlineData("1/0")]
    [InlineData("ln(0)")]
    [InlineData("sqrt(-1)")]
    [InlineData("1,2,3+1")]
    [InlineData("2..5+1")]
    [InlineData("foo(2)")]
    [InlineData("system(1)")]
    [InlineData("2**3")]
    [InlineData("10:30")]
    [InlineData("1e400*1")]
    [InlineData("visual studio")]
    public void RejectsAnythingThatIsNotAnExpression(string query)
    {
        Assert.False(SearchCalculator.TryEvaluate(query, En, out var result), query);
        Assert.Equal("", result);
    }

    [Fact]
    public void RejectsNullControlCharactersAndOverlongText()
    {
        Assert.False(SearchCalculator.TryEvaluate(null, En, out _));
        Assert.False(SearchCalculator.TryEvaluate("1+\n1", En, out _));
        Assert.False(SearchCalculator.TryEvaluate(string.Join("+", Enumerable.Repeat("1", 150)), En, out _));
    }

    [Fact]
    public void DeepNestingFailsInsteadOfOverflowingTheStack()
    {
        Assert.False(SearchCalculator.TryEvaluate(new string('(', 90) + "1" + new string(')', 90), En, out _));
        Assert.False(SearchCalculator.TryEvaluate(new string('-', 150) + "1", En, out _));
        Assert.True(SearchCalculator.TryEvaluate(new string('(', 20) + "1+1" + new string(')', 20), En, out var result));
        Assert.Equal("2", result);
    }

    [Fact]
    public void HugeValuesAreRejectedOrReadable()
    {
        Assert.False(SearchCalculator.TryEvaluate("10^400", En, out _));
        Assert.True(SearchCalculator.TryEvaluate("2^60", En, out var result));
        Assert.Equal("1.15292150461E+18", result);
    }
}
