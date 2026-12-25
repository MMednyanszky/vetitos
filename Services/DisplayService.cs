using System.Runtime.InteropServices;

namespace HymnProjector.Services;

/// <summary>Téglalap képpontokban (fizikai pixel).</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>Egy csatlakoztatott kijelző.</summary>
public sealed record DisplayInfo(string DeviceName, PixelRect Bounds, bool IsPrimary, int Index)
{
    public int Width => Bounds.Width;
    public int Height => Bounds.Height;
    public string Label => $"{Index}. kijelző – {Width}×{Height}{(IsPrimary ? " (elsődleges)" : "")}";
}

/// <summary>Kijelzők felsorolása és ablakok pontos (pixeles) elhelyezése. Win32 hívásokat használ, WinForms nélkül.</summary>
public static class DisplayService
{
    // ---------- Win32 ----------
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref Rect lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc cb, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx info);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint MONITORINFOF_PRIMARY = 1;

    // ---------- Nyilvános API ----------

    /// <summary>A kijelzők listája: az elsődleges az első, utána balról jobbra. Sosem üres.</summary>
    public static IReadOnlyList<DisplayInfo> GetDisplays()
    {
        var found = new List<DisplayInfo>();
        MonitorEnumProc callback = (IntPtr hMon, IntPtr hdc, ref Rect rc, IntPtr data) =>
        {
            var mi = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
            if (GetMonitorInfo(hMon, ref mi))
            {
                var r = mi.rcMonitor;
                found.Add(new DisplayInfo(mi.szDevice ?? "",
                    new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top),
                    (mi.dwFlags & MONITORINFOF_PRIMARY) != 0, 0));
            }
            return true;
        };

        try { EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero); }
        catch { /* alább tartalék érték */ }
        GC.KeepAlive(callback);

        if (found.Count == 0)   // tartalék: legalább az elsődleges kijelző
        {
            found.Add(new DisplayInfo("", new PixelRect(0, 0,
                (int)System.Windows.SystemParameters.PrimaryScreenWidth,
                (int)System.Windows.SystemParameters.PrimaryScreenHeight), true, 0));
        }

        return found.OrderByDescending(d => d.IsPrimary).ThenBy(d => d.Bounds.Left).ThenBy(d => d.Bounds.Top)
                    .Select((d, i) => d with { Index = i + 1 })
                    .ToList();
    }

    /// <summary>Azon a kijelzőn lévő ablak kijelzője, amelyen az ablak legnagyobb része van.</summary>
    public static DisplayInfo? DisplayOf(IntPtr hwnd)
    {
        try
        {
            IntPtr hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            var mi = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
            if (hMon == IntPtr.Zero || !GetMonitorInfo(hMon, ref mi)) return null;
            return GetDisplays().FirstOrDefault(d => d.DeviceName == mi.szDevice);
        }
        catch { return null; }
    }

    public static PixelRect GetWindowBounds(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out Rect r);
        return new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    /// <summary>Igaz, ha a téglalap közepe valamelyik kijelzőre esik (pl. kihúzott monitor után hamis).</summary>
    public static bool IsVisibleOnAnyDisplay(PixelRect r)
    {
        int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
        return r.Width > 0 && r.Height > 0 && GetDisplays().Any(d => d.Bounds.Contains(cx, cy));
    }

    /// <summary>Ablakméretű (a kijelző ~60%-a) téglalap a kijelző közepén.</summary>
    public static PixelRect Centered(DisplayInfo d)
    {
        int w = Math.Min(d.Width, Math.Max(640, (int)(d.Width * 0.6)));
        int h = Math.Min(d.Height, Math.Max(360, (int)(d.Height * 0.6)));
        return new PixelRect(d.Bounds.Left + (d.Width - w) / 2, d.Bounds.Top + (d.Height - h) / 2, w, h);
    }

    /// <summary>
    /// Az ablakot pixelpontosan a megadott téglalapra teszi, fókuszváltás nélkül.
    /// Kétszer hívja: ha az első mozgatás másik DPI-jű kijelzőre visz, a WPF a WM_DPICHANGED
    /// kezelésekor átméretezheti az ablakot; a második hívás már a célkijelzőn rögzíti a méretet.
    /// </summary>
    public static void Place(IntPtr hwnd, PixelRect r, bool topmost)
    {
        IntPtr insertAfter = new(topmost ? -1 : -2);   // HWND_TOPMOST / HWND_NOTOPMOST
        const uint flags = SWP_NOACTIVATE | SWP_SHOWWINDOW;
        SetWindowPos(hwnd, insertAfter, r.Left, r.Top, r.Width, r.Height, flags);
        SetWindowPos(hwnd, insertAfter, r.Left, r.Top, r.Width, r.Height, flags);
    }
}
