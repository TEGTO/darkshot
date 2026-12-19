using Darkshot.Capture;
using Darkshot.Overlay;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Overlay;

// Drives a real (never shown) overlay window with real window messages.
[NonParallelizable]
public sealed class OverlayWindowTests
{
    private const ushort VkEscape = 0x1B;
    private const ushort VkReturn = 0x0D;
    private const nuint MkLButton = 0x0001;
    private const uint Red = 0xFF3B30; // AnnotationStyle default

    private readonly List<(OverlayAction Action, Rectangle? Selection)> _finished = [];
    private OverlayWindow _overlay = null!;
    private OverlayCommand? _menu; // what the stand-in right-click menu picks; null = dismissed

    [SetUp]
    public void SetUp()
    {
        _finished.Clear();
        _menu = null;
        _overlay = new OverlayWindow(CapturedScreen.Blank(new Rectangle(0, 0, 640, 480)), (a, s) => _finished.Add((a, s)), chooseCommand: (_, _) => _menu);
    }

    [TearDown]
    public void TearDown() => _overlay.Dispose();

    [Test]
    public void MouseDrag_ThenEnter_CopiesSelection()
    {
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(100, 120));
        Send(PInvoke.WM_MOUSEMOVE, 0, Coords(200, 180));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(300, 240));
        Send(PInvoke.WM_KEYDOWN, VkReturn, 0);

        Assert.That(_finished, Is.EqualTo([(OverlayAction.Copy, (Rectangle?)Rectangle.FromLTRB(100, 120, 300, 240))]));
    }

    [Test]
    public void Escape_WithSelection_ClosesAtOnce()
    {
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(10, 10));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(50, 50));

        Send(PInvoke.WM_KEYDOWN, VkEscape, 0);

        Assert.That(_finished.Single().Action, Is.EqualTo(OverlayAction.Close));
    }

    [Test]
    public void RightClick_MenuCancel_Closes()
    {
        _menu = OverlayCommand.Cancel;

        Send(PInvoke.WM_RBUTTONUP, 0, Coords(10, 10));

        Assert.That(_finished.Single().Action, Is.EqualTo(OverlayAction.Close));
    }

    [Test]
    public void RightClick_MenuCopyAfterSelecting_CopiesSelection()
    {
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(100, 120));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(300, 240));
        _menu = OverlayCommand.Copy;

        Send(PInvoke.WM_RBUTTONUP, 0, Coords(200, 200));

        Assert.That(_finished, Is.EqualTo([(OverlayAction.Copy, (Rectangle?)Rectangle.FromLTRB(100, 120, 300, 240))]));
    }

    [Test]
    public void RightClick_MenuDismissed_KeepsTheOverlayOpen()
    {
        Send(PInvoke.WM_RBUTTONUP, 0, Coords(10, 10));

        Assert.That(_finished, Is.Empty);
    }

    [TestCase("Save", true)] // stays under the Save dialog, as in Lightshot
    [TestCase("Copy", false)]
    [TestCase("Pin", false)]
    public void Finish_WithSelection_HidesUnlessSaving(string command, bool staysVisible)
    {
        _overlay.Show();
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(100, 120));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(300, 240));
        _menu = Enum.Parse<OverlayCommand>(command);

        Send(PInvoke.WM_RBUTTONUP, 0, Coords(200, 200));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_finished, Has.Count.EqualTo(1));
            Assert.That((bool)PInvoke.IsWindowVisible(_overlay.Handle), Is.EqualTo(staysVisible));
        }
    }

    [Test]
    public void DisplayChange_ClosesOnceEvenIfMoreInputFollows()
    {
        Send(PInvoke.WM_DISPLAYCHANGE, 0, 0);
        Send(PInvoke.WM_KEYDOWN, VkEscape, 0);

        Assert.That(_finished, Has.Count.EqualTo(1));
    }

    [Test]
    public void Paint_WhileHidden_DoesNotThrow()
    {
        Send(PInvoke.WM_PAINT, 0, 0);

        Assert.That(_finished, Is.Empty);
    }

    [Test]
    public void RectangleTool_DragInsideSelection_IsFlattenedIntoCrop()
    {
        var selection = Select(100, 100, 300, 300);
        Send(PInvoke.WM_KEYDOWN, 'R', 0);

        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(150, 150));
        Send(PInvoke.WM_MOUSEMOVE, MkLButton, Coords(200, 200));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(250, 250));
        var image = _overlay.Crop(selection);
        uint At(int x, int y) => image.Pixels[((y - selection.Y) * image.Width) + (x - selection.X)] & 0xFFFFFF;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_overlay.State.Selection, Is.EqualTo(selection), "drawing must not move the selection");
            Assert.That(At(200, 150), Is.EqualTo(Red), "top edge of the rectangle");
            Assert.That(At(200, 200), Is.Zero, "inside the rectangle stays the captured (black) pixels");
        }
    }

    [Test]
    public void TextTool_TypedCharacters_AreFlattenedIntoCrop()
    {
        var selection = Select(100, 100, 400, 300);
        Send(PInvoke.WM_KEYDOWN, 'T', 0);
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(150, 150));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(150, 150));

        Send(PInvoke.WM_CHAR, 'H', 0);
        Send(PInvoke.WM_CHAR, 'i', 0);
        Send(PInvoke.WM_KEYDOWN, VkReturn, 0);
        var image = _overlay.Crop(selection);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_finished, Is.Empty, "Enter while typing commits the text instead of copying");
            Assert.That(_overlay.Session.Editor.Shapes.Single().Tool.ToString(), Is.EqualTo("Text"));
            Assert.That(image.Pixels.Count(p => (p & 0xFFFFFF) == Red), Is.GreaterThan(20), "solid text pixels");
        }
    }

    [Test]
    public void MouseWheel_WithTool_ChangesWidth()
    {
        Select(100, 100, 300, 300);
        Send(PInvoke.WM_KEYDOWN, 'P', 0);

        Send(PInvoke.WM_MOUSEWHEEL, (nuint)(2 * 120) << 16, Coords(150, 150));

        Assert.That(_overlay.Session.Editor.Style.Width, Is.EqualTo(5));
    }

    [Test]
    public void ToolbarCopyButton_FinishesWithCopy()
    {
        var selection = Select(100, 100, 300, 300);
        var copy = _overlay.Session.Toolbars!.Area(ToolbarButton.Copy);

        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(copy.X + 5, copy.Y + 5));

        Assert.That(_finished, Is.EqualTo([(OverlayAction.Copy, (Rectangle?)selection)]));
    }

    [Test]
    public void ToolbarUndoButton_RemovesLastShape()
    {
        Select(100, 100, 300, 300);
        Send(PInvoke.WM_KEYDOWN, 'L', 0);
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(150, 150));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(200, 200));
        var undo = _overlay.Session.Toolbars!.Area(ToolbarButton.Undo);

        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(undo.X + 5, undo.Y + 5));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(undo.X + 5, undo.Y + 5));

        Assert.That(_overlay.Session.Editor.Shapes, Is.Empty);
    }

    private Rectangle Select(int left, int top, int right, int bottom)
    {
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(left, top));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(right, bottom));
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private static nint Coords(int x, int y) => (y << 16) | x;

    private void Send(uint msg, nuint wParam, nint lParam) => PInvoke.SendMessage(_overlay.Handle, msg, new WPARAM(wParam), new LPARAM(lParam));
}