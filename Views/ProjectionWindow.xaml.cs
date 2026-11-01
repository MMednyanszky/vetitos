using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using HymnProjector.Services;

namespace HymnProjector.Views;

/// <summary>
/// Kizárólag a vetített szöveget mutatja. A kijelzőre helyezést és a teljes képernyőt a kezelőablak kéri.
/// Billentyűzetről csak a versszaklépés és az Esc (kilépés a teljes képernyőből) működik.
/// </summary>
public partial class ProjectionWindow : Window
{
    private readonly PresentationSession _session;
    private PixelRect? _windowedBounds;   // az ablakos állapot helye (pixel), a visszaálláshoz

    public bool IsFullScreen { get; private set; }
    public event Action? FullScreenChanged;

    private IntPtr Hwnd => new WindowInteropHelper(this).EnsureHandle();

    public ProjectionWindow(PresentationSession session)
    {
        InitializeComponent();
        _session = session;
        _session.Changed += Refresh;
        _session.AppearanceChanged += Refresh;
        Closed += (_, _) =>
        {
            _session.Changed -= Refresh;
            _session.AppearanceChanged -= Refresh;
        };
        Refresh();
    }

    private void Refresh()
    {
        TextView.FontFamilyName = _session.FontFamilyName;
        TextView.MaxFontSize = _session.MaxFontSize;
        TextView.Text = _session.CurrentVerseText;
    }

    /// <summary>
    /// Áthelyezi az ablakot a megadott kijelzőre. Teljes képernyős módban az egész kijelzőt kitölti,
    /// egyébként a kijelző közepére kerül ablakos méretben.
    /// </summary>
    public void MoveToDisplay(DisplayInfo display, bool topmostWhenFullScreen)
    {
        if (IsFullScreen)
        {
            _windowedBounds = DisplayService.Centered(display);   // Esc után ide áll vissza
            Topmost = topmostWhenFullScreen;
            DisplayService.Place(Hwnd, display.Bounds, topmostWhenFullScreen);
        }
        else
        {
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            DisplayService.Place(Hwnd, DisplayService.Centered(display), false);
        }
    }

    /// <summary>Teljes képernyő a megadott kijelzőn (keret nélkül, a kijelző teljes területén).</summary>
    public void EnterFullScreen(DisplayInfo display, bool topmost)
    {
        if (!IsFullScreen)
        {
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            _windowedBounds = DisplayService.GetWindowBounds(Hwnd);

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Cursor = Cursors.None;
            IsFullScreen = true;
        }
        Topmost = topmost;
        DisplayService.Place(Hwnd, display.Bounds, topmost);
        FullScreenChanged?.Invoke();
    }

    /// <summary>Visszaállás ablakos módba az előző helyre (vagy az elsődleges kijelző közepére).</summary>
    public void ExitFullScreen()
    {
        if (!IsFullScreen) return;

        Topmost = false;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ResizeMode = ResizeMode.CanResize;
        Cursor = null;
        IsFullScreen = false;

        PixelRect rect;
        if (_windowedBounds is { } saved && DisplayService.IsVisibleOnAnyDisplay(saved))
            rect = saved;
        else
            rect = DisplayService.Centered(DisplayService.GetDisplays()[0]);   // pl. kihúzott kijelző után

        DisplayService.Place(Hwnd, rect, false);
        FullScreenChanged?.Invoke();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        switch (e.Key)
        {
            case Key.Right:
            case Key.Down:
            case Key.PageDown:
            case Key.Space:
            case Key.Enter:
                _session.NextVerse(); break;

            case Key.Left:
            case Key.Up:
            case Key.PageUp:
            case Key.Back:
                _session.PrevVerse(); break;

            case Key.Home: _session.GoToVerse(0); break;
            case Key.End: _session.GoToLastVerse(); break;

            case Key.Escape:
                if (!IsFullScreen) return;      // ablakos módban az Esc nem csinál semmit
                ExitFullScreen();
                break;

            default: return;
        }
        e.Handled = true;
    }
}
