using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HymnProjector.Models;
using HymnProjector.Services;
using Microsoft.Win32;

namespace HymnProjector.Views;

public partial class MainWindow : Window
{
    public sealed record VerseItem(int Index, string Label, string Text);

    private readonly PresentationSession _session = new();
    private readonly AppSettings _settings = SettingsService.Load();
    private ProjectionWindow? _projection;
    private List<DisplayInfo> _displays = new();
    private List<ParseIssue> _issues = new();
    private string? _currentPath;
    private Hymn? _verseListOwner;
    private bool _suppress = true;   // igaz, amíg a felületet programból töltjük (nem felhasználói művelet)

    private static readonly Brush BoundaryBrush = new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));

    public MainWindow()
    {
        InitializeComponent();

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

        _session.SetAppearance(FontBox.SelectedItem as string ?? "Segoe UI", _settings.MaxFontSize);
        _session.Changed += RefreshFromSession;
        _session.Notice += msg => NoticeText.Text = msg;

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _suppress = false;
        RefreshFromSession();
        UpdateProjectionButtons();
        Loaded += (_, _) =>
        {
            RefreshDisplays();   // az ablak kezelője már létezik, így a „nem ezen a kijelzőn" alapértelmezés számítható
            AutoLoad();
        };
    }

    private IntPtr MyHandle => new WindowInteropHelper(this).Handle;

    // ---------- Fájl betöltése ----------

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

    // ---------- Megjelenés ----------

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
        }
        finally
        {
            _suppress = previous;
        }

        NoticeText.Text = "";
        StatusLabel.Text = _session.StatusText;
        PositionText.Text = _session.PositionText;
        PositionText.Foreground = BoundaryBrush;

        PrevVerseButton.IsEnabled = _session.CanPrevVerse;
        NextVerseButton.IsEnabled = _session.CanNextVerse;
        PrevHymnButton.IsEnabled = _session.CurrentHymn != null && !ReferenceEquals(_session.Hymns.FirstOrDefault(), _session.CurrentHymn);
        NextHymnButton.IsEnabled = _session.Hymns.Count > 0 && !ReferenceEquals(_session.Hymns.LastOrDefault(), _session.CurrentHymn);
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
            _projection.Closed += (_, _) => { _projection = null; UpdateProjectionButtons(); };
            _projection.FullScreenChanged += UpdateProjectionButtons;
            _projection.Show();                       // ShowActivated=False: a kezelőablak megtartja a fókuszt

            if (StartFullScreenCheck.IsChecked == true) _projection.EnterFullScreen(display, TopmostFor(display));
            else _projection.MoveToDisplay(display, false);

            UpdateProjectionButtons();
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

        if (e.Key == Key.PageDown) { _session.NextVerse(); e.Handled = true; }
        else if (e.Key == Key.PageUp) { _session.PrevVerse(); e.Handled = true; }
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;   // statikus esemény: le kell iratkozni
        _settings.StartFullScreen = StartFullScreenCheck.IsChecked == true;
        SettingsService.Save(_settings);
        _projection?.Close();
    }
}
