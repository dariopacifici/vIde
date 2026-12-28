using System.Diagnostics;

namespace VDev.Core;

/// <summary>Esegue un <see cref="RunPlan"/> tramite bash, con streaming di stdout/stderr e stop dell'intero albero di processi.</summary>
public sealed class RunSession : IDisposable
{
    private readonly Process _process;
    private readonly Action<string>? _outputHandler;
    private readonly Action<string>? _errorHandler;
    private readonly Action<int>? _exitHandler;
    private int _stopping;
    private int _disposed;

    private RunSession(
        RunPlan plan,
        Process process,
        Action<string>? outputHandler,
        Action<string>? errorHandler,
        Action<int>? exitHandler)
    {
        Plan = plan;
        _process = process;
        _outputHandler = outputHandler;
        _errorHandler = errorHandler;
        _exitHandler = exitHandler;
    }

    public RunPlan Plan { get; }
    public int? ExitCode { get; private set; }
    public bool IsRunning => !_process.HasExited;

    public event Action<string>? OutputReceived;
    public event Action<string>? ErrorReceived;
    public event Action<int>? Exited;

    /// <summary>
    /// Avvia il piano. I callback opzionali vengono registrati prima dell'avvio del processo,
    /// così nessuna riga di output o evento di uscita può andare perso.
    /// </summary>
    public static RunSession Start(
        RunPlan plan,
        Action<string>? outputHandler = null,
        Action<string>? errorHandler = null,
        Action<int>? exitHandler = null)
    {
        var shell = File.Exists("/bin/bash") ? "/bin/bash" : "/bin/sh";
        var startInfo = new ProcessStartInfo
        {
            FileName = shell,
            WorkingDirectory = Directory.Exists(plan.WorkingDirectory)
                ? plan.WorkingDirectory
                : Environment.CurrentDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(plan.ShellCommand);
        startInfo.Environment["PYTHONUNBUFFERED"] = "1";
        startInfo.Environment["PYTHONIOENCODING"] = "utf-8";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["VDEV_RUN"] = "1";
        startInfo.Environment["TERM"] = "dumb";

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var session = new RunSession(plan, process, outputHandler, errorHandler, exitHandler);

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                session._outputHandler?.Invoke(e.Data);
                session.OutputReceived?.Invoke(e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                session._errorHandler?.Invoke(e.Data);
                session.ErrorReceived?.Invoke(e.Data);
            }
        };
        process.Exited += (_, _) => session.HandleExited();

        if (!process.Start())
        {
            throw new InvalidOperationException($"Impossibile avviare il processo per: {plan.DisplayName}");
        }

        // Il processo non legge stdin: chiudilo subito per evitare blocchi di programmi interattivi.
        try
        {
            process.StandardInput.Close();
        }
        catch
        {
            // ignorato
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return session;
    }

    public void Stop()
    {
        if (Interlocked.Exchange(ref _stopping, 1) == 1)
        {
            return;
        }

        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // il processo potrebbe essere già terminato
        }
    }

    private void HandleExited()
    {
        int code;
        try
        {
            // WaitForExit() senza timeout attende anche il completo svuotamento di stdout/stderr asincroni.
            _process.WaitForExit();
            code = _process.ExitCode;
        }
        catch
        {
            code = -1;
        }

        ExitCode = code;
        Exited?.Invoke(code);
        _exitHandler?.Invoke(code);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // ignorato
        }

        _process.Dispose();
    }
}
