namespace Astro2Mai.Core.Abstractions;

/// <summary>Minimal logging abstraction so Core carries no framework dependency.</summary>
public interface ILog
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? ex = null);
}

/// <summary>Default console logger used by the CLI and tests.</summary>
public sealed class ConsoleLog : ILog
{
    private readonly bool _verbose;
    public ConsoleLog(bool verbose = true) => _verbose = verbose;

    public void Info(string message) { if (_verbose) Console.WriteLine($"[info] {message}"); }
    public void Warn(string message) => Console.WriteLine($"[warn] {message}");
    public void Error(string message, Exception? ex = null)
        => Console.Error.WriteLine($"[error] {message}{(ex is null ? "" : $" :: {ex.GetType().Name}: {ex.Message}")}");
}

/// <summary>Sink that captures messages (for tests / GUI log panes).</summary>
public sealed class ListLog : ILog
{
    public readonly List<string> Infos = new();
    public readonly List<string> Warnings = new();
    public readonly List<string> Errors = new();
    public void Info(string message) => Infos.Add(message);
    public void Warn(string message) => Warnings.Add(message);
    public void Error(string message, Exception? ex = null) => Errors.Add(ex is null ? message : $"{message} :: {ex.Message}");
}
