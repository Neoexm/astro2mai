using Astro2Mai.Core.Abstractions;

namespace Astro2Mai.App.Services;

/// <summary>ILog implementation that forwards messages to the UI (marshalled by the caller).</summary>
public sealed class UiLog : ILog
{
    private readonly Action<string> _sink;
    public UiLog(Action<string> sink) => _sink = sink;

    public void Info(string message) => _sink($"  {message}");
    public void Warn(string message) => _sink($"! {message}");
    public void Error(string message, Exception? ex = null)
        => _sink($"✗ {message}{(ex is null ? "" : $" — {ex.Message}")}");
}
