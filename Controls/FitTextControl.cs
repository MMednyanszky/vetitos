using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace HymnProjector.Controls;

/// <summary>
/// Vezérlő, amely a szöveget középre igazítva rajzolja ki a megadott háttéren (színnel és opcionális háttérképpel).
/// Egy vagy két szövegblokkot tud megjeleníteni egymás alatt: az elsődleges (Text) és a másodlagos (Text2),
/// amely ugyanazt a betűtípust használja, de saját színnel és az elsődleges méretének arányában kisebb betűvel.
/// A betűméretet bináris kereséssel úgy választja meg, hogy minden szöveg kiférjen (az elsődleges legnagyobb
/// mérete MaxFontSize), és egyetlen szó se törjön ketté. Az OffsetX/Y az elsődleges, az Offset2X/Y a másodlagos
/// szöveg elmozdítása a vezérlő szélességének/magasságának törtrészében.
///
/// Morph animáció (MorphMs &gt; 0): ha a szöveg megváltozik, és a régi vagy az új állapotban van másodlagos
/// szöveg, a blokkok átúsznak: az azonos szövegű blokk (akár a másik helyről is, pl. a „következő versszak”
/// előlép „aktuálissá”) mozog, méretet és színt vált; az új blokk előtűnik, az elmaradó elhalványul.
/// </summary>
public sealed class FitTextControl : FrameworkElement
{
    public const double MinimumFontSize = 8;
    private const double GapFactor = 0.6;   // a két szöveg közti hézag az elsődleges betűméret többszöröse

    private sealed record SceneBlock(string Text, Color Color, double Size, Point Origin, double Width, double Height)
    {
        public Point Center => new(Origin.X + Width / 2, Origin.Y + Height / 2);
    }

    /// <summary>A kirajzolandó állapot: legfeljebb két blokk (0: elsődleges, 1: másodlagos).</summary>
    private sealed record Scene(Size Area, Typeface Typeface, double Dpi, SceneBlock?[] Blocks);

    private static FrameworkPropertyMetadata Render(object? defaultValue, PropertyChangedCallback? changed = null)
        => new(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender, changed);

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(FitTextControl), Render(string.Empty, OnContentChanged));
    public static readonly DependencyProperty Text2Property = DependencyProperty.Register(
        nameof(Text2), typeof(string), typeof(FitTextControl), Render(string.Empty, OnContentChanged));
    public static readonly DependencyProperty FontFamilyNameProperty = DependencyProperty.Register(
        nameof(FontFamilyName), typeof(string), typeof(FitTextControl), Render("Segoe UI"));
    public static readonly DependencyProperty MaxFontSizeProperty = DependencyProperty.Register(
        nameof(MaxFontSize), typeof(double), typeof(FitTextControl), Render(160.0));
    public static readonly DependencyProperty TextColorProperty = DependencyProperty.Register(
        nameof(TextColor), typeof(Color), typeof(FitTextControl), Render(Colors.White));
    public static readonly DependencyProperty Text2ColorProperty = DependencyProperty.Register(
        nameof(Text2Color), typeof(Color), typeof(FitTextControl), Render(Colors.White));
    public static readonly DependencyProperty Text2ScaleProperty = DependencyProperty.Register(
        nameof(Text2Scale), typeof(double), typeof(FitTextControl), Render(0.7));
    public static readonly DependencyProperty BackgroundColorProperty = DependencyProperty.Register(
        nameof(BackgroundColor), typeof(Color), typeof(FitTextControl), Render(Colors.Black));
    public static readonly DependencyProperty BackgroundImageProperty = DependencyProperty.Register(
        nameof(BackgroundImage), typeof(ImageSource), typeof(FitTextControl), Render(null));
    public static readonly DependencyProperty BackgroundDimProperty = DependencyProperty.Register(
        nameof(BackgroundDim), typeof(double), typeof(FitTextControl), Render(0.0));
    public static readonly DependencyProperty OffsetXProperty = DependencyProperty.Register(
        nameof(OffsetX), typeof(double), typeof(FitTextControl), Render(0.0));
    public static readonly DependencyProperty OffsetYProperty = DependencyProperty.Register(
        nameof(OffsetY), typeof(double), typeof(FitTextControl), Render(0.0));
    public static readonly DependencyProperty Offset2XProperty = DependencyProperty.Register(
        nameof(Offset2X), typeof(double), typeof(FitTextControl), Render(0.0));
    public static readonly DependencyProperty Offset2YProperty = DependencyProperty.Register(
        nameof(Offset2Y), typeof(double), typeof(FitTextControl), Render(0.0));
    public static readonly DependencyProperty MorphMsProperty = DependencyProperty.Register(
        nameof(MorphMs), typeof(double), typeof(FitTextControl), Render(0.0));

    // Az animáció előrehaladása (0–1); csak belső használatra.
    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(FitTextControl), Render(0.0));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string Text2 { get => (string)GetValue(Text2Property); set => SetValue(Text2Property, value); }
    public string FontFamilyName { get => (string)GetValue(FontFamilyNameProperty); set => SetValue(FontFamilyNameProperty, value); }
    public double MaxFontSize { get => (double)GetValue(MaxFontSizeProperty); set => SetValue(MaxFontSizeProperty, value); }
    public Color TextColor { get => (Color)GetValue(TextColorProperty); set => SetValue(TextColorProperty, value); }
    public Color Text2Color { get => (Color)GetValue(Text2ColorProperty); set => SetValue(Text2ColorProperty, value); }
    /// <summary>A másodlagos szöveg betűmérete az elsődleges méretének arányában (0,2–1,0).</summary>
    public double Text2Scale { get => (double)GetValue(Text2ScaleProperty); set => SetValue(Text2ScaleProperty, value); }
    public Color BackgroundColor { get => (Color)GetValue(BackgroundColorProperty); set => SetValue(BackgroundColorProperty, value); }
    public ImageSource? BackgroundImage { get => (ImageSource?)GetValue(BackgroundImageProperty); set => SetValue(BackgroundImageProperty, value); }
    /// <summary>A háttérkép elsötétítése 0 (nincs) és 0,9 között.</summary>
    public double BackgroundDim { get => (double)GetValue(BackgroundDimProperty); set => SetValue(BackgroundDimProperty, value); }
    public double OffsetX { get => (double)GetValue(OffsetXProperty); set => SetValue(OffsetXProperty, value); }
    public double OffsetY { get => (double)GetValue(OffsetYProperty); set => SetValue(OffsetYProperty, value); }
    public double Offset2X { get => (double)GetValue(Offset2XProperty); set => SetValue(Offset2XProperty, value); }
    public double Offset2Y { get => (double)GetValue(Offset2YProperty); set => SetValue(Offset2YProperty, value); }
    /// <summary>A morph animáció hossza ezredmásodpercben; 0: kikapcsolva.</summary>
    public double MorphMs { get => (double)GetValue(MorphMsProperty); set => SetValue(MorphMsProperty, value); }

    private double Progress => (double)GetValue(ProgressProperty);

    // A betűméret-keresés eredményét gyorsítótárazzuk: a szöveg mozgatása ne indítson új keresést.
    private string? _fitKey;
    private double _fitSize;

    // Jelenet- és animációállapot
    private Scene? _shown;          // az utoljára kirajzolt (cél) jelenet
    private Scene? _morphFrom;      // a változás előtti jelenet, amíg az animáció indítása függőben van
    private bool _morphScheduled;
    private Scene? _from, _to;      // a futó animáció két vége
    private bool _animating;
    private int _morphId;

    public FitTextControl()
    {
        ClipToBounds = true;
    }

    /// <summary>Igaz, ha jelenleg van másodlagos szövegblokk is a képen.</summary>
    public bool HasSecondaryBlock => _shown?.Blocks[1] != null;

    /// <summary>
    /// Melyik szövegblokk esik a legközelebb a megadott ponthoz (a vezérlő koordinátáiban):
    /// 0 az elsődleges, 1 a másodlagos; -1, ha nincs szöveg a képen.
    /// </summary>
    public int HitTestBlock(Point p)
    {
        Scene? scene = _shown;
        if (scene == null) return -1;

        int best = -1;
        double bestDistance = double.MaxValue;
        for (int i = 0; i < scene.Blocks.Length; i++)
        {
            SceneBlock? b = scene.Blocks[i];
            if (b == null) continue;

            double top = b.Origin.Y, bottom = top + b.Height;
            double distance = p.Y < top ? top - p.Y : p.Y > bottom ? p.Y - bottom : 0;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }
        return best;
    }

    // ---------- Átmenet indítása ----------

    private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((FitTextControl)d).ScheduleMorph();

    /// <summary>
    /// A Text és a Text2 külön-külön változik; az átmenetet egyszer, a változtatások után indítjuk
    /// (a megjelenítés előtt, hogy ne villanjon fel az új állapot).
    /// </summary>
    private void ScheduleMorph()
    {
        if (_morphScheduled) return;

        _morphScheduled = true;
        _morphFrom = _animating ? _to : _shown;
        Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(StartMorph));
    }

    private void StartMorph()
    {
        _morphScheduled = false;
        Scene? from = _morphFrom;
        _morphFrom = null;

        Scene? to = BuildScene();
        if (!ShouldMorph(from, to))
        {
            StopMorph();
            InvalidateVisual();
            return;
        }

        _from = from;
        _to = to;
        _animating = true;

        int id = ++_morphId;
        var animation = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Math.Max(50, MorphMs)))
        {
            FillBehavior = FillBehavior.HoldEnd
        };
        animation.Completed += (_, _) =>
        {
            if (id != _morphId) return;   // közben újabb átmenet indult
            StopMorph();
            InvalidateVisual();
        };
        BeginAnimation(ProgressProperty, animation);
    }

    private void StopMorph()
    {
        _morphId++;
        _animating = false;
        _from = _to = null;
    }

    private bool ShouldMorph(Scene? from, Scene? to)
    {
        if (MorphMs <= 0 || from == null || to == null) return false;
        if (from.Area != to.Area) return false;                                   // átméretezés: nincs animáció
        if (from.Blocks[1] == null && to.Blocks[1] == null) return false;        // csak páros vetítésnél

        for (int i = 0; i < 2; i++)
            if (!Equals(from.Blocks[i], to.Blocks[i])) return true;
        return false;
    }

    // ---------- Rajzolás ----------

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        var rect = new Rect(0, 0, w, h);

        dc.DrawRectangle(Solid(BackgroundColor), null, rect);
        DrawBackgroundImage(dc, rect);

        Scene? scene = BuildScene();
        _shown = scene;
        if (scene == null) return;

        if (_animating && _from != null && _to != null && _to.Area == scene.Area)
        {
            double t = Math.Clamp(Progress, 0, 1);
            DrawMorph(dc, _from, _to, t * t * (3 - 2 * t));   // lágy indulás és érkezés
        }
        else
        {
            foreach (SceneBlock? block in scene.Blocks)
                if (block != null) DrawBlock(dc, scene, block, block.Center, 1.0, block.Color, 1.0);
        }
    }

    /// <summary>A két jelenet közti átmenet: azonos szövegű blokkok mozognak, a többi elő- vagy eltűnik.</summary>
    private static void DrawMorph(DrawingContext dc, Scene from, Scene to, double p)
    {
        var usedFrom = new bool[2];

        foreach (SceneBlock? t in to.Blocks)
        {
            if (t == null) continue;

            int match = -1;
            for (int i = 0; i < 2; i++)
                if (!usedFrom[i] && from.Blocks[i] is { } f && string.Equals(f.Text, t.Text, StringComparison.Ordinal))
                {
                    match = i;
                    break;
                }

            if (match < 0)
            {
                DrawBlock(dc, to, t, t.Center, 1.0, t.Color, p);   // új szöveg: előtűnik
                continue;
            }

            usedFrom[match] = true;
            SceneBlock f0 = from.Blocks[match]!;
            Point center = Lerp(f0.Center, t.Center, p);
            Color color = Lerp(f0.Color, t.Color, p);
            double ratio = f0.Size > 0 && t.Size > 0 ? t.Size / f0.Size : 1.0;

            // A régi és az új elrendezés (sortörés) eltérhet, ezért a kettő egymásba úszik, miközben mozognak.
            DrawBlock(dc, from, f0, center, Lerp(1.0, ratio, p), color, 1 - p);
            DrawBlock(dc, to, t, center, Lerp(1.0 / ratio, 1.0, p), color, p);
        }

        for (int i = 0; i < 2; i++)
            if (!usedFrom[i] && from.Blocks[i] is { } gone)
                DrawBlock(dc, from, gone, gone.Center, 1.0, gone.Color, 1 - p);   // elmaradó szöveg: elhalványul
    }

    /// <summary>
    /// Egy blokk kirajzolása úgy, hogy a közepe a megadott pontra kerül, a megadott nagyítással és átlátszósággal.
    /// </summary>
    private static void DrawBlock(DrawingContext dc, Scene scene, SceneBlock block, Point center, double scale, Color color, double opacity)
    {
        if (opacity <= 0.001) return;

        FormattedText text = Create(block.Text, scene.Typeface, block.Size, scene.Dpi, block.Width, Solid(color));

        bool plain = Math.Abs(scale - 1.0) < 1e-6 && center == block.Center;
        if (plain && opacity >= 0.999)
        {
            dc.DrawText(text, block.Origin);
            return;
        }

        var m = Matrix.Identity;
        m.Translate(-block.Center.X, -block.Center.Y);
        m.Scale(scale, scale);
        m.Translate(center.X, center.Y);

        dc.PushOpacity(Math.Clamp(opacity, 0, 1));
        dc.PushTransform(new MatrixTransform(m));
        dc.DrawText(text, block.Origin);
        dc.Pop();
        dc.Pop();
    }

    // ---------- Elrendezés ----------

    /// <summary>Kiszámolja a jelenlegi tulajdonságokhoz tartozó jelenetet; null, ha nincs mit kirajzolni.</summary>
    private Scene? BuildScene()
    {
        double w = ActualWidth, h = ActualHeight;
        string t1 = (Text ?? "").Trim();
        string t2 = (Text2 ?? "").Trim();
        if (t1.Length == 0 && t2.Length == 0) return null;

        double pad = Math.Max(6, Math.Min(w, h) * 0.04);
        double availW = w - 2 * pad, availH = h - 2 * pad;
        if (availW < 10 || availH < 10) return null;     // extrém kicsi ablak

        string family = string.IsNullOrWhiteSpace(FontFamilyName) ? "Segoe UI" : FontFamilyName;
        var typeface = new Typeface(new FontFamily(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double scale2 = Math.Clamp(Text2Scale, 0.2, 1.0);

        // (hely, szöveg, méretarány, szín)
        var entries = new List<(int Slot, string Text, double Scale, Color Color)>();
        if (t1.Length > 0) entries.Add((0, t1, 1.0, TextColor));
        if (t2.Length > 0) entries.Add((1, t2, scale2, Text2Color));

        string key = string.Join("|", family, MaxFontSize, Math.Round(availW, 1), Math.Round(availH, 1), dpi,
                                 string.Join("¦", entries.Select(e => e.Scale + ":" + e.Text)));
        double size;
        if (key == _fitKey) size = _fitSize;
        else
        {
            size = FindBestSize(entries.Select(e => (e.Text, e.Scale)).ToList(), typeface, dpi, availW, availH);
            _fitKey = key;
            _fitSize = size;
        }

        var heights = entries.Select(e => Create(e.Text, typeface, size * e.Scale, dpi, availW, Brushes.White).Height).ToList();
        double gap = entries.Count > 1 ? size * GapFactor : 0;
        double total = heights.Sum() + gap * (entries.Count - 1);

        double y = pad + Math.Max(0, (availH - total) / 2);
        var blocks = new SceneBlock?[2];
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            double ox = entry.Slot == 0 ? OffsetX : Offset2X;
            double oy = entry.Slot == 0 ? OffsetY : Offset2Y;
            blocks[entry.Slot] = new SceneBlock(entry.Text, entry.Color, size * entry.Scale,
                                                new Point(pad + ox * w, y + oy * h), availW, heights[i]);
            y += heights[i] + gap;
        }
        return new Scene(new Size(w, h), typeface, dpi, blocks);
    }

    /// <summary>A háttérkép kitölti a területet (a képarány megmarad, a széle levágódhat), majd opcionálisan elsötétül.</summary>
    private void DrawBackgroundImage(DrawingContext dc, Rect rect)
    {
        if (BackgroundImage is not { } img || img.Width <= 0 || img.Height <= 0 || rect.Width <= 0 || rect.Height <= 0)
            return;

        double scale = Math.Max(rect.Width / img.Width, rect.Height / img.Height);
        double dw = img.Width * scale, dh = img.Height * scale;
        var dest = new Rect((rect.Width - dw) / 2, (rect.Height - dh) / 2, dw, dh);

        dc.PushClip(new RectangleGeometry(rect));
        dc.DrawImage(img, dest);
        dc.Pop();

        double dim = Math.Clamp(BackgroundDim, 0, 0.9);
        if (dim > 0)
            dc.DrawRectangle(Solid(Color.FromArgb((byte)Math.Round(255 * dim), 0, 0, 0)), null, rect);
    }

    private double FindBestSize(List<(string Text, double Scale)> blocks, Typeface typeface, double dpi, double availW, double availH)
    {
        // Blokkonként a leghosszabb szavak: ezeknek egy sorba kell férniük, hogy ne törjenek szó közben.
        var longWords = blocks.Select(b => (b.Scale, Words: b.Text
                .Split(new[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Distinct().OrderByDescending(s => s.Length).Take(3).ToArray())).ToList();

        Brush measureBrush = Brushes.White;   // a méréshez a szín közömbös

        bool Fits(double size)
        {
            double total = blocks.Count > 1 ? size * GapFactor * (blocks.Count - 1) : 0;
            foreach (var b in blocks)
                total += Create(b.Text, typeface, size * b.Scale, dpi, availW, measureBrush).Height;
            if (total > availH) return false;

            foreach (var (scale, words) in longWords)
                foreach (string word in words)
                    if (Create(word, typeface, size * scale, dpi, 100000, measureBrush).Width > availW) return false;
            return true;
        }

        double lo = MinimumFontSize;
        double hi = Math.Max(MaxFontSize, lo);
        if (Fits(hi)) return hi;
        if (!Fits(lo)) return lo;                   // nem fér ki: a minimum, a többi levágódik

        while (hi - lo > 0.5)
        {
            double mid = (lo + hi) / 2;
            if (Fits(mid)) lo = mid; else hi = mid;
        }
        return lo;
    }

    // ---------- Segédek ----------

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
    private static Point Lerp(Point a, Point b, double t) => new(Lerp(a.X, b.X, t), Lerp(a.Y, b.Y, t));
    private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (byte)Math.Round(Lerp(a.A, b.A, t)), (byte)Math.Round(Lerp(a.R, b.R, t)),
        (byte)Math.Round(Lerp(a.G, b.G, t)), (byte)Math.Round(Lerp(a.B, b.B, t)));

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static FormattedText Create(string text, Typeface typeface, double size, double dpi, double maxWidth, Brush brush)
        => new(text, CultureInfo.GetCultureInfo("hu-HU"), FlowDirection.LeftToRight,
               typeface, size, brush, dpi)
        {
            TextAlignment = TextAlignment.Center,
            MaxTextWidth = maxWidth
        };
}
