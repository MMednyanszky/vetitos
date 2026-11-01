using System.Windows;
using System.Windows.Input;
using HymnProjector.Services;

namespace HymnProjector.Views;

public partial class ProjectionWindow : Window
{
    private readonly PresentationSession _session;

    public bool IsFullScreen { get; private set; }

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
        Title = "Vetítés – " + _session.StatusText;
    }

    public void ToggleFullScreen() => SetFullScreen(!IsFullScreen);

    public void SetFullScreen(bool on)
    {
        if (on == IsFullScreen) return;
        IsFullScreen = on;

        if (on)
        {
            WindowState = WindowState.Normal;      // stílusváltás előtt normál állapot kell
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;   // azon a monitoron, ahol az ablak éppen van
            Topmost = true;
            Cursor = Cursors.None;
        }
        else
        {
            Topmost = false;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            Cursor = null;
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        switch (e.Key)
        {
            case Key.Right when ctrl: _session.NextHymn(); break;
            case Key.Left when ctrl: _session.PrevHymn(); break;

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

            case Key.F11: ToggleFullScreen(); break;

            case Key.Escape:
                if (IsFullScreen) SetFullScreen(false);
                else Close();                       // ablakos módban az Esc bezárja a vetítést
                break;

            default: return;
        }
        e.Handled = true;
    }

    private void Window_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ToggleFullScreen();
}
