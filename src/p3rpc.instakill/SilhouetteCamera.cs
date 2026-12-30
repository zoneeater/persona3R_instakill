using System.Runtime.InteropServices;

namespace p3rpc.instakill;

/// <summary>
/// A second camera inside the game that sees only the actors it is told about. Uses the engine's own scene-capture actor, so what
/// comes back is the game's real character, in his current outfit and pose. Game thread only.
/// </summary>
public sealed unsafe class SilhouetteCamera
{
    private readonly nint _exe;
    public SilhouetteCamera(nint exe) => _exe = exe;
    private nint At(uint rva) => _exe + (nint)rva;

    [StructLayout(LayoutKind.Sequential)] private struct TArray { public nint Data; public int Num, Max; }
    public readonly record struct Place(float X, float Y, float Z, float Yaw);

    private nint _actor, _lens, _target, _world; private int _w, _h;
   
    /// <summary>Where an actor stands and which way it faces (its root's rotation and position in the world).</summary>
    public static bool Where(nint actor, out Place p)
    {
        p = default; if (actor == 0) return false;
        nint root = *(nint*)(actor + 0x130); if (root == 0) return false;
        float* q = (float*)(root + 0x1C0), t = (float*)(root + 0x1D0);
        float yaw = MathF.Atan2(2 * (q[3] * q[2] + q[0] * q[1]), 1 - 2 * (q[1] * q[1] + q[2] * q[2]));
        p = new Place(t[0], t[1], t[2], yaw); return float.IsFinite(yaw) && float.IsFinite(t[0] + t[1] + t[2]);
    }

    public bool Open(nint inWorld, int w, int h, float fov)
    {
        nint cls = ((delegate* unmanaged[Cdecl]<nint>)At(GameBuild.SceneCaptureClass))(); if (cls == 0) return false;
        byte* raw = stackalloc byte[80]; float* tr = (float*)(((nint)raw + 15) & ~15);
        for (int i = 0; i < 12; i++) tr[i] = 0; tr[3] = 1; tr[8] = tr[9] = tr[10] = 1;
        _actor = ((delegate* unmanaged[Cdecl]<nint, nint, float*, byte, nint, nint>)At(GameBuild.SpawnDeferred))(inWorld, cls, tr, 1, 0); if (_actor == 0) return false;
        ((delegate* unmanaged[Cdecl]<nint, float*, nint>)At(GameBuild.SpawnFinish))(_actor, tr);
        _lens = *(nint*)(_actor + 0x230); if (_lens == 0) { Close(); return false; }
        _world = inWorld; _w = w; _h = h;
        *(byte*)(_lens + 0x1FA) &= 0xFC;                                           // only when asked: not every frame, not on moving
        *(float*)(_lens + 0x2B4) = fov;
        return true;
    }

    public void Show(nint actor) { if (_lens != 0 && actor != 0) ((delegate* unmanaged[Cdecl]<nint, nint, byte, void>)At(GameBuild.ShowOnlyActor))(_lens, actor, 1); }
    public void ShowNothing() { if (_lens != 0) *(int*)(_lens + 0x228) = 0; }

    /// <summary>Only this actor and whatever it is carrying right now: his sword is an actor of its own. Returns how many things that is.</summary>
    public int ShowWithCarried(nint actor)
    {
        ShowNothing(); Show(actor); if (_lens == 0) return 0;
        TArray list = default; ((delegate* unmanaged[Cdecl]<nint, TArray*, byte, void>)At(GameBuild.AttachedActors))(actor, &list, 1); int n = 0;
        for (; n < list.Num && n < 16; n++) Show(((nint*)list.Data)[n]);
        if (list.Data != 0) ((delegate* unmanaged[Cdecl]<nint, void>)At(GameBuild.FreeMemory))(list.Data);
        return n;
    }

    /// <summary>Angles in degrees; pitch up is positive.</summary>
    public void Aim(float x, float y, float z, float pitch, float yaw, float roll = 0)
    {
        float* loc = stackalloc float[] { x, y, z }; float* rot = stackalloc float[] { pitch, yaw, roll }; byte* hit = stackalloc byte[0x200]; new Span<byte>(hit, 0x200).Clear();
        ((delegate* unmanaged[Cdecl]<nint, float*, float*, byte, byte*, byte, byte>)At(GameBuild.MoveActor))(_actor, loc, rot, 0, hit, 1);
    }

    /// <summary>One picture of whoever is shown, as an outline.</summary>
    public bool Film(float fov, Mask into)
    {
        if (_lens == 0) return false;
        if (_target == 0)
        {
            float* clear = stackalloc float[] { 0, 0, 0, 1 };
            _target = ((delegate* unmanaged[Cdecl]<nint, int, int, byte, float*, byte, nint>)At(GameBuild.CreateTarget))(_world, _w, _h, 2, clear, 0);     // 8-bit colour + coverage
            if (_target == 0) return false;
            *(nint*)(_lens + 0x2C0) = _target;                                      // the lens holding it keeps it alive
        }
        *(byte*)(_lens + 0x1F8) = 2; *(byte*)(_lens + 0x1F9) = 0; *(float*)(_lens + 0x2B4) = fov;
        ((delegate* unmanaged[Cdecl]<nint, void>)At(GameBuild.CaptureScene))(_lens);
        TArray a = default, b = default;
        int got = ((delegate* unmanaged[Cdecl]<TArray*, TArray*, nint, nint, int, int, int, int, int>)At(GameBuild.ReadTarget))(&a, &b, _world, _target, 0, 0, _w, _h);
        bool ok = got == 2 && a.Data != 0 && a.Num >= _w * _h;
        if (ok) into.Fill(new ReadOnlySpan<byte>((void*)a.Data, _w * _h * 4));
        if (a.Data != 0) ((delegate* unmanaged[Cdecl]<nint, void>)At(GameBuild.FreeMemory))(a.Data);
        if (b.Data != 0) ((delegate* unmanaged[Cdecl]<nint, void>)At(GameBuild.FreeMemory))(b.Data);
        return ok;
    }

    public void Close()
    {
        if (_actor != 0) ((delegate* unmanaged[Cdecl]<nint, void>)(*(nint*)(*(nint*)_actor + 0x310)))(_actor);
        _actor = _lens = _target = 0;
    }
}

/// <summary>Films one kill from in front: the Shadow as it stood, then the player running at the lens in one unbroken move.</summary>
public sealed class KillFilm
{
    public const int Size = 1200; private const float Deg = 57.29578f, Swing = .62f;     // how far round to his side the lens stands
    private static readonly Mask[] Reel = Enumerable.Range(0, 6).Select(_ => new Mask(Size, Size)).ToArray();         // used in turn
    private static readonly Mask ShadowShot = new(Size, Size); private static int _at;

    private readonly SilhouetteCamera _camera; private readonly nint _player; public readonly Cast Cast = new();
    public bool Done { get; private set; } public int Shots { get; private set; } public long Worst { get; private set; }
    public KillFilm(nint exe, nint player) { _camera = new SilhouetteCamera(exe); _player = player; }

    /// <param name="run">The standard run, if there is one: then only the Shadow needs filming.</param>
    public bool Begin(nint shadow, RunReel.Cut? run = null)
    {
        if (!SilhouetteCamera.Where(_player, out var p) || !SilhouetteCamera.Where(shadow, out var s) || !_camera.Open(_player, Size, Size, 60)) { End(); return false; }
        _camera.ShowNothing(); _camera.Show(shadow);
        if (Shoot(_camera, s, p.Yaw, ShadowShot, 620, 90, 520, 130, 0)) Cast.Shadow = ShadowShot;
        if (run != null) { Cast.Run = run; End(); return true; }
        Run(0);
        return true;
    }

    public static bool Shoot(SilhouetteCamera camera, SilhouetteCamera.Place at, float yaw, Mask into, float far, float up, float tall, float middle, float roll)
    {
        float a = yaw + Swing, floor = at.Z - 88; camera.Aim(at.X + MathF.Cos(a) * far, at.Y + MathF.Sin(a) * far, floor + up, MathF.Atan2(middle - up, far) * Deg, (a + MathF.PI) * Deg, roll);
        into.Tall = tall; into.Middle = middle; return camera.Film(2 * MathF.Atan(tall / 2 / far) * Deg, into);
    }

    /// <summary>The lens sinks and closes in as he comes, so the last frames loom.</summary>
    private void Run(float seconds)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew(); if (!SilhouetteCamera.Where(_player, out var p)) return;
        float k = Math.Clamp((seconds - Takeover.Lunge) / (Takeover.Hit - Takeover.Lunge), 0, 1); k = k * k * (3 - 2 * k); static float M(float a, float b, float t) => a + (b - a) * t;
        _camera.ShowWithCarried(_player); var m = Reel[_at++ % Reel.Length]; if (Shoot(_camera, p, p.Yaw, m, M(560, 205, k), M(105, 58, k), M(300, 290, k), M(92, 90, k), M(0, 7, k))) { Cast.Runner = m; Shots++; }
        Worst = Math.Max(Worst, sw.ElapsedMilliseconds);
    }

    /// <summary>Once per game frame while the kill is on screen.</summary>
    public void Tick(float seconds) { if (Done) return; Run(seconds); if (seconds >= Takeover.Hit) End(); }

    public void End() { if (Done) return; Done = true; _camera.Close(); }
}
