namespace Darkshot.App;

internal static class SingleInstance
{
    // Local\ = per user session, so two signed-in users can each run their own copy.
    public const string MutexName = @"Local\Darkshot.SingleInstance";
}