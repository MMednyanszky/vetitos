using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HymnProjector.Controls;

/// <summary>
/// Vezérlő, amely a szöveget középre igazítva rajzolja ki a megadott háttéren (színnel és opcionális háttérképpel).
/// Egy vagy két szövegblokkot tud megjeleníteni egymás alatt: az elsődleges (Text) és a másodlagos (Text2),
/// amely ugyanazt a betűtípust használja, de saját színnel és az elsődleges méretének arányában kisebb betűvel.
/// A betűméretet bináris kereséssel úgy választja meg, hogy minden szöveg kiférjen (az elsődleges legnagyobb
/// mérete MaxFontSize), és egyetlen szó se törjön ketté. Az OffsetX/OffsetY a szöveg elmozdítása a
/// vezérlő szélességének/magasságának törtrészében. Átméretezéskor automatikusan újraszámol.
/// </summary>
public sealed class FitTextControl : FrameworkElement
{
    public const double MinimumFontSize = 8;
    private const double GapFactor = 0.6;   // a két szöveg közti hézag az elsődleges betűméret többszöröse

    private readonly record struct Block(string Text, double Scale, Brush Brush);

    private static FrameworkPropertyMetadata Render(object? defaultValue)
        => new(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender);

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(FitTextControl), Render(string.Empty));
    public static readonly DependencyProperty Text2Property = DependencyProperty.Register(
        nameof(Text2), typeof(string), typeof(FitTextControl), Render(string.Empty));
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

    // A betűméret-keresés eredményét gyorsítótárazzuk: a szöveg mozgatása (OffsetX/Y) ne indítson új keresést.
    private string? _fitKey;
    private double _fitSize;

    public FitTextControl()
    {
        ClipToBounds = true;
    }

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

        string t1 = (Text ?? "").Trim();
        string t2 = (Text2 ?? "").Trim();
        if (t1.Length == 0 && t2.Length == 0) return;

        double pad = Math.Max(6, Math.Min(w, h) * 0.04);
        double availW = w - 2 * pad, availH = h - 2 * pad;
        if (availW < 10 || availH < 10) return;     // extrém kicsi ablak

        string family = string.IsNullOrWhiteSpace(FontFamilyName) ? "Segoe UI" : FontFamilyName;
        var typeface = new Typeface(new FontFamily(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double scale2 = Math.Clamp(Text2Scale, 0.2, 1.0);

        var blocks = new List<Block>();
        if (t1.Length > 0) blocks.Add(new Block(t1, 1.0, Solid(TextColor)));
        if (t2.Length > 0) blocks.Add(new Block(t2, scale2, Solid(Text2Color)));

        string key = string.Join("|", family, MaxFontSize, Math.Round(availW, 1), Math.Round(availH, 1), dpi,
                                 string.Join("¦", blocks.Select(b => b.Scale + ":" + b.Text)));
        double size;
        if (key == _fitKey) size = _fitSize;
        else
        {
            size = FindBestSize(blocks, typeface, dpi, availW, availH);
            _fitKey = key;
            _fitSize = size;
        }

        var texts = blocks.Select(b => Create(b.Text, typeface, size * b.Scale, dpi, availW, b.Brush)).ToList();
        double gap = blocks.Count > 1 ? size * GapFactor : 0;
        double total = texts.Sum(t => t.Height) + gap * (texts.Count - 1);

        double x = pad + OffsetX * w;
        double y = pad + Math.Max(0, (availH - total) / 2) + OffsetY * h;
        foreach (FormattedText ft in texts)
        {
            dc.DrawText(ft, new Point(x, y));
            y += ft.Height + gap;
        }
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

    private double FindBestSize(List<Block> blocks, Typeface typeface, double dpi, double availW, double availH)
    {
        // Blokkonként a leghosszabb szavak: ezeknek egy sorba kell férniük, hogy ne törjenek szó közben.
        var longWords = blocks.Select(b => (b.Scale, Words: b.Text
                .Split(new[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Distinct().OrderByDescending(s => s.Length).Take(3).ToArray())).ToList();

        Brush measureBrush = Brushes.White;   // a méréshez a szín közömbös

        bool Fits(double size)
        {
            double total = blocks.Count > 1 ? size * GapFactor * (blocks.Count - 1) : 0;
            foreach (Block b in blocks)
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
