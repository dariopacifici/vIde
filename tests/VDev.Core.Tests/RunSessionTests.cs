using System.Text;
using VDev.Core;
using Xunit;

namespace VDev.Core.Tests;

public sealed class RunSessionTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private RunPlan Plan(string command, string? cwd = null) =>
        new("test", "Test", command, cwd ?? _temp.Path, Path.Combine(_temp.Path, "test.py"));

    [Fact]
    public async Task Start_StreamsStdoutAndStderr_AndReportsExitCode()
    {
        var output = new StringBuilder();
        var errors = new StringBuilder();
        var exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var session = RunSession.Start(Plan("printf 'out-1\\n'; printf 'err-1\\n' >&2; printf 'out-2\\n'"));
        session.OutputReceived += line => { lock (output) output.AppendLine(line); };
        session.ErrorReceived += line => { lock (errors) errors.AppendLine(line); };
        session.Exited += code => exited.TrySetResult(code);

        var exitCode = await exited.Task.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(0, exitCode);
        Assert.Contains("out-1", output.ToString());
        Assert.Contains("out-2", output.ToString());
        Assert.Contains("err-1", errors.ToString());
    }

    [Fact]
    public async Task Start_PropagatesNonZeroExitCode()
    {
        var exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var session = RunSession.Start(Plan("exit 7"));
        session.Exited += code => exited.TrySetResult(code);

        Assert.Equal(7, await exited.Task.WaitAsync(TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public async Task Stop_KillsLongRunningProcess()
    {
        var exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var session = RunSession.Start(Plan("sleep 30"));
        session.Exited += code => exited.TrySetResult(code);
        await Task.Delay(250);

        session.Stop();

        var code = await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotEqual(0, code);
    }

    [Fact]
    public async Task WorkspaceRun_RealPythonScript_WhenPythonAvailable()
    {
        var script = Path.Combine(_temp.Path, "hello.py");
        File.WriteAllText(script, "print('ciao da vDev')\n");
        var plan = RunCommandBuilder.Build(script, _temp.Path, new AppConfig(), Path.Combine(_temp.Path, "cache"));
        Assert.NotNull(plan);

        var output = new StringBuilder();
        var exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var session = RunSession.Start(plan!);
        session.OutputReceived += line => { lock (output) output.AppendLine(line); };
        session.Exited += code => exited.TrySetResult(code);

        var code = await exited.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(0, code);
        Assert.Contains("ciao da vDev", output.ToString());
    }
}
