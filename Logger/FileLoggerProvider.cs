using Microsoft.Extensions.Logging;
using System;
using System.IO;

public class FileLoggerProvider : ILoggerProvider
{
    private readonly string _logDirectory;

    public FileLoggerProvider(string logDirectory)
    {
        _logDirectory = logDirectory;
        Directory.CreateDirectory(_logDirectory);
    }

    public ILogger CreateLogger(string categoryName)
    {
        var logFileName = $"RmExtrator-log-{DateTime.Now:yyyy-MM-dd}.txt";
        var logPath = Path.Combine(_logDirectory, logFileName);
        return new FileLogger(logPath, categoryName);
    }

    public void Dispose() { }
}

public class FileLogger : ILogger
{
    private readonly string _logPath;
    private readonly string _category;
    private static readonly object _lock = new();

    public FileLogger(string logPath, string category)
    {
        _logPath = logPath;
        _category = category;
    }

    public IDisposable BeginScope<TState>(TState state) => null!;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId,
        TState state, Exception exception, Func<TState, Exception?, string> formatter)
    {
        // Ignora logs da categoria Microsoft.Hosting.Lifetime
        if (_category == "Microsoft.Hosting.Lifetime")
            return;

        var message = $"{DateTime.Now:dd/MM/yyyy HH:mm:ss} [{logLevel}] {formatter(state, exception)}";
        if (exception != null)
            message += $" | EXCEPTION: {exception.Message}";

        lock (_lock)
        {
            File.AppendAllText(_logPath, message + Environment.NewLine);
        }
    }
}