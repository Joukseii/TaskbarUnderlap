// TaskbarUnderlap: makes apps look like they continue underneath a see-through Windows 11 taskbar.
//
// Apps keep their normal size and stop above the taskbar, so none of their buttons end up hidden
// behind it. Under the taskbar, this draws the app's bottom edge stretched down to the bottom of
// the screen, so the app's color and vertical pattern carry on behind the clear taskbar. Over white
// apps the taskbar's white text would be unreadable, so the stretched edge is darkened there.
// Over the desktop, and while a full-screen video or game covers the taskbar, nothing is drawn.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int L, T, R, B; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO { public int Size; public RECT Monitor; public RECT Work; public uint Flags; }

    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA
    {
        public int Size; public IntPtr Hwnd; public uint Callback; public uint Edge; public RECT Rect; public IntPtr LParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct LASTINPUTINFO { public int Size; public int Time; }

    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int Size, Width, Height; public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool GdiFlush();
    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
}

static class Taskbars
{
    public static bool AutoHide()
    {
        var data = new Native.APPBARDATA();
        data.Size = Marshal.SizeOf(typeof(Native.APPBARDATA));
        return ((int)Native.SHAppBarMessage(4 /* ABM_GETSTATE */, ref data) & 1) != 0;
    }

    public static List<IntPtr> Find()
    {
        var bars = new List<IntPtr>();
        foreach (string cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            IntPtr bar = IntPtr.Zero;
            while ((bar = Native.FindWindowEx(IntPtr.Zero, bar, cls, null)) != IntPtr.Zero)
                if (Native.IsWindowVisible(bar)) bars.Add(bar);
        }
        return bars;
    }
}

// How dark one window's part of the extension is, so a white app next to a dark one is handled apart.
sealed class Shade
{
    public double Darkness, Target;
    public int PendingSince;   // when a different darkness was first wanted; 0 when none is
    public bool Seen;
}

// The stretched app edge behind one taskbar.
sealed class Extension : Form
{
    const int SampleRows = 6;                       // rows just above the taskbar that get stretched
    const int Cover = 1;                            // rows of app edge drawn over: a window's 1-pixel
                                                    // bottom outline sits there when it is snapped
    const int Jump = 24;                            // a color step bigger than this is a sharp edge
    const int DetailReach = 8, DetailEdges = 3;     // this many sharp edges within this many pixels
                                                    // either side is detail (an image or text)
    const int BlurRadius = 48;                      // how far detail is blended sideways
    const int Step = 16;                            // spacing when looking for which window is where
    const double Darken = 0.5;                      // how much white apps are darkened
    const int BrightAbove = 170, DarkBelow = 140;   // 0-255; the gap stops flicker in between
    const int SettleTime = 150;                     // ms a scroll-in brightness has to last to count
    const int HotTime = 2500;                       // ms after input or a window change to watch every frame
    static readonly int Hole = Color.FromArgb(255, 0, 254).ToArgb();   // drawn see-through: the desktop

    const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80;
    const int WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
    const uint SWP_NOACTIVATE = 0x10, GW_HWNDNEXT = 2, GW_OWNER = 4, GA_ROOT = 2;
    const int WS_CAPTION = 0xC00000;
    static readonly IntPtr Popup = new IntPtr(-1);   // a menu, tooltip, link bubble or taskbar flyout

    readonly IntPtr bar;
    readonly System.Windows.Forms.Timer fade = new System.Windows.Forms.Timer();
    readonly int[] histogram = new int[256];
    readonly StringBuilder className = new StringBuilder(32);
    Bitmap row;
    Rectangle area;
    int[] latest, source, shown;
    IntPtr[] owner;   // the window shown in each column just above the taskbar; zero for the desktop
    IntPtr[] found;   // the same, as just looked up, where a popup may be in the way
    int[] soft, edges;   // edges: running count of sharp color steps along the row
    long[] sumR, sumG, sumB, sumN;
    readonly Dictionary<IntPtr, Shade> shades = new Dictionary<IntPtr, Shade>();
    readonly List<IntPtr> owners = new List<IntPtr>();

    // The watcher thread copies the screen just above the taskbar and hands over rows that changed.
    public static volatile int LastWindowChange;
    readonly Thread watcher;
    readonly object gate = new object();
    Rectangle watchArea;   // guarded by gate; empty while paused
    volatile bool running = true;
    volatile bool resend;   // set on resuming, so the current edge is drawn even if it did not change

    public Extension(IntPtr taskbar)
    {
        bar = taskbar;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(Hole);
        TransparencyKey = Color.FromArgb(Hole);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        fade.Interval = 15;
        fade.Tick += delegate { FadeStep(); };
        GC.KeepAlive(Handle);   // created now, so the watcher can hand rows to this thread
        watcher = new Thread(Watch) { IsBackground = true, Name = "Taskbar edge watcher" };
        watcher.Start();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE;
            return p;
        }
    }

    // True while a change is half confirmed or fading, so the next check should come soon.
    public bool Busy
    {
        get
        {
            if (fade.Enabled) return true;
            foreach (Shade shade in shades.Values) if (shade.PendingSince != 0) return true;
            return false;
        }
    }

    // Runs on a timer: keeps up with the taskbar's position, full-screen apps, popups, and darkness
    // changes that are waiting to settle. New colors arrive from the watcher as they happen.
    public void Check()
    {
        Native.RECT r;
        if (!Native.GetWindowRect(bar, out r)) { Pause(); return; }
        Rectangle now = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);

        // A full-screen video or game covers the taskbar: get out of the way.
        if (now.Width < 100 || now.Height < 10 || now.Top < SampleRows + Cover + 2 || FullScreenApp()) { Pause(); return; }
        if (now != area) { area = now; Allocate(area); latest = null; }
        lock (gate)
        {
            if (watchArea != area) resend = true;
            watchArea = area;
        }
        // New colors arrive from the watcher; this only catches what changes without new pixels.
        if (latest != null && (Busy || unchecked(Environment.TickCount - lastProcess) > 1000)) Process(latest);
    }

    public void Pause()
    {
        lock (gate) watchArea = Rectangle.Empty;
        latest = null;
        HideNow();
    }

    void HideNow()
    {
        fade.Stop();
        shades.Clear();
        if (Visible) Hide();
    }

    int lastProcess;

    void Process(int[] edge)
    {
        lastProcess = Environment.TickCount;
        if (!FindApps(area)) { HideNow(); return; }
        bool switched = Merge(edge);
        if (Array.TrueForAll(source, c => c == Hole)) { HideNow(); return; }
        SoftenDetail();
        UpdateShades(switched);
        Render();
        if (!Visible) Show();
        PlaceUnderTaskbar(area);
    }

    void OnEdge(int[] edge, Rectangle from)
    {
        if (IsDisposed || from != area) return;
        lock (gate) if (watchArea.IsEmpty) return;
        latest = edge;
        Process(edge);
    }

    void Allocate(Rectangle area)
    {
        if (row != null && row.Width == area.Width) return;
        if (row != null) row.Dispose();
        row = new Bitmap(area.Width, 1, PixelFormat.Format32bppRgb);
        source = new int[area.Width];
        shown = new int[area.Width];
        owner = new IntPtr[area.Width];
        found = new IntPtr[area.Width];
        soft = new int[area.Width];
        edges = new int[area.Width + 1];
        sumR = new long[area.Width + 1];
        sumG = new long[area.Width + 1];
        sumB = new long[area.Width + 1];
        sumN = new long[area.Width + 1];
    }

    // Finds which window shows in each column just above the taskbar, following the windows actually
    // on top, so it is right for overlapping and side-by-side windows.
    bool FindApps(Rectangle area)
    {
        int y = area.Top - Cover - 2;
        bool any = false;
        IntPtr previous = IntPtr.Zero;
        int previousX = 0;
        for (int x = 0; x < area.Width; x += Step)
        {
            IntPtr here = AppAt(new Point(area.Left + x, y));
            if (x > 0 && here != previous)
            {
                // Find the exact edge between the last two samples.
                int lo = previousX, hi = x;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) / 2;
                    if (AppAt(new Point(area.Left + mid, y)) == previous) lo = mid; else hi = mid;
                }
                for (int i = previousX; i < hi; i++) found[i] = previous;
                previousX = hi;
            }
            previous = here;
            any |= here != IntPtr.Zero;
        }
        for (int i = previousX; i < area.Width; i++) found[i] = previous;
        if (any) TrimToVisibleEdges(area);
        return any;
    }

    // Windows have an invisible resize border, about 8 pixels wide, that counts as part of the window
    // when asking what is at a point. Where windows sit side by side, one window's invisible border
    // lies over its neighbor, so the split would be off. Hand those columns to the window actually
    // seen there: the neighbor whose visible frame covers them, or else the desktop.
    readonly Dictionary<IntPtr, Native.RECT> frames = new Dictionary<IntPtr, Native.RECT>();

    void TrimToVisibleEdges(Rectangle area)
    {
        frames.Clear();
        int n = found.Length;
        for (int x = 0; x < n; )
        {
            if (Inside(found[x], x, area)) { x++; continue; }
            int start = x;
            while (x < n && !Inside(found[x], x, area)) x++;
            IntPtr left = start > 0 ? found[start - 1] : IntPtr.Zero;
            IntPtr right = x < n ? found[x] : IntPtr.Zero;
            for (int i = start; i < x; i++)
                found[i] = Inside(left, i, area) ? left : Inside(right, i, area) ? right : IntPtr.Zero;
        }
    }

    bool Inside(IntPtr window, int x, Rectangle area)
    {
        if (window == IntPtr.Zero || window == Popup) return true;
        Native.RECT frame;
        if (!frames.TryGetValue(window, out frame))
        {
            const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
            if (Native.DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, out frame, Marshal.SizeOf(typeof(Native.RECT))) != 0)
                Native.GetWindowRect(window, out frame);
            frames[window] = frame;
        }
        int screenX = area.Left + x;
        return screenX >= frame.L && screenX < frame.R;
    }

    IntPtr AppAt(Point point)
    {
        IntPtr hwnd = Native.GetAncestor(Native.WindowFromPoint(point), GA_ROOT);
        if (hwnd == IntPtr.Zero || hwnd == bar || hwnd == Handle) return IntPtr.Zero;
        string cls = ClassOf(hwnd);
        if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return IntPtr.Zero;
        return IsPopup(hwnd, cls) ? Popup : hwnd;
    }

    // Short-lived windows that sit over an app: menus, tooltips, link bubbles, and the taskbar's own
    // previews and flyouts. File Explorer windows belong to the same process but are real apps.
    bool IsPopup(IntPtr hwnd, string cls)
    {
        if ((Native.GetWindowLong(hwnd, -20 /* GWL_EXSTYLE */) & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0) return true;
        bool captioned = (Native.GetWindowLong(hwnd, -16 /* GWL_STYLE */) & WS_CAPTION) == WS_CAPTION;
        if (!captioned && Native.GetWindow(hwnd, GW_OWNER) != IntPtr.Zero) return true;
        return SameProcessAsTaskbar(hwnd) && cls != "CabinetWClass";
    }

    bool SameProcessAsTaskbar(IntPtr hwnd)
    {
        uint process, barProcess;
        Native.GetWindowThreadProcessId(hwnd, out process);
        Native.GetWindowThreadProcessId(bar, out barProcess);
        return process == barProcess;
    }

    string ClassOf(IntPtr hwnd)
    {
        className.Length = 0;
        Native.GetClassName(hwnd, className, className.Capacity);
        return className.ToString();
    }

    // A video or game filling this taskbar's screen: Windows lowers the taskbar under it.
    bool FullScreenApp()
    {
        IntPtr app = Native.GetForegroundWindow();
        if (app == IntPtr.Zero || SameProcessAsTaskbar(app)) return false;
        string cls = ClassOf(app);
        if (cls == "Progman" || cls == "WorkerW") return false;
        Native.RECT r;
        if (!Native.GetWindowRect(app, out r)) return false;
        var info = new Native.MONITORINFO();
        info.Size = Marshal.SizeOf(typeof(Native.MONITORINFO));
        if (!Native.GetMonitorInfo(Native.MonitorFromWindow(bar, 2), ref info)) return false;
        return r.L <= info.Monitor.L && r.T <= info.Monitor.T && r.R >= info.Monitor.R && r.B >= info.Monitor.B;
    }

    // Combines the new edge with which window is where. Under a popup, what was there just before it
    // opened is kept. Returns true when most of it changed at once, as when switching tabs or apps.
    bool Merge(int[] edge)
    {
        int changed = 0, counted = 0;
        for (int x = 0; x < source.Length; x++)
        {
            if (found[x] == Popup) { if (owner[x] == IntPtr.Zero) source[x] = Hole; continue; }
            int before = source[x];
            owner[x] = found[x];
            source[x] = owner[x] == IntPtr.Zero ? Hole : edge[x];
            if (source[x] == Hole) continue;
            counted++;
            if (before == Hole || Math.Abs(Luma(before) - Luma(source[x])) > 40) changed++;
        }
        return counted > 0 && changed * 2 > counted;
    }

    // The watcher thread. While the PC is in use it waits for each new frame on screen, so a new
    // color is drawn within a frame or two. Otherwise it looks only now and then.
    void Watch()
    {
        // A screen copy kept between frames: setting one up costs more than the copy itself.
        IntPtr screen = Native.GetDC(IntPtr.Zero), memory = Native.CreateCompatibleDC(screen);
        IntPtr bitmap = IntPtr.Zero, bits = IntPtr.Zero, original = IntPtr.Zero;
        int width = 0;
        int[] pixels = null, lastPixels = null;
        long[] keys = new long[SampleRows];
        int changingFrames = 0;

        while (running)
        {
            Rectangle at;
            lock (gate) at = watchArea;
            if (at.IsEmpty) { Thread.Sleep(100); continue; }

            if (Hot()) { if (Native.DwmFlush() != 0) Thread.Sleep(7); }
            else
            {
                int until = Environment.TickCount + (IdleTime() < 60000 ? 750 : 2000);
                while (running && !Hot() && unchecked(until - Environment.TickCount) > 0) Thread.Sleep(50);
            }
            // Something animated on the edge, such as a video: no need for every frame.
            if (changingFrames > 30) Thread.Sleep(25);

            if (width != at.Width)
            {
                var info = new Native.BITMAPINFOHEADER();
                info.Size = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                info.Width = at.Width;
                info.Height = -SampleRows;   // top row first
                info.Planes = 1;
                info.BitCount = 32;
                IntPtr fresh = Native.CreateDIBSection(memory, ref info, 0, out bits, IntPtr.Zero, 0);
                IntPtr old = Native.SelectObject(memory, fresh);
                if (original == IntPtr.Zero) original = old; else Native.DeleteObject(old);
                bitmap = fresh;
                width = at.Width;
                pixels = new int[at.Width * SampleRows];
                lastPixels = new int[pixels.Length];
                resend = true;
            }
            const uint SRCCOPY = 0x00CC0020;
            if (!Native.BitBlt(memory, 0, 0, at.Width, SampleRows, screen, at.Left, at.Top - Cover - SampleRows, SRCCOPY))
            {
                Thread.Sleep(500);   // locked, or the UAC prompt is up
                continue;
            }
            Native.GdiFlush();
            Marshal.Copy(bits, pixels, 0, pixels.Length);

            // Most frames show nothing new: stop before doing any work on them.
            if (!resend && SameEdge(pixels, lastPixels)) { changingFrames = 0; continue; }
            resend = false;
            changingFrames++;
            int[] swap = lastPixels; lastPixels = pixels; pixels = swap;

            // Per column, the middle of the last rows by brightness, so a line of text or a 1-pixel
            // border on the edge does not get stretched into a streak.
            int[] edge = new int[at.Width];
            for (int x = 0; x < at.Width; x++)
            {
                for (int y = 0; y < SampleRows; y++)
                {
                    int c = lastPixels[y * at.Width + x];
                    long key = ((long)Luma(c) << 32) | (uint)c;
                    int i = y;
                    for (; i > 0 && keys[i - 1] > key; i--) keys[i] = keys[i - 1];
                    keys[i] = key;
                }
                edge[x] = (int)(uint)keys[SampleRows / 2] | unchecked((int)0xFF000000);
                if (edge[x] == Hole) edge[x] ^= 1;
            }

            try { BeginInvoke(new Action<int[], Rectangle>(OnEdge), edge, at); }
            catch (InvalidOperationException) { return; }   // closing
        }
        if (original != IntPtr.Zero) Native.SelectObject(memory, original);
        if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
        Native.DeleteDC(memory);
        Native.ReleaseDC(IntPtr.Zero, screen);
    }

    static bool SameEdge(int[] a, int[] b)
    {
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static bool Hot()
    {
        return IdleTime() < HotTime || unchecked(Environment.TickCount - LastWindowChange) < HotTime;
    }

    static int IdleTime()
    {
        var input = new Native.LASTINPUTINFO();
        input.Size = Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
        Native.GetLastInputInfo(ref input);
        return unchecked(Environment.TickCount - input.Time);
    }

    // Plain areas, gradients and single borders stretch down crisply. Where the edge is busy, such as
    // an image or a line of text crossing it, stretching would draw hard streaks, so those parts are
    // blended sideways into a soft glow of the same colors instead. Busy means several sharp color
    // steps close together: a gradient changes in small steps, and a border is one or two steps.
    void SoftenDetail()
    {
        int n = source.Length;
        for (int x = 0; x < n; x++)
        {
            bool step = x > 0 && owner[x] == owner[x - 1] && source[x] != Hole && source[x - 1] != Hole
                && !Close(source[x], source[x - 1], Jump);
            edges[x + 1] = edges[x] + (step ? 1 : 0);

            int c = source[x];
            bool counted = c != Hole;
            sumR[x + 1] = sumR[x] + (counted ? (c >> 16) & 255 : 0);
            sumG[x + 1] = sumG[x] + (counted ? (c >> 8) & 255 : 0);
            sumB[x + 1] = sumB[x] + (counted ? c & 255 : 0);
            sumN[x + 1] = sumN[x] + (counted ? 1 : 0);
        }

        int spanStart = 0, spanEnd = 0;
        for (int x = 0; x < n; x++)
        {
            soft[x] = source[x];
            if (source[x] == Hole) continue;
            int near = edges[Math.Min(n, x + DetailReach + 1)] - edges[Math.Max(0, x - DetailReach)];
            if (near < DetailEdges) continue;

            // Blend only within this window's part of the row.
            if (x >= spanEnd || owner[x] != owner[spanStart])
            {
                spanStart = x;
                while (spanStart > 0 && owner[spanStart - 1] == owner[x]) spanStart--;
                spanEnd = x;
                while (spanEnd < n && owner[spanEnd] == owner[x]) spanEnd++;
            }
            int lo = Math.Max(spanStart, x - BlurRadius), hi = Math.Min(spanEnd, x + BlurRadius + 1);
            long count = Math.Max(1, sumN[hi] - sumN[lo]);
            int c = unchecked((int)0xFF000000) | (int)((sumR[hi] - sumR[lo]) / count) << 16
                | (int)((sumG[hi] - sumG[lo]) / count) << 8 | (int)((sumB[hi] - sumB[lo]) / count);
            soft[x] = c == Hole ? c ^ 1 : c;
        }
    }

    static bool Close(int a, int b, int tolerance)
    {
        return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= tolerance
            && Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= tolerance
            && Math.Abs((a & 255) - (b & 255)) <= tolerance;
    }

    static int Luma(int c) { return (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000; }

    // Darkens each window's part when its edge is bright. Two checks in a row have to agree, so
    // content scrolling past does not make it blink.
    // A switch to another tab or app changes the darkness at once. Content scrolling into view has to
    // stay bright (or dark) for a moment first, and then fades, so it does not blink.
    void UpdateShades(bool switched)
    {
        owners.Clear();
        for (int x = 0; x < owner.Length; x++)
            if (owner[x] != IntPtr.Zero && (x == 0 || owner[x] != owner[x - 1]) && !owners.Contains(owner[x]))
                owners.Add(owner[x]);
        foreach (Shade shade in shades.Values) shade.Seen = false;

        int now = Environment.TickCount | 1;   // never 0, which means "nothing pending"
        foreach (IntPtr window in owners)
        {
            int brightness = Brightness(window);
            Shade shade;
            bool isNew = !shades.TryGetValue(window, out shade);
            if (isNew) { shade = new Shade(); shades.Add(window, shade); }
            shade.Seen = true;

            bool want = brightness > BrightAbove || (shade.Target > 0 && brightness >= DarkBelow);
            double target = want ? Darken : 0;
            if (target == shade.Target) { shade.PendingSince = 0; continue; }
            if (isNew || switched)
            {
                shade.Target = shade.Darkness = target;
                shade.PendingSince = 0;
                continue;
            }
            if (shade.PendingSince == 0) { shade.PendingSince = now; continue; }
            if (unchecked(now - shade.PendingSince) < SettleTime) continue;
            shade.Target = target;
            shade.PendingSince = 0;
            fade.Start();
        }

        foreach (IntPtr gone in new List<IntPtr>(shades.Keys))
            if (!shades[gone].Seen) shades.Remove(gone);
    }

    int Brightness(IntPtr window)
    {
        Array.Clear(histogram, 0, histogram.Length);
        int count = 0;
        for (int x = 0; x < source.Length; x++)
            if (owner[x] == window) { histogram[Luma(source[x])]++; count++; }
        int median = 0;
        for (int seen = histogram[0]; seen <= count / 2 && median < 255; seen += histogram[median]) median++;
        return median;
    }

    void Render()
    {
        bool changed = false;
        Shade shade = null;
        for (int x = 0; x < source.Length; x++)
        {
            int c = soft[x];
            if (c == Hole) shade = null;
            else if (x == 0 || owner[x] != owner[x - 1] || shade == null) shades.TryGetValue(owner[x], out shade);
            double keep = shade == null ? 1 : 1 - shade.Darkness;
            if (c != Hole && keep < 1)
            {
                c = unchecked((int)0xFF000000) | ((int)(((c >> 16) & 255) * keep) << 16)
                    | ((int)(((c >> 8) & 255) * keep) << 8) | (int)((c & 255) * keep);
                if (c == Hole) c ^= 1;
            }
            if (shown[x] != c) { shown[x] = c; changed = true; }
        }
        if (!changed) return;
        BitmapData data = row.LockBits(new Rectangle(0, 0, row.Width, 1), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(shown, 0, data.Scan0, shown.Length);
        row.UnlockBits(data);
        Invalidate();
        Update();   // draw now rather than when Windows gets round to it
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (row == null) return;
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.CompositingMode = CompositingMode.SourceCopy;
        e.Graphics.DrawImage(row, ClientRectangle);
    }

    void FadeStep()
    {
        bool moving = false;
        foreach (Shade shade in shades.Values)
        {
            double gap = shade.Target - shade.Darkness;
            shade.Darkness = Math.Abs(gap) <= 0.05 ? shade.Target : shade.Darkness + Math.Sign(gap) * 0.05;
            moving |= shade.Darkness != shade.Target;
        }
        if (!moving) fade.Stop();
        Render();
    }

    void PlaceUnderTaskbar(Rectangle area)
    {
        Rectangle place = Rectangle.FromLTRB(area.Left, area.Top - Cover, area.Right, area.Bottom);
        if (Bounds == place && Native.GetWindow(bar, GW_HWNDNEXT) == Handle) return;
        Native.SetWindowPos(Handle, bar, place.X, place.Y, place.Width, place.Height, SWP_NOACTIVATE);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            running = false;
            watcher.Join(1000);
            fade.Dispose();
            if (row != null) row.Dispose();
        }
        base.Dispose(disposing);
    }
}

// A hidden top-level window: message-only windows do not receive the broadcasts needed here.
sealed class App : NativeWindow, IDisposable
{
    public const string WindowTitle = "TaskbarUnderlap.Host";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "TaskbarUnderlap";
    const int WM_CLOSE = 0x10, WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E;
    const uint EVENT_SYSTEM_FOREGROUND = 0x3, EVENT_SYSTEM_MOVESIZEEND = 0xB, EVENT_SYSTEM_MINIMIZEEND = 0x17;

    // Time between checks: quick while the PC is in use, slower when nobody is scrolling.
    const int InUse = 150, Watching = 750, Away = 2000;

    readonly uint taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
    readonly NotifyIcon tray = new NotifyIcon();
    readonly System.Windows.Forms.Timer checkTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer taskbarTimer = new System.Windows.Forms.Timer();
    readonly Dictionary<IntPtr, Extension> extensions = new Dictionary<IntPtr, Extension>();
    readonly ToolStripMenuItem enabledItem = new ToolStripMenuItem("Extend apps under taskbar");
    readonly ToolStripMenuItem startupItem = new ToolStripMenuItem("Start with Windows");
    readonly Native.WinEventProc windowChanged;
    readonly IntPtr[] hooks;
    readonly IntPtr iconHandle;
    bool autoHide;

    public App()
    {
        CreateHandle(new CreateParams { Caption = WindowTitle });

        enabledItem.Checked = true;
        enabledItem.Click += delegate { SetEnabled(!enabledItem.Checked); };
        startupItem.Click += delegate { ToggleStartup(); };
        var exit = new ToolStripMenuItem("Exit");
        exit.Click += delegate { Application.ExitThread(); };

        var menu = new ContextMenuStrip();
        menu.Items.AddRange(new ToolStripItem[] { enabledItem, startupItem, new ToolStripSeparator(), exit });
        menu.Opening += delegate { startupItem.Checked = StartupCommand() == OwnCommand(); };

        using (Bitmap image = DrawIcon()) iconHandle = image.GetHicon();
        tray.Icon = Icon.FromHandle(iconHandle);
        tray.Text = "Taskbar Underlap";
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { SetEnabled(!enabledItem.Checked); };
        tray.Visible = true;

        // Monitors and Explorer restarts come with messages, but look now and then as well.
        taskbarTimer.Interval = 2000;
        taskbarTimer.Tick += delegate { MatchTaskbars(); };
        taskbarTimer.Start();
        checkTimer.Interval = InUse;
        checkTimer.Tick += delegate { CheckAll(); };
        checkTimer.Start();
        // Switching, moving or restoring a window: check now, and quickly for a moment after,
        // since the app may still be drawing.
        windowChanged = delegate { Extension.LastWindowChange = Environment.TickCount; CheckAll(); };
        hooks = new[] { EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MINIMIZEEND }.Select(
            ev => Native.SetWinEventHook(ev, ev, IntPtr.Zero, windowChanged, 0, 0, 0)).ToArray();
        MatchTaskbars();
    }

    void CheckAll()
    {
        bool busy = false;
        foreach (Extension extension in extensions.Values)
        {
            // An auto-hidden taskbar slides over the app itself, so there is nothing to extend.
            if (autoHide || !enabledItem.Checked) extension.Pause();
            else extension.Check();
            busy |= extension.Busy;
        }

        var input = new Native.LASTINPUTINFO();
        input.Size = Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
        Native.GetLastInputInfo(ref input);
        int idle = unchecked(Environment.TickCount - input.Time);
        bool recent = unchecked(Environment.TickCount - Extension.LastWindowChange) < 2000;
        int next = busy || recent || idle < 2000 ? InUse : idle < 60000 ? Watching : Away;
        if (checkTimer.Interval != next) checkTimer.Interval = next;
    }

    // One extension per monitor's taskbar.
    void MatchTaskbars()
    {
        autoHide = Taskbars.AutoHide();
        List<IntPtr> bars = Taskbars.Find();
        foreach (IntPtr old in new List<IntPtr>(extensions.Keys))
            if (!bars.Contains(old)) { extensions[old].Dispose(); extensions.Remove(old); }
        foreach (IntPtr bar in bars)
            if (!extensions.ContainsKey(bar)) extensions.Add(bar, new Extension(bar));
    }

    void SetEnabled(bool on)
    {
        enabledItem.Checked = on;
        CheckAll();
    }

    static string OwnCommand() { return "\"" + Application.ExecutablePath + "\""; }

    static string StartupCommand()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
            return key == null ? null : key.GetValue(RunName) as string;
    }

    static void ToggleStartup()
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (StartupCommand() == OwnCommand()) key.DeleteValue(RunName, false);
            else key.SetValue(RunName, OwnCommand());
        }
    }

    static Bitmap DrawIcon()
    {
        var image = new Bitmap(32, 32);
        using (Graphics g = Graphics.FromImage(image))
        using (var window = new SolidBrush(Color.FromArgb(76, 160, 255)))
        using (var bar = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
        {
            g.FillRectangle(window, 2, 3, 28, 26);
            g.FillRectangle(bar, 6, 21, 20, 5);
        }
        return image;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_CLOSE) { Application.ExitThread(); return; }
        base.WndProc(ref m);
        if (m.Msg == WM_SETTINGCHANGE || m.Msg == WM_DISPLAYCHANGE || m.Msg == (int)taskbarCreated) MatchTaskbars();
    }

    public void Dispose()
    {
        checkTimer.Dispose();
        taskbarTimer.Dispose();
        foreach (IntPtr hook in hooks) Native.UnhookWinEvent(hook);
        foreach (Extension extension in extensions.Values) extension.Dispose();
        extensions.Clear();
        tray.Visible = false;
        tray.Dispose();
        Native.DestroyIcon(iconHandle);
        DestroyHandle();
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // "TaskbarUnderlap.exe --exit" closes the running copy.
        if (args.Length > 0 && args[0] == "--exit")
        {
            IntPtr running = Native.FindWindow(null, App.WindowTitle);
            if (running != IntPtr.Zero) Native.PostMessage(running, 0x10, IntPtr.Zero, IntPtr.Zero);
            return;
        }

        bool first;
        using (var mutex = new Mutex(true, "TaskbarUnderlap.SingleInstance", out first))
        {
            if (!first) return;
            Application.EnableVisualStyles();
            using (new App()) Application.Run();
            GC.KeepAlive(mutex);
        }
    }
}
