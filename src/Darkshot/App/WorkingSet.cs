using Windows.Win32;

namespace Darkshot.App;

internal static class WorkingSet
{
    // A capture allocates tens of MB, mostly on the large-object heap, which a normal GC rarely visits. An aggressive
    // compacting GC decommits it, then the trim hands the pages back, so idle memory returns to baseline (PRD G4).
    public static void Trim()
    {
#pragma warning disable S1215 // deliberate: runs once per capture, after the work, in an otherwise idle tray app
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
#pragma warning restore S1215
        PInvoke.SetProcessWorkingSetSize(PInvoke.GetCurrentProcess(), nuint.MaxValue, nuint.MaxValue);
    }
}