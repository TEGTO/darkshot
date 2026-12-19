using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Darkshot.Settings;

// Mapped by hand with JsonDocument/Utf8JsonWriter: JsonSerializer (even source-generated) added ~0.85 MB to the AOT exe.
internal static class SettingsStore
{
    // Settings files from before 0.9.12 store this default even when it was never changed; it moves to the new one.
    private const string OldDefaultFileNamePattern = "Darkshot_{yyyy}-{MM}-{dd}_{HH}-{mm}-{ss}";

    private static readonly JsonDocumentOptions ReadOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    // Relaxed escaping keeps non-ASCII folder names readable in the file.
    private static readonly JsonWriterOptions WriteOptions = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "darkshot", "settings.json");

    // Missing file: defaults, silently (first run). Unreadable file: defaults plus a warning; the next save replaces it.
    public static (AppSettings Settings, bool Exists, string? Warning) Load(string path)
    {
        if (!File.Exists(path))
        {
            return (new AppSettings(), false, null);
        }

        try
        {
            return Deserialize(File.ReadAllText(path)) is { } settings
                ? (settings, true, null)
                : (new AppSettings(), true, $"Settings file {path} is not a JSON object; using defaults.");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return (new AppSettings(), true, $"Settings file {path} is unreadable, using defaults: {ex.Message}");
        }
    }

    // Written next to the target, then swapped in, so a crash mid-write never leaves a truncated file.
    public static void Save(string path, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, Serialize(settings));
        File.Move(temporary, path, overwrite: true);
    }

    public static string Serialize(AppSettings settings)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, WriteOptions))
        {
            json.WriteStartObject();
            json.WriteString(nameof(AppSettings.Format), settings.Format.ToString());
            json.WriteNumber(nameof(AppSettings.JpegQuality), settings.JpegQuality);
            json.WriteString(nameof(AppSettings.SaveFolder), settings.SaveFolder);
            json.WriteString(nameof(AppSettings.FileNamePattern), settings.FileNamePattern);
            json.WriteBoolean(nameof(AppSettings.AutoSaveOnCopy), settings.AutoSaveOnCopy);
            json.WriteBoolean(nameof(AppSettings.IncludeCursor), settings.IncludeCursor);
            json.WriteBoolean(nameof(AppSettings.FullscreenAllMonitors), settings.FullscreenAllMonitors);
            json.WriteString(nameof(AppSettings.RegionHotkey), settings.RegionHotkey);
            json.WriteString(nameof(AppSettings.FullscreenHotkey), settings.FullscreenHotkey);
            json.WriteString(nameof(AppSettings.WindowHotkey), settings.WindowHotkey);
            json.WriteString(nameof(AppSettings.RepeatHotkey), settings.RepeatHotkey);
            json.WriteBoolean(nameof(AppSettings.ShowLoupe), settings.ShowLoupe);
            json.WriteNumber(nameof(AppSettings.LoupeZoom), settings.LoupeZoom);
            json.WriteNumber(nameof(AppSettings.LoupeSize), settings.LoupeSize);
            json.WriteNumber(nameof(AppSettings.AnnotationColor), settings.AnnotationColor);
            json.WriteNumber(nameof(AppSettings.AnnotationWidth), settings.AnnotationWidth);
            json.WriteBoolean(nameof(AppSettings.SnippingHintShown), settings.SnippingHintShown);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // Missing or wrongly typed keys keep their defaults; unknown keys (a newer version's) are ignored.
    public static AppSettings? Deserialize(string text)
    {
        using var document = JsonDocument.Parse(text, ReadOptions);
        var json = document.RootElement;
        if (json.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var defaults = new AppSettings();
        return new AppSettings
        {
            Format = Enum.TryParse<ImageFormat>(Text(json, nameof(AppSettings.Format)), ignoreCase: true, out var format) ? format : defaults.Format,
            JpegQuality = Number(json, nameof(AppSettings.JpegQuality)) ?? defaults.JpegQuality,
            SaveFolder = Text(json, nameof(AppSettings.SaveFolder)) ?? defaults.SaveFolder,
            FileNamePattern = Text(json, nameof(AppSettings.FileNamePattern)) is { } pattern && pattern != OldDefaultFileNamePattern ? pattern : defaults.FileNamePattern,
            AutoSaveOnCopy = Flag(json, nameof(AppSettings.AutoSaveOnCopy)) ?? defaults.AutoSaveOnCopy,
            IncludeCursor = Flag(json, nameof(AppSettings.IncludeCursor)) ?? defaults.IncludeCursor,
            FullscreenAllMonitors = Flag(json, nameof(AppSettings.FullscreenAllMonitors)) ?? defaults.FullscreenAllMonitors,
            RegionHotkey = Text(json, nameof(AppSettings.RegionHotkey)) ?? defaults.RegionHotkey,
            FullscreenHotkey = Text(json, nameof(AppSettings.FullscreenHotkey)) ?? defaults.FullscreenHotkey,
            WindowHotkey = Text(json, nameof(AppSettings.WindowHotkey)) ?? defaults.WindowHotkey,
            RepeatHotkey = Text(json, nameof(AppSettings.RepeatHotkey)) ?? defaults.RepeatHotkey,
            ShowLoupe = Flag(json, nameof(AppSettings.ShowLoupe)) ?? defaults.ShowLoupe,
            LoupeZoom = Number(json, nameof(AppSettings.LoupeZoom)) ?? defaults.LoupeZoom,
            LoupeSize = Number(json, nameof(AppSettings.LoupeSize)) ?? defaults.LoupeSize,
            AnnotationColor = Color(json, nameof(AppSettings.AnnotationColor)) ?? defaults.AnnotationColor,
            AnnotationWidth = Number(json, nameof(AppSettings.AnnotationWidth)) ?? defaults.AnnotationWidth,
            SnippingHintShown = Flag(json, nameof(AppSettings.SnippingHintShown)) ?? defaults.SnippingHintShown,
        }.Normalized();
    }

    private static string? Text(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool? Flag(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    private static int? Number(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static uint? Color(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out var color) ? color : null;
}