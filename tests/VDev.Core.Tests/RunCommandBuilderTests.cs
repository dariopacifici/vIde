using VDev.Core;
using Xunit;

namespace VDev.Core.Tests;

public sealed class RunCommandBuilderTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private string CreateFile(string relativePath, string content = "print('hi')\n")
    {
        var full = Path.Combine(_temp.Path, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    [Fact]
    public void Build_Python_UsesConfiguredInterpreter()
    {
        var file = CreateFile("src/app.py");
        var config = new AppConfig();
        config.Runner.Python = "python3.13";

        var plan = RunCommandBuilder.Build(file, _temp.Path, config, Path.Combine(_temp.Path, "cache"));

        Assert.NotNull(plan);
        Assert.Equal("Python", plan!.Language);
        Assert.Equal(_temp.Path, plan.WorkingDirectory);
        Assert.Contains("'python3.13'", plan.ShellCommand);
        Assert.Contains("-u", plan.ShellCommand);
        Assert.Contains("'src/app.py'", plan.ShellCommand.Replace(_temp.Path + "/", ""));
    }

    [Fact]
    public void Build_Python_PrefersWorkspaceVirtualenv()
    {
        var file = CreateFile("app.py");
        var venvPython = CreateFile(".venv/bin/python", "#!/bin/sh\n");
        var config = new AppConfig { Runner = new RunnerConfig { Python = "python3" } };

        var plan = RunCommandBuilder.Build(file, _temp.Path, config, Path.Combine(_temp.Path, "cache"));

        Assert.NotNull(plan);
        Assert.Contains(venvPython, plan!.ShellCommand);
    }

    [Fact]
    public void Build_JavaScript_UsesNode()
    {
        var file = CreateFile("web/index.js", "console.log('hi')\n");
        var config = new AppConfig { Runner = new RunnerConfig { JavaScript = "nodejs" } };

        var plan = RunCommandBuilder.Build(file, _temp.Path, config, Path.Combine(_temp.Path, "cache"));

        Assert.NotNull(plan);
        Assert.Equal("JavaScript", plan!.Language);
        Assert.StartsWith("'nodejs' ", plan.ShellCommand);
        Assert.EndsWith("index.js'", plan.ShellCommand);
    }

    [Fact]
    public void Build_C_CompilesIntoCacheAndRunsBinary()
    {
        var file = CreateFile("src/main.c", "int main(void){return 0;}\n");
        var cache = Path.Combine(_temp.Path, "cache");
        var config = new AppConfig { Runner = new RunnerConfig { C = "gcc-14" } };

        var plan = RunCommandBuilder.Build(file, _temp.Path, config, cache);

        Assert.NotNull(plan);
        Assert.Equal("C", plan!.Language);
        Assert.Contains("'gcc-14'", plan.ShellCommand);
        Assert.Contains("-O2 -Wall -Wextra", plan.ShellCommand);
        Assert.Contains("mkdir -p", plan.ShellCommand);
        Assert.Contains(Path.Combine(cache, "run"), plan.ShellCommand);
        Assert.Contains("-lm", plan.ShellCommand);
        Assert.Contains(" -o ", plan.ShellCommand);
    }

    [Fact]
    public void Build_CSharp_UsesNearestProject_WhenPresent()
    {
        var project = CreateFile("App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        var file = CreateFile("App/Program.cs", "Console.WriteLine(1);\n");
        var config = new AppConfig { Runner = new RunnerConfig { DotNet = "dotnet" } };

        var plan = RunCommandBuilder.Build(file, _temp.Path, config, Path.Combine(_temp.Path, "cache"));

        Assert.NotNull(plan);
        Assert.Equal("C#", plan!.Language);
        Assert.Contains("run --project", plan.ShellCommand);
        Assert.Contains(project, plan.ShellCommand);
        Assert.DoesNotContain("--file", plan.ShellCommand);
    }

    [Fact]
    public void Build_CSharp_FallsBackToFileBasedApp()
    {
        var file = CreateFile("scripts/tool.cs", "Console.WriteLine(1);\n");
        var config = new AppConfig();

        var plan = RunCommandBuilder.Build(file, _temp.Path, config, Path.Combine(_temp.Path, "cache"));

        Assert.NotNull(plan);
        Assert.Contains("run --file", plan!.ShellCommand);
        Assert.Contains("tool.cs'", plan.ShellCommand);
    }

    [Fact]
    public void Build_UnsupportedOrMissing_ReturnsNull()
    {
        var markdown = CreateFile("README.md", "# ciao\n");
        var missing = Path.Combine(_temp.Path, "missing.py");
        var config = new AppConfig();

        Assert.Null(RunCommandBuilder.Build(markdown, _temp.Path, config, Path.Combine(_temp.Path, "cache")));
        Assert.Null(RunCommandBuilder.Build(missing, _temp.Path, config, Path.Combine(_temp.Path, "cache")));
        Assert.Null(RunCommandBuilder.Build("", _temp.Path, config, Path.Combine(_temp.Path, "cache")));
    }

    [Fact]
    public void ShellQuote_HandlesSingleQuotes()
    {
        Assert.Equal("'it'\\''s ok'", ShellQuote.Quote("it's ok"));
        Assert.Equal("''", ShellQuote.Quote(""));
        Assert.Equal("'a b'", ShellQuote.Quote("a b"));
    }
}
