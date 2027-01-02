using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HymnProjector.Models;
using HymnProjector.Services;
using Microsoft.Win32;

namespace HymnProjector.Views;

public partial class MainWindow : Window
{
    public sealed record VerseItem(int Index, string Label, string Text);
    public sealed record PlaylistEntry(int Index, string Label);
    public sealed record ColorPreset(string Name, string Hex);

    // Az utolsó elem az „Egyéni” (üres Hex): a hexkód mezőbe írt érték.
    private static readonly ColorPreset[] ColorPresets =
    {
        new("Fehér", "#FFFFFF"),
        new("Sárga", "#FFE600"),
        new("Világoszöld", "#90EE90"),
        new("Világoskék", "#87CEFA"),
        new("Narancs", "#FFA500"),
        new("Fekete", "#000000"),
        new("Sötétkék", "#0B1F3A"),
        new("Sötétzöld", "#0B3D1E"),
        new("Bordó", "#4A0E1B"),
        new("Egyéni", "")
    };

    private const string ContrastWarning =
        "Figyelem: a szöveg és a háttér színe túl közel van egymáshoz, a vetítés nehezen olvasható lehet.";

    private readonly PresentationSession _session = new();
    private readonly AppSettings _settings = SettingsService.Load();
    private readonly HashSet<PlaylistItem> _missing = new();   // hiányzó ének/fájl az énekrendben
    private ProjectionWindow? _projection;
    private List<DisplayInfo> _displays = new();
    private List<ParseIssue> _issues = new();
    private string? _currentPath;
    private string? _playlistPath;
    private string? _lastMediaDir;
    private bool _playlistDirty;
    private Hymn? _verseListOwner;
    private bool _draggingText;           // a szöveg húzása az előnézeten
    private bool _dragTogether;           // igaz: a páros szövegek együtt mozognak
    private int _dragSlot;                // külön mozgatásnál a megfogott blokk (0: elsődleges, 1: másodlagos)
    private Point _dragStart;
    private double[] _dragOffsets = new double[4];   // a húzás kezdetén: x1, y1, x2, y2
    private readonly ObsServer _obs;
    private string? _obsError;
    private bool _obsVideoWants = true;   // a kezelő szándéka a videónál: lejátszás (igaz) vagy szünet
    private int _obsRestart;              // az „Elölről” nyomásainak száma
    private int _obsSeenVersion = -1;     // melyik tartalomverziót láttuk utoljára
    private string? _miniImageKey;   // melyik képet töltöttük be az élő előnézetbe
    private bool _suppress = true;   // igaz, amíg a felületet programból töltjük (nem felhasználói művelet)

    private Brush _boundaryBrush = Brushes.DarkOrange;
    private static readonly string[] ThemeKeys = { "Dark", "Light", "System" };
    
    public MainWindow()
    {
        InitializeComponent();
        _obs = new ObsServer(() => _settings.BackgroundImagePath, () => _session.CurrentMediaPath, ImageConverter.ToPngBytes);

        // Kisebb képernyőn (pl. 1366×768) az ablak ne lógjon ki a munkaterületről.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 16);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 16);

        LineSepBox.Text = _settings.LineSeparator;
        VerseSepBox.Text = _settings.VerseSeparator;
        SongSepBox.Text = _settings.SongSeparator;

        var fonts = Fonts.SystemFontFamilies.Select(f => f.Source)
                         .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        FontBox.ItemsSource = fonts;
        FontBox.SelectedItem = fonts.Contains(_settings.FontFamilyName) ? _settings.FontFamilyName
                             : fonts.Contains("Segoe UI") ? "Segoe UI" : fonts.FirstOrDefault();
        FontSizeSlider.Value = _settings.MaxFontSize;
        FontSizeValue.Text = $"{_settings.MaxFontSize:0}";
        StartFullScreenCheck.IsChecked = _settings.StartFullScreen;
        AutoAdvanceCheck.IsChecked = _settings.AutoAdvance;
        VolumeSlider.Value = _settings.VideoVolume;
        VolumeValue.Text = $"{_settings.VideoVolume:0}%";
        ThemeBox.ItemsSource = new[] { "Sötét", "Világos", "Rendszer szerinti" };
        int themeIndex = Array.IndexOf(ThemeKeys, _settings.Theme);
        ThemeBox.SelectedIndex = themeIndex < 0 ? 0 : themeIndex;
        ApplyThemeColors();

        _session.SetAppearance(FontBox.SelectedItem as string ?? "Segoe UI", _settings.MaxFontSize);
        _session.SetAutoAdvance(_settings.AutoAdvance);
        _session.SetVolume(_settings.VideoVolume / 100.0);
        UpdateMuteButton();
        InitColorControls();
        InitExtras();
        _session.Changed += RefreshFromSession;
        _session.AppearanceChanged += UpdateMiniPreview;
        _session.PlaylistChanged += RecheckMissing;
        _session.Notice += msg => NoticeText.Text = msg;

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _suppress = false;
        RefreshFromSession();
        UpdateProjectionButtons();
        Loaded += (_, _) =>
        {
            RefreshDisplays();   // az ablak kezelője már létezik, így a „nem ezen a kijelzőn" alapértelmezés számítható
            AutoLoad();
            AutoLoadPlaylist();
        };
    }

    private IntPtr MyHandle => new WindowInteropHelper(this).Handle;

    // ---------- Énekfájl betöltése ----------

    private void AutoLoad()
    {
        string? path = _settings.LastFilePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            path = Path.Combine(AppContext.BaseDirectory, "sample", "enekek.txt");
        if (File.Exists(path)) LoadFile(path, interactive: false);
    }

    private void Open_Click(object sender, RoutedEventArgs e) => OpenFile();

    private void OpenFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Énekfájl kiválasztása",
            Filter = "Szövegfájlok (*.txt)|*.txt|Minden fájl (*.*)|*.*",
            CheckFileExists = true
        };
        string? dir = string.IsNullOrEmpty(_settings.LastFilePath) ? null : Path.GetDirectoryName(_settings.LastFilePath);
        if (dir != null && Directory.Exists(dir)) dlg.InitialDirectory = dir;

        if (dlg.ShowDialog(this) == true) LoadFile(dlg.FileName, interactive: true);
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPath != null) LoadFile(_currentPath, interactive: true);
    }

    private void LoadFile(string path, bool interactive)
    {
        try
        {
            var separators = new SeparatorSet(LineSepBox.Text, VerseSepBox.Text, SongSepBox.Text);
            string text = HymnFileReader.ReadAllText(path);
            ParseResult result = HymnParser.Parse(text, separators);

            _currentPath = path;
            _settings.LastFilePath = path;
            _settings.LineSeparator = LineSepBox.Text;
            _settings.VerseSeparator = VerseSepBox.Text;
            _settings.SongSeparator = SongSepBox.Text;
            SettingsService.Save(_settings);

            _issues = result.Issues;
            _suppress = true;
            HymnList.ItemsSource = result.Hymns;
            _suppress = false;
            _session.SetHymns(result.Hymns);

            FilePathText.Text = path;
            ReloadButton.IsEnabled = true;

            int errors = _issues.Count(i => i.Severity == IssueSeverity.Error);
            int warnings = _issues.Count - errors;
            MessageText.Text = $"{result.Hymns.Count} ének betöltve. Kihagyott hibás blokk: {errors}, figyelmeztetés: {warnings}.";
            IssuesButton.Visibility = _issues.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            if (result.Hymns.Count == 0)
                ShowProblem("A fájlban nem található érvényes ének. Ellenőrizze az elválasztókat a Beállításokban, " +
                            "és azt, hogy minden ének sorszámmal kezdődik.", interactive);
        }
        catch (HymnFormatException ex)
        {
            ShowProblem(ex.Message, interactive);
        }
        catch (Exception ex)
        {
            ShowProblem("Váratlan hiba a fájl feldolgozásakor: " + ex.Message, interactive);
        }
    }

    private void ShowProblem(string message, bool interactive)
    {
        MessageText.Text = message;
        if (interactive)
            MessageBox.Show(this, message, "Énekvetítő", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Issues_Click(object sender, RoutedEventArgs e)
    {
        const int max = 25;
        var lines = _issues.Take(max).Select(i => (i.Severity == IssueSeverity.Error ? "✖ " : "⚠ ") + i.Message);
        string msg = string.Join(Environment.NewLine + Environment.NewLine, lines);
        if (_issues.Count > max) msg += $"{Environment.NewLine}{Environment.NewLine}…és még {_issues.Count - max} további üzenet.";
        MessageBox.Show(this, msg, "Feldolgozási üzenetek", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- Elválasztók ----------

    private void ApplySeparators_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _ = new SeparatorSet(LineSepBox.Text, VerseSepBox.Text, SongSepBox.Text).Resolve();   // csak ellenőrzés
        }
        catch (HymnFormatException ex)
        {
            ShowProblem(ex.Message, true);
            return;
        }

        if (_currentPath != null)
        {
            LoadFile(_currentPath, interactive: true);
        }
        else
        {
            _settings.LineSeparator = LineSepBox.Text;
            _settings.VerseSeparator = VerseSepBox.Text;
            _settings.SongSeparator = SongSepBox.Text;
            SettingsService.Save(_settings);
            MessageText.Text = "Az elválasztók elmentve. Töltsön be egy énekfájlt.";
        }
    }

    private void ResetSeparators_Click(object sender, RoutedEventArgs e)
    {
        LineSepBox.Text = SeparatorSet.Default.Line;
        VerseSepBox.Text = SeparatorSet.Default.Verse;
        SongSepBox.Text = SeparatorSet.Default.Song;
    }
    
    // ---------- Színek ----------

    private void InitColorControls()
    {
        TextColorBox.ItemsSource = ColorPresets;
        BackgroundColorBox.ItemsSource = ColorPresets;
        SetColorUi(isText: true, _settings.TextColor, updateHex: true);
        SetColorUi(isText: false, _settings.BackgroundColor, updateHex: true);

        if (ColorHelper.TryParse(_settings.TextColor, out Color t) &&
            ColorHelper.TryParse(_settings.BackgroundColor, out Color b))
            _session.SetColors(t, b);
    }

    private void SetColorUi(bool isText, string hex, bool updateHex)
    {
        bool previous = _suppress;
        _suppress = true;
        try
        {
            ComboBox box = isText ? TextColorBox : BackgroundColorBox;
            TextBox hexBox = isText ? TextColorHex : BackgroundColorHex;
            Border swatch = isText ? TextSwatch : BackgroundSwatch;

            if (updateHex) hexBox.Text = hex;
            box.SelectedItem = ColorPresets.FirstOrDefault(p => string.Equals(p.Hex, hex, StringComparison.OrdinalIgnoreCase))
                               ?? ColorPresets[^1];
            if (ColorHelper.TryParse(hex, out Color c)) swatch.Background = new SolidColorBrush(c);
        }
        finally { _suppress = previous; }
    }

    private void CommitColor(bool isText, string hex, bool updateHex = true)
    {
        if (!ColorHelper.TryParse(hex, out Color c)) return;
        string normalized = ColorHelper.ToHex(c);

        if (isText) _settings.TextColor = normalized; else _settings.BackgroundColor = normalized;
        SetColorUi(isText, normalized, updateHex);
        PushColors();
    }

    private void PushColors()
    {
        if (!ColorHelper.TryParse(_settings.TextColor, out Color text) ||
            !ColorHelper.TryParse(_settings.BackgroundColor, out Color bg)) return;

        _session.SetColors(text, bg);

        if (ColorHelper.ContrastRatio(text, bg) < 3.0) NoticeText.Text = ContrastWarning;
        else if (NoticeText.Text == ContrastWarning) NoticeText.Text = "";
    }

    private void OnPresetChanged(bool isText)
    {
        if (_suppress) return;
        ComboBox box = isText ? TextColorBox : BackgroundColorBox;
        if (box.SelectedItem is ColorPreset p && p.Hex.Length > 0) CommitColor(isText, p.Hex);
    }

    private void OnHexChanged(bool isText)
    {
        if (_suppress) return;
        TextBox hexBox = isText ? TextColorHex : BackgroundColorHex;
        CommitColor(isText, hexBox.Text, updateHex: false);   // csak érvényes hexkódnál hat; gépelés közben nem írjuk át a mezőt
    }

    private void OnHexLostFocus(bool isText)
    {
        // Érvénytelen bevitel esetén visszaáll az utolsó érvényes értékre.
        SetColorUi(isText, isText ? _settings.TextColor : _settings.BackgroundColor, updateHex: true);
    }

    private void TextColorBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => OnPresetChanged(true);
    private void BackgroundColorBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => OnPresetChanged(false);
    private void TextColorHex_TextChanged(object sender, TextChangedEventArgs e) => OnHexChanged(true);
    private void BackgroundColorHex_TextChanged(object sender, TextChangedEventArgs e) => OnHexChanged(false);
    private void TextColorHex_LostFocus(object sender, RoutedEventArgs e) => OnHexLostFocus(true);
    private void BackgroundColorHex_LostFocus(object sender, RoutedEventArgs e) => OnHexLostFocus(false);

    private void ResetColors_Click(object sender, RoutedEventArgs e)
    {
        CommitColor(true, "#FFFFFF");
        CommitColor(false, "#000000");
    }

    // ---------- Versszaklista követése ----------

    /// <summary>Az aktuális versszakot a versszaklista közepére görgeti.</summary>
    private void ScrollVerseIntoView()
    {
        if (_session.CurrentHymn == null) return;

        // A lista frissítése (új ének esetén ItemsSource csere) után fut le, amikor az elemek már léteznek.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            int index = _session.VerseIndex;
            if (_session.CurrentHymn == null || index < 0 || index >= VerseList.Items.Count) return;

            try
            {
                VerseList.UpdateLayout();
                ScrollViewer? sv = FindScrollViewer(VerseList);
                if (sv == null ||
                    VerseList.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement item)
                {
                    VerseList.ScrollIntoView(VerseList.Items[index]);
                    return;
                }

                Point p = item.TransformToAncestor(sv).Transform(new Point(0, 0));
                double target = sv.VerticalOffset + p.Y - Math.Max(0, (sv.ViewportHeight - item.ActualHeight) / 2);
                sv.ScrollToVerticalOffset(Math.Max(0, target));
            }
            catch
            {
                try { VerseList.ScrollIntoView(VerseList.Items[index]); } catch { /* nem kritikus */ }
            }
        }));
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is ScrollViewer sv) return sv;
            ScrollViewer? found = FindScrollViewer(child);
            if (found != null) return found;
        }
        return null;
    }
    // ---------- Megjelenés ----------

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || ThemeBox.SelectedIndex < 0) return;
        _settings.Theme = ThemeKeys[ThemeBox.SelectedIndex];
        ThemeService.Apply(_settings.Theme);
        ApplyThemeColors();
        SettingsService.Save(_settings);
    }

    /// <summary>A kódból színezett feliratok színe a témához igazodik (sötéten világosabb árnyalatok).</summary>
    private void ApplyThemeColors()
    {
        bool dark = ThemeService.IsDark(_settings.Theme);
        _boundaryBrush = new SolidColorBrush(dark ? Color.FromRgb(0xFB, 0xBF, 0x24) : Color.FromRgb(0xB4, 0x53, 0x09));
        PositionText.Foreground = _boundaryBrush;
        NoticeText.Foreground = new SolidColorBrush(dark ? Color.FromRgb(0xFF, 0x8A, 0x80) : Color.FromRgb(0xB2, 0x22, 0x22));
        PlaylistStatus.Foreground = new SolidColorBrush(dark ? Color.FromRgb(0xB0, 0xB0, 0xB0) : Color.FromRgb(0x55, 0x55, 0x55));
    }

    private void FontBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || FontBox.SelectedItem is not string name) return;
        _settings.FontFamilyName = name;
        _session.SetAppearance(name, _settings.MaxFontSize);
    }

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppress) return;
        FontSizeValue.Text = $"{e.NewValue:0}";
        _settings.MaxFontSize = e.NewValue;
        _session.SetAppearance(FontBox.SelectedItem as string ?? "Segoe UI", e.NewValue);
    }

    // ---------- Kiválasztás és navigáció ----------

    private void HymnList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (HymnList.SelectedItem is Hymn h) _session.SelectHymn(h);
    }

    private void VerseList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (VerseList.SelectedItem is VerseItem item) _session.GoToVerse(item.Index);
    }

    private void PrevHymn_Click(object sender, RoutedEventArgs e) => _session.PrevHymn();
    private void NextHymn_Click(object sender, RoutedEventArgs e) => _session.NextHymn();
    private void PrevVerse_Click(object sender, RoutedEventArgs e) => _session.PrevVerse();
    private void NextVerse_Click(object sender, RoutedEventArgs e) => _session.NextVerse();
    private void PrevItem_Click(object sender, RoutedEventArgs e) => _session.PrevItem();
    private void NextItem_Click(object sender, RoutedEventArgs e) => _session.NextItem();

    private void MediaPlay_Click(object sender, RoutedEventArgs e) => _session.RequestMedia(MediaCommand.Play);
    private void MediaPause_Click(object sender, RoutedEventArgs e) => _session.RequestMedia(MediaCommand.Pause);
    private void MediaRestart_Click(object sender, RoutedEventArgs e) => _session.RequestMedia(MediaCommand.Restart);

    // ---------- A szöveg mozgatása az előnézeten, animáció ----------

    private void MiniFrame_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_session.CurrentContent != ContentType.Verse) return;   // csak énekszöveg mozgatható

        // Együtt mozgatásnál minden szöveg mozog; külön mozgatásnál az, amelyik a kurzorhoz a legközelebb van.
        bool together = MoveTogetherCheck.IsChecked == true;
        int slot = 0;
        if (!together && MiniText.HasSecondaryBlock)
            slot = MiniText.HitTestBlock(e.GetPosition(MiniText));
        if (!together && slot < 0) return;

        _draggingText = true;
        _dragTogether = together;
        _dragSlot = slot;
        _dragStart = e.GetPosition(MiniScreen);   // a vetítés logikai koordinátáiban (a kicsinyítést a Viewbox már beleszámolja)
        _dragOffsets = new[] { _session.TextOffsetX, _session.TextOffsetY, _session.TextOffset2X, _session.TextOffset2Y };
        MiniFrame.CaptureMouse();
        e.Handled = true;
    }

    private void MiniFrame_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_draggingText) return;

        Point p = e.GetPosition(MiniScreen);
        double w = Math.Max(1, MiniScreen.ActualWidth), h = Math.Max(1, MiniScreen.ActualHeight);
        double dx = (p.X - _dragStart.X) / w, dy = (p.Y - _dragStart.Y) / h;

        double x1 = _dragOffsets[0], y1 = _dragOffsets[1], x2 = _dragOffsets[2], y2 = _dragOffsets[3];
        if (_dragTogether || _dragSlot == 0) { x1 += dx; y1 += dy; }
        if (_dragTogether || _dragSlot == 1) { x2 += dx; y2 += dy; }
        _session.SetTextOffsets(x1, y1, x2, y2);
    }

    private void MiniFrame_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingText) return;

        _draggingText = false;
        MiniFrame.ReleaseMouseCapture();
        SaveTextOffsets();
    }

    private void ResetTextPosition_Click(object sender, RoutedEventArgs e)
    {
        _session.SetTextOffsets(0, 0, 0, 0);
        SaveTextOffsets();
    }

    private void SaveTextOffsets()
    {
        _settings.TextOffsetX = _session.TextOffsetX;
        _settings.TextOffsetY = _session.TextOffsetY;
        _settings.TextOffset2X = _session.TextOffset2X;
        _settings.TextOffset2Y = _session.TextOffset2Y;
    }

    private void MoveTogether_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        _settings.MoveTogether = MoveTogetherCheck.IsChecked == true;
    }

    private void Morph_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        _settings.MorphEnabled = MorphCheck.IsChecked == true;
        _session.SetMorph(_settings.MorphEnabled, _settings.MorphMs);
    }

    private void MorphSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppress) return;
        MorphValue.Text = $"{e.NewValue:0} ms";
        _settings.MorphMs = e.NewValue;
        _session.SetMorph(_settings.MorphEnabled, e.NewValue);
    }

    // ---------- Páros vetítés, háttérkép, másodlagos szöveg ----------

    private void InitExtras()
    {
        DualCheck.IsChecked = _settings.DualEnabled;
        _session.SetDualEnabled(_settings.DualEnabled);

        PairModeBox.ItemsSource = new[] { "Nincs (egy szöveg)", "Ugyanazon ének másik versszaka", "Másik ének párhuzamosan" };
        PairModeBox.SelectedIndex = 0;

        SecondaryScaleSlider.Value = _settings.SecondaryScale;
        SecondaryScaleValue.Text = $"{_settings.SecondaryScale:0}%";
        SecondaryColorBox.ItemsSource = ColorPresets;
        SetSecondaryColorUi(_settings.SecondaryColor, updateHex: true);
        PushSecondaryStyle();

        BackgroundDimSlider.Value = _settings.BackgroundDim;
        BackgroundDimValue.Text = $"{_settings.BackgroundDim:0}%";
        ApplyBackgroundFromSettings();

        _session.SetTextOffsets(_settings.TextOffsetX, _settings.TextOffsetY, _settings.TextOffset2X, _settings.TextOffset2Y);
        MoveTogetherCheck.IsChecked = _settings.MoveTogether;

        MorphCheck.IsChecked = _settings.MorphEnabled;
        MorphSlider.Value = _settings.MorphMs;
        MorphValue.Text = $"{_settings.MorphMs:0} ms";
        _session.SetMorph(_settings.MorphEnabled, _settings.MorphMs);

        LivePairExpander.IsExpanded = _settings.DualEnabled;

        InitObs();
    }

    private void Dual_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        bool on = DualCheck.IsChecked == true;
        _settings.DualEnabled = on;
        LivePairExpander.IsExpanded = on;
        _session.SetDualEnabled(on);
    }

    // -- másodlagos szöveg stílusa --

    private void SecondaryScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppress) return;
        SecondaryScaleValue.Text = $"{e.NewValue:0}%";
        _settings.SecondaryScale = e.NewValue;
        PushSecondaryStyle();
    }

    private void SecondaryColorBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (SecondaryColorBox.SelectedItem is ColorPreset p && p.Hex.Length > 0) CommitSecondaryColor(p.Hex);
    }

    private void SecondaryColorHex_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppress) return;
        CommitSecondaryColor(SecondaryColorHex.Text, updateHex: false);   // csak érvényes hexkódnál hat
    }

    private void SecondaryColorHex_LostFocus(object sender, RoutedEventArgs e)
        => SetSecondaryColorUi(_settings.SecondaryColor, updateHex: true);   // érvénytelen bevitelnél visszaáll

    private void CommitSecondaryColor(string hex, bool updateHex = true)
    {
        if (!ColorHelper.TryParse(hex, out Color c)) return;
        _settings.SecondaryColor = ColorHelper.ToHex(c);
        SetSecondaryColorUi(_settings.SecondaryColor, updateHex);
        PushSecondaryStyle();
    }

    private void SetSecondaryColorUi(string hex, bool updateHex)
    {
        bool previous = _suppress;
        _suppress = true;
        try
        {
            if (updateHex) SecondaryColorHex.Text = hex;
            SecondaryColorBox.SelectedItem = ColorPresets.FirstOrDefault(p => string.Equals(p.Hex, hex, StringComparison.OrdinalIgnoreCase))
                                             ?? ColorPresets[^1];
            if (ColorHelper.TryParse(hex, out Color c)) SecondarySwatch.Background = new SolidColorBrush(c);
        }
        finally { _suppress = previous; }
    }

    private void PushSecondaryStyle()
    {
        if (ColorHelper.TryParse(_settings.SecondaryColor, out Color c))
            _session.SetSecondaryStyle(c, _settings.SecondaryScale / 100.0);
    }

    // -- háttérkép --

    private void ChooseBackground_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Háttérkép kiválasztása",
            Filter = "Képek (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp|Minden fájl (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) != true) return;

        BitmapImage? img = LoadBackgroundImage(dlg.FileName);
        if (img == null)
        {
            ShowProblem("A kép nem tölthető be háttérnek. Válasszon JPG, PNG vagy BMP fájlt.", true);
            return;
        }

        _settings.BackgroundImagePath = dlg.FileName;
        BackgroundFileText.Text = Path.GetFileName(dlg.FileName);
        _session.SetBackground(img, _settings.BackgroundDim / 100.0);
    }

    private void RemoveBackground_Click(object sender, RoutedEventArgs e)
    {
        _settings.BackgroundImagePath = null;
        BackgroundFileText.Text = "(nincs háttérkép)";
        _session.SetBackground(null, _settings.BackgroundDim / 100.0);
    }

    private void BackgroundDimSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppress) return;
        BackgroundDimValue.Text = $"{e.NewValue:0}%";
        _settings.BackgroundDim = e.NewValue;
        _session.SetBackground(_session.BackgroundImage, e.NewValue / 100.0);
    }

    private void ApplyBackgroundFromSettings()
    {
        string? path = _settings.BackgroundImagePath;
        double dim = _settings.BackgroundDim / 100.0;

        if (string.IsNullOrEmpty(path))
        {
            BackgroundFileText.Text = "(nincs háttérkép)";
            _session.SetBackground(null, dim);
            return;
        }

        BitmapImage? img = File.Exists(path) ? LoadBackgroundImage(path) : null;
        if (img == null)
        {
            _settings.BackgroundImagePath = null;
            BackgroundFileText.Text = "(nincs háttérkép)";
            MessageText.Text = "A korábban beállított háttérkép nem található vagy nem olvasható, ezért kikapcsoltuk.";
            _session.SetBackground(null, dim);
            return;
        }

        BackgroundFileText.Text = Path.GetFileName(path);
        _session.SetBackground(img, dim);
    }

    private static BitmapImage? LoadBackgroundImage(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;   // a fájl nem marad zárolva
            bmp.DecodePixelWidth = 2560;                  // nagy képnél memóriát spórol, projektorra elég
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    // -- énekrendi párosítás (előkészítés: a kijelölt elem) --

    private PlaylistItem? SelectedPlaylistItem
    {
        get
        {
            int i = PlaylistList.SelectedIndex;
            return i >= 0 && i < _session.PlaylistItems.Count ? _session.PlaylistItems[i] : null;
        }
    }

    private void PlaylistList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        UpdatePairUi();
    }

    private void PairModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        ApplyPairing();
    }

    private void PairVerseBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        ApplyPairing();
    }

    private void PairNumberBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        => e.Handled = !e.Text.All(char.IsAsciiDigit);

    private void PairNumberBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ApplyPairing(); e.Handled = true; }
    }

    private void PairNumberBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_suppress) ApplyPairing();
    }

    /// <summary>A párosítás beállítása a kijelölt énekrendi elemre a felület értékei alapján.</summary>
    private void ApplyPairing()
    {
        PlaylistItem? item = SelectedPlaylistItem;
        if (item == null || item.Kind != PlaylistItemKind.Hymn) return;

        var mode = (PairingMode)Math.Max(0, PairModeBox.SelectedIndex);
        int? number = null;
        if (mode == PairingMode.Hymn && int.TryParse(PairNumberBox.Text, out int n) && n is >= 0 and <= 9999)
            number = n;

        // Ha a páros forrás (a mód vagy az ének) változott, a rögzített versszak érvénytelen: automatikusra áll vissza.
        bool sourceChanged = mode != item.Pairing || number != item.PairNumber;
        int? verse = mode == PairingMode.None || sourceChanged ? null
                   : PairVerseBox.SelectedIndex > 0 ? PairVerseBox.SelectedIndex : null;

        if (!sourceChanged && verse == item.PairVerse)
        {
            UpdatePairUi();
            return;
        }

        _session.SetPairing(PlaylistList.SelectedIndex, mode, number, verse);
        MarkDirty();
    }

    /// <summary>A kijelölt énekrendi elem párosítási beállításainak megjelenítése.</summary>
    private void UpdatePairUi()
    {
        bool previous = _suppress;
        _suppress = true;
        try
        {
            PlaylistItem? item = SelectedPlaylistItem;
            bool isHymn = item?.Kind == PlaylistItemKind.Hymn;

            PairExpander.IsEnabled = isHymn;
            PairModeBox.SelectedIndex = isHymn ? (int)item!.Pairing : 0;
            PairNumberPanel.Visibility = isHymn && item!.Pairing == PairingMode.Hymn ? Visibility.Visible : Visibility.Collapsed;
            PairNumberBox.Text = isHymn && item!.PairNumber != null ? item.PairNumber.ToString() : "";

            PairVersePanel.Visibility = isHymn && item!.Pairing != PairingMode.None ? Visibility.Visible : Visibility.Collapsed;
            FillVerseBox(PairVerseBox, isHymn ? _session.GetPairSource(item!) : null, isHymn ? item!.PairVerse : null);

            PairInfoText.Text = BuildPairInfo(item);
        }
        finally { _suppress = previous; }
    }

    private string BuildPairInfo(PlaylistItem? item)
    {
        if (item == null) return "Jelöljön ki egy éneket az énekrendben.";
        if (item.Kind != PlaylistItemKind.Hymn) return "Képhez és videóhoz nem állítható párosítás.";

        string info;
        switch (item.Pairing)
        {
            case PairingMode.NextVerse:
                info = item.PairVerse is int fixedVerse
                    ? $"Az aktuális versszak alatt végig a(z) {fixedVerse}. versszak látszik ugyanabból az énekből, kisebb betűvel."
                    : "Az aktuális versszak alatt a következő versszak látszik, kisebb betűvel. A lépés egyesével történik.";
                break;

            case PairingMode.Hymn:
                if (item.PairNumber == null)
                {
                    info = "Adja meg a páros ének sorszámát, majd nyomjon Entert.";
                    break;
                }
                Hymn? pair = _session.Hymns.FirstOrDefault(h => h.Number == item.PairNumber);
                Hymn? main = _session.Hymns.FirstOrDefault(h => h.Number == item.Number);
                if (pair == null)
                    info = $"⚠ A(z) {item.PairNumber}. ének nem található a betöltött énekfájlban.";
                else if (item.PairVerse is int pv)
                    info = pv > pair.Verses.Count
                        ? $"⚠ A páros énekben nincs {pv}. versszak ({pair.Verses.Count} versszakos)."
                        : $"A páros ének {pv}. versszaka látszik végig. A lépés az elsődleges énekhez igazodik.";
                else if (main != null && main.Verses.Count != pair.Verses.Count)
                    info = $"⚠ Az elsődleges ének {main.Verses.Count}, a páros {pair.Verses.Count} versszakos. A lépés az elsődleges énekhez igazodik: " +
                           (pair.Verses.Count < main.Verses.Count ? "a páros szöveg a hiányzó versszakoknál üres marad."
                                                                   : "a páros ének felesleges versszakai nem jelennek meg.");
                else
                    info = "Az azonos sorszámú versszakok látszanak egyszerre.";
                break;

            default:
                info = "Egy szöveg látszik.";
                break;
        }

        if (item.Pairing != PairingMode.None && !_session.DualEnabled)
            info += " A páros vetítés most ki van kapcsolva (Vezérlés: „Páros vetítés” jelölő).";
        return info;
    }

    /// <summary>Versszaklista egy legördülőbe: az első elem az „Automatikus”, utána az ének versszakai (1-től).</summary>
    private static void FillVerseBox(ComboBox box, Hymn? source, int? selectedVerse)
    {
        var items = new List<string> { "Automatikus" };
        if (source != null)
            for (int i = 0; i < source.Verses.Count; i++)
            {
                string first = source.Verses[i].Lines.FirstOrDefault() ?? "";
                if (first.Length > 26) first = first[..26] + "…";
                items.Add($"{i + 1}. versszak – {first}");
            }

        box.ItemsSource = items;
        box.SelectedIndex = selectedVerse is int v && v >= 1 && v < items.Count ? v : 0;
    }

    // -- élő páros vezérlés: beszúrás és kuka (a most vetített énekrendi elemre) --

    private void UpdateLivePairUi()
    {
        bool previous = _suppress;
        _suppress = true;
        try
        {
            PlaylistItem? item = _session.CurrentPlaylistItem;
            bool isHymn = item?.Kind == PlaylistItemKind.Hymn && _session.CurrentHymn != null;
            bool usable = _session.DualEnabled && isHymn;
            bool hasPair = usable && item!.Pairing != PairingMode.None;

            LivePairNumberBox.IsEnabled = usable;
            LivePairVerseBox.IsEnabled = usable;
            PairInsertButton.IsEnabled = usable;
            PairTrashButton.IsEnabled = hasPair && !_session.SecondaryHidden;

            // Gépelés közben ne írjuk felül a mezőket.
            if (!LivePairExpander.IsKeyboardFocusWithin)
            {
                Hymn? source = hasPair ? _session.GetPairSource(item!) : null;
                LivePairNumberBox.Text = !hasPair ? ""
                    : item!.Pairing == PairingMode.Hymn ? item.PairNumber?.ToString() ?? "" : item.Number?.ToString() ?? "";
                FillVerseBox(LivePairVerseBox, source, hasPair ? item!.PairVerse : null);
            }

            if (!_session.DualEnabled)
                LivePairInfo.Text = "A páros vetítés ki van kapcsolva (jelölő fent).";
            else if (!isHymn)
                LivePairInfo.Text = "Énekrendből indított éneknél használható (Énekrend fül → Vetítés innen).";
            else if (!hasPair)
                LivePairInfo.Text = "Nincs páros szöveg. Adja meg az ének sorszámát, válasszon versszakot, majd Beszúrás.";
            else if (_session.SecondaryHidden)
                LivePairInfo.Text = "A páros szöveg el van rejtve (kuka). A Beszúrás visszahozza.";
            else
                LivePairInfo.Text = "Látszik: " +
                    (item!.Pairing == PairingMode.Hymn ? $"{item.PairNumber}. ének, " : "ugyanaz az ének, ") +
                    (item.PairVerse is int v ? $"{v}. versszak." : "automatikus versszak.");
        }
        finally { _suppress = previous; }
    }

    private void LivePairNumberBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        => e.Handled = !e.Text.All(char.IsAsciiDigit);

    private void LivePairNumberBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { RefillLiveVerses(); e.Handled = true; }
    }

    private void LivePairNumberBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_suppress) RefillLiveVerses();
    }

    /// <summary>A beírt ének versszakainak betöltése a legördülőbe (még nem módosítja a vetítést).</summary>
    private void RefillLiveVerses()
    {
        Hymn? hymn = int.TryParse(LivePairNumberBox.Text, out int n)
            ? _session.Hymns.FirstOrDefault(h => h.Number == n)
            : null;

        PlaylistItem? item = _session.CurrentPlaylistItem;
        Hymn? active = item != null ? _session.GetPairSource(item) : null;
        int? keep = hymn != null && ReferenceEquals(hymn, active) ? item!.PairVerse : null;   // azonos forrásnál megmarad a választás

        bool previous = _suppress;
        _suppress = true;
        try { FillVerseBox(LivePairVerseBox, hymn, keep); }
        finally { _suppress = previous; }

        if (hymn == null && LivePairNumberBox.Text.Length > 0)
            NoticeText.Text = $"Nincs {LivePairNumberBox.Text}. sorszámú ének a betöltött énekfájlban.";
    }

    private void PairInsert_Click(object sender, RoutedEventArgs e)
    {
        PlaylistItem? item = _session.CurrentPlaylistItem;
        if (item == null || item.Kind != PlaylistItemKind.Hymn)
        {
            NoticeText.Text = "A beszúrás csak énekrendből vetített éneknél használható.";
            return;
        }
        if (!int.TryParse(LivePairNumberBox.Text, out int number) || number is < 0 or > 9999)
        {
            NoticeText.Text = "Adja meg a beszúrandó ének sorszámát (0–9999).";
            return;
        }
        if (!_session.Hymns.Any(h => h.Number == number))
        {
            NoticeText.Text = $"Nincs {number}. sorszámú ének a betöltött énekfájlban.";
            return;
        }

        int? verse = LivePairVerseBox.SelectedIndex > 0 ? LivePairVerseBox.SelectedIndex : null;

        // Ugyanazon ének = „ugyanazon ének másik versszaka”, másik ének = „másik ének párhuzamosan”.
        PairingMode mode = number == item.Number ? PairingMode.NextVerse : PairingMode.Hymn;
        _session.SetPairing(_session.PlaylistIndex, mode, mode == PairingMode.Hymn ? number : null, verse);
        MarkDirty();
    }

    private void PairTrash_Click(object sender, RoutedEventArgs e) => _session.SetSecondaryHidden(true);

    // ---------- OBS kimenet ----------

    private void InitObs()
    {
        ObsCheck.IsChecked = _settings.ObsEnabled;
        ObsPortBox.Text = _settings.ObsPort.ToString();

        _session.Changed += PublishObs;
        _session.AppearanceChanged += PublishObs;
        _session.AudioChanged += PublishObs;
        _session.MediaCommandRequested += OnObsMediaCommand;

        if (_settings.ObsEnabled) ApplyObs();
        else UpdateObsUi();
    }

    /// <summary>A vetítés pillanatnyi állapotának elküldése az OBS böngészőforrásoknak.</summary>
    private void PublishObs()
    {
        // Új tartalomnál a videó újra automatikusan indul (mint a vetítőablakban). Ezt a szerver állapotától függetlenül követjük.
        if (_session.ContentVersion != _obsSeenVersion)
        {
            _obsSeenVersion = _session.ContentVersion;
            _obsVideoWants = true;
        }

        if (!_obs.IsRunning) return;

        PresentationSession s = _session;
        double referenceHeight = MiniScreen.Height > 0 ? MiniScreen.Height : 720;   // a vetítés logikai magassága
        bool verse = s.CurrentContent == ContentType.Verse;

        _obs.Publish(new ObsState(
            Kind: s.CurrentContent switch
            {
                ContentType.Verse => "verse",
                ContentType.Image => "image",
                ContentType.Video => "video",
                _ => "none"
            },
            Text: verse ? s.CurrentVerseText : "",
            Text2: verse ? s.CurrentSecondaryText : "",
            Font: s.FontFamilyName,
            MaxFontFrac: s.MaxFontSize / referenceHeight,
            Color: ColorHelper.ToHex(s.TextColor),
            Color2: ColorHelper.ToHex(s.SecondaryColor),
            Scale2: s.SecondaryScale,
            BgColor: ColorHelper.ToHex(s.BackgroundColor),
            BgDim: s.BackgroundDim,
            HasBgImage: s.BackgroundImage != null,
            BgVersion: s.BackgroundImage == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s.BackgroundImage),
            OffsetX: s.TextOffsetX,
            OffsetY: s.TextOffsetY,
            Offset2X: s.TextOffset2X,
            Offset2Y: s.TextOffset2Y,
            Blackout: s.IsBlackout,
            MorphMs: s.MorphMs,
            MediaUrl: s.CurrentContent is ContentType.Image or ContentType.Video ? $"/media?v={s.ContentVersion}" : "",
            VideoPlaying: _obsVideoWants,
            VideoRestart: _obsRestart,
            Volume: s.Volume,
            Muted: s.IsMuted));
    }

    /// <summary>A Lejátszás / Szünet / Elölről gombok átvétele: az OBS-ben lévő videó is követi őket.</summary>
    private void OnObsMediaCommand(MediaCommand command)
    {
        switch (command)
        {
            case MediaCommand.Play: _obsVideoWants = true; break;
            case MediaCommand.Pause: _obsVideoWants = false; break;
            case MediaCommand.Restart: _obsRestart++; _obsVideoWants = true; break;
        }
        PublishObs();
    }

    /// <summary>A szerver (újra)indítása vagy leállítása a beállítások szerint.</summary>
    private void ApplyObs()
    {
        _obs.Stop();
        _obsError = null;

        if (_settings.ObsEnabled)
        {
            try
            {
                _obs.Start(_settings.ObsPort);
                PublishObs();
            }
            catch (HymnFormatException ex)
            {
                _settings.ObsEnabled = false;
                _obsError = ex.Message;
                MessageText.Text = ex.Message;

                bool previous = _suppress;
                _suppress = true;
                ObsCheck.IsChecked = false;
                _suppress = previous;
            }
        }
        UpdateObsUi();
    }

    private void UpdateObsUi()
    {
        int port = _settings.ObsPort;
        ObsUrlBox.Text = $"http://localhost:{port}/";
        ObsUrlFullBox.Text = $"http://localhost:{port}/?bg=1";
        ObsStatusText.Text = _obs.IsRunning
            ? $"Fut a(z) {port}. porton. Az OBS-ben a fenti címet adja meg a böngészőforrásnál."
            : _obsError ?? "Ki van kapcsolva.";
    }

    private void Obs_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        _settings.ObsEnabled = ObsCheck.IsChecked == true;
        ApplyObs();
    }

    private void ObsPortBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        => e.Handled = !e.Text.All(char.IsAsciiDigit);

    private void ObsPortBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { CommitObsPort(); e.Handled = true; }
    }

    private void ObsPortBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_suppress) CommitObsPort();
    }

    private void CommitObsPort()
    {
        if (!int.TryParse(ObsPortBox.Text, out int port) || port is < 1024 or > 65535)
        {
            ObsPortBox.Text = _settings.ObsPort.ToString();
            MessageText.Text = "A port 1024 és 65535 közötti szám lehet.";
            return;
        }
        if (port == _settings.ObsPort) return;

        _settings.ObsPort = port;
        if (_settings.ObsEnabled) ApplyObs();
        else UpdateObsUi();
    }

    private void CopyObsUrl_Click(object sender, RoutedEventArgs e) => CopyToClipboard(ObsUrlBox.Text);
    private void CopyObsUrlFull_Click(object sender, RoutedEventArgs e) => CopyToClipboard(ObsUrlFullBox.Text);

    private void CopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            MessageText.Text = "A cím a vágólapra másolva: " + text;
        }
        catch (Exception ex)
        {
            MessageText.Text = "A vágólap nem érhető el: " + ex.Message;   // pl. másik program éppen használja
        }
    }

    // ---------- Beállításpanel ----------

    private void ToggleSettings_Click(object sender, RoutedEventArgs e)
        => SettingsPanel.Visibility = SettingsPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;

    private void CloseSettings_Click(object sender, RoutedEventArgs e)
        => SettingsPanel.Visibility = Visibility.Collapsed;

    // ---------- Élő előnézet ----------

    /// <summary>
    /// A vetítőablak kicsinyített képe. A tartalmat a vetítőablak tényleges méretén (nyitott vetítésnél),
    /// egyébként a kiválasztott kijelző méretén rendereli, majd lekicsinyíti, így a sortörések és a
    /// betűméret megegyeznek azzal, ami a vásznon látszik. Videónál felirat látszik, nem mozgókép.
    /// </summary>
    private void UpdateMiniPreview()
    {
        // 1) A vetítés logikai mérete (DIP).
        double w = 1280, h = 720;
        if (_projection != null && _projection.ContentSize is { Width: > 50, Height: > 50 } cs)
        {
            w = cs.Width;
            h = cs.Height;
        }
        else if (DisplayBox.SelectedItem is DisplayInfo d && d.Width > 0 && d.Height > 0)
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            w = d.Width / dpi.DpiScaleX;
            h = d.Height / dpi.DpiScaleY;
        }
        if (MiniScreen.Width != w) MiniScreen.Width = w;
        if (MiniScreen.Height != h) MiniScreen.Height = h;

        // 2) Háttér és szöveg ugyanazokkal a beállításokkal, mint a vetítőablakban.
        var background = new SolidColorBrush(_session.BackgroundColor);
        background.Freeze();
        MiniScreen.Background = background;

        ContentType type = _session.CurrentContent;
        bool showText = type is ContentType.Verse or ContentType.None;
        MiniText.Visibility = showText ? Visibility.Visible : Visibility.Collapsed;
        MiniText.FontFamilyName = _session.FontFamilyName;
        MiniText.MaxFontSize = _session.MaxFontSize;
        MiniText.TextColor = _session.TextColor;
        MiniText.BackgroundColor = _session.BackgroundColor;
        MiniText.Text = showText ? _session.CurrentVerseText : "";
        MiniText.Text2 = showText ? _session.CurrentSecondaryText : "";
        MiniText.Text2Color = _session.SecondaryColor;
        MiniText.Text2Scale = _session.SecondaryScale;
        MiniText.OffsetX = _session.TextOffsetX;
        MiniText.OffsetY = _session.TextOffsetY;
        MiniText.Offset2X = _session.TextOffset2X;
        MiniText.Offset2Y = _session.TextOffset2Y;
        MiniText.MorphMs = _session.MorphMs;
        MiniText.BackgroundImage = _session.BackgroundImage;
        MiniText.BackgroundDim = _session.BackgroundDim;
        MiniFrame.Cursor = type == ContentType.Verse ? Cursors.SizeAll : Cursors.Arrow;

        // 3) Kép: csak új tartalomnál töltjük be.
        string? path = _session.CurrentMediaPath;
        if (type == ContentType.Image && !string.IsNullOrEmpty(path))
        {
            string key = path + "|" + _session.ContentVersion;
            if (key != _miniImageKey)
            {
                _miniImageKey = key;
                MiniImage.Source = LoadMiniImage(path);
            }
            MiniImage.Visibility = Visibility.Visible;
        }
        else
        {
            MiniImage.Visibility = Visibility.Collapsed;
            if (_miniImageKey != null)
            {
                MiniImage.Source = null;
                _miniImageKey = null;
            }
        }

        // 4) Videó: felirat; elsötétítés: fekete réteg.
        bool video = type == ContentType.Video;
        MiniVideoLabel.Visibility = video ? Visibility.Visible : Visibility.Collapsed;
        if (video) MiniVideoLabel.Text = "🎬  Videó: " + Path.GetFileName(path ?? "");
        MiniBlackout.Visibility = _session.IsBlackout ? Visibility.Visible : Visibility.Collapsed;
    }

    private static BitmapImage? LoadMiniImage(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;   // a fájl nem marad zárolva
            bmp.DecodePixelWidth = 800;                   // az előnézethez elég kis felbontás
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;   // a vetítőablak jelzi a hibát, az előnézet csak üres marad
        }
    }

    // ---------- Elsötétítés, hangerő ----------

    private void Blackout_Click(object sender, RoutedEventArgs e) => _session.ToggleBlackout();

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppress) return;
        VolumeValue.Text = $"{e.NewValue:0}%";
        _settings.VideoVolume = e.NewValue;
        _session.SetVolume(e.NewValue / 100.0);
    }

    private void MuteToggle_Click(object sender, RoutedEventArgs e)
    {
        _session.SetMuted(!_session.IsMuted);
        UpdateMuteButton();
    }

    private void UpdateMuteButton()
        => MuteButton.Content = _session.IsMuted ? "🔇 Hang bekapcsolása" : "🔊 Némítás";

    private void GotoBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        => e.Handled = !e.Text.All(char.IsAsciiDigit);

    private void GotoBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { GoToNumber(); e.Handled = true; }
    }

    private void Goto_Click(object sender, RoutedEventArgs e) => GoToNumber();

    private void GoToNumber()
    {
        if (!int.TryParse(GotoBox.Text, out int n))
        {
            NoticeText.Text = "Adjon meg egy számot (0–9999).";
            return;
        }
        Hymn? h = _session.Hymns.FirstOrDefault(x => x.Number == n);
        if (h == null) NoticeText.Text = $"Nincs {n}. sorszámú ének a betöltött fájlban.";
        else _session.SelectHymn(h);
    }

    /// <summary>A közös állapot változásakor frissíti a kezelőfelületet.</summary>
    private void RefreshFromSession()
    {
        bool previous = _suppress;
        _suppress = true;
        try
        {
            Hymn? current = _session.CurrentHymn;

            if (!ReferenceEquals(HymnList.SelectedItem, current))
            {
                HymnList.SelectedItem = current;
                if (current != null) HymnList.ScrollIntoView(current);
            }

            if (!ReferenceEquals(_verseListOwner, current))
            {
                _verseListOwner = current;
                VerseList.ItemsSource = current?.Verses
                    .Select((v, i) => new VerseItem(i, $"{i + 1}. versszak", v.Text)).ToList();
            }
            VerseList.SelectedIndex = current == null ? -1 : _session.VerseIndex;

            RebuildPlaylistView();
        }
        finally
        {
            _suppress = previous;
        }

        ScrollVerseIntoView();

        NoticeText.Text = "";
        StatusLabel.Text = _session.StatusText;
        PositionText.Text = _session.PositionText;
        PositionText.Foreground = _boundaryBrush;
        PlaylistStatus.Text = _session.PlaylistStatusText;

        PreviewInfo nxt = _session.NextPreview;
        NextPreviewBox.Text = nxt.Label;
        NextPreviewText.Text = nxt.Text;

        bool blackout = _session.IsBlackout;
        BlackoutBanner.Visibility = blackout ? Visibility.Visible : Visibility.Collapsed;
        BlackoutButton.Content = blackout ? "▶ Folytatás – a vetítő visszakapcsolása (B)" : "⬛ Elsötétítés (B)";
        BlackoutButton.Style = (Style)FindResource(blackout ? "DangerButton" : "SecondaryButton");

        UpdateMiniPreview();
        UpdatePairUi();
        UpdateLivePairUi();
        MediaPanel.Visibility = _session.CurrentContent == ContentType.Video ? Visibility.Visible : Visibility.Collapsed;

        PrevVerseButton.IsEnabled = _session.CanPrevVerse;
        NextVerseButton.IsEnabled = _session.CanNextVerse;
        PrevItemButton.IsEnabled = _session.PlaylistIndex > 0;
        NextItemButton.IsEnabled = _session.PlaylistItems.Count > 0 && _session.PlaylistIndex < _session.PlaylistItems.Count - 1;
        PrevHymnButton.IsEnabled = _session.CurrentHymn != null && !ReferenceEquals(_session.Hymns.FirstOrDefault(), _session.CurrentHymn);
        NextHymnButton.IsEnabled = _session.Hymns.Count > 0 && !ReferenceEquals(_session.Hymns.LastOrDefault(), _session.CurrentHymn);
    }

    // ---------- Énekrend ----------

    private void RecheckMissing()
    {
        _missing.Clear();
        foreach (PlaylistItem it in _session.PlaylistItems)
        {
            bool missing = it.Kind == PlaylistItemKind.Hymn
                ? !_session.Hymns.Any(h => h.Number == it.Number)
                : string.IsNullOrEmpty(it.FilePath) || !File.Exists(it.FilePath);
            bool pairMissing = it.Kind == PlaylistItemKind.Hymn && it.Pairing == PairingMode.Hymn
                && (it.PairNumber == null || !_session.Hymns.Any(h => h.Number == it.PairNumber));
            if (missing || pairMissing) _missing.Add(it);
        }
    }

    private void RebuildPlaylistView()
    {
        int selected = PlaylistList.SelectedIndex;
        int playing = _session.PlaylistIndex;

        var entries = _session.PlaylistItems.Select((it, i) => new PlaylistEntry(i,
            $"{(i == playing ? "▶" : "   ")} {i + 1}. {it.Describe()}{(_missing.Contains(it) ? "    ⚠ hiányzik" : "")}")).ToList();

        PlaylistList.ItemsSource = entries;
        if (selected >= 0 && selected < entries.Count) PlaylistList.SelectedIndex = selected;
        if (playing >= 0 && playing < entries.Count) PlaylistList.ScrollIntoView(entries[playing]);
    }

    private void MarkDirty()
    {
        _playlistDirty = true;
        UpdatePlaylistHeader();
    }

    private void UpdatePlaylistHeader()
    {
        string name = _playlistPath == null ? "(új énekrend, nincs elmentve)" : Path.GetFileNameWithoutExtension(_playlistPath);
        PlaylistNameText.Text = name + (_playlistDirty ? "  *" : "");
    }

    private void AutoAdvance_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        bool on = AutoAdvanceCheck.IsChecked == true;
        _settings.AutoAdvance = on;
        _session.SetAutoAdvance(on);
    }

    private void AddSelectedHymn_Click(object sender, RoutedEventArgs e)
    {
        if (HymnList.SelectedItem is not Hymn h)
        {
            NoticeText.Text = "Előbb válasszon ki egy éneket a listából.";
            return;
        }
        _session.AddToPlaylist(PlaylistItem.ForHymn(h.Number));
        MarkDirty();
        PlaylistList.SelectedIndex = _session.PlaylistItems.Count - 1;
    }

    private void NumbersBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { AddNumbers_Click(sender, e); e.Handled = true; }
    }

    private void AddNumbers_Click(object sender, RoutedEventArgs e)
    {
        string[] tokens = NumbersBox.Text.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            NoticeText.Text = "Írjon be egy vagy több sorszámot, vesszővel elválasztva (pl. 12, 45, 100).";
            return;
        }

        var rejected = new List<string>();
        int added = 0;
        foreach (string t in tokens)
        {
            if (!int.TryParse(t, out int n) || n < 0 || n > 9999 || !_session.Hymns.Any(h => h.Number == n))
            {
                rejected.Add(t);
                continue;
            }
            _session.AddToPlaylist(PlaylistItem.ForHymn(n));
            added++;
        }

        if (added > 0)
        {
            MarkDirty();
            PlaylistList.SelectedIndex = _session.PlaylistItems.Count - 1;
        }
        NumbersBox.Text = string.Join(", ", rejected);
        NoticeText.Text = rejected.Count == 0
            ? $"{added} ének hozzáadva az énekrendhez."
            : $"{added} ének hozzáadva. Nem található vagy érvénytelen sorszám: {string.Join(", ", rejected)}.";
    }

    private void AddImage_Click(object sender, RoutedEventArgs e) => AddMedia(PlaylistItemKind.Image);
    private void AddVideo_Click(object sender, RoutedEventArgs e) => AddMedia(PlaylistItemKind.Video);

    private void AddMedia(PlaylistItemKind kind)
    {
        bool image = kind == PlaylistItemKind.Image;
        var dlg = new OpenFileDialog
        {
            Title = image ? "Képek kiválasztása" : "Videók kiválasztása",
            Filter = image
                ? "Képek (*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff)|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|Minden fájl (*.*)|*.*"
                : "Videók (*.mp4;*.m4v;*.wmv;*.avi;*.mov)|*.mp4;*.m4v;*.wmv;*.avi;*.mov|Minden fájl (*.*)|*.*",
            Multiselect = true,
            CheckFileExists = true
        };
        if (_lastMediaDir != null && Directory.Exists(_lastMediaDir)) dlg.InitialDirectory = _lastMediaDir;
        if (dlg.ShowDialog(this) != true) return;

        _lastMediaDir = Path.GetDirectoryName(dlg.FileName);
        foreach (string f in dlg.FileNames)
            _session.AddToPlaylist(PlaylistItem.ForMedia(kind, f));

        MarkDirty();
        PlaylistList.SelectedIndex = _session.PlaylistItems.Count - 1;
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveSelected(1);

    private void MoveSelected(int delta)
    {
        int i = PlaylistList.SelectedIndex;
        if (i < 0) { NoticeText.Text = "Előbb jelöljön ki egy elemet az énekrendben."; return; }
        int target = i + delta;
        if (target < 0 || target >= _session.PlaylistItems.Count) return;

        int newIndex = _session.MoveInPlaylist(i, delta);
        MarkDirty();
        PlaylistList.SelectedIndex = newIndex;
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e) => RemoveSelected();

    private void RemoveSelected()
    {
        int i = PlaylistList.SelectedIndex;
        if (i < 0) { NoticeText.Text = "Előbb jelöljön ki egy elemet az énekrendben."; return; }

        _session.RemoveFromPlaylist(i);
        MarkDirty();
        int count = _session.PlaylistItems.Count;
        PlaylistList.SelectedIndex = count == 0 ? -1 : Math.Min(i, count - 1);
    }

    private void PlayItem_Click(object sender, RoutedEventArgs e)
    {
        int i = PlaylistList.SelectedIndex;
        if (i < 0) { NoticeText.Text = "Előbb jelöljön ki egy elemet az énekrendben."; return; }
        _session.PlayPlaylistItem(i);
    }

    private void PlaylistList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Csak elemre kattintva (üres területre nem).
        if (e.OriginalSource is DependencyObject d &&
            ItemsControl.ContainerFromElement(PlaylistList, d) is ListBoxItem &&
            PlaylistList.SelectedIndex >= 0)
        {
            _session.PlayPlaylistItem(PlaylistList.SelectedIndex);
            e.Handled = true;
        }
    }

    private void PlaylistList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) { RemoveSelected(); e.Handled = true; }
    }

    // ---------- Énekrend mentése és betöltése ----------

    private void NewPlaylist_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardPlaylist()) return;
        _session.SetPlaylist(Array.Empty<PlaylistItem>());
        _playlistPath = null;
        _playlistDirty = false;
        UpdatePlaylistHeader();
    }

    private void OpenPlaylist_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardPlaylist()) return;

        var dlg = new OpenFileDialog
        {
            Title = "Énekrend megnyitása",
            Filter = "Énekrend (*.enekrend)|*.enekrend|Minden fájl (*.*)|*.*",
            CheckFileExists = true
        };
        string? dir = _playlistPath != null ? Path.GetDirectoryName(_playlistPath) : null;
        if (dir != null && Directory.Exists(dir)) dlg.InitialDirectory = dir;

        if (dlg.ShowDialog(this) == true) LoadPlaylistFile(dlg.FileName, interactive: true);
    }

    private void AutoLoadPlaylist()
    {
        string? path = _settings.LastPlaylistPath;
        if (!string.IsNullOrEmpty(path) && File.Exists(path)) LoadPlaylistFile(path, interactive: false);
    }

    private void LoadPlaylistFile(string path, bool interactive)
    {
        try
        {
            LoadedPlaylist pl = PlaylistService.Load(path);

            // Az énekrendhez mentett énekfájl betöltése, ha az más, mint a jelenlegi.
            if (!string.IsNullOrWhiteSpace(pl.HymnFile))
            {
                if (!File.Exists(pl.HymnFile))
                {
                    pl.Warnings.Add("Az énekrendhez mentett énekfájl nem található: " + pl.HymnFile +
                                    ". A jelenleg betöltött énekfájlt használjuk.");
                }
                else if (_currentPath == null ||
                         !string.Equals(Path.GetFullPath(pl.HymnFile), Path.GetFullPath(_currentPath),
                                        StringComparison.OrdinalIgnoreCase))
                {
                    LoadFile(pl.HymnFile, interactive: false);
                }
            }

            _session.SetPlaylist(pl.Items);
            _playlistPath = path;
            _playlistDirty = false;
            _settings.LastPlaylistPath = path;
            SettingsService.Save(_settings);
            UpdatePlaylistHeader();

            string msg = $"Énekrend betöltve: {pl.Items.Count} elem.";
            if (_missing.Count > 0) msg += $" ⚠ {_missing.Count} elem hiányzik (ének vagy fájl).";
            if (pl.Warnings.Count > 0) msg += $" Figyelmeztetés: {pl.Warnings.Count}.";
            MessageText.Text = msg;

            if (pl.Warnings.Count > 0 && interactive)
                MessageBox.Show(this, string.Join(Environment.NewLine, pl.Warnings), "Énekrend betöltése",
                                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (HymnFormatException ex)
        {
            ShowProblem(ex.Message, interactive);
        }
        catch (Exception ex)
        {
            ShowProblem("Váratlan hiba az énekrend betöltésekor: " + ex.Message, interactive);
        }
    }

    private void SavePlaylist_Click(object sender, RoutedEventArgs e) => SavePlaylist(saveAs: false);
    private void SavePlaylistAs_Click(object sender, RoutedEventArgs e) => SavePlaylist(saveAs: true);

    /// <summary>Elmenti az énekrendet. Igaz, ha sikerült.</summary>
    private bool SavePlaylist(bool saveAs)
    {
        string? path = _playlistPath;
        if (saveAs || path == null)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Énekrend mentése",
                Filter = "Énekrend (*.enekrend)|*.enekrend",
                DefaultExt = PlaylistService.Extension,
                AddExtension = true,
                FileName = path != null ? Path.GetFileName(path) : "énekrend " + DateTime.Today.ToString("yyyy-MM-dd")
            };
            string? dir = path != null ? Path.GetDirectoryName(path) : null;
            if (dir != null && Directory.Exists(dir)) dlg.InitialDirectory = dir;
            if (dlg.ShowDialog(this) != true) return false;
            path = dlg.FileName;
        }

        try
        {
            PlaylistService.Save(path, _session.PlaylistItems, _currentPath);
            _playlistPath = path;
            _playlistDirty = false;
            _settings.LastPlaylistPath = path;
            SettingsService.Save(_settings);
            UpdatePlaylistHeader();
            MessageText.Text = "Énekrend elmentve: " + path;
            return true;
        }
        catch (HymnFormatException ex)
        {
            ShowProblem(ex.Message, true);
            return false;
        }
        catch (Exception ex)
        {
            ShowProblem("Váratlan hiba az énekrend mentésekor: " + ex.Message, true);
            return false;
        }
    }

    /// <summary>Mentetlen módosításnál rákérdez. Igaz, ha folytatható a művelet.</summary>
    private bool ConfirmDiscardPlaylist()
    {
        if (!_playlistDirty || (_session.PlaylistItems.Count == 0 && _playlistPath == null)) return true;

        MessageBoxResult r = MessageBox.Show(this,
            "Az énekrend módosult, és még nincs elmentve. Menti a változásokat?",
            "Énekvetítő", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) return SavePlaylist(saveAs: false);
        return true;
    }

    // ---------- Kijelzők ----------

    private void RefreshDisplays_Click(object sender, RoutedEventArgs e) => RefreshDisplays();

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() =>
    {
        RefreshDisplays();
        // Felbontás/elrendezés változott: a teljes képernyős vetítést újra a választott kijelzőre igazítjuk.
        if (_projection is { IsFullScreen: true } && DisplayBox.SelectedItem is DisplayInfo d)
            _projection.EnterFullScreen(d, TopmostFor(d));
    });

    /// <summary>Újraolvassa a kijelzőlistát, és lehetőleg megtartja a korábbi választást.</summary>
    private void RefreshDisplays()
    {
        string? wanted = (DisplayBox.SelectedItem as DisplayInfo)?.DeviceName ?? _settings.ProjectionDisplay;
        _displays = DisplayService.GetDisplays().ToList();

        DisplayInfo? chosen = _displays.FirstOrDefault(d => d.DeviceName == wanted);
        if (chosen == null)
        {
            if (!string.IsNullOrEmpty(wanted) && DisplayBox.SelectedItem != null)
                MessageText.Text = "A korábban választott kijelző már nem érhető el, másik kijelző lett kiválasztva.";
            chosen = PreferredDisplay();
        }

        bool previous = _suppress;
        _suppress = true;
        DisplayBox.ItemsSource = _displays;
        DisplayBox.SelectedItem = chosen;
        _suppress = previous;

        DisplayHint.Text = _displays.Count > 1
            ? $"{_displays.Count} kijelző csatlakozik. A vetítés a kiválasztott kijelzőn jelenik meg; a kezelőablak a saját kijelzőjén marad."
            : "Csak egy kijelző érzékelhető. Teljes képernyős vetítésnél a vetítőablak eltakarhatja ezt az ablakot: Alt+Tab-bal válthat vissza, a vetítésen pedig a nyílbillentyűk és a PageUp/PageDown is működnek.";

        // Több kijelzőnél nincs mit magyarázni, a sor ilyenkor eltűnik (helyet spórol).
        DisplayHint.Visibility = _displays.Count > 1 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Alapértelmezett kijelző: az első, amelyiken nem a kezelőablak van (tipikusan a projektor).</summary>
    private DisplayInfo PreferredDisplay()
    {
        DisplayInfo? mine = DisplayService.DisplayOf(MyHandle);
        return _displays.FirstOrDefault(d => mine == null || d.DeviceName != mine.DeviceName) ?? _displays[0];
    }

    /// <summary>Legfelül tartjuk a vetítést, ha másik kijelzőn van, mint a kezelőablak (egy monitornál nem, hogy a kezelőablak elérhető maradjon).</summary>
    private bool TopmostFor(DisplayInfo display)
    {
        if (_displays.Count < 2) return false;
        DisplayInfo? mine = DisplayService.DisplayOf(MyHandle);
        return mine == null || mine.DeviceName != display.DeviceName;
    }

    private void DisplayBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || DisplayBox.SelectedItem is not DisplayInfo d) return;
        _settings.ProjectionDisplay = d.DeviceName;
        _projection?.MoveToDisplay(d, TopmostFor(d));   // nyitott vetítés azonnal átkerül az új kijelzőre
        UpdateMiniPreview();
    }

    // ---------- Vetítés ----------

    private void StartProjection_Click(object sender, RoutedEventArgs e)
    {
        if (_projection != null) return;

        RefreshDisplays();
        if (DisplayBox.SelectedItem is not DisplayInfo display)
        {
            ShowProblem("Nem található kijelző a vetítéshez.", true);
            return;
        }

        try
        {
            _projection = new ProjectionWindow(_session);
            _projection.Closed += (_, _) => { _projection = null; UpdateProjectionButtons(); UpdateMiniPreview(); };
            _projection.ContentSizeChanged += UpdateMiniPreview;
            _projection.FullScreenChanged += UpdateProjectionButtons;
            _projection.Show();                       // ShowActivated=False: a kezelőablak megtartja a fókuszt

            if (StartFullScreenCheck.IsChecked == true) _projection.EnterFullScreen(display, TopmostFor(display));
            else _projection.MoveToDisplay(display, false);

            UpdateProjectionButtons();
            UpdateMiniPreview();
        }
        catch (Exception ex)
        {
            _projection?.Close();
            _projection = null;
            UpdateProjectionButtons();
            ShowProblem("A vetítőablak nem nyitható meg: " + ex.Message, true);
        }
    }

    private void CloseProjection_Click(object sender, RoutedEventArgs e) => _projection?.Close();

    private void FullScreen_Click(object sender, RoutedEventArgs e)
    {
        if (_projection == null) return;
        if (_projection.IsFullScreen)
        {
            _projection.ExitFullScreen();
        }
        else if (DisplayBox.SelectedItem is DisplayInfo d)
        {
            _projection.EnterFullScreen(d, TopmostFor(d));
        }
    }

    private void UpdateProjectionButtons()
    {
        bool open = _projection != null;
        StartButton.IsEnabled = !open;
        CloseProjButton.IsEnabled = open;
        FullScreenButton.IsEnabled = open;
        FullScreenButton.Content = open && _projection!.IsFullScreen
            ? "Kilépés a teljes képernyőből (Esc)"
            : "Teljes képernyő";
    }

    // ---------- Billentyűk, zárás ----------

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.O)
        {
            OpenFile();
            e.Handled = true;
            return;
        }
        if (Keyboard.FocusedElement is TextBox) return;

        if (e.Key == Key.B && Keyboard.Modifiers == ModifierKeys.None)
        {
            _session.ToggleBlackout();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.PageDown) { _session.NextVerse(); e.Handled = true; }
        else if (e.Key == Key.PageUp) { _session.PrevVerse(); e.Handled = true; }
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!ConfirmDiscardPlaylist()) { e.Cancel = true; return; }   // mentetlen énekrend: a felhasználó dönt

        _obs.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;   // statikus esemény: le kell iratkozni
        _settings.StartFullScreen = StartFullScreenCheck.IsChecked == true;
        SettingsService.Save(_settings);
        _projection?.Close();
    }
}
