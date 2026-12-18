using System.Globalization;

namespace Darkshot.Logging;

// Deliberately not Microsoft.Extensions.Logging: that stack alone costs more RAM than the whole idle budget.
internal sealed class FileLog
{
    public const int MaxFiles = 10;
    private const string FilePrefix = "darkshot-";

    private readonly LogLevel _minLevel;
    private readonly Lock _gate = new();

    private FileLog(string path, LogLevel minLevel)
    {
        FilePath = path;
        _minLevel = minLevel;
    }

    public string FilePath { get; }

    public static FileLog Create(string directory, LogLevel minLevel, DateTime now)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{FilePrefix}{now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}.log");
        Prune(directory, keep: MaxFiles - 1);
        return new FileLog(path, minLevel);
    }

    public void Information(string message) => Write(LogLevel.Information, message);

    public void Warning(string message) => Write(LogLevel.Warning, message);

    public void Error(string message) => Write(LogLevel.Error, message);

    public void Write(LogLevel level, string message)
    {
        if (level < _minLevel)
        {
            return;
        }

        var line = $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} [{level}] {message}{Environment.NewLine}";
        lock (_gate)
        {
            File.AppendAllText(FilePath, line);
        }
    }

    // File names sort chronologically, so ordinal order = age order.
    private static void Prune(string directory, int keep)
    {
        var stale = Directory.GetFiles(directory, $"{FilePrefix}*.log")
            .Order(StringComparer.Ordinal)
            .SkipLast(keep);

        foreach (var file in stale)
        {
            File.Delete(file);
        }
    }
}