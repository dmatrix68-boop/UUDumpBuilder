namespace UUDumpBuilder.Core.Logging;

public enum LogLevel
{
    Debug,
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>Eine Zeile im Livelog.</summary>
/// <param name="Time">Zeitpunkt der Meldung.</param>
/// <param name="Level">Schwere.</param>
/// <param name="Source">Herkunft, z. B. "aria2", "wimlib", "dism", "converter", "app".</param>
/// <param name="StepId">Build-Schritt, zu dem die Zeile gehört (für Filter und Sprung zum Abschnitt).</param>
/// <param name="Message">Text.</param>
public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Source, string? StepId, string Message)
{
    /// <summary>
    /// Fortschrittszeile (z. B. DISM-Balken „[====  81.0% ====]“). Folgen mehrere davon direkt aufeinander,
    /// ersetzt das Livelog die vorige statt eine neue Zeile anzuhängen.
    /// </summary>
    public bool IsProgress { get; init; }
}

/// <summary>Senke für Logzeilen. Die App hängt hier das Livelog an.</summary>
public interface ILogSink
{
    void Write(LogEntry entry);
}

public static class LogSinkExtensions
{
    public static void Log(this ILogSink sink, LogLevel level, string source, string? stepId, string message) =>
        sink.Write(new LogEntry(DateTimeOffset.Now, level, source, stepId, message));
}
