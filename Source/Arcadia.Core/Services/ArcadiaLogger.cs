using System;
using System.IO;

namespace Arcadia.Core.Services;

public enum ArcadiaLogLevel { Debug, Info, Warning, Error }

/// <summary>Small structured, line-oriented application logger with synchronized file writes.</summary>
public sealed class ArcadiaLogger
{
    private readonly string _logPath;
    private readonly object _gate = new();
    public ArcadiaLogger(string logDirectory)
    {
        Directory.CreateDirectory(logDirectory);
        _logPath = Path.Combine(logDirectory, "arcadia-" + DateTime.UtcNow.ToString("yyyyMMdd") + ".log");
    }

    public void Write(ArcadiaLogLevel level, string eventName, string message, Exception? exception = null)
    {
        var line = $"{DateTimeOffset.UtcNow:o}\t{level}\t{eventName}\t{message.Replace('\t', ' ')}" +
                   (exception == null ? string.Empty : $"\t{exception.GetType().FullName}: {exception.Message}\n{exception.StackTrace}");
        lock (_gate) File.AppendAllText(_logPath, line + Environment.NewLine);
    }
}
