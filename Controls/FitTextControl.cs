using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HymnProjector.Controls;

/// <summary>
/// Vezérlő, amely a szöveget a megadott színnel, középre igazítva rajzolja ki a megadott háttéren.
/// A betűméretet bináris kereséssel úgy választja meg, hogy a teljes szöveg kiférjen
/// (a legnagyobb méret MaxFontSize), és egyetlen szó se törjön ketté.
/// Átméretezéskor automatikusan újraszámol.
/// </summary>
public sealed class FitTextControl : FrameworkElement
{
    public const double MinimumFontSize = 8;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(FitTextControl),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyNameProperty = DependencyProperty.Register(
        nameof(FontFamilyName), typeof(string), typeof(FitTextControl),
        new FrameworkPropertyMetadata("Segoe UI", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxFontSizeProperty = DependencyProperty.Register(
        nameof(MaxFontSize), typeof(double), typeof(FitTextControl),
        new FrameworkPropertyMetadata(160.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TextColorProperty = DependencyProperty.Register(
        nameof(TextColor), typeof(Color), typeof(FitTextControl),
        new FrameworkPropertyMetadata(Colors.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BackgroundColorProperty = DependencyProperty.Register(
        nameof(BackgroundColor), typeof(Color), typeof(FitTextControl),
        new FrameworkPropertyMetadata(Colors.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string FontFamilyName { get => (string)GetValue(FontFamilyNameProperty); set => SetValue(FontFamilyNameProperty, value); }
    public double MaxFontSize { get => (double)GetValue(MaxFontSizeProperty); set => SetValue(MaxFontSizeProperty, value); }
    public Color TextColor { get => (Color)GetValue(TextColorProperty); set => SetValue(TextColorProperty, value); }
    public Color BackgroundColor { get => (Color)GetValue(BackgroundColorProperty); set => SetValue(BackgroundColorProperty, value); }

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

        var background = new SolidColorBrush(BackgroundColor);
        background.Freeze();
        dc.DrawRectangle(background, null, new Rect(0, 0, w, h));

        string text = (Text ?? "").Trim();
        if (text.Length == 0) return;

        double pad = Math.Max(6, Math.Min(w, h) * 0.04);
        double availW = w - 2 * pad, availH = h - 2 * pad;
        if (availW < 10 || availH < 10) return;     // extrém kicsi ablak

        string family = string.IsNullOrWhiteSpace(FontFamilyName) ? "Segoe UI" : FontFamilyName;
        var typeface = new Typeface(new FontFamily(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var foreground = new SolidColorBrush(TextColor);
        foreground.Freeze();

        double size = FindBestSize(text, typeface, dpi, availW, availH);
        FormattedText ft = Create(text, typeface, size, dpi, availW, foreground);

        double y = pad + Math.Max(0, (availH - ft.Height) / 2);
        dc.DrawText(ft, new Point(pad, y));
    }

    private double FindBestSize(string text, Typeface typeface, double dpi, double availW, double availH)
    {
        // A leghosszabb szavak: ezeknek egy sorba kell férniük, hogy ne törjenek szó közben.
        string[] longWords = text.Split(new[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                                 .Distinct().OrderByDescending(s => s.Length).Take(3).ToArray();

        Brush measureBrush = Brushes.White;   // a méréshez a szín közömbös

        bool Fits(double size)
        {
            if (Create(text, typeface, size, dpi, availW, measureBrush).Height > availH) return false;
            foreach (string word in longWords)
                if (Create(word, typeface, size, dpi, 100000, measureBrush).Width > availW) return false;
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

    private static FormattedText Create(string text, Typeface typeface, double size, double dpi, double maxWidth, Brush brush)
        => new(text, CultureInfo.GetCultureInfo("hu-HU"), FlowDirection.LeftToRight,
               typeface, size, brush, dpi)
        {
            TextAlignment = TextAlignment.Center,
            MaxTextWidth = maxWidth
        };
}
