using Windows.Win32;

namespace Darkshot.App;

internal static class WorkingSet
{
    // A capture touches tens of MB; hand those pages back so idle memory returns to baseline (PRD G4).
    public static void Trim() => PInvoke.SetProcessWorkingSetSize(PInvoke.GetCurrentProcess(), nuint.MaxValue, nuint.MaxValue);
}