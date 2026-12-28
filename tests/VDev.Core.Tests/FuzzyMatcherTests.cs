using VDev.Core;
using Xunit;

namespace VDev.Core.Tests;

public sealed class FuzzyMatcherTests
{
    [Theory]
    [InlineData("cfg", "src/Services/ConfigService.cs")]
    [InlineData("mwin", "src/VDev/Views/MainWindow.axaml.cs")]
    [InlineData("hpy", "examples/hello.py")]
    [InlineData("PY", "src/hello.py")]
    [InlineData("config service", "src/Services/ConfigService.cs")]
    public void Score_MatchesSubsequences(string query, string candidate)
    {
        Assert.NotNull(FuzzyMatcher.Score(query, candidate));
    }

    [Theory]
    [InlineData("zzz", "src/Services/ConfigService.cs")]
    [InlineData("csx", "main.py")]
    [InlineData("config", "src/main.py")]
    public void Score_RejectsNonMatches(string query, string candidate)
    {
        Assert.Null(FuzzyMatcher.Score(query, candidate));
    }

    [Fact]
    public void Score_PrefersBasenamePrefixAndTighterMatches()
    {
        var prefix = FuzzyMatcher.Score("config", "src/ConfigService.cs")!.Value;
        var scattered = FuzzyMatcher.Score("config", "src/collections/old/naming/figures.cs")!.Value;
        var basename = FuzzyMatcher.Score("main", "src/app/main.py")!.Value;
        var nested = FuzzyMatcher.Score("main", "src/main/helpers/domain.py")!.Value;

        Assert.True(prefix > scattered);
        Assert.True(basename > nested);
    }

    [Fact]
    public void Score_EmptyQuery_ReturnsNeutralScore()
    {
        Assert.NotNull(FuzzyMatcher.Score("  ", "anything"));
    }

    [Fact]
    public void Score_SortsFilesLikeQuickOpen()
    {
        var files = new[]
        {
            "src/Services/ConfigService.cs",
            "src/Views/MainWindow.axaml.cs",
            "README.md",
            "tests/ConfigServiceTests.cs",
        };

        var ranked = files
            .Select(f => (File: f, Score: FuzzyMatcher.Score("src conf", f)))
            .Where(x => x.Score is not null)
            .OrderByDescending(x => x.Score)
            .Select(x => x.File)
            .ToList();

        Assert.NotEmpty(ranked);
        Assert.Equal("src/Services/ConfigService.cs", ranked[0]);
    }
}
