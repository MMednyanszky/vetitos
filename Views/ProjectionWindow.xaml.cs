using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HymnProjector.Services;

namespace HymnProjector.Views;

/// <summary>
/// Kizárólag a vetített tartalmat mutatja (szöveg, kép vagy videó). A kijelzőre helyezést és a
/// teljes képernyőt a kezelőablak kéri. Billentyűzetről a léptetés és az Esc működik.
/// </summary>
public partial class ProjectionWindow : Window
{
    private readonly PresentationSession _session;
    private PixelRect? _windowedBounds;   // az ablakos állapot helye (pixel), a visszaálláshoz
    private ContentType _shownType = ContentType.None;
    private int _shownVersion = -1;

    public bool IsFullScreen { get; private set; }
    public event Action? FullScreenChanged;

    private IntPtr Hwnd => new WindowInteropHelper(this).EnsureHandle();

    public ProjectionWindow(PresentationSession session)
    {
        InitializeComponent();
        _session = session;
        _session.Changed += Refresh;
        _session.AppearanceChanged += Refresh;
        _session.MediaCommandRequested += OnMediaCommand;
        Closed += (_, _) =>
        {
            _session.Changed -= Refresh;
            _session.AppearanceChanged -= Refresh;
            _session.MediaCommandRequested -= OnMediaCommand;
            ClearMedia();
        };
        Refresh();
    }

    // ---------- Tartalom ----------

    private void Refresh()
    {
        TextView.FontFamilyName = _session.FontFamilyName;
        TextView.MaxFontSize = _session.MaxFontSize;
        TextView.TextColor = _session.TextColor;
        TextView.BackgroundColor = _session.BackgroundColor;

        var backgroundBrush = new SolidColorBrush(_session.BackgroundColor);
        backgroundBrush.Freeze();
        Background = backgroundBrush;
        Root.Background = backgroundBrush;
        
        ContentType type = _session.CurrentContent;
        bool isMedia = type is ContentType.Image or ContentType.Video;

        if (!isMedia)
        {
            if (_shownType is ContentType.Image or ContentType.Video) ClearMedia();
            TextView.Visibility = Visibility.Visible;
            TextView.Text = _session.CurrentVerseText;
        }
        else if (type != _shownType || _shownVersion != _session.ContentVersion)
        {
            ShowMedia(type, _session.CurrentMediaPath);   // csak új tartalomnál töltünk újra
        }

        _shownType = type;
        _shownVersion = _session.ContentVersion;
    }

    private void ShowMedia(ContentType type, string? path)
    {
        ClearMedia();
        TextView.Text = "";
        TextView.Visibility = Visibility.Collapsed;
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            if (type == ContentType.Image)
            {
                ImageView.Source = LoadImage(path);
                ImageView.Visibility = Visibility.Visible;
            }
            else
            {
                VideoView.Visibility = Visibility.Visible;
                VideoView.Source = new Uri(path, UriKind.Absolute);
                VideoView.Play();
            }
        }
        catch (Exception ex)
        {
            _session.Report("A tartalom nem jeleníthető meg: " + ex.Message);
        }
    }

    private static BitmapImage LoadImage(string path)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;   // betöltés után a fájl nem marad zárolva
        bmp.UriSource = new Uri(path, UriKind.Absolute);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private void ClearMedia()
    {
        try
        {
            VideoView.Stop();
            VideoView.Close();
            VideoView.Source = null;
        }
        catch { /* nincs betöltött média */ }
        VideoView.Visibility = Visibility.Collapsed;
        ImageView.Source = null;
        ImageView.Visibility = Visibility.Collapsed;
    }

    private void OnMediaCommand(MediaCommand command)
    {
        if (_shownType != ContentType.Video) return;
        try
        {
            switch (command)
            {
                case MediaCommand.Play: VideoView.Play(); break;
                case MediaCommand.Pause: VideoView.Pause(); break;
                case MediaCommand.Restart: VideoView.Position = TimeSpan.Zero; VideoView.Play(); break;
            }
        }
        catch { /* a videó közben megszűnt */ }
    }

    private void Video_Failed(object sender, ExceptionRoutedEventArgs e)
        => _session.Report("A videó nem játszható le: " + e.ErrorException?.Message +
                           " (Javasolt formátum: MP4, H.264 képpel és AAC hanggal.)");

    // ---------- Kijelző és teljes képernyő ----------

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
