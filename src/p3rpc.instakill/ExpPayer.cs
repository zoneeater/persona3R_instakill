namespace p3rpc.instakill;

/// <summary>
/// Pays EXP on the spot the way a won battle would: split between the members, scaled by difficulty and level gap, with
/// equipment and Growth-skill bonuses, then raised levels, stats and skills through the game's own functions.
/// </summary>
public sealed unsafe class ExpPayer
{
    private readonly nint _exe;
    public ExpPayer(nint exe) => _exe = exe;
    private nint At(uint rva) => _exe + (nint)rva;

    // EXP that would teach a skill with no free slot, by (character, persona id). The next battle's results pay it.
    // At is the Persona's EXP when it was held: if that no longer matches, another save was loaded and the EXP isn't its.
    private readonly Dictionary<(int Who, int Persona), (long Exp, uint At)> _held = new();
    public IReadOnlyDictionary<(int Who, int Persona), (long Exp, uint At)> Held => _held;

    private nint Work => ((delegate* unmanaged[Cdecl]<nint>)At(GameBuild.GetGlobalWork))();
    private int Hero => ((delegate* unmanaged[Cdecl]<int>)At(GameBuild.HeroId))();
    private nint Unit(int id) => ((delegate* unmanaged[Cdecl]<nint, ushort, nint>)At(GameBuild.UnitOf))(Work, (ushort)id);
    private nint Persona(int id, int slot) => ((delegate* unmanaged[Cdecl]<ushort, short, nint>)At(GameBuild.PersonaAt))((ushort)id, (short)slot);
    private uint HeroExpFor(int level) => ((delegate* unmanaged[Cdecl]<ushort, uint>)At(GameBuild.HeroExpForLevel))((ushort)level);
    private bool Effect(nint unit, int effect) => ((delegate* unmanaged[Cdecl]<nint, int, byte>)At(GameBuild.HasEquipEffect))(unit, effect) != 0;

    private bool Earns(int id, out bool counted)
    {
        counted = false;
        if (((delegate* unmanaged[Cdecl]<int, byte>)At(GameBuild.IsCharacter))(id) == 0) return false;
        if (((delegate* unmanaged[Cdecl]<nint, ushort, byte>)At(GameBuild.IsInParty))(Work, (ushort)id) != 0)
            return counted = ((delegate* unmanaged[Cdecl]<nint, int, byte>)At(GameBuild.IsDown))(Unit(id), 0) == 0;
        return id == 6 && ((delegate* unmanaged[Cdecl]<nint, uint, byte>)At(GameBuild.CheckFlag))(Work, GameBuild.NavigatorFlag) != 0;
    }

    public (string Log, bool LevelUp) Pay(long groupExp, int enemyLevel)
    {
        var log = new List<string>(); bool up = false;
        nint calc = ((delegate* unmanaged[Cdecl]<nint>)At(GameBuild.BattleCalc))();
        if (calc == 0) return ("the game's EXP rules are not loaded, nothing paid", false);
        float rate = ((delegate* unmanaged[Cdecl]<nint, float>)At(GameBuild.ExpRate))(calc);
        if (!float.IsFinite(rate) || rate is < 0 or > 100) return ($"odd EXP rate {rate}, nothing paid", false);

        var earners = new List<int>(); int members = 0;
        for (int id = 1; id < 13; id++) if (Earns(id, out bool counted)) { earners.Add(id); if (counted) members++; }
        if (members == 0) return ("no members found, nothing paid", false);
        float extra = Bonus(); int hero = Hero; float share = (int)(groupExp * rate * extra / members);
        log.Add($"rate {rate:F2}{(extra != 1 ? $" x bonus {extra:F2}" : "")}, {members} members, share {share}");

        foreach (int id in earners)
        {
            nint unit = Unit(id), main = Persona(id, 0);
            int level = id == hero ? ((delegate* unmanaged[Cdecl]<ushort, ushort>)At(GameBuild.CharacterLevel))((ushort)id) : main != 0 ? *(byte*)(main + 4) : 0;
            if (level is < 1 or > 99) continue;
            float bonus = (Effect(unit, 0x8E) ? Clean(*(float*)(calc + 0x33C)) : 1) * (Effect(unit, 0x8F) ? Clean(*(float*)(calc + 0x340)) : 1);
            float ratio = ((delegate* unmanaged[Cdecl]<nint, int, float>)At(GameBuild.LevelExpRatio))(calc, enemyLevel - level);
            if (!float.IsFinite(ratio) || ratio is < 0 or > 100) ratio = 1;
            int earned = (int)((int)(share * ratio) * bonus);
            if (id == hero) { up |= PayHero(id, level, earned, log); up |= PayStock(id, share, bonus, calc, log); }
            else up |= Grow(id, main, earned, log);
        }
        return (string.Join("; ", log), up);
    }

    private float Bonus()
    {
        nint w = Work;
        if (((delegate* unmanaged[Cdecl]<nint, uint, byte>)At(GameBuild.CheckFlag))(w, GameBuild.ExpBonusFlag) == 0) return 1;
        int row = *(byte*)(w + 0x10947) > 0 ? *(byte*)(w + 0x10931) : 0;
        return Clean(*((delegate* unmanaged[Cdecl]<int, float*>)At(GameBuild.ExpBonusRow))(row));
    }

    private static float Clean(float f) => float.IsFinite(f) && f is >= 1 and <= 10 ? f : 1;

    private bool PayHero(int id, int level, int earned, List<string> log)
    {
        if (level >= 99) { log.Add($"#{id} Lv99 (max)"); return false; }
        uint old = ((delegate* unmanaged[Cdecl]<ushort, uint>)At(GameBuild.GetHeroExp))((ushort)id), now = (uint)Math.Min(old + (long)earned, HeroExpFor(99));
        int target = level;
        while (target < 99 && HeroExpFor(target + 1) <= now) target++;
        ((delegate* unmanaged[Cdecl]<ushort, uint, void>)At(GameBuild.SetHeroExp))((ushort)id, now);
        if (target > level) ((delegate* unmanaged[Cdecl]<ushort, ushort, void>)At(GameBuild.SetHeroLevel))((ushort)id, (ushort)target);
        log.Add($"#{id} +{earned}{(target > level ? $" Lv{level}->{target}" : "")}");
        return target > level;
    }

    /// <summary>The equipped Persona earns the full share; the others only what their Growth 1/2/3 skills give.</summary>
    private bool PayStock(int hero, float share, float bonus, nint calc, List<string> log)
    {
        bool up = false; int slots = ((delegate* unmanaged[Cdecl]<ushort, ushort>)At(GameBuild.StockSlots))((ushort)hero);
        int equipped = ((delegate* unmanaged[Cdecl]<ushort, ushort>)At(GameBuild.EquippedPersona))((ushort)hero);
        for (int i = 0; i < Math.Min(slots, 32); i++)
        {
            nint p = Persona(hero, i); if (p == 0) continue;
            float earned = 0;
            if (*(ushort*)(p + 2) == equipped) earned = share;
            else for (int k = 0; k < 8; k++)
                    earned += *(ushort*)(p + 0xC + k * 2) switch
                    {
                        0x34D => (int)(share * Fraction(*(float*)(calc + 0x310))), 0x34E => (int)(share * Fraction(*(float*)(calc + 0x314))),
                        0x34F => (int)(share * Fraction(*(float*)(calc + 0x318))), _ => 0
                    };
            if (earned > 0) up |= Grow(hero, p, (int)(earned * bonus), log);
        }
        return up;
    }

    private static float Fraction(float f) => float.IsFinite(f) ? Math.Clamp(f, 0, 1) : 0;

    private bool Grow(int who, nint p, int exp, List<string> log)
    {
        int level = *(byte*)(p + 4), id = *(ushort*)(p + 2); string name = $"#{who}/{id:X}";
        if (level >= 99) { log.Add($"{name} Lv99 (max)"); return false; }
        if (exp <= 0) return false;
        byte* growth = stackalloc byte[0x140]; new Span<byte>(growth, 0x140).Clear();
        long total = exp + (_held.TryGetValue((who, id), out var h) && h.At == *(uint*)(p + 8) ? h.Exp : 0);
        ((delegate* unmanaged[Cdecl]<byte*, nint, uint, void>)At(GameBuild.PersonaGrowth))(growth, p, (uint)total);
        if (NeedsScreen(p, growth))
        {
            _held[(who, id)] = (total, *(uint*)(p + 8));
            log.Add($"{name} +{exp} held for the next battle's results (it has a skill to choose)");
            return false;
        }
        _held.Remove((who, id));
        string before = Sheet(p);
        *(uint*)(p + 8) += (uint)total;
        ((delegate* unmanaged[Cdecl]<nint, byte*, void>)At(GameBuild.ApplyGrowth))(p, growth);
        int after = *(byte*)(p + 4);
        log.Add($"{name} +{total}{(after > level ? $" Lv{level}->{after} (St/Ma/En/Ag/Lu + skills: {before} => {Sheet(p)})" : "")}");
        return after > level;
    }

    private static string Sheet(nint p)
    {
        var stats = Enumerable.Range(0, 5).Select(i => (int)*(byte*)(p + 0x1C + i));
        var skills = Enumerable.Range(0, 8).Select(i => *(ushort*)(p + 0xC + i * 2)).Where(k => k != 0).Select(k => k.ToString("X"));
        return $"{string.Join("/", stats)} [{string.Join(" ", skills)}]";
    }

    /// <summary>More new skills than free slots, or a level-up gift: things only the results screen can hand over.</summary>
    public static bool NeedsScreen(nint persona, byte* growth)
    {
        if (growth[0] == 0) return false;
        if (*(ushort*)(growth + 0x102) != 0 || *(ushort*)(growth + 0x10A) != 0) return true;
        int free = 0, learned = 0;
        for (int i = 0; i < 8; i++) if (*(ushort*)(persona + 0xC + i * 2) == 0) free++;
        for (int i = 0; i < 32; i++) if (*(ushort*)(growth + 2 + i * 2) != 0) learned++;
        return learned > free;
    }

    // ABtlPhaseResult: EXP by character id at +0x2CC, by the protagonist's stock slot at +0x300
    public void PayHeldToParty(nint result, Action<string> log)
    {
        int hero = Hero;
        foreach (var ((who, id), (exp, at)) in _held.ToArray())
        {
            if (who == hero || who is < 1 or > 12) continue;
            nint p = Persona(who, 0); int* slot = (int*)(result + 0x2CC + who * 4);
            if (p == 0 || *(ushort*)(p + 2) != id || *(uint*)(p + 8) != at) { _held.Remove((who, id)); continue; }
            if (*slot <= 0) continue;                                               // not in this battle: keep it
            *slot += (int)exp; _held.Remove((who, id)); log($"Held EXP {exp} added to this battle for #{who}");
        }
    }

    public void PayHeldToStock(nint result, Action<string> log)
    {
        int hero = Hero;
        if (!_held.Keys.Any(k => k.Who == hero)) return;
        for (int i = 0; i < 12; i++)
        {
            nint p = Persona(hero, i); if (p == 0) continue;
            int id = *(ushort*)(p + 2);
            if (_held.Remove((hero, id), out var h) && h.At == *(uint*)(p + 8)) { long exp = h.Exp; *(int*)(result + 0x300 + i * 4) += (int)exp; log($"Held EXP {exp} added to this battle for Persona {id:X}"); }
        }
    }
}
