namespace Darkshot.App;

internal static class AppPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "darkshot");

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");
}