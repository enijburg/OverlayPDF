using Microsoft.Extensions.Logging;

namespace OverlayPDF.Tests.Shared.Logging;

internal sealed record RecordedLog(LogLevel Level, string Message, string Template,
    IReadOnlyDictionary<string, object?> Properties, Exception? Exception);

internal sealed class RecordingLogger<T>(bool enabled, Action<RecordedLog>? onLog = null) : ILogger<T>
{
    internal List<RecordedLog> Entries { get; } = [];

    public bool IsEnabled(LogLevel logLevel) => enabled;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!enabled)
            Assert.Fail("Disabled logging must not call ILogger.Log.");

        if (state is not IReadOnlyList<KeyValuePair<string, object?>> values)
            throw new InvalidDataException("Expected structured logging state.");

        var properties = values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var template = properties["{OriginalFormat}"] as string ?? throw new InvalidDataException("Missing log template.");
        RecordedLog entry = new(logLevel, formatter(state, exception), template, properties, exception);
        Entries.Add(entry);
        onLog?.Invoke(entry);
    }
}
