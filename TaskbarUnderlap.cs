// TaskbarUnderlap: makes apps look like they continue underneath a see-through Windows 11 taskbar.
//
// Browsers, and any app chosen from the tray menu, reach under the taskbar for real: a maximized
// window is made a window as big as the whole screen, and a snapped one that ends at the taskbar is
// made taller, so the page itself shows through the clear taskbar. Web pages scroll, so nothing stays
// stuck under the taskbar.
// Other apps keep their normal size and stop above the taskbar, so none of their buttons end up
// hidden behind it. Under the taskbar, this draws their bottom edge stretched down, so their colors
// carry on behind the clear taskbar. Over white apps the taskbar's white text would be unreadable,
// so the part under the taskbar is darkened there. Over the desktop, and while a full-screen video
// or game covers the taskbar, nothing is drawn.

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

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT { public int Length, Flags, ShowCmd; public POINT Min, Max; public RECT Normal; }

    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT place);
    [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT place);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hwnd, int show);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "IsWindowArranged")] static extern bool IsWindowArrangedApi(IntPtr hwnd);
    [DllImport("user32.dll")]
    public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref POINT at, ref SIZE size,
        IntPtr source, ref POINT from, int key, ref BLENDFUNCTION blend, int flags);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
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
    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // A window's visible frame, without the invisible resize border.
    public static RECT Frame(IntPtr hwnd)
    {
        RECT frame;
        if (DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out frame, Marshal.SizeOf(typeof(RECT))) != 0)
            GetWindowRect(hwnd, out frame);
        return frame;
    }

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
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(uint process);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetLastActivePopup(IntPtr hwnd);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    static extern int DwmGetWindowAttributeInt(IntPtr hwnd, int attribute, out int value, int size);

    // Hidden by Windows without being minimized: on another virtual desktop, for one.
    public static bool Cloaked(IntPtr hwnd)
    {
        int cloaked;
        return DwmGetWindowAttributeInt(hwnd, 14 /* DWMWA_CLOAKED */, out cloaked, 4) == 0 && cloaked != 0;
    }

    // Snapped into half, a third or a quarter of the screen. Windows 10 before 2019 cannot tell.
    static bool noArranged;
    public static bool IsArranged(IntPtr hwnd)
    {
        if (noArranged) return false;
        try { return IsWindowArrangedApi(hwnd); }
        catch (EntryPointNotFoundException) { noArranged = true; return false; }
    }
}

// The choices made in the Settings window, kept in the registry under HKCU\Software\TaskbarUnderlap.
static class Settings
{
    const string Key = @"Software\TaskbarUnderlap";

    public static bool On;               // the whole program
    public static bool PagesUnder;       // chosen apps (browsers) reach under the taskbar for real
    public static bool ContinueColors;   // other apps' colors carry on under the taskbar
    public static int Darken;            // percent: how much white apps and pages are darkened there
    public static bool GuideBar;         // a see-through bar behind the taskbar's icons
    public static int GuideColor;        // one of ColorNames
    public static int GuideOpacity;      // percent
    public static bool GuideRounded;     // the bar a little in from the edges, with round ends
    public static bool IconShadows;      // shadows behind the taskbar's icons and text
    public static int ShadowStrength;    // percent
    public static bool TopShadow;        // a shadow along the top of the taskbar, inside it
    public static bool LiftShadow;       // a shadow above the taskbar, over the app, as if the taskbar floated

    public static readonly string[] DarkenNames = { "Off", "Light", "Medium", "Strong" };
    public static readonly int[] DarkenLevels = { 0, 25, 50, 75 };
    public static readonly string[] ColorNames = { "Grey", "Dark", "Light", "Accent color" };

    public static int Version;       // goes up with every change, so what was drawn before can be redrawn
    public static Action Changed;    // told after a change, to show it at once

    static Settings() { Defaults(); }

    public static void Defaults()
    {
        On = PagesUnder = ContinueColors = true;
        Darken = 50;
        GuideBar = GuideRounded = false;
        GuideColor = 0;
        GuideOpacity = 40;
        IconShadows = TopShadow = LiftShadow = false;
        ShadowStrength = 60;
    }

    public static void Load()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Key))
        {
            if (key == null) return;
            On = Get(key, "On", On);
            PagesUnder = Get(key, "PagesUnder", PagesUnder);
            ContinueColors = Get(key, "ContinueColors", ContinueColors);
            Darken = Get(key, "Darken", Darken, 0, 100);
            GuideBar = Get(key, "GuideBar", GuideBar);
            GuideColor = Get(key, "GuideColor", GuideColor, 0, ColorNames.Length - 1);
            GuideOpacity = Get(key, "GuideOpacity", GuideOpacity, 5, 95);
            GuideRounded = Get(key, "GuideRounded", GuideRounded);
            IconShadows = Get(key, "IconShadows", IconShadows);
            ShadowStrength = Get(key, "ShadowStrength", ShadowStrength, 10, 100);
            TopShadow = Get(key, "TopShadow", TopShadow);
            LiftShadow = Get(key, "LiftShadow", LiftShadow);
        }
    }

    // Saves the settings and shows them at once.
    public static void Apply()
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Key))
        {
            Set(key, "On", On ? 1 : 0);
            Set(key, "PagesUnder", PagesUnder ? 1 : 0);
            Set(key, "ContinueColors", ContinueColors ? 1 : 0);
            Set(key, "Darken", Darken);
            Set(key, "GuideBar", GuideBar ? 1 : 0);
            Set(key, "GuideColor", GuideColor);
            Set(key, "GuideOpacity", GuideOpacity);
            Set(key, "GuideRounded", GuideRounded ? 1 : 0);
            Set(key, "IconShadows", IconShadows ? 1 : 0);
            Set(key, "ShadowStrength", ShadowStrength);
            Set(key, "TopShadow", TopShadow ? 1 : 0);
            Set(key, "LiftShadow", LiftShadow ? 1 : 0);
        }
        Touch();
        if (Changed != null) Changed();
    }

    // Windows' colors or theme changed: whatever uses them is drawn again.
    public static void Touch() { Version++; }

    static bool Get(RegistryKey key, string name, bool fallback)
    {
        object value = key.GetValue(name);
        return value is int ? (int)value != 0 : fallback;
    }

    static int Get(RegistryKey key, string name, int fallback, int min, int max)
    {
        object value = key.GetValue(name);
        return value is int ? Math.Max(min, Math.Min(max, (int)value)) : fallback;
    }

    static void Set(RegistryKey key, string name, int value) { key.SetValue(name, value, RegistryValueKind.DWord); }

    // Windows' light taskbar has dark icons and text, which get a light glow instead of a shadow.
    public static bool LightTaskbar()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
        {
            object value = key == null ? null : key.GetValue("SystemUsesLightTheme");
            return value is int && (int)value != 0;
        }
    }

    public static Color GuideRgb()
    {
        switch (GuideColor)
        {
            case 1: return Color.FromArgb(24, 24, 24);
            case 2: return Color.FromArgb(240, 240, 240);
            case 3: return Accent();
            default: return Color.FromArgb(128, 128, 128);
        }
    }

    // The accent color chosen in Windows' Personalization settings.
    static Color Accent()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
        {
            object value = key == null ? null : key.GetValue("AccentColor");
            if (value is int)
            {
                int c = (int)value;   // stored as 0xAABBGGRR
                return Color.FromArgb(c & 255, (c >> 8) & 255, (c >> 16) & 255);
            }
        }
        return Color.FromArgb(0, 120, 212);
    }
}

// Apps whose windows reach under the taskbar, so the real page shows through the clear taskbar
// instead of a drawn extension. Browsers by default: a web page scrolls, so nothing stays stuck under
// the taskbar. Other apps often keep buttons along their bottom edge (a chat box, a status bar), so
// they stop above the taskbar unless chosen from the tray menu.
//
// Windows holds a maximized window to the screen minus the taskbar, and getting around that stalls
// every program for up to a second each time. So a maximized window of such an app is made a normal
// window as big as the whole screen instead ("full size"), with square corners and no border, so it
// looks maximized. A browser draws a normal window a little differently at the top: a 1-pixel line
// along it, which goes just past the screen's top edge here, and below that a thin resize edge where a
// maximized window has the small gap above its tabs. That edge stays, so the tabs sit where they do on
// a maximized window, with an invisible strip over it that makes it act as a maximized window's title
// bar instead of resizing the window (see TopStrip). The thin resize edge along its left side goes just
// past the screen's edge, so the left edge is the page. Its restore size is kept here, and it behaves
// as a maximized window would:
//  - its maximize button, or a double-click on its title bar, gives it its restore size back;
//  - Win+Down restores it; Win+Up leaves it full size;
//  - dragged by its title bar, it is full size while dragged, and takes its restore size where it is
//    let go. So does a new window dragged out of it by a tab.
// A browser window opening at that full size (opened again as it was closed, or a new window opened
// from a full-size one) is made full size as well. Snapped windows that end at the taskbar are made
// taller instead. When this program exits or is turned off, or the app is taken off the list, full-size
// windows are maximized again, with their restore size, and snapped ones get their own size back.
static class Underneath
{
    const string Key = @"Software\TaskbarUnderlap\UnderTaskbar";
    const string SizesKey = @"Software\TaskbarUnderlap\RestoreSizes";
    const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200, SWP_ASYNCWINDOWPOS = 0x4000;
    const uint Resize = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
    const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    const int SW_SHOWNORMAL = 1, SW_SHOWMAXIMIZED = 3, SW_SHOWNOACTIVATE = 4, SW_SHOWMINNOACTIVE = 7, SW_SHOWNA = 8;
    const int WPF_RESTORETOMAXIMIZED = 2;
    const int WS_CHILD = 0x40000000, WS_THICKFRAME = 0x40000, WS_EX_TOOLWINDOW = 0x80;
    const int Settle = 300;   // ms at most that a window made bigger here may take to draw its new part
    const int MaxEdge = 40;   // rows or columns at most that a window's own resize edge inside it is taken to be
    const int TopLine = 1;    // rows along a browser's top put above the screen: the line it draws along a normal window's top
    static readonly HashSet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe", "arc.exe", "zen.exe",
        "librewolf.exe", "waterfox.exe", "floorp.exe", "chromium.exe", "thorium.exe", "iexplore.exe", "comet.exe"
    };

    // A window this made full size, or a snapped one made taller.
    sealed class Made
    {
        public bool Full;            // made full size; otherwise snapped and made taller
        public bool Holding;         // still as made here: not moved, resized or put in full screen since
        public Native.RECT Rect;     // its window rectangle as made here
        public Native.RECT Normal;   // full size: the size it is restored to
        public int Grow;             // snapped: how much taller it was made
        public int Since;            // when it was last made so
        public TopStrip Strip;       // full size: the invisible strip over its top resize edge
        public int WinDown;          // when Win+Down started to minimize it; 0 if not
        public Native.RECT Seen;     // its rectangle when last looked at
        public int Tries, TriesSince, RestSince;
        public bool Resting;
    }
    static readonly Dictionary<IntPtr, Made> made = new Dictionary<IntPtr, Made>();
    static readonly Dictionary<uint, IntPtr> watching = new Dictionary<uint, IntPtr>();   // process id, size hook
    static readonly HashSet<uint> found = new HashSet<uint>();
    static readonly Native.WinEventProc onMove = OnMove;
    static readonly Native.EnumProc scanOne = ScanOne;
    static readonly Dictionary<uint, string> paths = new Dictionary<uint, string>();
    static readonly Dictionary<string, int[]> borders = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, int[]> edges = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> sizes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static Dictionary<string, bool> chosen;   // the user's own choices, by program file name
    static bool changing;                     // a window is being changed here just now
    static IntPtr moving;                     // the window being dragged, if any
    static int movingSince;

    public static bool On = true;   // false when turned off, or when the taskbar hides itself
    public static int LastChange;   // when a window was last changed here
    public static Action Changed;   // told when a window was changed here, so the picture keeps up

    static void Done()
    {
        LastChange = Environment.TickCount;
        if (Changed != null) Changed();
    }

    public static string PathOf(IntPtr hwnd)
    {
        uint id;
        Native.GetWindowThreadProcessId(hwnd, out id);
        string path;
        if (paths.TryGetValue(id, out path)) return path;
        path = "";
        IntPtr process = Native.OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, id);
        if (process != IntPtr.Zero)
        {
            var name = new StringBuilder(1024);
            int size = name.Capacity;
            if (Native.QueryFullProcessImageName(process, 0, name, ref size)) path = name.ToString();
            Native.CloseHandle(process);
        }
        if (paths.Count > 256) paths.Clear();
        paths[id] = path;
        return path;
    }

    public static string ProgramOf(IntPtr hwnd)
    {
        string path = PathOf(hwnd);
        return path.Length == 0 ? "" : System.IO.Path.GetFileName(path).ToLowerInvariant();
    }

    public static bool Wants(string program)
    {
        if (program.Length == 0) return false;
        Load();
        bool on;
        return chosen.TryGetValue(program, out on) ? on : Browsers.Contains(program);
    }

    public static void Choose(string program, bool on)
    {
        Load();
        chosen[program] = on;
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Key)) key.SetValue(program, on ? 1 : 0, RegistryValueKind.DWord);
        if (on) Scan(); else Release(w => ProgramOf(w) == program);
    }

    public static List<string> Chosen() { Load(); return new List<string>(chosen.Keys); }

    static void Load()
    {
        if (chosen != null) return;
        chosen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Key))
        {
            if (key == null) return;
            foreach (string name in key.GetValueNames())
            {
                object value = key.GetValue(name);
                if (value is int) chosen[name.ToLowerInvariant()] = (int)value != 0;
            }
        }
    }

    // Looks at one top-level window that moved, changed state or came to the front, and makes it full
    // size, notices it was moved or maximized since, or takes it as full size.
    public static void Look(IntPtr hwnd)
    {
        if (!On || changing || hwnd == IntPtr.Zero) return;
        Made m;
        made.TryGetValue(hwnd, out m);
        if (Native.IsIconic(hwnd))
        {
            if (m != null) HideStrip(m);
            // Win+Down: a maximized window would be restored, not minimized.
            if (m != null && m.Full && m.Holding && m.WinDown != 0 && unchecked(Environment.TickCount - m.WinDown) < 1500)
            {
                m.WinDown = 0;
                RestoreDown(hwnd, m, SW_SHOWNORMAL);
            }
            return;
        }
        bool zoomed = Native.IsZoomed(hwnd);
        if (m != null && m.Holding)
        {
            if (m.Full && zoomed)
            {
                // Its maximize button, or a double-click on its title bar: what restore does on a
                // maximized window. Win+Up keeps it full size.
                if (WinKey()) MakeFull(hwnd, m); else RestoreDown(hwnd, m, SW_SHOWNOACTIVATE);
                return;
            }
            Native.RECT r;
            if (!Native.GetWindowRect(hwnd, out r)) return;
            if (Same(r, m.Rect)) { KeepStrip(hwnd, m); return; }
            m.Holding = false;   // moved, resized, snapped, or put in full screen by the app
            HideStrip(m);
            if (m.Full) Square(hwnd, false);
        }
        if (Dragged(hwnd) || !Candidate(hwnd)) return;
        Watch(hwnd);
        Native.MONITORINFO screen;
        if (!BottomTaskbar(hwnd, out screen)) return;
        int dx, dy;
        if (zoomed) MakeFull(hwnd, m);
        else if (Native.IsArranged(hwnd)) MakeTaller(hwnd, m, screen);
        else if (FullSized(hwnd, screen, out dx, out dy) && dx >= -MaxEdge && dy >= -MaxEdge && dx <= 48 && dy <= 48) Adopt(hwnd, m, screen);
    }

    // A visible, resizable top-level window of an app chosen to reach under the taskbar.
    static bool Candidate(IntPtr hwnd)
    {
        if ((Native.GetWindowLong(hwnd, -16 /* GWL_STYLE */) & (WS_CHILD | WS_THICKFRAME)) != WS_THICKFRAME) return false;
        if ((Native.GetWindowLong(hwnd, -20 /* GWL_EXSTYLE */) & WS_EX_TOOLWINDOW) != 0) return false;
        if (!Native.IsWindowVisible(hwnd) || !Wants(ProgramOf(hwnd)) || !Allowed(hwnd)) return false;
        return !Native.IsHungAppWindow(hwnd);
    }

    static bool Allowed(IntPtr hwnd) { return true; }

    // The window's screen, if its taskbar is along the bottom. There, the coordinates Windows uses for a
    // window's restore size are the same as screen coordinates.
    static bool BottomTaskbar(IntPtr hwnd, out Native.MONITORINFO screen)
    {
        screen = new Native.MONITORINFO();
        screen.Size = Marshal.SizeOf(typeof(Native.MONITORINFO));
        if (!Native.GetMonitorInfo(Native.MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */), ref screen)) return false;
        Native.RECT all = screen.Monitor, work = screen.Work;
        return work.L == all.L && work.T == all.T && work.R == all.R && work.B < all.B;
    }

    // A maximized window: made a normal window whose visible frame is the whole screen.
    static void MakeFull(IntPtr hwnd, Made m)
    {
        int now = Environment.TickCount;
        if (m == null) m = Add(hwnd);
        if (Tired(m, now)) return;
        Native.MONITORINFO screen;
        if (!BottomTaskbar(hwnd, out screen)) return;
        Native.WINDOWPLACEMENT place = Placement(hwnd);
        // The size it goes back to: the one Windows kept, unless that is full size from before.
        if (!Big(place.Normal, screen)) { m.Normal = place.Normal; Remember(hwnd, place.Normal); }
        else if (!m.Full || Empty(m.Normal)) m.Normal = RestoreSize(hwnd, screen);
        m.Full = true;

        changing = true;
        try
        {
            // Restored straight to full size, so its restore size never shows on the way.
            place.Flags = 0;
            place.ShowCmd = SW_SHOWNOACTIVATE;
            place.Normal = Cover(hwnd, screen);
            Native.SetWindowPlacement(hwnd, ref place);
            if (Native.IsZoomed(hwnd)) return;   // not taken: tried again next time
            Fit(hwnd, screen);
            Square(hwnd, true);
            Native.GetWindowRect(hwnd, out m.Rect);
            m.Holding = true;
            m.Since = now;
        }
        finally { changing = false; }
        ShowStrip(hwnd, m, screen);
        Done();
    }

    // A normal window already the size of the screen, give or take a little: a browser opened again at
    // the size it was closed at, a new window opened from a full-size one, or one back from full screen.
    static void Adopt(IntPtr hwnd, Made m, Native.MONITORINFO screen)
    {
        int now = Environment.TickCount;
        if (m == null) m = Add(hwnd);
        if (Tired(m, now)) return;
        if (!m.Full || Empty(m.Normal)) m.Normal = RestoreSize(hwnd, screen);
        m.Full = true;
        changing = true;
        try
        {
            Fit(hwnd, screen);
            Square(hwnd, true);
            Native.GetWindowRect(hwnd, out m.Rect);
            m.Holding = true;
            m.Since = now;
        }
        finally { changing = false; }
        ShowStrip(hwnd, m, screen);
        Done();
    }

    // A snapped window ending at the taskbar: made taller by the taskbar's height. Its 1-pixel outline
    // goes just past the screen's edge, so no line shows there.
    static void MakeTaller(IntPtr hwnd, Made m, Native.MONITORINFO screen)
    {
        Native.RECT frame = Native.Frame(hwnd), r;
        if (frame.B != screen.Work.B || !Native.GetWindowRect(hwnd, out r)) return;
        int now = Environment.TickCount;
        if (m == null) m = Add(hwnd);
        if (Tired(m, now)) return;
        int grow = screen.Monitor.B + 1 - frame.B;
        changing = true;
        try { Native.SetWindowPos(hwnd, IntPtr.Zero, r.L, r.T, r.R - r.L, r.B - r.T + grow, Resize); }
        finally { changing = false; }
        m.Full = false;
        m.Grow = grow;
        Native.GetWindowRect(hwnd, out m.Rect);
        m.Holding = true;
        m.Since = now;
        Done();
    }

    // Gives a full-size window its restore size back.
    static void RestoreDown(IntPtr hwnd, Made m, int show)
    {
        Native.WINDOWPLACEMENT place = Placement(hwnd);
        place.Flags = 0;
        place.ShowCmd = show;
        if (!Empty(m.Normal)) place.Normal = m.Normal;
        changing = true;
        try
        {
            Native.SetWindowPlacement(hwnd, ref place);
            Square(hwnd, false);
        }
        finally { changing = false; }
        m.Holding = false;
        HideStrip(m);
        Done();
    }

    // Win+Down starting to minimize a full-size window: it is restored instead once minimized (see Look).
    public static void Minimizing(IntPtr hwnd)
    {
        Made m;
        if (!On || !made.TryGetValue(hwnd, out m) || !m.Full || !m.Holding || !WinKey()) return;
        m.WinDown = Environment.TickCount | 1;
        if (Native.IsIconic(hwnd)) Look(hwnd);   // already minimized: its size change may have come first
    }

    public static void MoveStarted(IntPtr hwnd)
    {
        moving = hwnd;
        movingSince = Environment.TickCount;
        Made m;
        if (made.TryGetValue(hwnd, out m) && m.Strip != null) m.Strip.MoveStarted();
    }

    // True while the window is being dragged or resized by its edges.
    public static bool Moving(IntPtr hwnd) { return Dragged(hwnd); }

    // Left alone while being dragged. A missed end of a drag is not waited for forever.
    static bool Dragged(IntPtr hwnd) { return hwnd == moving && unchecked(Environment.TickCount - movingSince) < 60000; }

    // Let go after dragging. A full-size window dragged by its title bar, or a new window dragged out of
    // one by a tab, takes its restore size where it was let go, as a dragged maximized window does
    // (that one at once). Moved only a few pixels, it goes back to full size.
    public static void MoveEnded(IntPtr hwnd)
    {
        moving = IntPtr.Zero;
        if (!On || changing || hwnd == IntPtr.Zero) return;
        Native.MONITORINFO screen;
        int dx, dy;
        if (Native.IsZoomed(hwnd) || Native.IsIconic(hwnd) || Native.IsArranged(hwnd) || !Candidate(hwnd)
            || !BottomTaskbar(hwnd, out screen) || !FullSized(hwnd, screen, out dx, out dy)) { Look(hwnd); return; }
        Made m;
        made.TryGetValue(hwnd, out m);
        int[] e = EdgesOf(hwnd);
        if (Math.Abs(dx + e[0]) <= 8 && Math.Abs(dy + Lift(e)) <= 8) { Adopt(hwnd, m, screen); return; }

        Native.RECT normal = m != null && m.Full && !Empty(m.Normal) ? m.Normal : RestoreSize(hwnd, screen);
        Native.RECT r;
        Native.POINT at;
        if (!Native.GetWindowRect(hwnd, out r) || !Native.GetCursorPos(out at)) return;
        int width = normal.R - normal.L, height = normal.B - normal.T;
        // The point held stays at the same place across the window.
        int left = at.X - (int)((long)(at.X - r.L) * width / Math.Max(1, r.R - r.L));
        left = Math.Max(screen.Work.L + 120 - width, Math.Min(left, screen.Work.R - 120));
        int top = Math.Max(screen.Work.T, Math.Min(r.T, screen.Work.B - 120));
        changing = true;
        try
        {
            Native.SetWindowPos(hwnd, IntPtr.Zero, left, top, width, height, Resize);
            Square(hwnd, false);
        }
        finally { changing = false; }
        if (m != null) { m.Holding = false; HideStrip(m); }
        Done();
    }

    // True if the window's visible frame is the size of the screen, or a little bigger for its own
    // resize edges past the screen's edges (see Fit). It must have an invisible resize border, so a
    // full-screen video or game is not taken for one.
    static bool FullSized(IntPtr hwnd, Native.MONITORINFO screen, out int dx, out int dy)
    {
        Native.RECT frame = Native.Frame(hwnd), r;
        dx = frame.L - screen.Monitor.L;
        dy = frame.T - screen.Monitor.T;
        if (!Native.GetWindowRect(hwnd, out r) || r.L >= frame.L) return false;
        int wider = frame.R - frame.L - (screen.Monitor.R - screen.Monitor.L);
        int taller = frame.B - frame.T - (screen.Monitor.B - screen.Monitor.T);
        return wider >= -2 && wider <= 2 * MaxEdge + 2 && taller >= -2 && taller <= MaxEdge + 2;
    }

    // The window rectangle whose visible frame is the whole screen, from the program's resize borders,
    // with its own resize edges along its sides and its top line just past the screen's edges (see Fit).
    static Native.RECT Cover(IntPtr hwnd, Native.MONITORINFO screen)
    {
        int[] b;
        if (!borders.TryGetValue(ProgramOf(hwnd), out b))
        {
            // Not known yet: its side borders as they are now, and none at the top, as browsers have.
            Native.RECT r, frame = Native.Frame(hwnd);
            Native.GetWindowRect(hwnd, out r);
            int side = Math.Max(0, frame.L - r.L);
            b = new[] { side, 0, side, side };
        }
        Native.RECT all = screen.Monitor;
        int[] e = EdgesOf(hwnd);
        return new Native.RECT { L = all.L - b[0] - e[0], T = all.T - b[1] - Lift(e), R = all.R + b[2] + e[2], B = all.B + b[3] };
    }

    // Puts a normal window exactly where its visible frame is the whole screen, and notes its borders.
    // The resize edges a browser keeps inside its window along its sides go just past the screen's
    // edges, so the left edge is the page, as on a maximized window, instead of resizing it. At the top
    // only the 1-pixel line it draws there goes past the screen's edge: the resize edge below it shows as
    // the gap above its tabs a maximized window has, and the strip over it keeps it from resizing.
    static void Fit(IntPtr hwnd, Native.MONITORINFO screen)
    {
        Native.RECT r, frame = Native.Frame(hwnd);
        if (!Native.GetWindowRect(hwnd, out r)) return;
        int[] b = { frame.L - r.L, frame.T - r.T, r.R - frame.R, r.B - frame.B };
        if (b[0] >= 0 && b[1] >= 0 && b[2] >= 0 && b[3] >= 0) borders[ProgramOf(hwnd)] = b;
        int[] e = InnerEdges(hwnd, frame);
        if (e != null) edges[ProgramOf(hwnd)] = e; else e = EdgesOf(hwnd);   // no answer: as last time
        Native.RECT all = screen.Monitor;
        var want = new Native.RECT { L = all.L - e[0], T = all.T - Lift(e), R = all.R + e[2], B = all.B };
        if (Same(frame, want)) return;
        Native.SetWindowPos(hwnd, IntPtr.Zero, want.L - b[0], want.T - b[1],
            want.R - want.L + b[0] + b[2], want.B - want.T + b[1] + b[3], Resize);
    }

    // How far a normal window's own resize edges reach inside its visible frame, along its left side,
    // top and right side: browsers draw their own title bar and keep thin edges there for resizing
    // (Chrome at 125% scaling: 8 rows along the top, 1 column along the left). The window is asked
    // what is at each point, from the middle of each side inwards; null if it doesn't answer in time.
    static int[] InnerEdges(IntPtr hwnd, Native.RECT frame)
    {
        const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
        int x = (frame.L + frame.R) / 2, y = (frame.T + frame.B) / 2;
        int left = Band(hwnd, frame.L, y, 1, 0, HTLEFT, HTTOPLEFT, HTBOTTOMLEFT);
        int top = left < 0 ? -1 : Band(hwnd, x, frame.T, 0, 1, HTTOP, HTTOPLEFT, HTTOPRIGHT);
        int right = top < 0 ? -1 : Band(hwnd, frame.R - 1, y, -1, 0, HTRIGHT, HTTOPRIGHT, HTBOTTOMRIGHT);
        return right < 0 ? null : new[] { left, top, right };
    }

    // How many points in a row, from (x, y) a step (dx, dy) at a time, the window says are one of the
    // given resize edges; 0 if it says so all the way (not a thin edge, so nothing is hidden); -1 if it
    // doesn't answer in time.
    static int Band(IntPtr hwnd, int x, int y, int dx, int dy, int a, int b, int c)
    {
        const uint WM_NCHITTEST = 0x84, SMTO_ABORTIFHUNG = 0x2;
        for (int i = 0; i < MaxEdge; i++, x += dx, y += dy)
        {
            IntPtr hit;
            if (Native.SendMessageTimeout(hwnd, WM_NCHITTEST, IntPtr.Zero, (IntPtr)((y << 16) | (x & 0xFFFF)), SMTO_ABORTIFHUNG, 100, out hit) == IntPtr.Zero)
                return -1;
            int what = hit.ToInt32();
            if (what != a && what != b && what != c) return i;
        }
        return 0;
    }

    // The rows of the window's top put above the screen: its 1-pixel top line, if it has a resize edge
    // along its top (see Fit).
    static int Lift(int[] e) { return Math.Min(e[1], TopLine); }

    // The invisible strip over a full-size window's top resize edge (see TopStrip): measured whenever the
    // window is made full size, and shown while the window stays as made here.
    static void ShowStrip(IntPtr hwnd, Made m, Native.MONITORINFO screen)
    {
        int[] e = EdgesOf(hwnd);
        int rows = e[1] - Lift(e);
        if (!m.Holding || rows <= 0) { DropStrip(m); return; }
        var area = new Native.RECT { L = screen.Monitor.L, T = screen.Monitor.T, R = screen.Monitor.R, B = screen.Monitor.T + rows };
        if (m.Strip == null) m.Strip = new TopStrip(hwnd);
        m.Strip.Measure(area);
        KeepStrip(hwnd, m);
    }

    // Shows a full-size window's strip just above it while the window is on the screen as made here;
    // hides it otherwise.
    static void KeepStrip(IntPtr hwnd, Made m)
    {
        if (m.Strip == null) return;
        Native.RECT r;
        if (On && m.Full && m.Holding && Native.IsWindowVisible(hwnd) && !Native.IsIconic(hwnd) && !Native.Cloaked(hwnd)
            && Native.GetWindowRect(hwnd, out r) && Same(r, m.Rect))
            m.Strip.Keep();
        else m.Strip.Hide();
    }

    // Keeps every strip just above its window: after switching windows, a window put in front of
    // another, or a move to another virtual desktop.
    public static void KeepStrips()
    {
        foreach (KeyValuePair<IntPtr, Made> pair in made) KeepStrip(pair.Key, pair.Value);
    }

    static void HideStrip(Made m) { if (m.Strip != null) m.Strip.Hide(); }

    static void DropStrip(Made m)
    {
        if (m.Strip == null) return;
        m.Strip.Dispose();
        m.Strip = null;
    }

    // A double-click on the gap above a full-size window's tabs, or its maximize button there: what that
    // does on a maximized window.
    public static void RestoreFromStrip(IntPtr hwnd)
    {
        Made m;
        if (!On || changing || !made.TryGetValue(hwnd, out m) || !m.Full || !m.Holding) return;
        RestoreDown(hwnd, m, SW_SHOWNORMAL);
    }

    // The program's resize edges inside its window, as last asked: left, top, right.
    static int[] EdgesOf(IntPtr hwnd)
    {
        int[] e;
        return edges.TryGetValue(ProgramOf(hwnd), out e) ? e : new[] { 0, 0, 0 };
    }

    // Square corners and no outline, as on a maximized window; or back to how Windows draws it.
    static void Square(IntPtr hwnd, bool on)
    {
        int corners = on ? 1 /* DWMWCP_DONOTROUND */ : 0 /* DWMWCP_DEFAULT */;
        int border = on ? unchecked((int)0xFFFFFFFE) /* DWMWA_COLOR_NONE */ : unchecked((int)0xFFFFFFFF) /* DWMWA_COLOR_DEFAULT */;
        Native.DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref corners, 4);
        Native.DwmSetWindowAttribute(hwnd, 34 /* DWMWA_BORDER_COLOR */, ref border, 4);
    }

    // A restore size at least as big as the screen: one this program made, not one to go back to.
    static bool Big(Native.RECT r, Native.MONITORINFO screen)
    {
        return r.R - r.L >= screen.Monitor.R - screen.Monitor.L && r.B - r.T >= screen.Monitor.B - screen.Monitor.T;
    }

    static bool Empty(Native.RECT r) { return r.R <= r.L || r.B <= r.T; }

    // The program's last restore size, kept between runs for windows that open at full size; or else
    // three quarters of the screen, in the middle.
    static Native.RECT RestoreSize(IntPtr hwnd, Native.MONITORINFO screen)
    {
        Native.RECT work = screen.Work;
        string text = Remembered(ProgramOf(hwnd));
        if (text != null)
        {
            string[] parts = text.Split(',');
            int l, t, r, b;
            if (parts.Length == 4 && int.TryParse(parts[0], out l) && int.TryParse(parts[1], out t)
                && int.TryParse(parts[2], out r) && int.TryParse(parts[3], out b)
                && r - l >= 200 && b - t >= 150 && l >= work.L - 60 && t >= work.T && r <= work.R + 60 && b <= work.B + 60)
                return new Native.RECT { L = l, T = t, R = r, B = b };
        }
        int width = (work.R - work.L) * 3 / 4, height = (work.B - work.T) * 3 / 4;
        int x = work.L + (work.R - work.L - width) / 2, y = work.T + (work.B - work.T - height) / 2;
        return new Native.RECT { L = x, T = y, R = x + width, B = y + height };
    }

    static string Remembered(string program)
    {
        string text;
        if (sizes.TryGetValue(program, out text)) return text;
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SizesKey))
            text = key == null ? null : key.GetValue(program) as string;
        sizes[program] = text;
        return text;
    }

    static void Remember(IntPtr hwnd, Native.RECT r)
    {
        string program = ProgramOf(hwnd), text = r.L + "," + r.T + "," + r.R + "," + r.B;
        if (program.Length == 0 || Remembered(program) == text) return;
        sizes[program] = text;
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SizesKey)) key.SetValue(program, text);
    }

    static Native.WINDOWPLACEMENT Placement(IntPtr hwnd)
    {
        var place = new Native.WINDOWPLACEMENT();
        place.Length = Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT));
        Native.GetWindowPlacement(hwnd, ref place);
        return place;
    }

    static bool WinKey() { return ((Native.GetAsyncKeyState(0x5B) | Native.GetAsyncKeyState(0x5C)) & 0x8000) != 0; }

    static Made Add(IntPtr hwnd)
    {
        if (made.Count > 64) Forget();
        var m = new Made();
        made[hwnd] = m;
        return m;
    }

    // An app that put its own size straight back every time would be fought over forever: after many
    // tries in a short time, it is left alone for a while.
    static bool Tired(Made m, int now)
    {
        if (m.Resting)
        {
            if (unchecked(now - m.RestSince) < 30000) return true;
            m.Resting = false;
        }
        if (unchecked(now - m.TriesSince) > 2000) { m.TriesSince = now; m.Tries = 0; }
        if (++m.Tries <= 8) return false;
        m.Resting = true;
        m.RestSince = now;
        return true;
    }

    // Size and state changes are followed for the programs with a window that can be made full size.
    static void OnMove(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || child != 0 || hwnd == IntPtr.Zero) return;   // OBJID_WINDOW, CHILDID_SELF
        if ((Native.GetWindowLong(hwnd, -16 /* GWL_STYLE */) & WS_CHILD) != 0) return;
        Look(hwnd);
    }

    static void Watch(IntPtr hwnd)
    {
        uint process;
        Native.GetWindowThreadProcessId(hwnd, out process);
        if (process == 0 || watching.ContainsKey(process)) return;
        IntPtr hook = Native.SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, onMove, process, 0, 0);
        if (hook != IntPtr.Zero) watching[process] = hook;
    }

    // Every few seconds: finds the windows of chosen apps, so one maximized behind other windows is made
    // full size before it comes to the front, and stops following programs with none left. A program
    // with a window in full screen (no resize border then) is still followed, to see it come back.
    public static void Scan()
    {
        Forget();
        found.Clear();
        if (On)
        {
            Native.EnumWindows(scanOne, IntPtr.Zero);
            foreach (IntPtr hwnd in made.Keys)
            {
                uint process;
                Native.GetWindowThreadProcessId(hwnd, out process);
                found.Add(process);
            }
        }
        foreach (uint process in new List<uint>(watching.Keys))
        {
            if (found.Contains(process)) continue;
            Native.UnhookWinEvent(watching[process]);
            watching.Remove(process);
        }
    }

    static bool ScanOne(IntPtr hwnd, IntPtr unused)
    {
        if (!Native.IsWindowVisible(hwnd) || (Native.GetWindowLong(hwnd, -16 /* GWL_STYLE */) & WS_CHILD) != 0) return true;
        if (!Wants(ProgramOf(hwnd))) return true;
        uint process;
        Native.GetWindowThreadProcessId(hwnd, out process);
        found.Add(process);
        if (Candidate(hwnd)) Look(hwnd);
        return true;
    }

    // True when a window this changed has moved or changed size since last asked: it is then looked at
    // again straight away.
    public static bool Moved()
    {
        bool moved = false;
        foreach (KeyValuePair<IntPtr, Made> pair in made)
        {
            Native.RECT r;
            if (!Native.GetWindowRect(pair.Key, out r) || Same(r, pair.Value.Seen)) continue;
            pair.Value.Seen = r;
            moved = true;
        }
        return moved;
    }

    // True for a window this made full size or taller, still as made: not a full-screen video, for one.
    public static bool Reaches(IntPtr hwnd)
    {
        Made m;
        Native.RECT r;
        return made.TryGetValue(hwnd, out m) && m.Holding && Native.GetWindowRect(hwnd, out r) && Same(r, m.Rect);
    }

    // True after a window was made bigger here until it has drawn itself at its new size, which shows
    // as a change just above the taskbar (seen: when the last change there was seen), or for a moment
    // at most. Until then the picture under the taskbar stays as it was, so no undrawn black shows.
    // A window maximized by hand is made full size before it draws anything, so this is short.
    public static bool Settling(IntPtr hwnd, int seen)
    {
        Made m;
        return made.TryGetValue(hwnd, out m) && m.Holding && unchecked(seen - m.Since) <= 0
            && unchecked(Environment.TickCount - m.Since) < Settle;
    }

    public static void ReleaseAll() { Release(w => true); }

    // Full-size windows are maximized again, with their restore size; snapped ones get their own size
    // back. Each window maximizes itself, so none comes in front of the window in use.
    static void Release(Func<IntPtr, bool> which)
    {
        var maximizing = new List<KeyValuePair<IntPtr, Made>>();
        bool any = false;
        foreach (KeyValuePair<IntPtr, Made> pair in new List<KeyValuePair<IntPtr, Made>>(made))
        {
            if (!which(pair.Key)) continue;
            made.Remove(pair.Key);
            DropStrip(pair.Value);
            any = true;
            IntPtr hwnd = pair.Key;
            Made m = pair.Value;
            if (!m.Holding || !Native.IsWindow(hwnd)) continue;
            Native.RECT r;
            if (!m.Full)
            {
                if (Native.GetWindowRect(hwnd, out r) && Same(r, m.Rect))
                    Native.SetWindowPos(hwnd, IntPtr.Zero, r.L, r.T, r.R - r.L, r.B - r.T - m.Grow, Resize | SWP_ASYNCWINDOWPOS);
                continue;
            }
            Square(hwnd, false);
            if (Native.IsIconic(hwnd))
            {
                // Minimized: it opens maximized.
                Native.WINDOWPLACEMENT place = Placement(hwnd);
                place.Flags = WPF_RESTORETOMAXIMIZED;
                place.ShowCmd = SW_SHOWMINNOACTIVE;
                if (!Empty(m.Normal)) place.Normal = m.Normal;
                Native.SetWindowPlacement(hwnd, ref place);
                continue;
            }
            if (!Native.GetWindowRect(hwnd, out r) || !Same(r, m.Rect)) continue;
            Native.ShowWindowAsync(hwnd, SW_SHOWMAXIMIZED);
            maximizing.Add(pair);
        }
        // Then their restore size, once they are maximized.
        int until = Environment.TickCount + 1000;
        while (maximizing.Count > 0 && unchecked(until - Environment.TickCount) > 0)
        {
            for (int i = maximizing.Count - 1; i >= 0; i--)
            {
                IntPtr hwnd = maximizing[i].Key;
                if (Native.IsWindow(hwnd) && !Native.IsZoomed(hwnd)) continue;
                Native.WINDOWPLACEMENT place = Placement(hwnd);
                place.Flags = 0;
                place.ShowCmd = SW_SHOWNA;
                if (!Empty(maximizing[i].Value.Normal)) place.Normal = maximizing[i].Value.Normal;
                if (Native.IsWindow(hwnd)) Native.SetWindowPlacement(hwnd, ref place);
                maximizing.RemoveAt(i);
            }
            if (maximizing.Count > 0) Thread.Sleep(15);
        }
        if (any) Done();
        if (!On) Scan();   // stops following every program
    }

    // Drops closed windows.
    static void Forget()
    {
        foreach (IntPtr hwnd in new List<IntPtr>(made.Keys))
            if (!Native.IsWindow(hwnd)) { DropStrip(made[hwnd]); made.Remove(hwnd); }
    }

    static bool Same(Native.RECT a, Native.RECT b) { return a.L == b.L && a.T == b.T && a.R == b.R && a.B == b.B; }
}

// An invisible window over the thin resize edge a full-size browser window keeps along its top, which
// shows as the small gap above its tabs (see Underneath). Over it, the gap acts as a maximized window's
// title bar: the normal pointer, a drag moves the window (which then takes its restore size where it is
// let go), a double-click gives it its restore size back, and a right-click opens its window menu. Over
// its minimize, maximize and close buttons, which reach the top of the screen on a maximized window, it
// acts as those buttons. It catches the mouse only where the window would resize (drawn at 1/255 there,
// which shows no difference, and fully see-through elsewhere), and stays just above its window, so any
// window in front of the browser is in front of it too.
sealed class TopStrip : NativeWindow, IDisposable
{
    const int WS_POPUP = unchecked((int)0x80000000), WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80;
    const int WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
    const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    const uint SWP_HIDEWINDOW = 0x80, SWP_NOOWNERZORDER = 0x200, GW_HWNDPREV = 3;
    const int WM_SETCURSOR = 0x20, WM_MOUSEACTIVATE = 0x21, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201;
    const int WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205, WM_CAPTURECHANGED = 0x215, MA_NOACTIVATE = 3;
    const uint WM_SYSCOMMAND = 0x112, WM_CANCELMODE = 0x1F;
    const uint WM_SYSMENU = 0x313;   // opens a window's menu at a point, as Shift+right-click on its taskbar button does
    const int SC_DRAGMOVE = 0xF012;  // a move by the title bar, following the mouse
    const int SC_MINIMIZE = 0xF020, SC_CLOSE = 0xF060, HTMINBUTTON = 8, HTMAXBUTTON = 9, HTCLOSE = 20;

    public readonly IntPtr Window;   // the browser window it is over
    Native.RECT area;                // where it is on the screen: across the screen, over the window's top resize edge
    int[] from, to;                  // per row: the columns where the window would resize, which it catches
    bool measured, shown;
    int measuredAt;                  // when last measured, so one that did not answer is not asked again at once
    bool pressing;                   // pressed on it as on a title bar: moving the mouse moves the window
    Point pressAt;
    int pressButton;                 // pressed above one of the window's own buttons: which one
    int lastPress;                   // when it was pressed before, for a double-click
    Point lastPressAt;
    readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();   // see Watch
    int watchSince, upSince;
    bool moveStarted, letGoSent, calledOff;
    uint sharedWith;                 // the browser's thread, while this one shares its input state with it (see Share)
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr process);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);

    public TopStrip(IntPtr window)
    {
        Window = window;
        CreateHandle(new CreateParams { Caption = "", Style = WS_POPUP, ExStyle = WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE });
        watch.Interval = 30;
        watch.Tick += delegate { Watch(); };
    }

    // Finds, row by row, where the window says the strip's area would resize it, and draws the strip to
    // catch the mouse there. Not shown if the window doesn't answer in time (asked again soon after), or
    // nothing there resizes it.
    public void Measure(Native.RECT where)
    {
        area = where;
        measuredAt = Environment.TickCount;
        measured = false;
        int rows = area.B - area.T;
        var f = new int[rows];
        var t = new int[rows];
        bool any = false;
        for (int i = 0; i < rows; i++)
        {
            int y = area.T + i;
            if (i > 0 && t[i - 1] > f[i - 1])
            {
                int same = SameSpan(y, f[i - 1], t[i - 1]);   // usually as the row above
                if (same < 0) return;
                if (same > 0) { f[i] = f[i - 1]; t[i] = t[i - 1]; any = true; continue; }
            }
            if (!Span(y, out f[i], out t[i])) return;
            any |= t[i] > f[i];
        }
        if (!any) return;
        from = f;
        to = t;
        Draw();
        measured = true;
    }

    // The part of one row the window would resize: the stretch through the middle of the screen, from
    // its first column to just past its last; none if the middle doesn't resize it. False if the window
    // doesn't answer in time.
    bool Span(int y, out int a, out int b)
    {
        a = b = 0;
        int mid = (area.L + area.R) / 2, hit = Hit(mid, y);
        if (hit < 0) return false;
        if (!Resizes(hit)) return true;
        int first = Hit(area.L, y), last = Hit(area.R - 1, y);
        if (first < 0 || last < 0) return false;
        a = Resizes(first) ? area.L : Change(y, area.L, mid, true);
        b = Resizes(last) ? area.R : Change(y, mid, area.R - 1, false);
        if (a < 0 || b < 0) { a = b = 0; return false; }
        return true;
    }

    // The first column after lo, up to hi, where the window's answer is (resize or not) as at hi, by
    // halving; -1 if it doesn't answer in time.
    int Change(int y, int lo, int hi, bool resizesAtHi)
    {
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2, hit = Hit(mid, y);
            if (hit < 0) return -1;
            if (Resizes(hit) == resizesAtHi) hi = mid; else lo = mid;
        }
        return hi;
    }

    // 1 if the window resizes from column a to just before b in this row too (checked at both ends and
    // just past them), 0 if not, -1 if it doesn't answer in time.
    int SameSpan(int y, int a, int b)
    {
        int[] xs = { a, b - 1, a - 1, b };
        for (int k = 0; k < xs.Length; k++)
        {
            if (xs[k] < area.L || xs[k] >= area.R) continue;   // past the screen's edge
            int hit = Hit(xs[k], y);
            if (hit < 0) return -1;
            if (Resizes(hit) != (k < 2)) return 0;
        }
        return 1;
    }

    // What the window says is at a point of the screen (WM_NCHITTEST); -1 if it doesn't answer in time.
    int Hit(int x, int y)
    {
        IntPtr hit;
        if (Native.SendMessageTimeout(Window, 0x84, IntPtr.Zero, (IntPtr)((y << 16) | (x & 0xFFFF)), 2 /* SMTO_ABORTIFHUNG */, 100, out hit) == IntPtr.Zero)
            return -1;
        return hit.ToInt32();
    }

    static bool Resizes(int hit) { return hit >= 10 && hit <= 17; }   // HTLEFT to HTBOTTOMRIGHT

    // Black at 1/255 where it catches the mouse, which leaves the window's colors as they are, and
    // nothing (so clicks go through) elsewhere.
    void Draw()
    {
        int width = area.R - area.L, height = area.B - area.T;
        var pixels = new int[width * height];
        for (int i = 0; i < height; i++)
            for (int x = from[i]; x < to[i]; x++) pixels[i * width + x - area.L] = 0x01000000;
        IntPtr memory = Native.CreateCompatibleDC(IntPtr.Zero), bits;
        var info = new Native.BITMAPINFOHEADER();
        info.Size = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
        info.Width = width;
        info.Height = -height;   // top row first
        info.Planes = 1;
        info.BitCount = 32;
        IntPtr bitmap = Native.CreateDIBSection(memory, ref info, 0, out bits, IntPtr.Zero, 0);
        if (bitmap != IntPtr.Zero)
        {
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            IntPtr old = Native.SelectObject(memory, bitmap);
            var at = new Native.POINT { X = area.L, Y = area.T };
            var size = new Native.SIZE { CX = width, CY = height };
            var zero = new Native.POINT();
            var blend = new Native.BLENDFUNCTION { BlendOp = 0 /* AC_SRC_OVER */, SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, memory, ref zero, 0, ref blend, 2 /* ULW_ALPHA */);
            Native.SelectObject(memory, old);
            Native.DeleteObject(bitmap);
        }
        Native.DeleteDC(memory);
    }

    // Shows it just above its window, if it isn't there already.
    public void Keep()
    {
        if (!measured)
        {
            if (area.B <= area.T || unchecked(Environment.TickCount - measuredAt) < 250) return;
            Measure(area);
            if (!measured) return;
        }
        IntPtr above = Native.GetWindow(Window, GW_HWNDPREV);
        if (above == Handle)
        {
            if (!shown) Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
        else
        {
            // Just under the window above the browser; at the top, under the always-on-top windows, when
            // only those are above it.
            bool top = above == IntPtr.Zero || (Native.GetWindowLong(above, -20 /* GWL_EXSTYLE */) & WS_EX_TOPMOST) != 0;
            Native.SetWindowPos(Handle, top ? IntPtr.Zero /* HWND_TOP */ : above, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
        }
        shown = true;
    }

    public void Hide()
    {
        if (pressing || pressButton != 0) { pressing = false; pressButton = 0; Native.ReleaseCapture(); }
        if (!shown) return;
        Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW);
        shown = false;
    }

    protected override void WndProc(ref Message msg)
    {
        switch (msg.Msg)
        {
            case WM_MOUSEACTIVATE: msg.Result = (IntPtr)MA_NOACTIVATE; return;   // a click never makes this the active window
            case WM_SETCURSOR: Cursor.Current = Cursors.Default; msg.Result = (IntPtr)1; return;   // the normal pointer
            case WM_LBUTTONDOWN: Press(At(msg.LParam)); return;
            case WM_MOUSEMOVE: if (pressing) Drag(At(msg.LParam)); return;
            case WM_LBUTTONUP: Release(At(msg.LParam)); return;
            case WM_RBUTTONUP: Menu(At(msg.LParam)); return;
            case WM_CAPTURECHANGED: pressing = false; pressButton = 0; break;
        }
        base.WndProc(ref msg);
    }

    // A point of a mouse message, on the screen.
    Point At(IntPtr lParam)
    {
        int value = unchecked((int)(long)lParam);
        return new Point(area.L + (short)(value & 0xFFFF), area.T + (short)(value >> 16));
    }

    static IntPtr Pack(Point p) { return (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)); }

    void Press(Point at)
    {
        int button = ButtonBelow(at);
        if (button != 0) { pressButton = button; Native.SetCapture(Handle); return; }
        int now = Environment.TickCount;
        Size near = SystemInformation.DoubleClickSize;
        if (lastPress != 0 && unchecked(now - lastPress) <= SystemInformation.DoubleClickTime
            && Math.Abs(at.X - lastPressAt.X) <= near.Width / 2 && Math.Abs(at.Y - lastPressAt.Y) <= near.Height / 2)
        {
            lastPress = 0;
            if (Native.IsWindowEnabled(Window)) Underneath.RestoreFromStrip(Window); else Activate();
            return;
        }
        lastPress = now == 0 ? 1 : now;
        lastPressAt = at;
        Activate();
        pressing = true;
        pressAt = at;
        Native.SetCapture(Handle);
    }

    // Moved far enough while pressed: the window's own move, as from its title bar, with snapping, and
    // its restore size where it is let go.
    void Drag(Point at)
    {
        Size drag = SystemInformation.DragSize;
        if (Math.Abs(at.X - pressAt.X) <= drag.Width / 2 && Math.Abs(at.Y - pressAt.Y) <= drag.Height / 2) return;
        pressing = false;
        lastPress = 0;   // not the first click of a double-click
        Native.ReleaseCapture();
        if (!Native.IsWindowEnabled(Window)) return;   // a dialog of its own is open
        moveStarted = false;
        upSince = 0;
        watchSince = Environment.TickCount;
        letGoSent = calledOff = false;
        Share(true);
        Native.PostMessage(Window, WM_SYSCOMMAND, (IntPtr)SC_DRAGMOVE, Pack(pressAt));
        watch.Start();
    }

    // Windows starts a window's move only if the window's own thread saw the button go down, and the
    // browser's didn't: this one did. So this thread shares its input state with the browser's, with the
    // button down in it, until the move has started.
    void Share(bool on)
    {
        if (on && sharedWith == 0)
        {
            uint thread = GetWindowThreadProcessId(Window, IntPtr.Zero), mine = GetCurrentThreadId();
            if (thread == 0 || thread == mine || !AttachThreadInput(mine, thread, true)) return;
            sharedWith = thread;
            var keys = new byte[256];
            GetKeyboardState(keys);
            keys[1 /* VK_LBUTTON */] |= 0x80;
            SetKeyboardState(keys);
        }
        else if (!on && sharedWith != 0)
        {
            AttachThreadInput(GetCurrentThreadId(), sharedWith, false);
            sharedWith = 0;
        }
    }

    // This thread saw the button go down on the strip, but its let-go went to the browser.
    static void ButtonUp()
    {
        var keys = new byte[256];
        GetKeyboardState(keys);
        keys[1 /* VK_LBUTTON */] &= 0x7F;
        SetKeyboardState(keys);
    }

    public void MoveStarted() { moveStarted = true; Share(false); }

    // The window picks up the move a moment after it is asked to. If the button was let go before that,
    // it would wait for a let-go that already happened and follow the pointer until the next click. So
    // once the button has been up for a moment and the move has not ended, the window is told it was let
    // go, and if that doesn't end it, the move is called off.
    void Watch()
    {
        int now = Environment.TickCount, since = unchecked(now - watchSince);
        if (since > 2000) Share(false);
        int button = SystemInformation.MouseButtonsSwapped ? 2 /* VK_RBUTTON */ : 1 /* VK_LBUTTON */;
        if ((Native.GetAsyncKeyState(button) & 0x8000) != 0 && since < 120000) { upSince = 0; return; }
        if (!moveStarted)
        {
            if (since > 2000) { watch.Stop(); ButtonUp(); }   // it never started
            return;
        }
        if (upSince == 0) { upSince = now == 0 ? 1 : now; return; }
        int up = unchecked(now - upSince);
        if (!Underneath.Moving(Window) || up > 600) { watch.Stop(); Share(false); ButtonUp(); return; }
        if (up >= 100 && !letGoSent) { letGoSent = true; Native.PostMessage(Window, (uint)WM_LBUTTONUP, IntPtr.Zero, IntPtr.Zero); }
        if (up >= 400 && !calledOff) { calledOff = true; Native.PostMessage(Window, WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero); }
    }

    void Release(Point at)
    {
        if (pressButton != 0)
        {
            int button = pressButton;
            pressButton = 0;
            Native.ReleaseCapture();
            if (at.X >= area.L && at.X < area.R && at.Y >= area.T && at.Y < area.B && ButtonBelow(at) == button) Click(button);
            return;
        }
        if (pressing) { pressing = false; Native.ReleaseCapture(); }
    }

    // A click above one of the window's own buttons.
    void Click(int button)
    {
        if (!Native.IsWindowEnabled(Window)) { Activate(); return; }
        if (button == HTMINBUTTON) Native.PostMessage(Window, WM_SYSCOMMAND, (IntPtr)SC_MINIMIZE, IntPtr.Zero);
        else if (button == HTMAXBUTTON) Underneath.RestoreFromStrip(Window);   // as on a maximized window: its restore size
        else if (button == HTCLOSE) Native.PostMessage(Window, WM_SYSCOMMAND, (IntPtr)SC_CLOSE, IntPtr.Zero);
    }

    void Menu(Point at)
    {
        if (ButtonBelow(at) != 0) return;
        Activate();
        Native.PostMessage(Window, WM_SYSMENU, IntPtr.Zero, Pack(at));
    }

    // Brings the browser to the front, as a click on its title bar does; or the dialog it has open.
    void Activate()
    {
        IntPtr target = Native.IsWindowEnabled(Window) ? Window : Native.GetLastActivePopup(Window);
        if (target != IntPtr.Zero && Native.GetForegroundWindow() != target) Native.SetForegroundWindow(target);
    }

    // The window's own button just below a point of the strip: minimize, maximize or close; or 0.
    int ButtonBelow(Point at)
    {
        for (int y = at.Y + 1; y < at.Y + 48; y++)
        {
            int hit = Hit(at.X, y);
            if (hit < 0) return 0;
            if (Resizes(hit)) continue;
            return hit == HTMINBUTTON || hit == HTMAXBUTTON || hit == HTCLOSE ? hit : 0;
        }
        return 0;
    }

    public void Dispose()
    {
        watch.Dispose();
        Share(false);
        DestroyHandle();
    }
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

// Decides what each column of the extension shows, from the app's edge row just above the taskbar.
// Kept apart from the window so it can be tested on saved screenshots.
sealed class RowCleaner
{
    const int StepTolerance = 12;                   // neighbouring pixels further apart than this (in any
                                                    // of red, green, blue) are a step; gradients have none
    const int SolidMin = 12;                        // a stretch without steps this wide is solid
    const int WordGap = 40;                         // a solid gap this narrow between two bits of text
                                                    // (or photo) belongs to them
    const int Busy = 3;                             // this many narrow stretches in a row is text or photo
    const int Inside = 320;                         // a plain patch narrower than this, with mostly
    const double Dense = 0.35;                      // detail this far on either side (as a share of
    const int Look = 96;                            // this many pixels), is part of a photo or text
    public static double GrainLimit = 1.0;          // average unevenness (0-255 per pixel) a plain
                                                    // stretch may have: page backgrounds and CSS
                                                    // gradients have almost none, photos have grain
    const int Beside = 16;                          // the color beside detail: the average of this many
                                                    // pixels of the plain stretch next to it
    const int Long = 240;                           // detail this wide is too long to fill from one side
                                                    // unless that side is the page's color
    const double MainShare = 0.15;                  // the main color has to cover this much of the row
                                                    // to be remembered as the window's page color
    const int ObjectMax = 520;                      // an object on the page's background this wide or
    const double ObjectShare = 0.3;                 // less (and under this share of the window) gives
                                                    // way to the background; wider ones continue down
    const int ObjectMin = 4;                        // background narrower than this is not background

    public static readonly int Hole = unchecked((int)0xFFFF00FE);   // see-through: the desktop shows

    int[] source, soft;
    IntPtr[] owner;
    readonly int[] runStart, runEnd, runColor, colorCount, cluster, fine;
    readonly bool[] solid;
    readonly long[] sumR, sumG, sumB;
    readonly Dictionary<IntPtr, int> remembered = new Dictionary<IntPtr, int>();   // page color, by window

    public RowCleaner(int width)
    {
        runStart = new int[width + 1];
        runEnd = new int[width + 1];
        runColor = new int[width + 1];
        cluster = new int[width + 1];
        fine = new int[width + 1];
        solid = new bool[width + 1];
        colorCount = new int[32768];
        sumR = new long[width + 1];
        sumG = new long[width + 1];
        sumB = new long[width + 1];
    }

    // Works out what each column of the extension shows. Stretching the edge row down only looks right
    // where the row is plain, so: plain stretches (flat colors and gradients) continue down exactly as
    // they are, so colors change in the same place as above; anything else (text, photos, borders, a box's sides) is covered with the flat background
    // color around it; and small things on the page's background, such as buttons, give way to it.
    public void Clean(int[] source, IntPtr[] owner, int[] soft)
    {
        this.source = source; this.owner = owner; this.soft = soft;
        int n = source.Length;
        for (int x = 0; x < n; )
        {
            if (source[x] == Hole) { soft[x] = Hole; x++; continue; }
            int start = x;
            while (x < n && owner[x] == owner[start] && source[x] != Hole) x++;
            CleanSpan(start, x);
            ClearObjects(start, x);
        }
    }

    // One window's part of the row.
    void CleanSpan(int start, int end)
    {
        // Running sums, for averages over any stretch.
        sumR[start] = sumG[start] = sumB[start] = 0;
        for (int x = start; x < end; x++)
        {
            int c = source[x];
            sumR[x + 1] = sumR[x] + ((c >> 16) & 255);
            sumG[x + 1] = sumG[x] + ((c >> 8) & 255);
            sumB[x + 1] = sumB[x] + (c & 255);
        }

        // Stretches without a step.
        int runs = 0;
        for (int x = start; x < end; )
        {
            int from = x++;
            while (x < end && Close(source[x], source[x - 1], StepTolerance)) x++;
            runStart[runs] = from; runEnd[runs] = x;
            solid[runs] = x - from >= SolidMin && Grain(from, x) <= GrainLimit;
            runs++;
        }

        // The window's main plain color (the page background, usually): patches of it are never taken
        // to be part of a picture, so the background between and beside pictures stays background.
        int mainKey = -1, mainCount = 0;
        for (int r = 0; r < runs; r++)
        {
            runColor[r] = source[(runStart[r] + runEnd[r]) / 2];
            if (!solid[r]) continue;
            int key = Bucket(runColor[r]), count = colorCount[key] += runEnd[r] - runStart[r];
            if (count > mainCount) { mainCount = count; mainKey = r; }
        }
        for (int r = 0; r < runs; r++) if (solid[r]) colorCount[Bucket(runColor[r])] = 0;
        int main = mainKey >= 0 ? runColor[mainKey] : Hole;
        IntPtr window = owner[start];
        if (main != Hole && mainCount >= MainShare * (end - start)) remembered[window] = main;
        if (remembered.Count > 64) remembered.Clear();   // windows long gone

        // How many narrow stretches are in a row around each one: one or two are a border or a soft
        // edge, more are text or a photo.
        for (int r = 0; r < runs; )
        {
            if (solid[r]) { cluster[r] = 0; r++; continue; }
            int from = r;
            while (r < runs && !solid[r]) r++;
            for (int k = from; k < r; k++) cluster[k] = r - from;
        }
        // The gaps between words, and plain patches inside a photo, belong to the text or photo.
        for (int r = 1; r < runs - 1; r++)
            if (solid[r] && runEnd[r] - runStart[r] < WordGap && cluster[r - 1] >= Busy && cluster[r + 1] >= Busy
                && !Close(runColor[r], main, 10))
                solid[r] = false;
        // Plain patches inside or beside a photo or text, such as a highlight, a badge or the gaps
        // between pictures in a row, belong to it: otherwise a photo turns into blocks and bands.
        fine[start] = 0;
        for (int r = 0; r < runs; r++)
            for (int x = runStart[r]; x < runEnd[r]; x++) fine[x + 1] = fine[x] + (solid[r] ? 0 : 1);
        for (int r = 0; r < runs; r++)
        {
            int a = runStart[r], b = runEnd[r];
            if (!solid[r] || b - a >= Inside || Close(runColor[r], main, 10)) continue;
            // At the window's side only a sliver: a wider patch there is a sidebar or a margin.
            if ((a - start < Look / 2 || end - b < Look / 2) && b - a >= Look / 2) continue;
            int lo = Math.Max(start, a - Look), hi = Math.Min(end, b + Look);
            bool left = a - lo >= 8 && fine[a] - fine[lo] >= Dense * (a - lo);
            bool right = hi - b >= 8 && fine[hi] - fine[b] >= Dense * (hi - b);
            if (left || right) solid[r] = false;
        }

        for (int r = 0; r < runs; )
        {
            if (solid[r])
            {
                // Exactly as it is: two plain colors meet in the same place as on the app above, with
                // no blur between them.
                Array.Copy(source, runStart[r], soft, runStart[r], runEnd[r] - runStart[r]);
                r++;
                continue;
            }
            int first = r;
            while (r < runs && !solid[r]) r++;
            int from = runStart[first], to = runEnd[r - 1];
            int left = first > 0 ? Average(Math.Max(runStart[first - 1], from - Beside), from) : Hole;
            int right = r < runs ? Average(runStart[r], Math.Min(runEnd[r], runStart[r] + Beside)) : Hole;
            int leftSize = first > 0 ? runEnd[first - 1] - runStart[first - 1] : 0;
            int rightSize = r < runs ? runEnd[r] - runStart[r] : 0;
            int fill = Fill(left, right, leftSize, rightSize, to - from, main, window, from, to);
            for (int x = from; x < to; x++) soft[x] = fill;
        }
    }

    // One flat color for a stretch of text, photo or other detail: the background around it. Never a
    // blend or a blur, which change with every frame of scrolling and draw colors that are not there.
    int Fill(int left, int right, int leftSize, int rightSize, int size, int main, IntPtr window, int from, int to)
    {
        bool hasLeft = left != Hole, hasRight = right != Hole;
        if (hasLeft && hasRight)
        {
            if (Close(left, right, 10)) return left;
            if (main != Hole && Close(left, main, 10)) return left;
            if (main != Hole && Close(right, main, 10)) return right;
            return leftSize >= rightSize ? left : right;   // the bigger area around it
        }
        if (hasLeft || hasRight)
        {
            // Plain on one side only, the window's side on the other. For a long stretch, such as
            // a banner across the window, that one patch may be part of the picture: only take it
            // if it is the page's color.
            int side = hasLeft ? left : right;
            if (size <= Long || (main != Hole && Close(side, main, 10))) return side;
            int known;
            if (remembered.TryGetValue(window, out known)) return known;
            return side;
        }
        // Nothing plain in this window's row at all: the page color seen most recently.
        int last;
        if (remembered.TryGetValue(window, out last)) return last;
        int average = Average(from, to);
        remembered[window] = average;   // so it stays put while pictures scroll past
        return average;
    }

    // How unevenly the color changes from pixel to pixel along a stretch.
    double Grain(int from, int to)
    {
        if (to - from < 3) return 0;
        long total = 0;
        for (int x = from + 1; x < to - 1; x++)
        {
            int a = source[x - 1], b = source[x], c = source[x + 1], worst = 0;
            for (int shift = 0; shift <= 16; shift += 8)
            {
                int d = Math.Abs(((c >> shift) & 255) - 2 * ((b >> shift) & 255) + ((a >> shift) & 255));
                if (d > worst) worst = d;
            }
            total += worst;
        }
        return (double)total / (to - from - 2);
    }

    int Average(int lo, int hi)
    {
        int count = Math.Max(1, hi - lo);
        int c = unchecked((int)0xFF000000) | (int)((sumR[hi] - sumR[lo]) / count) << 16
            | (int)((sumG[hi] - sumG[lo]) / count) << 8 | (int)((sumB[hi] - sumB[lo]) / count);
        return c == Hole ? c ^ 1 : c;
    }

    // Things sitting on the page's background as they cross the edge, such as a button, a badge or a
    // picture placeholder, would be stretched into a block under the taskbar. Where the same color is
    // on both sides of something narrow, that color is the background and it continues instead. Panels
    // touching the window's sides, wide columns and lines between two different panels still continue.
    void ClearObjects(int start, int end)
    {
        int width = end - start;
        if (width < 16) return;
        int limit = Math.Min(ObjectMax, (int)(width * ObjectShare));

        // Split the row into stretches of nearly one color, and add up how much of each color there is.
        int runs = 0;
        for (int x = start; x < end; )
        {
            int from = x, color = soft[x];
            while (x < end && Close(soft[x], color, 10)) x++;
            runStart[runs] = from; runEnd[runs] = x; runColor[runs] = color; runs++;
            colorCount[Bucket(color)] += x - from;
        }

        for (int r = 0; r < runs; r++)
        {
            if (runEnd[r] - runStart[r] < ObjectMin) continue;   // too short to be background
            int background = runColor[r], backgroundCount = colorCount[Bucket(background)];
            for (int k = r + 1; k < runs && runStart[k] - runEnd[r] <= limit; k++)
            {
                if (runEnd[k] - runStart[k] >= ObjectMin && Close(runColor[k], background, 10))
                {
                    // The background again on the far side: fill what lies between with it.
                    int from = runEnd[r], to = runStart[k], size = to - from;
                    for (int x = from; x < to; x++) soft[x] = background;
                    r = k - 1;   // carry on from the background on the far side
                    break;
                }
                // What it would cover has to be less common in this window than the background, or a
                // row of colored bars would paint over the page between them. Blended edge pixels
                // do not count.
                if (runEnd[k] - runStart[k] >= ObjectMin && colorCount[Bucket(runColor[k])] >= backgroundCount) break;
            }
        }
        for (int r = 0; r < runs; r++) colorCount[Bucket(runColor[r])] = 0;
    }

    static int Bucket(int c) { return ((c >> 19) & 31) << 10 | ((c >> 11) & 31) << 5 | ((c >> 3) & 31); }

    static bool Close(int a, int b, int tolerance)
    {
        return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= tolerance
            && Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= tolerance
            && Math.Abs((a & 255) - (b & 255)) <= tolerance;
    }

    static int Luma(int c) { return (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000; }
}

// Holds each column's color steady from frame to frame. A new color is drawn once it has lasted a
// moment, so something that only flashes past, such as a strip of a photo that looks plain for a few
// frames as it scrolls by, never shows. Switching apps or tabs, a window moving, and small drifts (a
// gradient scrolling) are followed at once.
sealed class Steady
{
    public static int Hold = 100;  // ms a new color has to last
    const int Drift = 8;           // a change this small is followed at once
    const int Same = 16;           // a new color within this of the waiting one is the same color
    static readonly int Hole = RowCleaner.Hole;
    readonly int[] held, waiting, since;
    readonly IntPtr[] lastOwner;

    public Steady(int width)
    {
        held = new int[width];
        waiting = new int[width];
        since = new int[width];
        lastOwner = new IntPtr[width];
        Reset();
    }

    // True while a new color is waiting to be drawn: check again soon even if nothing else changes.
    public bool Pending { get; private set; }

    public void Reset()
    {
        for (int x = 0; x < held.Length; x++) { held[x] = waiting[x] = Hole; lastOwner[x] = IntPtr.Zero; }
        Pending = false;
    }

    public void Feed(int[] row, IntPtr[] owner, bool switched, int now, int[] shown)
    {
        bool pending = false;
        for (int x = 0; x < row.Length; x++)
        {
            int c = row[x];
            if (switched || owner[x] != lastOwner[x] || c == Hole || held[x] == Hole || Close(c, held[x], Drift))
            {
                held[x] = c;
                waiting[x] = Hole;
            }
            else if (waiting[x] != Hole && Close(c, waiting[x], Same))
            {
                if (unchecked(now - since[x]) >= Hold) { held[x] = c; waiting[x] = Hole; }
                else { waiting[x] = c; pending = true; }
            }
            else
            {
                waiting[x] = c;
                since[x] = now;
                pending = true;
            }
            lastOwner[x] = owner[x];
            shown[x] = held[x];
        }
        Pending = pending;
    }

    static bool Close(int a, int b, int tolerance)
    {
        return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= tolerance
            && Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= tolerance
            && Math.Abs((a & 255) - (b & 255)) <= tolerance;
    }
}

// The stretched app edge behind one taskbar.
sealed class Extension : Form
{
    const int SampleRows = 6;                       // rows just above the taskbar that get stretched
    const int Cover = 1;                            // rows of app edge drawn over: a window's 1-pixel
                                                    // bottom outline sits there when it is snapped
    const int Step = 16;                            // spacing when looking for which window is where
    const int BrightAbove = 170, DarkBelow = 140;   // 0-255; the gap stops flicker in between
    const int SettleTime = 150;                     // ms a scroll-in brightness has to last to count
    const int HotTime = 2500;                       // ms after input or a window change to watch every frame
    static readonly int Hole = RowCleaner.Hole;   // drawn see-through: the desktop

    const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80;
    const int WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
    const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, GW_HWNDNEXT = 2, GW_OWNER = 4, GA_ROOT = 2;
    const int WS_CAPTION = 0xC00000;
    static readonly IntPtr Popup = new IntPtr(-1);   // a menu, tooltip, link bubble or taskbar flyout

    readonly IntPtr bar;
    readonly System.Windows.Forms.Timer fade = new System.Windows.Forms.Timer();
    readonly int[] histogram = new int[256];
    readonly StringBuilder className = new StringBuilder(32);
    Rectangle area;
    int[] latest, source;
    IntPtr[] owner;   // the window shown in each column just above the taskbar; zero for the desktop
    IntPtr[] found;   // the same, as just looked up, where a popup may be in the way
    int[] soft, held;
    bool[] real;               // the window itself reaches under the taskbar in this column
    int[] coverRow, underRow;  // what is drawn, premultiplied: over the app's edge row, and under the taskbar
    bool redraw;
    readonly HashSet<IntPtr> reached = new HashSet<IntPtr>();
    RowCleaner cleaner;
    Steady steady;
    // The picture handed to Windows, with see-through parts: the cover row, then the rows under the taskbar.
    IntPtr memory, picture, pictureBits, original;
    int pictureWidth, pictureHeight;
    readonly Dictionary<IntPtr, Shade> shades = new Dictionary<IntPtr, Shade>();
    readonly List<IntPtr> owners = new List<IntPtr>();
    public List<IntPtr> Windows { get { return owners; } }   // the windows along this taskbar just now
    readonly Decor decor;      // the guide bar and shadows, drawn just over this
    bool restyle;              // the settings changed: draw again at the next check
    volatile int[] liftUndo;   // per sample row: how much to brighten it (16.16), to undo the shadow above the taskbar

    // The watcher thread copies the screen just above the taskbar and hands over rows that changed.
    public static volatile int LastWindowChange;
    readonly Thread watcher;
    readonly object gate = new object();
    readonly AutoResetEvent wake = new AutoResetEvent(false);   // set when the watcher is needed again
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
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        fade.Interval = 15;
        fade.Tick += delegate { FadeStep(); };
        GC.KeepAlive(Handle);   // created now, so the watcher can hand rows to this thread
        decor = new Decor(taskbar);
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
            if (steady != null && steady.Pending) return true;
            if (unchecked(Environment.TickCount - Underneath.LastChange) < 1000) return true;   // a window made full size
            if (unchecked(Environment.TickCount - LastWindowChange) < 1000) return true;     // a switch: look again soon
            foreach (Shade shade in shades.Values) if (shade.PendingSince != 0) return true;
            return false;
        }
    }

    // A full-screen app was covering the taskbar at the last check.
    public bool Covered { get; private set; }

    // Runs on a timer: keeps up with the taskbar's position, full-screen apps, popups, and darkness
    // changes that are waiting to settle. New colors arrive from the watcher as they happen.
    public void Check()
    {
        Native.RECT r;
        if (!Native.GetWindowRect(bar, out r)) { Pause(); return; }
        Rectangle now = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);

        // A full-screen video or game covers the taskbar: get out of the way until it is gone.
        Covered = now.Width < 100 || now.Height < 10 || now.Top < SampleRows + Cover + 2 || FullScreenApp();
        if (Covered) { Pause(); return; }
        if (now != area) { area = now; Allocate(area); latest = null; redraw = true; }
        lock (gate)
        {
            if (watchArea != area) resend = true;
            if (watchArea.IsEmpty) wake.Set();
            watchArea = area;
        }
        // The guide bar and shadows come back together with the extension, once it has the edge again.
        if (latest != null) ShowDecor();
        // New colors arrive from the watcher; this only catches what changes without new pixels.
        if (latest != null && (restyle || Busy || Underneath.Moved() || unchecked(Environment.TickCount - lastProcess) > 1000))
        {
            restyle = false;
            Process(latest);
        }
        else PlaceUnderTaskbar();
    }

    public void Pause()
    {
        lock (gate) watchArea = Rectangle.Empty;
        latest = null;
        HideNow();
        decor.Pause();
        SetUndo();
    }

    // The settings changed: darkness is worked out again from scratch, and the picture redrawn.
    public void Restyle()
    {
        shades.Clear();
        redraw = true;
        restyle = true;
    }

    // A window came, went or was switched to, which changes the taskbar's buttons.
    public void Poke() { decor.Poke(); }

    void ShowDecor()
    {
        decor.ShowOver(area);
        SetUndo();
    }

    // The shadow above the taskbar falls on the rows the watcher copies: it is undone there, so the
    // app's own colors are what gets continued.
    void SetUndo()
    {
        int[] undo = null;
        for (int y = 0; y < SampleRows; y++)
        {
            double dark = decor.LiftAt(Cover + SampleRows - y);   // y = 0 is the highest row
            if (dark <= 0) continue;
            if (undo == null) { undo = new int[SampleRows]; for (int i = 0; i < SampleRows; i++) undo[i] = 65536; }
            undo[y] = (int)Math.Round(65536 / (1 - dark));
        }
        int[] old = liftUndo;
        if (old == null ? undo == null : undo != null && old.SequenceEqual(undo)) return;
        liftUndo = undo;
        resend = true;
    }

    static int Brighter(int c, int times)
    {
        int r = Math.Min(255, (((c >> 16) & 255) * times + 32768) >> 16);
        int g = Math.Min(255, (((c >> 8) & 255) * times + 32768) >> 16);
        int b = Math.Min(255, ((c & 255) * times + 32768) >> 16);
        return (c & unchecked((int)0xFF000000)) | (r << 16) | (g << 8) | b;
    }

    void HideNow()
    {
        fade.Stop();
        shades.Clear();
        if (steady != null) steady.Reset();
        if (Visible) Hide();
    }

    int lastProcess;

    void Process(int[] edge)
    {
        lastProcess = Environment.TickCount;
        if (!FindApps(area)) { HideNow(); return; }
        Merge(edge);
        Reach();
        if (Array.TrueForAll(source, c => c == Hole)) { HideNow(); return; }
        cleaner.Clean(source, owner, soft);
        bool switched = Switched();
        steady.Feed(soft, owner, switched, Environment.TickCount, held);
        UpdateShades(switched);
        Render();
        PlaceUnderTaskbar();
    }

    // Windows of apps that go under the taskbar are made full size (see Underneath). Where a window
    // already reaches under the taskbar, that window itself shows there, so nothing is drawn over it.
    void Reach()
    {
        IntPtr last = IntPtr.Zero;
        bool under = false;
        for (int x = 0; x < owner.Length; x++)
        {
            IntPtr window = owner[x];
            if (x == 0 || window != last)
            {
                last = window;
                under = false;
                if (window != IntPtr.Zero)
                {
                    Native.RECT frame = Frame(window);
                    // Only a window reaching the screen's bottom shows itself there; one ending partway down the
                    // taskbar gets the drawn extension, so nothing from behind it shows below its edge.
                    if (frame.B >= area.Bottom) under = !Underneath.Settling(window, edgeSeen);
                    else if (reached.Add(window)) Underneath.Look(window);
                }
            }
            real[x] = under;
        }
        reached.Clear();
    }

    int edgeSeen;   // when the edge was last seen to change

    void OnEdge(int[] edge, Rectangle from, int seen)
    {
        if (IsDisposed || from != area) return;
        lock (gate) if (watchArea.IsEmpty) return;
        latest = edge;
        edgeSeen = seen;
        Process(edge);
        if (!decor.Visible) ShowDecor();
    }

    void Allocate(Rectangle area)
    {
        if (source != null && source.Length == area.Width) return;
        source = new int[area.Width];
        real = new bool[area.Width];
        coverRow = new int[area.Width];
        underRow = new int[area.Width];
        owner = new IntPtr[area.Width];
        found = new IntPtr[area.Width];
        soft = new int[area.Width];
        held = new int[area.Width];
        cleaner = new RowCleaner(area.Width);
        steady = new Steady(area.Width);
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
        Native.RECT frame = Frame(window);
        int screenX = area.Left + x;
        return screenX >= frame.L && screenX < frame.R;
    }

    // A window's visible frame, without the invisible resize border.
    Native.RECT Frame(IntPtr window)
    {
        Native.RECT frame;
        if (!frames.TryGetValue(window, out frame))
        {
            const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
            if (Native.DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, out frame, Marshal.SizeOf(typeof(Native.RECT))) != 0)
                Native.GetWindowRect(window, out frame);
            frames[window] = frame;
        }
        return frame;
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
        Underneath.Look(app);   // a browser opening at full size is taken as one first
        if (Underneath.Reaches(app)) return false;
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
    // opened is kept.
    void Merge(int[] edge)
    {
        for (int x = 0; x < source.Length; x++)
        {
            if (found[x] == Popup) { if (owner[x] == IntPtr.Zero) source[x] = Hole; continue; }
            owner[x] = found[x];
            source[x] = owner[x] == IntPtr.Zero ? Hole : edge[x];
        }
    }

    // Switching apps, moving a window, or a window's title changing (switching tabs, or going to another
    // page) just now: new colors are drawn at once rather than held, so they keep up with the switch.
    public static int LastRename;
    public static IntPtr RenamedWindow;
    const int SwitchTime = 400;

    bool Switched()
    {
        int now = Environment.TickCount;
        if (unchecked(now - LastWindowChange) < SwitchTime) return true;
        if (unchecked(now - LastRename) >= SwitchTime) return false;
        for (int x = 0; x < owner.Length; x++) if (owner[x] == RenamedWindow) return true;
        return false;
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
        int changingFrames = 0, resumed = 0;

        while (running)
        {
            Rectangle at;
            lock (gate) at = watchArea;
            if (at.IsEmpty) { wake.WaitOne(100); resumed = Environment.TickCount; continue; }

            // Copy at the next frame when something is to be redone, and every frame for a moment after
            // a pause such as a full-screen video, while the screen settles.
            if (resend || Hot() || unchecked(Environment.TickCount - resumed) < 1000) { if (Native.DwmFlush() != 0) Thread.Sleep(7); }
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
            int seen = Environment.TickCount;
            Marshal.Copy(bits, pixels, 0, pixels.Length);

            // Most frames show nothing new: stop before doing any work on them.
            if (!resend && SameEdge(pixels, lastPixels)) { changingFrames = 0; continue; }
            resend = false;
            changingFrames++;
            int[] swap = lastPixels; lastPixels = pixels; pixels = swap;

            // Per column, the middle of the last rows by brightness, so a line of text or a 1-pixel
            // border on the edge does not get stretched into a streak.
            int[] edge = new int[at.Width];
            int[] undo = liftUndo;
            for (int x = 0; x < at.Width; x++)
            {
                for (int y = 0; y < SampleRows; y++)
                {
                    int c = lastPixels[y * at.Width + x];
                    if (undo != null) c = Brighter(c, undo[y]);
                    long key = ((long)Luma(c) << 32) | (uint)c;
                    int i = y;
                    for (; i > 0 && keys[i - 1] > key; i--) keys[i] = keys[i - 1];
                    keys[i] = key;
                }
                edge[x] = (int)(uint)keys[SampleRows / 2] | unchecked((int)0xFF000000);
                if (edge[x] == Hole) edge[x] ^= 1;
            }

            try { BeginInvoke(new Action<int[], Rectangle, int>(OnEdge), edge, at, seen); }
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
        return IdleTime() < HotTime || unchecked(Environment.TickCount - LastWindowChange) < HotTime
            || unchecked(Environment.TickCount - Underneath.LastChange) < HotTime;
    }

    public static int IdleTime()
    {
        var input = new Native.LASTINPUTINFO();
        input.Size = Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
        Native.GetLastInputInfo(ref input);
        return unchecked(Environment.TickCount - input.Time);
    }

    static int Luma(int c) { return (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000; }

    // Darkens each window's part when its edge is bright. A switch to another tab or app changes the darkness at once. Content scrolling into view has to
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
            double target = want ? Settings.Darken / 100.0 : 0;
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
            if (owner[x] == window && held[x] != Hole) { histogram[Luma(held[x])]++; count++; }
        int median = 0;
        for (int seen = histogram[0]; seen <= count / 2 && median < 255; seen += histogram[median]) median++;
        return median;
    }

    // Works out what to show in each column and hands it to Windows. Under an app that stops above the
    // taskbar: its cleaned edge color, darkened over white apps. Under a window that reaches under the
    // taskbar: nothing, or a see-through black over white pages. Over the desktop: nothing.
    void Render()
    {
        bool changed = redraw, any = false;
        redraw = false;
        Shade shade = null;
        for (int x = 0; x < held.Length; x++)
        {
            IntPtr window = owner[x];
            if (x == 0 || window != owner[x - 1]) { shade = null; if (window != IntPtr.Zero) shades.TryGetValue(window, out shade); }
            double dark = shade == null ? 0 : shade.Darkness;
            int cover, under;
            if (window == IntPtr.Zero || held[x] == Hole) cover = under = 0;
            else if (real[x]) { cover = 0; under = (int)Math.Round(dark * 255) << 24; }
            else if (!Settings.ContinueColors) cover = under = 0;   // turned off: what is behind shows
            else cover = under = Darker(held[x], 1 - dark);
            if (coverRow[x] != cover || underRow[x] != under) { coverRow[x] = cover; underRow[x] = under; changed = true; }
            any |= cover != 0 || under != 0;
        }
        if (!any) { if (Visible) Hide(); return; }
        if (changed || !Visible) Draw();
        if (!Visible) Show();
    }

    static int Darker(int c, double keep)
    {
        if (keep >= 1) return c | unchecked((int)0xFF000000);
        return unchecked((int)0xFF000000) | ((int)(((c >> 16) & 255) * keep) << 16)
            | ((int)(((c >> 8) & 255) * keep) << 8) | (int)((c & 255) * keep);
    }

    // Hands the rows to Windows as a picture with see-through parts. Windows keeps showing it until the
    // next one, so nothing is painted in between and nothing flickers.
    void Draw()
    {
        int width = area.Width, height = area.Height + Cover;
        if (picture == IntPtr.Zero || pictureWidth != width || pictureHeight != height)
        {
            if (memory == IntPtr.Zero) memory = Native.CreateCompatibleDC(IntPtr.Zero);
            var info = new Native.BITMAPINFOHEADER();
            info.Size = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            info.Width = width;
            info.Height = -height;   // top row first
            info.Planes = 1;
            info.BitCount = 32;
            IntPtr fresh = Native.CreateDIBSection(memory, ref info, 0, out pictureBits, IntPtr.Zero, 0);
            if (fresh == IntPtr.Zero) return;
            IntPtr old = Native.SelectObject(memory, fresh);
            if (original == IntPtr.Zero) original = old; else Native.DeleteObject(old);
            picture = fresh;
            pictureWidth = width;
            pictureHeight = height;
        }
        for (int y = 0; y < height; y++)
            Marshal.Copy(y < Cover ? coverRow : underRow, 0, IntPtr.Add(pictureBits, y * width * 4), width);
        var at = new Native.POINT { X = area.Left, Y = area.Top - Cover };
        var size = new Native.SIZE { CX = width, CY = height };
        var from = new Native.POINT();
        var blend = new Native.BLENDFUNCTION { BlendOp = 0 /* AC_SRC_OVER */, SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, memory, ref from, 0, ref blend, 2 /* ULW_ALPHA */);
    }

    protected override void OnPaint(PaintEventArgs e) { }
    protected override void OnPaintBackground(PaintEventArgs e) { }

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

    // Directly under the taskbar, or under the guide bar and shadows when they show.
    void PlaceUnderTaskbar()
    {
        if (!Visible) return;
        IntPtr above = decor.Visible ? decor.Handle : bar;
        if (Native.GetWindow(above, GW_HWNDNEXT) == Handle) return;
        Native.SetWindowPos(Handle, above, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            running = false;
            wake.Set();
            watcher.Join(1000);
            fade.Dispose();
            decor.Dispose();
        }
        if (original != IntPtr.Zero) Native.SelectObject(memory, original);
        if (picture != IntPtr.Zero) Native.DeleteObject(picture);
        if (memory != IntPtr.Zero) Native.DeleteDC(memory);
        original = picture = memory = IntPtr.Zero;
        base.Dispose(disposing);
    }
}

// The looks chosen in the Settings window, drawn behind the taskbar's icons: a see-through guide bar,
// shadows behind the icons and text, a shadow along the top of the taskbar, and one cast above it over
// the app. It sits directly under the taskbar and over the extension, so it shows over the app or the
// page but under the icons. Clicks pass straight through it.
//
// The icons' shadows come from a copy of the taskbar on its own, without what is behind it. Windows
// draws that copy on black, so whatever is brighter than the taskbar's own faint button plates is an
// icon or text. It is copied on another thread: every second or so while the PC is in use, soon after
// windows come and go, and when the clock's minute changes.
sealed class Decor : Form
{
    const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80;
    const int WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
    const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, GW_HWNDNEXT = 2;
    const uint PW_RENDERFULLCONTENT = 2;
    const double LiftDark = 0.35;   // the shadow above the taskbar at its darkest, right next to it
    const double TopDark = 0.4;     // the shadow along the top of the taskbar at its darkest
    const int Plate = 96;           // brightness (0-255) of the taskbar's button plates and the search box's
                                    // outline, or less: these get no shadow

    readonly IntPtr bar;
    Rectangle area;        // the taskbar, when last drawn
    int above;             // rows drawn above the taskbar: the shadow over the app
    int made = -1;         // the Settings.Version the backdrop was made for
    int[] backdrop;        // the guide bar and the edge shadows, premultiplied, top row first
    int[] canvas;          // the backdrop with the icons' shadows on it: what is handed to Windows
    byte[] iconShade;      // the icons' shadow over the taskbar, a byte a pixel; null until copied
    bool glow;             // a light taskbar: its dark icons get a light glow instead of a shadow
    IntPtr memory, picture, pictureBits, original;
    int pictureWidth, pictureHeight;

    readonly Thread copier;
    readonly object gate = new object();
    readonly AutoResetEvent wake = new AutoResetEvent(false);
    Rectangle copyArea;           // guarded by gate; empty while icon shadows are off or not shown
    volatile bool running = true, recopy;
    volatile int poked;           // when a window last came, went or was switched to

    public Decor(IntPtr taskbar)
    {
        bar = taskbar;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        GC.KeepAlive(Handle);   // created now, so the copier can hand shadows to this thread
        copier = new Thread(Copy) { IsBackground = true, Name = "Taskbar icon copier" };
        copier.Start();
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

    protected override void OnPaint(PaintEventArgs e) { }
    protected override void OnPaintBackground(PaintEventArgs e) { }

    static bool Wanted { get { return Settings.GuideBar || Settings.IconShadows || Settings.TopShadow || Settings.LiftShadow; } }

    // Shows the chosen looks over this taskbar, or nothing when none is chosen.
    public void ShowOver(Rectangle taskbar)
    {
        if (!Wanted) { Pause(); return; }
        if (taskbar != area || made != Settings.Version)
        {
            if (taskbar != area) { iconShade = null; recopy = true; }
            area = taskbar;
            made = Settings.Version;
            Prepare();
            Draw();
        }
        lock (gate)
        {
            Rectangle copy = Settings.IconShadows ? area : Rectangle.Empty;
            if (copyArea != copy) { copyArea = copy; wake.Set(); }
        }
        if (!Visible) Show();
        if (Native.GetWindow(bar, GW_HWNDNEXT) != Handle)
            Native.SetWindowPos(Handle, bar, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public void Pause()
    {
        lock (gate) copyArea = Rectangle.Empty;
        if (Visible) Hide();
    }

    // A window came, went or was switched to: the taskbar's buttons change, so it is copied again soon.
    public void Poke()
    {
        poked = Environment.TickCount;
        wake.Set();
    }

    // How dark the shadow above the taskbar is (0-1), d rows above its top (1: the row just above it).
    public double LiftAt(int d)
    {
        if (!Visible || d < 1 || d > above) return 0;
        return LiftByte(d) / 255.0;
    }

    int LiftByte(int d) { return (int)Math.Round(255 * LiftDark * Square(1 - (d - 0.5) / above)); }

    static double Square(double v) { return v * v; }

    // What changes only with the settings or the taskbar's size: the guide bar and the shadows along the
    // top of the taskbar and above it. The taskbar is 48 pixels tall at 100% scaling; sizes follow it.
    void Prepare()
    {
        double scale = area.Height / 48.0;
        above = Settings.LiftShadow ? Math.Max(4, (int)Math.Round(12 * scale)) : 0;
        int width = area.Width, height = area.Height + above;
        backdrop = new int[width * height];
        canvas = new int[width * height];
        glow = Settings.LightTaskbar();

        for (int d = 1; d <= above; d++)
            Fill(backdrop, (above - d) * width, width, LiftByte(d) << 24);

        if (Settings.GuideBar)
        {
            Color color = Settings.GuideRgb();
            double opacity = Settings.GuideOpacity / 100.0;
            if (!Settings.GuideRounded)
                for (int y = 0; y < area.Height; y++) Fill(backdrop, (above + y) * width, width, Premultiplied(color, opacity));
            else
            {
                // A little in from every edge, with round ends.
                double inX = 6 * scale, inY = 4 * scale, radius = Math.Min(8 * scale, area.Height / 2.0 - inY);
                for (int y = 0; y < area.Height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        double cover = RoundedCover(x + 0.5, y + 0.5, inX, inY, width - inX, area.Height - inY, radius);
                        if (cover > 0) backdrop[(above + y) * width + x] = Premultiplied(color, opacity * cover);
                    }
            }
        }

        if (Settings.TopShadow)
        {
            int rows = Math.Max(3, (int)Math.Round(10 * scale));
            for (int y = 0; y < rows && y < area.Height; y++)
            {
                int shade = (int)Math.Round(255 * TopDark * Square(1 - (y + 0.5) / rows)) << 24;
                for (int x = 0, i = (above + y) * width; x < width; x++, i++) backdrop[i] = Over(shade, backdrop[i]);
            }
        }
    }

    static void Fill(int[] pixels, int start, int count, int color)
    {
        for (int i = start; i < start + count; i++) pixels[i] = color;
    }

    static int Premultiplied(Color c, double opacity)
    {
        int a = (int)Math.Round(255 * opacity);
        return (a << 24) | ((c.R * a + 127) / 255 << 16) | ((c.G * a + 127) / 255 << 8) | (c.B * a + 127) / 255;
    }

    // One premultiplied color over another.
    static int Over(int top, int under)
    {
        int keep = 255 - ((top >> 24) & 255);
        if (keep == 255) return under;
        int a = ((top >> 24) & 255) + (((under >> 24) & 255) * keep + 127) / 255;
        int r = ((top >> 16) & 255) + (((under >> 16) & 255) * keep + 127) / 255;
        int g = ((top >> 8) & 255) + (((under >> 8) & 255) * keep + 127) / 255;
        int b = (top & 255) + ((under & 255) * keep + 127) / 255;
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    // How much of the pixel centered on (x, y) a rounded rectangle covers, with smooth edges.
    static double RoundedCover(double x, double y, double left, double top, double right, double bottom, double radius)
    {
        double qx = Math.Abs(x - (left + right) / 2) - ((right - left) / 2 - radius);
        double qy = Math.Abs(y - (top + bottom) / 2) - ((bottom - top) / 2 - radius);
        double outside = Math.Sqrt(Square(Math.Max(qx, 0)) + Square(Math.Max(qy, 0)));
        double distance = outside + Math.Min(Math.Max(qx, qy), 0) - radius;
        return Math.Max(0, Math.Min(1, 0.5 - distance));
    }

    // Puts the icons' shadows on the backdrop and hands the picture to Windows.
    void Draw()
    {
        int width = area.Width, height = area.Height + above;
        Array.Copy(backdrop, canvas, canvas.Length);
        byte[] shade = iconShade;
        if (Settings.IconShadows && shade != null && shade.Length == width * area.Height)
        {
            int strength = Settings.ShadowStrength;
            for (int i = 0, j = above * width; i < shade.Length; i++, j++)
            {
                if (shade[i] == 0) continue;
                int a = Math.Min(strength * 255 / 100, shade[i] * 2);   // strength: how dark it gets at most
                canvas[j] = Over(glow ? a * 0x01010101 : a << 24, canvas[j]);
            }
        }

        if (picture == IntPtr.Zero || pictureWidth != width || pictureHeight != height)
        {
            if (memory == IntPtr.Zero) memory = Native.CreateCompatibleDC(IntPtr.Zero);
            var info = new Native.BITMAPINFOHEADER();
            info.Size = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            info.Width = width;
            info.Height = -height;   // top row first
            info.Planes = 1;
            info.BitCount = 32;
            IntPtr fresh = Native.CreateDIBSection(memory, ref info, 0, out pictureBits, IntPtr.Zero, 0);
            if (fresh == IntPtr.Zero) return;
            IntPtr old = Native.SelectObject(memory, fresh);
            if (original == IntPtr.Zero) original = old; else Native.DeleteObject(old);
            picture = fresh;
            pictureWidth = width;
            pictureHeight = height;
        }
        Marshal.Copy(canvas, 0, pictureBits, canvas.Length);
        var at = new Native.POINT { X = area.Left, Y = area.Top - above };
        var size = new Native.SIZE { CX = width, CY = height };
        var from = new Native.POINT();
        var blend = new Native.BLENDFUNCTION { BlendOp = 0 /* AC_SRC_OVER */, SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, memory, ref from, 0, ref blend, 2 /* ULW_ALPHA */);
    }

    void OnShade(byte[] shade, Rectangle at)
    {
        if (IsDisposed || at != area) return;
        iconShade = shade;
        if (Visible && Settings.IconShadows) Draw();
    }

    // The copier thread.
    void Copy()
    {
        IntPtr dc = Native.CreateCompatibleDC(IntPtr.Zero), bitmap = IntPtr.Zero, bits = IntPtr.Zero, first = IntPtr.Zero;
        int width = 0, height = 0, next = 0, followUps = 0;
        int[] pixels = null;
        byte[] last = null;   // what cast a shadow in the last copy
        while (running)
        {
            Rectangle at;
            lock (gate) at = copyArea;
            if (at.IsEmpty) { last = null; wake.WaitOne(); next = Environment.TickCount; continue; }
            int wait = unchecked(next - Environment.TickCount);
            if (wait > 0)
            {
                if (wake.WaitOne(wait))
                {
                    // Let the taskbar move its buttons first, then look a few times while they settle.
                    if (unchecked(Environment.TickCount - poked) < 100) { next = poked + 120; followUps = 3; }
                    else if (recopy) next = Environment.TickCount;
                }
                continue;
            }

            if (at.Width != width || at.Height != height)
            {
                var info = new Native.BITMAPINFOHEADER();
                info.Size = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                info.Width = at.Width;
                info.Height = -at.Height;   // top row first
                info.Planes = 1;
                info.BitCount = 32;
                IntPtr fresh = Native.CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
                if (fresh == IntPtr.Zero) { next = Environment.TickCount + 2000; continue; }
                IntPtr old = Native.SelectObject(dc, fresh);
                if (first == IntPtr.Zero) first = old; else Native.DeleteObject(old);
                bitmap = fresh;
                width = at.Width;
                height = at.Height;
                pixels = new int[width * height];
                last = null;
            }
            next = Environment.TickCount + (followUps > 0 ? 350 : Period(at));
            if (followUps > 0) followUps--;
            if (!Native.PrintWindow(bar, dc, PW_RENDERFULLCONTENT)) continue;
            Native.GdiFlush();
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            // Most copies differ only in a button's faint hover plate, or not at all: nothing to redo.
            byte[] casting = Casting(pixels);
            if (last != null && !recopy && Same(casting, last)) continue;
            recopy = false;
            last = casting;
            byte[] shade = Soften(casting, width, height, height / 48.0);
            try { BeginInvoke(new Action<byte[], Rectangle>(OnShade), shade, at); }
            catch (InvalidOperationException) { break; }   // closing
        }
        if (first != IntPtr.Zero) Native.SelectObject(dc, first);
        if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
        Native.DeleteDC(dc);
    }

    // Time until the next copy: soon while the mouse is on the taskbar, a second while the PC is in use,
    // a few seconds otherwise; and just after the clock's minute changes.
    static int Period(Rectangle at)
    {
        Native.POINT p;
        if (Native.GetCursorPos(out p) && at.Contains(p.X, p.Y)) return 400;
        DateTime time = DateTime.Now;
        int toMinute = 60200 - (time.Second * 1000 + time.Millisecond);
        return Math.Min(Extension.IdleTime() < 60000 ? 1000 : 4000, toMinute);
    }

    // What casts a shadow, from the taskbar drawn on black: what is brighter than the button plates.
    static byte[] Casting(int[] pixels)
    {
        var casting = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            int c = pixels[i];
            int bright = Math.Max((c >> 16) & 255, Math.Max((c >> 8) & 255, c & 255));
            if (bright > Plate) casting[i] = (byte)Math.Min(255, (bright - Plate) * 3);
        }
        return casting;
    }

    static bool Same(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // The icons' shadow: what casts one, made a little bigger, softened, and moved down a little.
    static byte[] Soften(byte[] casting, int width, int height, double scale)
    {
        var shade = (byte[])casting.Clone();
        var spare = new byte[shade.Length];
        Spread(shade, spare, width, height);
        int soft = Math.Max(1, (int)Math.Round(2 * scale));
        for (int pass = 0; pass < 2; pass++)
        {
            BlurRows(shade, spare, width, height, soft);
            BlurColumns(spare, shade, width, height, soft);
        }
        int drop = Math.Max(1, (int)Math.Round(scale)) * width;
        Array.Clear(spare, 0, drop);
        Array.Copy(shade, 0, spare, drop, shade.Length - drop);
        return spare;
    }

    // Each pixel becomes the brightest of itself and its 8 neighbours: one pixel bigger all round.
    static void Spread(byte[] a, byte[] spare, int width, int height)
    {
        for (int y = 0; y < height; y++)
            for (int x = 0, i = y * width; x < width; x++, i++)
            {
                byte m = a[i];
                if (x > 0 && a[i - 1] > m) m = a[i - 1];
                if (x < width - 1 && a[i + 1] > m) m = a[i + 1];
                spare[i] = m;
            }
        for (int y = 0; y < height; y++)
            for (int x = 0, i = y * width; x < width; x++, i++)
            {
                byte m = spare[i];
                if (y > 0 && spare[i - width] > m) m = spare[i - width];
                if (y < height - 1 && spare[i + width] > m) m = spare[i + width];
                a[i] = m;
            }
    }

    // The average of the pixels within r on either side, along rows and then along columns.
    static void BlurRows(byte[] from, byte[] to, int width, int height, int r)
    {
        int size = 2 * r + 1;
        for (int y = 0; y < height; y++)
        {
            int row = y * width, sum = 0;
            for (int x = 0; x <= r && x < width; x++) sum += from[row + x];
            for (int x = 0; x < width; x++)
            {
                to[row + x] = (byte)((sum + size / 2) / size);
                if (x + r + 1 < width) sum += from[row + x + r + 1];
                if (x - r >= 0) sum -= from[row + x - r];
            }
        }
    }

    static void BlurColumns(byte[] from, byte[] to, int width, int height, int r)
    {
        int size = 2 * r + 1;
        for (int x = 0; x < width; x++)
        {
            int sum = 0;
            for (int y = 0; y <= r && y < height; y++) sum += from[y * width + x];
            for (int y = 0; y < height; y++)
            {
                to[y * width + x] = (byte)((sum + size / 2) / size);
                if (y + r + 1 < height) sum += from[(y + r + 1) * width + x];
                if (y - r >= 0) sum -= from[(y - r) * width + x];
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            running = false;
            wake.Set();
            copier.Join(1000);
        }
        if (original != IntPtr.Zero) Native.SelectObject(memory, original);
        if (picture != IntPtr.Zero) Native.DeleteObject(picture);
        if (memory != IntPtr.Zero) Native.DeleteDC(memory);
        original = picture = memory = IntPtr.Zero;
        base.Dispose(disposing);
    }
}

// A hidden top-level window: message-only windows do not receive the broadcasts needed here.
sealed class App : NativeWindow, IDisposable
{
    public const string WindowTitle = "TaskbarUnderlap.Host";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "TaskbarUnderlap";
    const int WM_CLOSE = 0x10, WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E, WM_DWMCOLORIZATIONCOLORCHANGED = 0x320;
    public const int WM_STARTED_AGAIN = 0x8001;   // WM_APP + 1: someone opened the program while it runs
    const int WM_CHECK_NOW = 0x8002;               // WM_APP + 2: a window was just changed here
    bool checkPosted;
    const uint EVENT_SYSTEM_FOREGROUND = 0x3, EVENT_SYSTEM_MOVESIZESTART = 0xA, EVENT_SYSTEM_MOVESIZEEND = 0xB;
    const uint EVENT_SYSTEM_MINIMIZESTART = 0x16, EVENT_SYSTEM_MINIMIZEEND = 0x17;
    const uint EVENT_OBJECT_NAMECHANGE = 0x800C, EVENT_OBJECT_CLOAKED = 0x8017, EVENT_OBJECT_UNCLOAKED = 0x8018;
    const uint WINEVENT_SKIPOWNPROCESS = 0x2;

    // Time between checks: quick while the PC is in use, slower when nobody is scrolling. While a
    // full-screen app covers the taskbar, often enough to come back soon after it ends, which a video
    // can do with nobody touching the PC.
    const int InUse = 150, FullScreen = 250, Watching = 750, Away = 2000;

    readonly uint taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
    readonly NotifyIcon tray = new NotifyIcon();
    readonly System.Windows.Forms.Timer checkTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer taskbarTimer = new System.Windows.Forms.Timer();
    readonly Dictionary<IntPtr, Extension> extensions = new Dictionary<IntPtr, Extension>();
    readonly ToolStripMenuItem settingsItem = new ToolStripMenuItem("Settings\u2026");
    readonly ToolStripMenuItem enabledItem = new ToolStripMenuItem("Turned on");
    readonly ToolStripMenuItem startupItem = new ToolStripMenuItem("Start with Windows");
    readonly ToolStripMenuItem underItem = new ToolStripMenuItem("Apps shown under the taskbar");
    readonly ContextMenuStrip appsMenu = new ContextMenuStrip();   // the same list, from the Settings window
    readonly Native.WinEventProc windowChanged, windowRenamed, windowCloaked;
    readonly IntPtr[] hooks;
    readonly IntPtr iconHandle;
    SettingsWindow settingsWindow;
    bool autoHide;

    public App()
    {
        CreateHandle(new CreateParams { Caption = WindowTitle });

        settingsItem.Font = new Font(settingsItem.Font, FontStyle.Bold);   // what a double-click opens
        settingsItem.Click += delegate { ShowSettings(); };
        enabledItem.Click += delegate { SetEnabled(!Settings.On); };
        startupItem.Click += delegate { ToggleStartup(); };
        var exit = new ToolStripMenuItem("Exit");
        exit.Click += delegate { Application.ExitThread(); };

        var menu = new ContextMenuStrip();
        underItem.DropDownItems.Add(new ToolStripMenuItem("\u2026"));   // filled in when opened
        underItem.DropDownOpening += delegate { FillApps(underItem.DropDownItems); };
        menu.Items.AddRange(new ToolStripItem[] { settingsItem, new ToolStripSeparator(), enabledItem, underItem, startupItem,
            new ToolStripSeparator(), exit });
        menu.Opening += delegate
        {
            enabledItem.Checked = Settings.On;
            underItem.Enabled = Settings.PagesUnder;
            startupItem.Checked = StartsWithWindows();
        };

        using (Bitmap image = DrawIcon()) iconHandle = image.GetHicon();
        tray.Icon = Icon.FromHandle(iconHandle);
        tray.Text = "Taskbar Underlap";
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { ShowSettings(); };
        tray.Visible = true;
        Settings.Changed = delegate
        {
            foreach (Extension extension in extensions.Values) extension.Restyle();
            CheckAll();
        };

        // Monitors and Explorer restarts come with messages, but look now and then as well.
        taskbarTimer.Interval = 2000;
        taskbarTimer.Tick += delegate { MatchTaskbars(); Underneath.Scan(); };
        taskbarTimer.Start();
        checkTimer.Interval = InUse;
        checkTimer.Tick += delegate { CheckAll(); };
        checkTimer.Start();
        // Switching, moving or restoring a window: check now, and quickly for a moment after,
        // since the app may still be drawing.
        windowChanged = (hook, ev, hwnd, obj, child, thread, time) =>
        {
            if (obj != 0 || child != 0) return;   // OBJID_WINDOW, CHILDID_SELF
            foreach (Extension extension in extensions.Values) extension.Poke();
            if (ev == EVENT_SYSTEM_MOVESIZESTART) { Underneath.MoveStarted(hwnd); return; }
            if (ev == EVENT_SYSTEM_MINIMIZESTART) { Underneath.Minimizing(hwnd); return; }
            Extension.LastWindowChange = Environment.TickCount;
            if (ev == EVENT_SYSTEM_MOVESIZEEND) Underneath.MoveEnded(hwnd); else Underneath.Look(hwnd);
            CheckAll();
        };
        // A window's own title changing (not a button's or a web page's text): Chrome and Edge retitle
        // their window when switching tabs. Only noted here, as titles can change often.
        windowRenamed = (hook, ev, hwnd, obj, child, thread, time) =>
        {
            if (obj != 0 || child != 0 || hwnd == IntPtr.Zero) return;   // OBJID_WINDOW, CHILDID_SELF
            Extension.RenamedWindow = hwnd;
            Extension.LastRename = Environment.TickCount;
        };
        // A window hidden or shown again by Windows, as when switching virtual desktops: the strip over a
        // full-size browser goes with it.
        windowCloaked = (hook, ev, hwnd, obj, child, thread, time) =>
        {
            if (obj == 0 && child == 0) Underneath.KeepStrips();
        };
        hooks = new[] { EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_MOVESIZESTART, EVENT_SYSTEM_MOVESIZEEND,
                EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND }.Select(
            ev => Native.SetWinEventHook(ev, ev, IntPtr.Zero, windowChanged, 0, 0, 0))
            .Concat(new[] { Native.SetWinEventHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero,
                windowRenamed, 0, 0, WINEVENT_SKIPOWNPROCESS),
                Native.SetWinEventHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED, IntPtr.Zero,
                windowCloaked, 0, 0, WINEVENT_SKIPOWNPROCESS) }).ToArray();
        // A window changed here: checked as soon as this change is done (not in the middle of it),
        // and quickly for a moment after.
        Underneath.Changed = delegate
        {
            Extension.LastWindowChange = Environment.TickCount;
            if (checkTimer.Interval != InUse) checkTimer.Interval = InUse;
            if (!checkPosted) checkPosted = Native.PostMessage(Handle, WM_CHECK_NOW, IntPtr.Zero, IntPtr.Zero);
        };
        MatchTaskbars();
        Underneath.Scan();
    }

    void CheckAll()
    {
        Underneath.On = !autoHide && Settings.On && Settings.PagesUnder;
        if (!Underneath.On) Underneath.ReleaseAll(); else Underneath.KeepStrips();
        bool busy = false, covered = false;
        foreach (Extension extension in extensions.Values)
        {
            // An auto-hidden taskbar slides over the app itself, so there is nothing to extend.
            if (autoHide || !Settings.On) extension.Pause();
            else
            {
                extension.Check();
                covered |= extension.Covered;
            }
            busy |= extension.Busy;
        }

        var input = new Native.LASTINPUTINFO();
        input.Size = Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
        Native.GetLastInputInfo(ref input);
        int idle = unchecked(Environment.TickCount - input.Time);
        bool recent = unchecked(Environment.TickCount - Extension.LastWindowChange) < 2000;
        int next = busy || recent || idle < 2000 ? InUse : covered ? FullScreen : idle < 60000 ? Watching : Away;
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
        Settings.On = on;
        Settings.Apply();
        if (settingsWindow != null && !settingsWindow.IsDisposed) settingsWindow.Fill();
    }

    public void ShowSettings()
    {
        if (settingsWindow == null || settingsWindow.IsDisposed)
            settingsWindow = new SettingsWindow(StartsWithWindows, ToggleStartup, ShowAppsMenu);
        settingsWindow.Fill();
        if (!settingsWindow.Visible) settingsWindow.Show();
        if (settingsWindow.WindowState == FormWindowState.Minimized) settingsWindow.WindowState = FormWindowState.Normal;
        settingsWindow.Activate();
    }

    // Opens the Settings window once the program is up and running.
    public void ShowSettingsSoon() { Native.PostMessage(Handle, WM_STARTED_AGAIN, IntPtr.Zero, IntPtr.Zero); }

    void ShowAppsMenu(Control button)
    {
        FillApps(appsMenu.Items);
        appsMenu.Show(button, new Point(0, button.Height));
    }

    // The apps now along the bottom of the screen, and any chosen before. Checked ones are made full
    // size and show under the taskbar for real; the others stop above it and get the drawn extension.
    void FillApps(ToolStripItemCollection items)
    {
        items.Clear();
        var names = new SortedDictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);   // name shown -> program
        foreach (Extension extension in extensions.Values)
            foreach (IntPtr window in extension.Windows)
            {
                string program = Underneath.ProgramOf(window);
                if (program.Length > 0 && !names.ContainsValue(program)) names[NameOf(Underneath.PathOf(window), program)] = program;
            }
        foreach (string program in Underneath.Chosen())
            if (!names.ContainsValue(program)) names[program] = program;

        if (names.Count == 0)
            items.Add(new ToolStripMenuItem("Open an app full size to list it here") { Enabled = false });
        foreach (KeyValuePair<string, string> pair in names)
        {
            string program = pair.Value;
            var item = new ToolStripMenuItem(pair.Key) { Checked = Underneath.Wants(program) };
            item.Click += delegate { Underneath.Choose(program, !Underneath.Wants(program)); CheckAll(); };
            items.Add(item);
        }
    }

    static string NameOf(string path, string program)
    {
        try
        {
            string name = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription;
            if (!string.IsNullOrEmpty(name) && name.Trim().Length > 0) return name.Trim();
        }
        catch (Exception) { }
        return program;
    }

    static string OwnCommand() { return "\"" + Application.ExecutablePath + "\""; }

    static string StartupCommand()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
            return key == null ? null : key.GetValue(RunName) as string;
    }

    static bool StartsWithWindows() { return StartupCommand() == OwnCommand(); }

    static void ToggleStartup()
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (StartsWithWindows()) key.DeleteValue(RunName, false);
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
        if (m.Msg == WM_CHECK_NOW) { checkPosted = false; CheckAll(); return; }
        if (m.Msg == WM_STARTED_AGAIN) { ShowSettings(); return; }   // opened again from a shortcut
        base.WndProc(ref m);
        // Windows' theme or accent color may have changed: the guide bar and shadows use them.
        if (m.Msg == WM_SETTINGCHANGE || m.Msg == WM_DWMCOLORIZATIONCOLORCHANGED) Settings.Touch();
        if (m.Msg == WM_SETTINGCHANGE || m.Msg == WM_DISPLAYCHANGE || m.Msg == (int)taskbarCreated) MatchTaskbars();
    }

    public void Dispose()
    {
        if (settingsWindow != null) settingsWindow.Dispose();
        Settings.Changed = null;
        Underneath.On = false;
        Underneath.Changed = null;
        Underneath.ReleaseAll();   // full-size windows are maximized again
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

// The Settings window. Every change shows at once and is saved; there is nothing to confirm.
sealed class SettingsWindow : Form
{
    readonly CheckBox on = Box("Turn on Taskbar Underlap");
    readonly CheckBox startup = Box("Start with Windows");
    readonly CheckBox pages = Box("Show web pages under the taskbar");
    readonly Button apps = new Button { Text = "Choose apps\u2026", AutoSize = true };
    readonly CheckBox colors = Box("Continue the colors of other apps");
    readonly ComboBox darken = Choice(Settings.DarkenNames);
    readonly CheckBox guide = Box("Show a guide bar behind the taskbar icons");
    readonly Label colorCaption = Caption("Color:");
    readonly ComboBox color = Choice(Settings.ColorNames);
    readonly Label opacityCaption = Caption("Opacity:");
    readonly TrackBar opacity = Slider(10, 90);
    readonly Label opacityValue = Value();
    readonly CheckBox rounded = Box("Rounded, with a small gap around it");
    readonly CheckBox shadows = Box("Behind the taskbar icons and text");
    readonly Label strengthCaption = Caption("Strength:");
    readonly TrackBar strength = Slider(20, 100);
    readonly Label strengthValue = Value();
    readonly CheckBox top = Box("Along the top of the taskbar");
    readonly CheckBox lift = Box("Above the taskbar, over the app");
    readonly Func<bool> startsWithWindows;
    readonly Action toggleStartup;
    bool filling;   // the controls are being set from the settings, not by the user

    public SettingsWindow(Func<bool> startsWithWindows, Action toggleStartup, Action<Control> chooseApps)
    {
        this.startsWithWindows = startsWithWindows;
        this.toggleStartup = toggleStartup;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        Text = "Taskbar Underlap settings";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var title = new Label { Text = "Taskbar Underlap", AutoSize = true, Font = new Font(Font.FontFamily, 13F), Margin = new Padding(0, 0, 0, 2) };
        var reset = new Button { Text = "Reset to defaults", AutoSize = true, Anchor = AnchorStyles.Left };
        var close = new Button { Text = "Close", AutoSize = true, Anchor = AnchorStyles.Right };
        var buttons = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.Controls.Add(reset);
        buttons.Controls.Add(close);

        // Two columns: what is under the taskbar on the left, how the taskbar looks on the right.
        var left = Column(
            Group("General", on, startup),
            Group("Under the taskbar",
                Grid(0, new Control[] { pages, apps }),
                Note("Maximized browsers are made as big as the screen, so the page itself shows through the clear taskbar.", 20),
                colors,
                Note("Other apps stop above the taskbar, and their background color carries on under it.", 20),
                Grid(0, new Control[] { Caption("Darken behind white pages:"), darken }),
                Note("Keeps the taskbar's white icons readable over white apps and pages.", 0)));
        var right = Column(
            Group("Guide bar",
                guide,
                Note("A see-through bar behind the taskbar, for when you'd rather the icons didn't float over the page.", 20),
                Grid(20, new Control[] { colorCaption, color }, new Control[] { opacityCaption, opacity, opacityValue }),
                Grid(20, new Control[] { rounded })),
            Group("Shadows",
                shadows,
                Grid(20, new Control[] { strengthCaption, strength, strengthValue }),
                top,
                lift,
                Note("A soft shadow over the bottom of the app, as if the taskbar floated above it.", 20)));
        var root = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14, 10, 14, 12) };
        root.Controls.Add(title);
        root.SetColumnSpan(title, 2);
        Label subtitle = Note("Changes show right away and are kept.", 0);
        root.Controls.Add(subtitle);
        root.SetColumnSpan(subtitle, 2);
        left.Margin = new Padding(0, 0, 8, 0);
        root.Controls.Add(left);
        root.Controls.Add(right);
        root.Controls.Add(buttons);
        root.SetColumnSpan(buttons, 2);
        Controls.Add(root);
        AcceptButton = close;
        CancelButton = close;

        on.CheckedChanged += delegate { Change(() => Settings.On = on.Checked); };
        startup.CheckedChanged += delegate { if (!filling && startup.Checked != startsWithWindows()) toggleStartup(); };
        pages.CheckedChanged += delegate { Change(() => Settings.PagesUnder = pages.Checked); };
        apps.Click += delegate { chooseApps(apps); };
        colors.CheckedChanged += delegate { Change(() => Settings.ContinueColors = colors.Checked); };
        darken.SelectedIndexChanged += delegate { Change(() => Settings.Darken = Settings.DarkenLevels[Math.Max(0, darken.SelectedIndex)]); };
        guide.CheckedChanged += delegate { Change(() => Settings.GuideBar = guide.Checked); };
        color.SelectedIndexChanged += delegate { Change(() => Settings.GuideColor = Math.Max(0, color.SelectedIndex)); };
        opacity.ValueChanged += delegate
        {
            opacityValue.Text = opacity.Value + "%";
            Change(() => Settings.GuideOpacity = opacity.Value);
        };
        rounded.CheckedChanged += delegate { Change(() => Settings.GuideRounded = rounded.Checked); };
        shadows.CheckedChanged += delegate { Change(() => Settings.IconShadows = shadows.Checked); };
        strength.ValueChanged += delegate
        {
            strengthValue.Text = strength.Value + "%";
            Change(() => Settings.ShadowStrength = strength.Value);
        };
        top.CheckedChanged += delegate { Change(() => Settings.TopShadow = top.Checked); };
        lift.CheckedChanged += delegate { Change(() => Settings.LiftShadow = lift.Checked); };
        reset.Click += delegate
        {
            Settings.Defaults();
            Settings.Apply();
            Fill();
        };
        close.Click += delegate { Close(); };
        ResumeLayout();
    }

    // Sets every control from the settings.
    public void Fill()
    {
        filling = true;
        on.Checked = Settings.On;
        startup.Checked = startsWithWindows();
        pages.Checked = Settings.PagesUnder;
        colors.Checked = Settings.ContinueColors;
        darken.SelectedIndex = Nearest(Settings.DarkenLevels, Settings.Darken);
        guide.Checked = Settings.GuideBar;
        color.SelectedIndex = Settings.GuideColor;
        opacity.Value = Math.Max(opacity.Minimum, Math.Min(opacity.Maximum, Settings.GuideOpacity));
        opacityValue.Text = opacity.Value + "%";
        rounded.Checked = Settings.GuideRounded;
        shadows.Checked = Settings.IconShadows;
        strength.Value = Math.Max(strength.Minimum, Math.Min(strength.Maximum, Settings.ShadowStrength));
        strengthValue.Text = strength.Value + "%";
        top.Checked = Settings.TopShadow;
        lift.Checked = Settings.LiftShadow;
        filling = false;
        EnableParts();
    }

    void Change(Action change)
    {
        if (filling) return;
        change();
        Settings.Apply();
        EnableParts();
    }

    // The options that only matter while the one above them is on.
    void EnableParts()
    {
        apps.Enabled = pages.Checked;
        foreach (Control part in new Control[] { colorCaption, color, opacityCaption, opacity, opacityValue, rounded }) part.Enabled = guide.Checked;
        foreach (Control part in new Control[] { strengthCaption, strength, strengthValue }) part.Enabled = shadows.Checked;
    }

    static int Nearest(int[] levels, int value)
    {
        int best = 0;
        for (int i = 1; i < levels.Length; i++)
            if (Math.Abs(levels[i] - value) < Math.Abs(levels[best] - value)) best = i;
        return best;
    }

    static CheckBox Box(string text) { return new CheckBox { Text = text, AutoSize = true, Margin = new Padding(3, 3, 3, 1) }; }

    static ComboBox Choice(string[] names)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        box.Items.AddRange(names);
        return box;
    }

    static TrackBar Slider(int min, int max)
    {
        return new TrackBar { Minimum = min, Maximum = max, SmallChange = 5, LargeChange = 10, TickStyle = TickStyle.None,
            AutoSize = false, Width = 160, Height = 26 };
    }

    static Label Value() { return new Label { AutoSize = true, Text = "100%", MinimumSize = new Size(40, 0) }; }

    static Label Caption(string text) { return new Label { Text = text, AutoSize = true }; }

    // Gray words under an option, saying what it does.
    static Label Note(string text, int indent)
    {
        return new Label { Text = text, AutoSize = true, MaximumSize = new Size(360, 0), ForeColor = SystemColors.GrayText,
            Margin = new Padding(3 + indent, 0, 3, 6) };
    }

    // Rows of controls side by side, such as a label and its choice, lined up in columns and on their middles.
    static TableLayoutPanel Grid(int indent, params Control[][] rows)
    {
        int columns = 0;
        foreach (Control[] row in rows) columns = Math.Max(columns, row.Length);
        var grid = new TableLayoutPanel { ColumnCount = columns, RowCount = rows.Length, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(indent, 0, 0, 0) };
        for (int r = 0; r < rows.Length; r++)
            for (int c = 0; c < rows[r].Length; c++)
            {
                rows[r][c].Anchor = AnchorStyles.Left;
                grid.Controls.Add(rows[r][c], c, r);
            }
        return grid;
    }

    // Boxes of options one under the other, all as wide as the widest.
    static TableLayoutPanel Column(params Control[] boxes)
    {
        var column = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0) };
        foreach (Control box in boxes) column.Controls.Add(box);
        return column;
    }

    // A box of options, one under the other.
    static GroupBox Group(string title, params Control[] rows)
    {
        var list = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        foreach (Control row in rows) list.Controls.Add(row);
        var box = new GroupBox { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
            Padding = new Padding(8, 6, 8, 6), Margin = new Padding(0, 8, 0, 0) };
        box.Controls.Add(list);
        return box;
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
            if (!first)
            {
                // Opened from a shortcut while already running: the running copy shows its Settings window.
                IntPtr running = Native.FindWindow(null, App.WindowTitle);
                if (running != IntPtr.Zero)
                {
                    uint process;
                    Native.GetWindowThreadProcessId(running, out process);
                    Native.AllowSetForegroundWindow(process);   // so that window can come to the front
                    Native.PostMessage(running, App.WM_STARTED_AGAIN, IntPtr.Zero, IntPtr.Zero);
                }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Settings.Load();
            using (var app = new App())
            {
                // The shortcuts open it with its Settings window; starting with Windows, it stays in the tray.
                if (Array.IndexOf(args, "--settings") >= 0) app.ShowSettingsSoon();
                Application.Run();
            }
            GC.KeepAlive(mutex);
        }
    }
}
