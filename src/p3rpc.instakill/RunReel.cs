namespace p3rpc.instakill;

/// <summary>
/// The one run that every kill uses. Filmed once while he really is sprinting, then cut so that it always ends on his widest
/// stride. Refilmed only if his model changes. Game thread only, apart from At().
/// </summary>
public sealed unsafe class RunReel
{
    private const float Warm = .28f, Length = .85f, Step = 1 / 50f, Lead = .24f;            // seconds: steady running first; a full stride and more; between frames; needed before the landing
    private readonly nint _exe;
    private SilhouetteCamera? _camera; private readonly List<(float T, Mask M, int Stride)> _shots = new(); private static Mask? _alone; private int _carried;
    private nint _actor, _outfit, _filming; private float _steady, _t, _next, _yaw; private long _seen; private int _failures;

    /// <summary>The finished run: seconds before landing (negative or zero) and the outline.</summary>
    public sealed class Cut
    {
        public required (float T, Mask M)[] Frames;
        public Mask At(float beforeLanding) { var best = Frames[^1]; foreach (var f in Frames) if (MathF.Abs(f.T - beforeLanding) < MathF.Abs(best.T - beforeLanding)) best = f; return best.M; }
    }
    public Cut? Ready { get; private set; }
    private readonly Action<string> _note;
    public RunReel(nint exe, Action<string> note) { _exe = exe; _note = note; }

    /// <summary>The run, if it shows him as he is dressed now.</summary>
    public Cut? For(nint playerComp) => Ready != null && Outfit(playerComp) == _outfit ? Ready : null;

    /// <summary>Which body and clothes he has on: his skeletal mesh.</summary>
    public nint Outfit(nint playerComp)
    {
        nint body = ((delegate* unmanaged[Cdecl]<nint, nint>)(_exe + (nint)GameBuild.PlayerBody))(playerComp); if (body == 0) return 0;
        nint mesh = ((delegate* unmanaged[Cdecl]<nint, nint>)(*(nint*)(*(nint*)body + 0x590)))(body); return mesh == 0 ? 0 : *(nint*)(mesh + 0x480);
    }

    /// <summary>Every game frame. Returns a line for the log when a run has been filmed.</summary>
    public string? Tick(nint playerComp, bool sprinting, float dt)
    {
        long now = Environment.TickCount64; nint actor = *(nint*)(playerComp + 0xA0);
        if (actor != _actor || now - _seen > 1000) { _camera = null; _shots.Clear(); _steady = 0; }          // another floor: the old camera went with it
        _actor = actor; _seen = now;
        if (_failures > 3) return null;
        if (!sprinting || !SilhouetteCamera.Where(actor, out var p)) return Stop();
        float turn = MathF.Abs(MathF.IEEERemainder(p.Yaw - _yaw, MathF.Tau)); _yaw = p.Yaw;
        if (_camera == null)
        {
            if (turn > .06f) { _steady = 0; return null; }
            if ((_steady += dt) < Warm) return null;
            nint outfit = Outfit(playerComp); if (Ready != null && outfit == _outfit) { _steady = -2; return null; }      // already have him like this; look again in a while
            _note("trying"); var camera = new SilhouetteCamera(_exe); if (!camera.Open(actor, KillFilm.Size, KillFilm.Size, 60)) { _failures++; return null; }
            _carried = 0; _camera = camera; _filming = outfit; _t = 0; _next = 0; _shots.Clear();
        }
        else _t += dt;
        if (_t + 1e-4f >= _next)
        {
            // Twice: him with all he carries for the picture, and him alone to tell how wide his stride is (a trailing sword would hide it).
            const float Far = 205, Up = 58, Tall = 290, Middle = 90, Roll = 7; int stride = 0;
            var m = new Mask(KillFilm.Size, KillFilm.Size); _carried = Math.Max(_carried, _camera.ShowWithCarried(actor)); if (!KillFilm.Shoot(_camera, p, p.Yaw, m, Far, Up, Tall, Middle, Roll)) { _failures++; return Stop(); }
            if (_t >= Lead)
            {
                _alone ??= new Mask(KillFilm.Size, KillFilm.Size); _camera.ShowNothing(); _camera.Show(actor);
                if (KillFilm.Shoot(_camera, p, p.Yaw, _alone, Far, Up, Tall, Middle, Roll) && !_alone.Empty) stride = _alone.X1 - _alone.X0;
            }
            _note("ok"); if (!m.Empty) _shots.Add((_t, m, stride)); _next = _t + Step;
        }
        return _t >= Length ? Finish() : null;
    }

    /// <summary>He slowed, turned into a wall or hit something: keep what there is if it is enough.</summary>
    private string? Stop() { _steady = 0; return _camera == null ? null : Finish(); }

    /// <summary>Ends filming and cuts the run. Also called when a kill comes while filming.</summary>
    public string? Finish()
    {
        if (_camera == null) return null;
        _camera.Close(); _camera = null; _steady = 0;
        var good = _shots.Where(s => s.T >= Lead).ToList(); string? said = null;
        if (good.Count >= 3)
        {
            var land = good.MaxBy(s => s.Stride); var frames = _shots.Where(s => s.T <= land.T && s.T >= land.T - Lead - .06f).Select(s => (s.T - land.T, s.M)).ToArray();
            foreach (var (_, m) in frames) ThreadPool.QueueUserWorkItem(_ => m.Settle());
            Ready = new Cut { Frames = frames }; _outfit = _filming; said = $"His run is filmed: {_shots.Count} frames, using {frames.Length}, landing on a stride {land.Stride} dots wide, {land.M.X1 - land.M.X0} with the {_carried} things he carries ({land.M.X0}-{land.M.X1}, {land.M.Y0}-{land.M.Y1}).";
        }
        _shots.Clear(); return said;
    }
}
