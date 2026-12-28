using VDev.Core;
using Xunit;

namespace VDev.Core.Tests;

public sealed class WorkspaceIndexerTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task IndexAsync_ReturnsRelativePaths_AndSkipsExcludedDirectories()
    {
        Directory.CreateDirectory(Path.Combine(_temp.Path, "src", "nested"));
        Directory.CreateDirectory(Path.Combine(_temp.Path, "node_modules", "pkg"));
        Directory.CreateDirectory(Path.Combine(_temp.Path, "bin"));
        File.WriteAllText(Path.Combine(_temp.Path, "README.md"), "x");
        File.WriteAllText(Path.Combine(_temp.Path, "src", "main.py"), "x");
        File.WriteAllText(Path.Combine(_temp.Path, "src", "nested", "util.py"), "x");
        File.WriteAllText(Path.Combine(_temp.Path, "node_modules", "pkg", "index.js"), "x");
        File.WriteAllText(Path.Combine(_temp.Path, "bin", "app.dll"), "x");

        var files = await WorkspaceIndexer.IndexAsync(_temp.Path);

        Assert.Equal(new[] { "README.md", "src/main.py", "src/nested/util.py" }, files);
    }

    [Fact]
    public async Task IndexAsync_RespectsMaxFiles()
    {
        for (var i = 0; i < 10; i++)
        {
            File.WriteAllText(Path.Combine(_temp.Path, $"file{i}.txt"), "x");
        }

        var files = await WorkspaceIndexer.IndexAsync(_temp.Path, [], maxFiles: 4);

        Assert.Equal(4, files.Count);
    }

    [Fact]
    public async Task IndexAsync_MissingRoot_ReturnsEmpty()
    {
        var files = await WorkspaceIndexer.IndexAsync(Path.Combine(_temp.Path, "does-not-exist"));

        Assert.Empty(files);
    }
}
