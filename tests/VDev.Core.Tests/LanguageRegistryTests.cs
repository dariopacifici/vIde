using VDev.Core;
using Xunit;

namespace VDev.Core.Tests;

public sealed class LanguageRegistryTests
{
    [Theory]
    [InlineData("main.c", "c", RunKind.C)]
    [InlineData("include/foo.h", "c", RunKind.C)]
    [InlineData("Program.cs", "csharp", RunKind.CSharp)]
    [InlineData("index.mjs", "javascript", RunKind.JavaScript)]
    [InlineData("component.jsx", "javascript", RunKind.JavaScript)]
    [InlineData("script.py", "python", RunKind.Python)]
    [InlineData("MAIN.PY", "python", RunKind.Python)]
    [InlineData("notes.md", "markdown", RunKind.None)]
    [InlineData("unknown.xyz", "plaintext", RunKind.None)]
    [InlineData("Makefile", "makefile", RunKind.None)]
    public void GetByPath_DetectsLanguage(string path, string id, RunKind runKind)
    {
        var language = LanguageRegistry.GetByPath(path);

        Assert.Equal(id, language.Id);
        Assert.Equal(runKind, language.RunKind);
    }

    [Fact]
    public void PrimaryLanguages_AreExactlyTheRequestedFour()
    {
        Assert.Equal(new[] { "c", "csharp", "javascript", "python" }, LanguageRegistry.Primary.Select(l => l.Id));
        Assert.All(LanguageRegistry.Primary, l => Assert.True(l.IsPrimary));
    }

    [Fact]
    public void EmptyPath_ReturnsPlainText()
    {
        Assert.Same(LanguageRegistry.PlainText, LanguageRegistry.GetByPath(null));
        Assert.Same(LanguageRegistry.PlainText, LanguageRegistry.GetByPath(""));
    }
}
