namespace Darkshot.App;

// Doubles as the tray menu item id and the RegisterHotKey id, so 0 (= menu dismissed) is never used.
internal enum AppCommand
{
    CaptureRegion = 1,
    CaptureFullscreen,
    CaptureWindow,
    RepeatRegion,
    Options,
    Exit,
}