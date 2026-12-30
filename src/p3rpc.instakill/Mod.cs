using System.Diagnostics;
using System.Drawing;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.X64;
using Reloaded.Mod.Interfaces;
using Reloaded.Mod.Interfaces.Internal;
using System.Runtime.InteropServices;
using IReloadedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;

// Every system library we use is loaded from Windows' own folder only, never from a look-alike left beside the mod or the game.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace p3rpc.instakill;

public unsafe class Mod : IMod
{
    [Function(CallingConventions.Microsoft)] public delegate void RequestEncountFn(nint fieldManager, nint enemyHolder, int encountType);
    [Function(CallingConventions.Microsoft)] public delegate void StrikeHitTestFn(nint playerComp, nint hitShadow, nint objects);
    [Function(CallingConventions.Microsoft)] public delegate void PlayerTickFn(nint playerComp, float dt);
    [Function(CallingConventions.Microsoft)] public delegate void SetupPartyExpFn(nint result);
    [Function(CallingConventions.Microsoft)] public delegate void SetEnableDashFn(nint playerComp, byte held);

    // Touching: a Shadow's body is 100 cm in radius and the player's about 35, so their centres stop about 135 apart.
    private const float TouchDistance = 175, TouchHeight = 150;

    private ILogger? _logger;
    private string? _logPath;
    private readonly List<Delegate> _keep = new();      // so the garbage collector can't free the detours
    private IHook<RequestEncountFn>? _request;
    private IHook<StrikeHitTestFn>? _strike;
    private readonly List<IHook<StrikeHitTestFn>> _aigis = new();
    private IHook<PlayerTickFn>? _tick;
    private IHook<SetupPartyExpFn>? _exp, _stockExp;
    private ExpPayer _payer = null!;
    private IHook<SetEnableDashFn>? _dash;
    private PresentHook? _present;

    private Game _game = null!;
    private Config _config = new();
    private OverlayWindow? _overlay;
    private DateTime _configTime;
    private long _nextConfigCheck;

    private bool _inStrike, _killed;                    // the player's swing is being tested / defeated what it hit
    private bool _sprinting, _dashHeld;                 // sprint toggle
    private readonly Dictionary<nint, (int Id, Group? Group, long At)> _rolled = new();
    private readonly Dictionary<nint, long> _killedAt = new();
    private readonly HashSet<string> _logged = new();
    private long _nextNearLog;

    // ---------------------------------------------------------------- start-up

    public void StartEx(IModLoaderV1 loaderApi, IModConfigV1 modConfig)
    {
        var loader = (IModLoader)loaderApi;
        _logger = (ILogger)loader.GetLogger();
        _logPath = Path.Combine(loader.GetDirectoryForModId(modConfig.ModId), "instakill-log.txt");
        KeepOldLogs(_logPath);
        try { Install(loader, modConfig); }
        catch (Exception e) { Log($"Failed to start: {e}", Color.Red); }
    }

    private void Install(IModLoader loader, IModConfigV1 modConfig)
    {
        using var process = Process.GetCurrentProcess();
        var exe = (byte*)process.MainModule!.BaseAddress;
        uint stamp = GameBuild.Stamp(exe);
        bool known = stamp == GameBuild.KnownStamp; string trouble = "";
        if (!known)
        {
            var sw = Stopwatch.StartNew(); trouble = Signatures.Locate(exe) ?? "";
            Log($"This is not the game build the mod was made for. Looked its functions up by their code in {sw.ElapsedMilliseconds} ms: {(trouble == "" ? "all found" : "not usable: " + trouble)}.", Color.Orange);
        }
        var missing = trouble == "" ? GameBuild.Missing(exe) : new List<uint>();
        bool found = trouble == "" && missing.Count == 0;
        Log($"Insta-Kill {modConfig.ModVersion}. Game build 0x{stamp:X8} (expected 0x{GameBuild.KnownStamp:X8}), functions found: {found}{string.Concat(missing.Select(f => $" !{f:X}"))}");
        if (!found) { Log((known ? "Some functions are not where they should be" : "The mod needs an update for this version of the game") + ", so nothing was hooked and the game plays as normal.", Color.Red); return; }

        IReloadedHooks? hooks = null;
        loader.GetController<IReloadedHooks>()?.TryGetTarget(out hooks);
        if (hooks == null) { Log("Reloaded.Hooks is missing, nothing was hooked.", Color.Red); return; }

        _config = Config.Load(Path.Combine(loader.GetModConfigDirectory(modConfig.ModId), Configurator.FileName));
        if (!File.Exists(_config.FilePath)) _config.Write();
        _configTime = File.GetLastWriteTimeUtc(_config.FilePath!);
        _game = new Game((nint)exe); _exe = (nint)exe;
        _payer = new ExpPayer((nint)exe);

        _request = Hook<RequestEncountFn>(hooks, exe, GameBuild.RequestEncount, OnRequestEncount);
        _strike = Hook<StrikeHitTestFn>(hooks, exe, GameBuild.StrikeHitTest, OnStrikeHitTest);
        foreach (uint rva in new[] { GameBuild.StrikeAigis, GameBuild.StrikeAigisDash, GameBuild.StrikeAigisAssault })
        {
            IHook<StrikeHitTestFn>? own = null;
            own = Hook<StrikeHitTestFn>(hooks, exe, rva, (player, hit, objects) => Strike(own!, player, hit, objects)); _aigis.Add(own);
        }
        _tick = Hook<PlayerTickFn>(hooks, exe, GameBuild.PlayerDungeonTick, OnPlayerTick);
        _exp = Hook<SetupPartyExpFn>(hooks, exe, GameBuild.SetupPartyExp, OnSetupPartyExp);
        _stockExp = Hook<SetupPartyExpFn>(hooks, exe, GameBuild.SetupStockExp, OnSetupStockExp);
        // mov [rcx+2E8h], dl ; ret
        if (new ReadOnlySpan<byte>(exe + GameBuild.SetEnableDash, 7).SequenceEqual(new byte[] { 0x88, 0x91, 0xE8, 0x02, 0, 0, 0xC3 }))
            _dash = Hook<SetEnableDashFn>(hooks, exe, GameBuild.SetEnableDash, OnSetEnableDash);
        else Log("The sprint key code looks different, so the sprint toggle is off.", Color.Orange);

        _request.Activate(); _strike.Activate(); foreach (var h in _aigis) h.Activate(); _tick.Activate(); _exp.Activate(); _stockExp.Activate(); _dash?.Activate();
        try { _present = new PresentHook(hooks, m => Log(m), Path.Combine(Path.GetDirectoryName(_logPath)!, "drawing-check.txt"), modConfig.ModVersion); } catch (Exception e) { Log("In-game drawing is off: " + e.Message, Color.Orange); }
        _overlay = new OverlayWindow(_config, m => Log(m), _present);
        _overlay.Watch = () => Unfreeze(_player, 700);
        Log("Ready. F7 (or both sticks clicked in) opens the settings menu.", Color.LightGreen);
        Log($"Settings: {Describe(_config)}");
    }

    private IHook<T> Hook<T>(IReloadedHooks hooks, byte* exe, uint rva, T detour) where T : Delegate
    {
        _keep.Add(detour);
        return hooks.CreateHook(detour, (long)exe + rva);
    }

    // ---------------------------------------------------------------- the game's hooks (all on the game thread)

    /// <summary>
    /// The game sets *hitShadow when a swing connects, which puts the player into the "entering battle" state.
    /// If we defeated the Shadow instead, clear it so the swing simply plays out.
    /// </summary>
    private void OnStrikeHitTest(nint playerComp, nint hitShadow, nint objects) => Strike(_strike!, playerComp, hitShadow, objects);

    private void Strike(IHook<StrikeHitTestFn> hook, nint playerComp, nint hitShadow, nint objects)
    {
        _inStrike = true; _killed = false;
        try { hook.OriginalFunction(playerComp, hitShadow, objects); }
        finally { _inStrike = false; }
        if (_killed) *(byte*)hitShadow = 0;
    }

    private bool _sprintedThisFrame;

    private void OnRequestEncount(nint fieldManager, nint enemyHolder, int encountType)
    {
        try
        {
            nint comp = enemyHolder != 0 ? *(nint*)(enemyHolder + 8) : 0;
            var how = (EncountType)encountType;
            bool byStrike = _inStrike && ((how is EncountType.Assault or EncountType.AssaultChance && _config.AmbushKills)
                                          || (how == EncountType.Chance && _config.BackHitKills));
            // A Shadow that lunges at a sprinting player counts as being run into.
            bool byLunge = !_inStrike && how == EncountType.Pinch && _config.SprintContact && _sprintedThisFrame;
            if (comp != 0 && (byStrike || byLunge) && TryKill(comp, byStrike ? how.ToString() : "sprint, it lunged"))
            {
                if (_inStrike) _killed = true;
                return;                                                             // no battle
            }
            LogOnce($"battle: {(comp != 0 ? Game.TypeOf(comp) : "no")} Shadow #{(comp != 0 ? Game.IdOf(comp) : -1)}, {how}");
        }
        catch (Exception e) { Log($"Error, starting a normal battle: {e.Message}", Color.Red); }
        _request!.OriginalFunction(fieldManager, enemyHolder, encountType);
    }

    private void OnPlayerTick(nint playerComp, float dt)
    {
        _player = playerComp;
        Unfreeze(playerComp, 0);
        _tick!.OriginalFunction(playerComp, dt);
        try
        {
            ReloadSettings();
            if (_freezeEnds != 0 || _film != null) { TickFilm(); return; }                                           // the kill is still on screen
            _sprintedThisFrame = false;
            if (!_config.Enabled || !_config.SprintContact || !Game.IsFree(playerComp) || !_game.IsDashing(playerComp) || !_game.Playable()) { TickRun(playerComp, false, dt); return; }
            _sprintedThisFrame = true; TickRun(playerComp, true, dt);
            if (!Game.Position(playerComp, out float px, out float py, out float pz)) return;
            Span<nint> shadows = stackalloc nint[64];
            int n = _game.Shadows(shadows); float nearest = float.MaxValue, close = MarkFrom; nint next = 0;
            for (int i = 0; i < n; i++)
            {
                nint s = shadows[i];
                if (_game.IsDead(s) || !Game.Position(s, out float x, out float y, out float z)) continue;
                float d = MathF.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                if (MathF.Abs(z - pz) > TouchHeight) continue;
                if (!MayKill(s)) { if (d <= TouchDistance) LogOnce($"ran into a {Game.TypeOf(s)} Shadow #{Game.IdOf(s)}: left alone"); continue; }
                nearest = MathF.Min(nearest, d);
                if (d <= TouchDistance) { if (TryKill(s, $"sprint, {d:F0} cm")) next = 0; }
                else if (d < close && _freezeEnds == 0 && Ahead(x - px, y - py)) { close = d; next = s; }
            }
            Aim(next);
            if (nearest < 350 && Environment.TickCount64 > _nextNearLog)            // for tuning TouchDistance
            {
                _nextNearLog = Environment.TickCount64 + 500;
                Log($"  sprinting, nearest Shadow {nearest:F0} cm");
            }
        }
        catch (Exception e) { LogOnce("Sprint check failed: " + e.Message); }
    }

    // ---- the circle on the Shadow that he is about to run into ----
    private const float MarkFrom = 480; private nint _marked; private long _markSince;

    private bool Ahead(float dx, float dy)
        => SilhouetteCamera.Where(*(nint*)(_player + 0xA0), out var p) && (dx * MathF.Cos(p.Yaw) + dy * MathF.Sin(p.Yaw)) > .5f * MathF.Sqrt(dx * dx + dy * dy);

    private void Aim(nint shadow)
    {
        if (_overlay == null) return;
        if (shadow == 0 || _freezeEnds != 0 || _config.Effect != KillEffect.Full || !_overlay.CanTakeOver || !Weak(shadow, out _, out _) || !_game.OnScreen(_player, shadow, out float x, out float y, out float size))
        { _marked = 0; _overlay.Target = null; return; }
        long now = Stopwatch.GetTimestamp(); if (_marked != shadow) { _marked = shadow; _markSince = now; }
        _overlay.Target = new OverlayWindow.Mark(x, y, size, now, _markSince);
    }

    /// <summary>The game passes "sprint held and allowed" every frame. With the toggle on, each new press flips sprinting.</summary>
    private void OnSetEnableDash(nint playerComp, byte held)
    {
        bool now = held != 0;
        if (_config.SprintToggle)
        {
            if (now && !_dashHeld) _sprinting = !_sprinting;
            _dashHeld = now;
            held = (byte)(_sprinting && !_game.DashForbidden() ? 1 : 0);
        }
        else { _sprinting = false; _dashHeld = now; }
        _dash!.OriginalFunction(playerComp, held);
    }

    // These two run once per won battle, after the game has worked out who earns what. EXP that we held back because it
    // needs the "which skill to forget?" screen is added here, so that screen comes up as usual.
    private void OnSetupPartyExp(nint result)
    {
        _exp!.OriginalFunction(result);
        try { _payer.PayHeldToParty(result, m => Log(m, Color.LightGreen)); } catch (Exception e) { Log("Held EXP (party): " + e.Message, Color.Red); }
    }

    private void OnSetupStockExp(nint result)
    {
        _stockExp!.OriginalFunction(result);
        try { _payer.PayHeldToStock(result, m => Log(m, Color.LightGreen)); } catch (Exception e) { Log("Held EXP (stock): " + e.Message, Color.Red); }
    }

    // ---------------------------------------------------------------- the kill

    private bool MayKill(nint comp) => Game.TypeOf(comp) switch { EnemyType.Normal => true, EnemyType.Rare => _config.RareShadows, EnemyType.Strong => _config.StrongShadows, _ => false };

    /// <summary>Whether this Shadow may be defeated outright, and what its group is.</summary>
    private bool Weak(nint comp, out Group g, out int level)
    {
        int id = Game.IdOf(comp); long now = Environment.TickCount64; level = 0; g = null!;
        if (!_rolled.TryGetValue(comp, out var r) || r.Id != id || now - r.At > 30_000)
        {
            if (_rolled.Count > 200) _rolled.Clear();
            _rolled[comp] = r = (id, _game.RollGroup(Game.TypeOf(comp)), now);
        }
        if (r.Group == null) { LogOnce($"Shadow #{id}: could not read its enemy group, so it is a normal battle"); return false; }
        g = r.Group; level = _game.PlayerLevel();
        if (level - g.MaxLevel < _config.LevelGap) { LogOnce($"Shadow #{id}: too strong (its level {g.MaxLevel}, yours {level}, needs {_config.LevelGap} above)"); return false; }
        return true;
    }

    private bool TryKill(nint comp, string how)
    {
        if (!_config.Enabled || !_game.IsRoaming(comp) || !MayKill(comp)) return false;
        // Dying is only a request that the Shadow acts on when it next moves, so remember our own kills too: a Shadow that
        // lunges at you in the very frame you run into it must not be paid for twice.
        int id = Game.IdOf(comp); long now = Environment.TickCount64;
        if (_game.IsDead(comp) || (_killedAt.TryGetValue(comp, out long at) && now - at < 3000)) return true;
        if (!Weak(comp, out var g, out int level)) return false;

        bool full = _config.Effect == KillEffect.Full && _overlay is { CanTakeOver: true };
        Cast? cast = null; (float, float, float)? mark = null;
        if (full)
        {
            if (_game.OnScreen(_player, comp, out float mx, out float my, out float ms)) { float w = _overlay!.FrameW, h = _overlay.FrameH; mark = (mx / w, my / h, Art.MarkSize(ms) / w); }
            cast = StartFilm(comp); Freeze(cast is { Run: null } ? Poised : .0001f);
        }
        if (_overlay != null) _overlay.Target = null; _marked = 0;
        KillSound.Play(_config.SoundVolume, full, m => Log(m));
        _game.Die(comp);
        if (_killedAt.Count > 200) _killedAt.Clear();
        _killedAt[comp] = now;
        _rolled.Remove(comp);
        Reward(g, id, Game.TypeOf(comp) == EnemyType.Normal ? how : $"{Game.TypeOf(comp).ToString().ToLowerInvariant()}, {how}", level, full, cast, mark);
        return true;
    }

    // ---- a second camera films the real figures for the full-screen kill ----
    private nint _exe; private KillFilm? _film; private long _filmStart; private bool _filmOff, _filmTold; private string? _filmNote;

    private const float Poised = .3f;                                             // time while he and the Shadow face each other
    private Cast? StartFilm(nint shadowComp)
    {
        if (_filmOff || _player == 0) return null;
        try
        {
            if (!MayFilm()) return null;
            if (_reel!.Finish() is { } said) Log(said);                              // killed while still filming the run
            _film?.End();
            var run = _reel.For(_player); NoteFilm("trying");
            var film = new KillFilm(_exe, *(nint*)(_player + 0xA0)); _filmStart = Stopwatch.GetTimestamp();
            if (!film.Begin(*(nint*)(shadowComp + 0xA0), run)) { LogOnce("The second camera could not be made.", Color.Orange); return null; }
            if (film.Done) { NoteFilm("ok"); return film.Cast; }
            LogOnce("No standard run yet, so this kill is filmed live.");
            _film = film; return film.Cast;
        }
        catch (Exception e) { _filmOff = true; Log("Filming failed: " + e.Message, Color.Red); return null; }
    }

    private RunReel? _reel; private bool _noteOk;
    /// <summary>"trying" goes down before the first picture of the session and "ok" after it. A run that died in between isn't repeated.</summary>
    private void NoteFilm(string word) { if (_noteOk) return; _noteOk = word == "ok"; File.WriteAllText(_filmNote!, word); }

    private bool MayFilm()
    {
        if (_filmOff) return false;
        if (_filmNote != null) return true;
        _filmNote = Path.Combine(Path.GetDirectoryName(_logPath)!, "silhouette-check.txt"); _reel = new RunReel(_exe, NoteFilm);
        if (!File.Exists(_filmNote) || !File.ReadAllText(_filmNote).StartsWith("trying")) return true;
        _filmOff = true; Log("Filming did not come back last time, so the figures are left out.", Color.Orange); return false;
    }

    /// <summary>Films the standard run the first time he sprints steadily, and again if his outfit changes.</summary>
    private void TickRun(nint playerComp, bool sprinting, float dt)
    {
        if (_filmOff) return;
        if (_config.Effect != KillEffect.Full || _overlay is not { CanTakeOver: true }) sprinting = false;         // no use for it now: stop if it was filming
        try { if ((_reel != null || sprinting) && MayFilm() && _reel!.Tick(playerComp, sprinting, dt) is { } said) Log(said); }
        catch (Exception e) { _filmOff = true; Log("Filming his run failed: " + e.Message, Color.Red); }
    }

    private void TickFilm()
    {
        if (_film == null) return;
        try
        {
            float now = (float)Stopwatch.GetElapsedTime(_filmStart).TotalSeconds;
            if (now >= Takeover.Lunge - .02f && _speedSet == Poised) SetSpeed(_speedWas);               // off he goes, at full speed
            _film.Tick(now);
            if (!_film.Done) return;
            SetSpeed(.0001f);                                                       // he has landed: hold everything
            if (!_filmTold) { _filmTold = true; NoteFilm("ok"); Log($"Filmed: {_film.Shots} frames of him, slowest {_film.Worst} ms, Shadow {_film.Cast.Shadow is { Empty: false }}, last frame {_film.Cast.Runner is { Empty: false }}"); }
            _film = null;
        }
        catch (Exception e) { _filmOff = true; try { _film?.End(); } catch { } _film = null; Log("Filming stopped: " + e.Message, Color.Red); }
    }

    // ---- the game holds still while the full-screen kill covers it ----
    private nint _player; private long _freezeEnds; private float _speedWas, _speedSet;

    private void SetSpeed(float speed) { if (_freezeEnds != 0) _game.TimeSpeed(_player, _speedSet = speed); }

    private void Freeze(float speed)
    {
        if (_player == 0 || _freezeEnds != 0) return;
        try
        {
            _speedWas = _game.TimeSpeed(_player);
            if (_speedWas is < .05f or > 5) return;                                 // the game is doing something with time itself
            _game.TimeSpeed(_player, _speedSet = speed);
            Interlocked.Exchange(ref _freezeEnds, Environment.TickCount64 + (long)(Takeover.Part * 1000));
        }
        catch (Exception e) { Log("Freeze failed: " + e.Message, Color.Red); }
    }

    /// <summary>Runs every game frame, and also from the overlay's thread in case the game's own frame never comes.</summary>
    private void Unfreeze(nint inWorld, int late)
    {
        long ends = Interlocked.Read(ref _freezeEnds);
        if (ends == 0 || inWorld == 0 || Environment.TickCount64 < ends + late || Interlocked.CompareExchange(ref _freezeEnds, 0, ends) != ends) return;
        try { if (MathF.Abs(_game.TimeSpeed(inWorld) - _speedSet) < .001f) _game.TimeSpeed(inWorld, _speedWas); } catch (Exception e) { Log("Unfreeze failed: " + e.Message, Color.Red); }
        if (late == 0 && _film != null) { try { _film.End(); } catch { } _film = null; }
        if (late > 0) Log("The game was still frozen, so it was released from outside.", Color.Orange);
    }

    private void Reward(Group g, int id, string how, int level, bool full, Cast? cast, (float, float, float)? mark)
    {
        string expLog = "off"; bool levelUp = false;
        if (_config.GiveExp && g.Exp > 0)
        {
            try { (expLog, levelUp) = _payer.Pay(g.Exp, g.AverageLevel); } catch (Exception e) { expLog = "failed: " + e.Message; }
        }
        if (_config.GiveMoney && g.Money > 0) { _game.AddMoney((int)g.Money); }
        int items = 0; var got = new List<string>();
        if (_config.GiveItems)
            foreach (var (item, chance) in g.Drops)
                if (Random.Shared.Next(100) < chance)
                {
                    int had = _game.ItemCount(item);
                    if (_game.AddItem(item)) items++;
                    got.Add($"{item:X} {had}->{_game.ItemCount(item)}");
                }
        Log($"INSTA-KILL Shadow #{id} ({how}). Group {g.Id}: {g.Count} enemies, top level {g.MaxLevel}, you {level}. EXP {g.Exp}, yen {g.Money}, "
            + $"items {items} from [{string.Join(", ", g.Drops.Select(d => $"{d.Id:X}:{d.Chance}"))}]", Color.LightGreen);
        if (got.Count > 0) Log($"  Items in the bag: {string.Join(", ", got)}");
        if (g.Exp > 0) Log($"  EXP: {expLog}");
        if (_config.Effect != KillEffect.Off)
            _overlay?.Splash(new KillInfo(_config.GiveExp ? g.Exp : null, _config.GiveMoney ? g.Money : null, _config.GiveItems ? items : null, levelUp, cast, mark), full);
    }

    // ---------------------------------------------------------------- settings and log

    private void ReloadSettings()
    {
        long now = Environment.TickCount64; if (now < _nextConfigCheck) return;
        _nextConfigCheck = now + 1000;
        var time = File.GetLastWriteTimeUtc(_config.FilePath!);
        if (time == _configTime) return;
        if (Config.TryLoad(_config.FilePath!) is not { } fresh) return;              // half written: look again in a second
        _configTime = time;
        _config = fresh;
        if (_overlay != null) _overlay.Settings = _config;
        if (!_config.SprintToggle) _sprinting = false;
        _logged.Clear();
        Log($"Settings changed: {Describe(_config)}");
    }

    private static string Describe(Config c) =>
        string.Join(", ", typeof(Config).GetProperties().Where(p => p.Name != nameof(Config.FilePath)).Select(p => $"{p.Name}={p.GetValue(c)}"));

    /// <summary>instakill-log.txt is this run; -1 is the run before it, up to -4.</summary>
    public static void KeepOldLogs(string path)
    {
        try
        {
            string Old(int i) => Path.ChangeExtension(path, null) + $"-{i}.txt";
            if (File.Exists(path) && new FileInfo(path).Length > 0)
                for (int i = 4; i >= 1; i--) { string from = i == 1 ? path : Old(i - 1); if (File.Exists(from)) File.Move(from, Old(i), true); }
            File.WriteAllText(path, "");
        }
        catch { }
    }

    private const long LogLimit = 2_000_000; private long _logBytes;
    private void LogOnce(string text, Color? color = null) { if (_logged.Count > 300) _logged.Clear(); if (_logged.Add(text)) Log(text, color); }

    private void Log(string text, Color? color = null)
    {
        _logger?.WriteLine($"[Insta-Kill] {text}", color ?? Color.White);
        if (_logPath == null || Interlocked.Add(ref _logBytes, text.Length + 11) > LogLimit) return;      // never fill the disk
        lock (_logged) try { File.AppendAllText(_logPath, $"{DateTime.Now:HH:mm:ss} {text}{Environment.NewLine}"); } catch { }
    }

    public Action Disposing => () => { };
    public void Suspend() { }
    public void Resume() { }
    public void Unload() { }
    public bool CanUnload() => false;
    public bool CanSuspend() => false;
}
