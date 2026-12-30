using System.Diagnostics;
using System.Runtime.InteropServices;

namespace p3rpc.instakill;

/// <summary>
/// A see-through, click-through window over the game that shows the splash and the settings menu, and reads the
/// menu keys. It runs on its own thread and never touches the game's memory.
/// </summary>
public sealed class OverlayWindow
{
    public Config Settings;                                 // swapped whole when the file changes
    private readonly Action<string> _log;
    private readonly object _lock = new();
    private (KillInfo Info, bool Full, long At)? _splash;
    private bool _menu; private long _menuAt; private int _selected;
    private readonly bool[] _down = new bool[256]; private ushort _padWas;

    private readonly PresentHook? _game; private long _version;

    public OverlayWindow(Config settings, Action<string> log, PresentHook? game)
    {
        _game = game;
        Settings = settings; _log = log;
        new Thread(() => { try { Run(); } catch (Exception e) { _log("Overlay stopped: " + e.Message); } }) { IsBackground = true, Name = "InstaKillOverlay" }.Start();
    }

    public void Splash(KillInfo info, bool full) { lock (_lock) _splash = (info, full, Stopwatch.GetTimestamp()); }
    /// <summary>The circle on the Shadow he is about to run into. Set by the game's thread on every frame that it is wanted.</summary>
    public sealed record Mark(float X, float Y, float Size, long At, long Since);
    public volatile Mark? Target;
    /// <summary>The whole screen can only be taken over from inside the game.</summary>
    public bool CanTakeOver => _game is { Working: true, FrameW: > 0 };
    public int FrameW => _game?.FrameW ?? 1; public int FrameH => _game?.FrameH ?? 1;
    /// <summary>Called on every pass of this thread, whatever the game is doing.</summary>
    public Action? Watch;
    private readonly Canvas?[] _big = new Canvas?[3]; private int _bigAt;

    private void DrawTakeover(KillInfo info, float age)
    {
        int w = _game!.FrameW, h = _game.FrameH; float fit = MathF.Min(1, MathF.Min((float)InGameDrawer.TexW / w, (float)InGameDrawer.TexH / h));
        int cw = (int)(w * fit), ch = (int)(h * fit);
        ref var c = ref _big[_bigAt++ % _big.Length];                               // three in turn: never paint the one being shown
        if (c == null || c.W != cw || c.H != ch) c = new Canvas(cw, ch, true);
        Takeover.Draw(c, age, info);
        if (_shown && !_inside) Hide();
        _inside = true; _shown = true;
        _game.Current = new Layer { Pixels = c.Pixels, W = cw, H = ch, ShowW = w, ShowH = h, Version = ++_version };
    }

    // ---- the menu ----
    private (string, string, bool)[] Rows()
    {
        var s = Settings; static (string, string, bool) B(string n, bool v) => (n, v ? "ON" : "OFF", v);
        return new[] { B("INSTA-KILL", s.Enabled), B("SPRINT INTO SHADOWS", s.SprintContact), B("SPECIAL: RARE SHADOWS", s.RareShadows), B("SPECIAL: STRONG SHADOWS", s.StrongShadows), B("HITS FROM BEHIND KILL", s.BackHitKills),
            ("LEVELS ABOVE SHADOW", $"< {s.LevelGap} >", false), B("EXP", s.GiveExp), B("YEN", s.GiveMoney), B("ITEMS", s.GiveItems), B("SPRINT TOGGLE", s.SprintToggle), ("KILL EFFECT", $"< {s.Effect.ToString().ToUpperInvariant()} >", false), ("KILL SOUND", s.SoundVolume == 0 ? "< OFF >" : $"< {s.SoundVolume} >", false) };
    }

    private void Change(int row, int dir)
    {
        var s = Settings;
        switch (row)
        {
            case 0: s.Enabled ^= true; break; case 1: s.SprintContact ^= true; break; case 2: s.RareShadows ^= true; break; case 3: s.StrongShadows ^= true; break; case 4: s.BackHitKills ^= true; break;
            case 5: s.LevelGap = Math.Clamp(s.LevelGap + dir, 0, 98); break;
            case 6: s.GiveExp ^= true; break; case 7: s.GiveMoney ^= true; break; case 8: s.GiveItems ^= true; break; case 9: s.SprintToggle ^= true; break; case 10: s.Effect = (KillEffect)(((int)s.Effect + dir + 3) % 3); break;
            case 11: s.SoundVolume = Math.Clamp(s.SoundVolume + dir, 0, 10); KillSound.Play(s.SoundVolume, s.Effect == KillEffect.Full, _log); break;   // let them hear it
        }
        s.Write();
    }

    private bool Pressed(int vk) { bool now = (GetAsyncKeyState(vk) & 0x8000) != 0, was = _down[vk]; _down[vk] = now; return now && !was; }

    private void Input()
    {
        bool f7 = Pressed(0x76), up = Pressed(0x26), dn = Pressed(0x28), lt = Pressed(0x25), rt = Pressed(0x27);
        ushort pad = Pad(), hit = (ushort)(pad & ~_padWas);
        bool sticks = (pad & 0xC0) == 0xC0 && (_padWas & 0xC0) != 0xC0;         // both sticks clicked in
        _padWas = pad;
        if (f7 || sticks) { _menu = !_menu; _menuAt = Stopwatch.GetTimestamp(); return; }
        if (!_menu) return;
        up |= (hit & 1) != 0; dn |= (hit & 2) != 0; lt |= (hit & 4) != 0; rt |= (hit & 8) != 0;
        int n = Rows().Length;
        if (up) _selected = (_selected + n - 1) % n;
        if (dn) _selected = (_selected + 1) % n;
        if (lt) Change(_selected, -1);
        if (rt) Change(_selected, 1);
    }

    private bool _noXInput;
    private ushort Pad()
    {
        if (_noXInput) return 0;
        try { return XInputGetState(0, out var st) == 0 ? st.Buttons : (ushort)0; } catch { _noXInput = true; return 0; }
    }

    // ---- the window ----
    private nint _wnd, _dc, _dib, _bits; private int _w, _h; private bool _shown;
    private WndProc? _proc;

    private void Run()
    {
        SetThreadDpiAwarenessContext(-4);
        _proc = DefWindowProcW;
        var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = GetModuleHandleW(null), lpszClassName = "P3RInstaKillOverlay" };
        RegisterClassExW(ref wc);
        // layered | click-through | topmost | no taskbar button | never takes focus
        _wnd = CreateWindowExW(0x80000 | 0x20 | 0x8 | 0x80 | 0x8000000, wc.lpszClassName, "", 0x80000000, 0, 0, 1, 1, 0, 0, wc.hInstance, 0);
        if (_wnd == 0) { _log($"Overlay window could not be made (error {Marshal.GetLastWin32Error()})"); return; }
        var splash = new Canvas(Art.SplashW, Art.SplashH); var menu = new Canvas(Art.MenuW, Art.MenuH);
        Canvas? ring = null; uint me = (uint)Environment.ProcessId; string menuKey = "";
        int off = 1; try { DwmSetWindowAttribute(_wnd, 3, ref off, 4); } catch { }          // no Windows open/close animation
        (nint, int, int, int, int) placed = default; long placedAt = 0; bool saidSkip = false;
        while (true)
        {
            while (PeekMessageW(out var msg, 0, 0, 0, 1)) { TranslateMessage(ref msg); DispatchMessageW(ref msg); }
            var p = new POINT(); var r = new RECT();
            Watch?.Invoke();
            nint front = GetForegroundWindow(); GetWindowThreadProcessId(front, out uint pid);
            if (pid != me) { Hide(); Thread.Sleep(100); continue; }
            // Only ever sit on the game's own picture. While that window is closing, minimised or being moved, stay hidden,
            // so nothing of ours slides across the desktop.
            bool game = IsGameWindow(front) && GetClientRect(front, out r) && r.Right >= 640 && r.Bottom >= 360 && ClientToScreen(front, ref p);
            if (!game) { if (!saidSkip) { saidSkip = true; _log($"Overlay: hidden over a '{ClassOf(front)}' window"); } if (_shown) _menu = false; Hide(); placed = default; Thread.Sleep(50); continue; }
            var place = (front, p.X, p.Y, r.Right, r.Bottom);
            if (place != placed) { placed = place; placedAt = Stopwatch.GetTimestamp(); Hide(); }
            Input();
            if (Stopwatch.GetElapsedTime(placedAt).TotalMilliseconds < 150) { Thread.Sleep(15); continue; }
            (KillInfo Info, bool Full, long At)? sp; lock (_lock) sp = _splash;
            float age = sp is { } v ? (float)Stopwatch.GetElapsedTime(v.At).TotalSeconds : 99;
            var mark = Target; if (mark != null && Stopwatch.GetElapsedTime(mark.At).TotalSeconds > .12) mark = null;
            if (_menu)
            {
                var rows = Rows(); float t = (float)Stopwatch.GetElapsedTime(_menuAt).TotalSeconds;
                string key = $"{_selected}|{string.Join(",", rows)}|{p.X},{p.Y}|{(t < .25f ? t : 1)}|{_game is { Working: true }}|{_game?.FrameW}x{_game?.FrameH}";
                if (key != menuKey || !_shown) { Art.Menu(menu, rows, _selected, t); if (!Put(menu, (w, h) => (w / 24, (h - menu.H) / 2))) Show(menu, p.X + r.Right / 24, p.Y + (r.Bottom - menu.H) / 2); menuKey = key; }
            }
            else if (sp is { Full: true } && age < Takeover.Seconds && CanTakeOver) { DrawTakeover(sp.Value.Info, age); menuKey = ""; }
            else if (sp is { Full: false } && age < Art.SplashSeconds) { Art.Splash(splash, age, sp.Value.Info.Line()); if (!Put(splash, (w, h) => (w - splash.W, (int)(h * .56f)))) Show(splash, p.X + r.Right - splash.W, p.Y + (int)(r.Bottom * .56f)); menuKey = ""; }
            else if (mark != null && CanTakeOver)
            {
                ring ??= new Canvas(Art.MarkW, Art.MarkW); float s = Art.MarkSize(mark.Size); Art.Mark(ring, (float)Stopwatch.GetElapsedTime(mark.Since).TotalSeconds, s);
                Put(ring, (w, h) => ((int)mark.X - ring.W / 2, (int)mark.Y - ring.H / 2)); menuKey = "";
            }
            else { Hide(); menuKey = ""; }
            Thread.Sleep(mark != null || (sp is { Full: true } && age < Takeover.Seconds) ? 2 : _shown ? 12 : 25);
        }
    }

    private static string ClassOf(nint h) { var c = new char[64]; return new string(c, 0, Math.Max(0, GetClassNameW(h, c, 64))); }
    private static bool IsGameWindow(nint h) => IsWindowVisible(h) && !IsIconic(h) && ClassOf(h) == "UnrealWindow";

    private void Hide() { if (_shown) { if (_game != null) _game.Current = null; ShowWindow(_wnd, 0); _shown = false; } }

    /// <summary>Hands the picture to the in-game drawing. False when that isn't running, so the window must show it.</summary>
    private bool Put(Canvas c, Func<int, int, (int X, int Y)> place)
    {
        bool can = _game is { Working: true, FrameW: > 0 };
        if (can != _inside) { Hide(); _inside = can; }
        if (!can) return false;
        var (x, y) = place(_game!.FrameW, _game.FrameH);
        ref var copy = ref _copies[_copyAt++ % _copies.Length];                 // a few buffers in turn, so the frame never reads one being written
        if (copy == null || copy.Length != c.Pixels.Length) copy = new uint[c.Pixels.Length];
        c.Pixels.CopyTo(copy, 0);
        _game.Current = new Layer { Pixels = copy, W = c.W, H = c.H, X = x, Y = y, ShowW = c.W, ShowH = c.H, Version = ++_version };
        _shown = true;
        return true;
    }
    private bool _inside; private readonly uint[]?[] _copies = new uint[]?[4]; private int _copyAt;

    private unsafe void Show(Canvas c, int x, int y)
    {
        if (_w != c.W || _h != c.H)
        {
            if (_dc != 0) { DeleteDC(_dc); DeleteObject(_dib); }
            _dc = CreateCompatibleDC(0);
            var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = c.W, biHeight = -c.H, biPlanes = 1, biBitCount = 32 };
            _dib = CreateDIBSection(_dc, ref bi, 0, out _bits, 0, 0); SelectObject(_dc, _dib); _w = c.W; _h = c.H;
            if (_bits == 0) { _w = 0; return; }
        }
        fixed (uint* src = c.Pixels) Buffer.MemoryCopy(src, (void*)_bits, c.Pixels.Length * 4L, c.Pixels.Length * 4L);
        var pos = new POINT { X = x, Y = y }; var size = new POINT { X = c.W, Y = c.H }; var zero = new POINT(); int blend = 0x01FF0000;   // per-pixel alpha
        UpdateLayeredWindow(_wnd, 0, ref pos, ref size, _dc, ref zero, 0, ref blend, 2);
        if (!_shown) { ShowWindow(_wnd, 8); _shown = true; }
        SetWindowPos(_wnd, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
    }

    private delegate nint WndProc(nint h, uint m, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public nint h; public uint m; public nint w, l; public uint t; public POINT p; public uint x; }
    [StructLayout(LayoutKind.Sequential)] private struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, a, b, c, d; }
    [StructLayout(LayoutKind.Sequential)] private struct XSTATE { public uint Packet; public ushort Buttons; public byte LT, RT; public short a, b, c, d; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct WNDCLASSEX { public int cbSize; public uint style; public nint lpfnWndProc; public int a, b; public nint hInstance, hIcon, hCursor, hbr; public string? lpszMenuName; public string lpszClassName; public nint hIconSm; }
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassExW(ref WNDCLASSEX c);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint p);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] private static extern bool PeekMessageW(out MSG m, nint h, uint a, uint b, uint r);
    [DllImport("user32")] private static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32")] private static extern nint DispatchMessageW(ref MSG m);
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32")] private static extern bool GetClientRect(nint h, out RECT r);
    [DllImport("user32")] private static extern bool ClientToScreen(nint h, ref POINT p);
    [DllImport("user32")] private static extern bool ShowWindow(nint h, int c);
    [DllImport("user32")] private static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int hh, uint f);
    [DllImport("user32")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32")] private static extern nint SetThreadDpiAwarenessContext(nint c);
    [DllImport("user32")] private static extern bool UpdateLayeredWindow(nint h, nint dst, ref POINT pos, ref POINT size, nint src, ref POINT sp, uint key, ref int blend, uint f);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint h, [Out] char[] s, int n);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] private static extern bool IsIconic(nint h);
    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint h, int a, ref int v, int n);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint d);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint d, ref BITMAPINFOHEADER b, uint u, out nint bits, nint s, uint o);
    [DllImport("gdi32")] private static extern nint SelectObject(nint d, nint o);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint d);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? n);
    [DllImport("xinput1_4")] private static extern uint XInputGetState(uint i, out XSTATE s);
}
