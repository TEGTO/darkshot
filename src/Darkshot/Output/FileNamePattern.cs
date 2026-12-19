using System.Globalization;
using System.Text;

namespace Darkshot.Output;

internal static class FileNamePattern
{
    private const string FallbackName = "Screenshot";
    private const string CounterToken = "{n}";

    // {n} picks the lowest free number; without it, collisions get "_1", "_2"… so nothing is ever overwritten.
    public static string UniquePath(string folder, string pattern, DateTime now, string extension, Func<string, bool> exists)
    {
        var name = Expand(pattern, now);
        var numbered = name.Contains(CounterToken, StringComparison.Ordinal);
        string Candidate(int n)
        {
            if (numbered)
            {
                return Path.Combine(folder, Sanitize(name.Replace(CounterToken, n.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)) + extension);
            }

            var suffix = n == 0 ? string.Empty : $"_{n}";
            return Path.Combine(folder, Sanitize(name) + suffix + extension);
        }

        var counter = numbered ? 1 : 0;
        var path = Candidate(counter);
        while (exists(path))
        {
            path = Candidate(++counter);
        }

        return path;
    }

    public static string Expand(string pattern, DateTime now) => new StringBuilder(pattern)
        .Replace("{yyyy}", now.ToString("yyyy", CultureInfo.InvariantCulture))
        .Replace("{MM}", now.ToString("MM", CultureInfo.InvariantCulture))
        .Replace("{dd}", now.ToString("dd", CultureInfo.InvariantCulture))
        .Replace("{HH}", now.ToString("HH", CultureInfo.InvariantCulture))
        .Replace("{mm}", now.ToString("mm", CultureInfo.InvariantCulture))
        .Replace("{ss}", now.ToString("ss", CultureInfo.InvariantCulture))
        .ToString();

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = string.Concat(name.Where(c => !invalid.Contains(c))).Trim().TrimEnd('.');
        return clean.Length == 0 ? FallbackName : clean;
    }
}