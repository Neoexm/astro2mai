using System.Diagnostics;
using System.Text;
using Astro2Mai.Core.Abstractions;

namespace Astro2Mai.Core.Audio;

public sealed class ProcessResult
{
    public int ExitCode { get; init; }
    public string StdOut { get; init; } = "";
    public string StdErr { get; init; } = "";
    public bool TimedOut { get; init; }
    public string CommandLine { get; init; } = "";
    public bool Success => !TimedOut && ExitCode == 0;
}

/// <summary>Runs external tools, capturing stdout/stderr and logging the exact command line.</summary>
public sealed class ProcessRunner
{
    private readonly ILog _log;
    public ProcessRunner(ILog? log = null) => _log = log ?? new ConsoleLog(false);

    public ProcessResult Run(string exe, IReadOnlyList<string> args, int timeoutMs = 120_000, string? workingDir = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDir ?? Environment.CurrentDirectory,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        string cmd = exe + " " + string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
        _log.Info($"exec: {cmd}");

        var outSb = new StringBuilder();
        var errSb = new StringBuilder();
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) outSb.AppendLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) errSb.AppendLine(e.Data); };

        try { p.Start(); }
        catch (Exception ex)
        {
            throw new ExternalToolException($"Failed to start '{exe}'. Is it installed and on PATH?", cmd, ex);
        }

        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { /* ignore */ }
            return new ProcessResult { TimedOut = true, CommandLine = cmd, StdErr = errSb.ToString() };
        }
        p.WaitForExit(); // flush async readers

        return new ProcessResult
        {
            ExitCode = p.ExitCode,
            StdOut = outSb.ToString(),
            StdErr = errSb.ToString(),
            CommandLine = cmd,
        };
    }
}

public sealed class ExternalToolException : Exception
{
    public string CommandLine { get; }
    public ExternalToolException(string message, string commandLine, Exception? inner = null)
        : base(message, inner) => CommandLine = commandLine;
}
