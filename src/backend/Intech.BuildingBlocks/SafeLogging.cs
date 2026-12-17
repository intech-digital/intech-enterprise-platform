using Microsoft.Extensions.Logging;

namespace Intech.BuildingBlocks;

// Deliberately allowlisted event fields. Framework/driver exception messages are never rendered.
public sealed class SafeLogProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new SafeLogger();
    public void Dispose() { }
    private sealed class SafeLogger : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(level)) return;
            var safe = new Dictionary<string, object?> { ["level"] = level.ToString(), ["eventId"] = id.Id };
            if (state is IEnumerable<KeyValuePair<string, object?>> fields)
                foreach (var field in fields)
                    if (field.Key is "Code" or "CorrelationId" or "StatusCode") safe[field.Key] = field.Value;
            if (exception is not null) safe["exceptionType"] = exception.GetType().Name;
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(safe));
        }
    }
}
