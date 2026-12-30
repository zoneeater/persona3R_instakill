namespace p3rpc.instakill;

/// <summary>Thin wrappers over the game's own functions and data. Call only on the game thread.</summary>
public sealed unsafe class Game
{
    private readonly nint _exe;
    public Game(nint exe) => _exe = exe;
    private nint At(uint rva) => _exe + (nint)rva;

    // UFldEnemyComp
    public static EnemyType TypeOf(nint comp) => (EnemyType)(*(byte*)(comp + 0x118));
    public static int IdOf(nint comp) => *(int*)(comp + 0x11C);
    public bool IsRoaming(nint comp) => comp != 0 && *(nint*)comp == At(GameBuild.NormalCompVtable);
    public bool IsDead(nint comp) => ((delegate* unmanaged[Cdecl]<nint, byte>)(*(nint*)(*(nint*)comp + GameBuild.VfIsDead)))(comp) != 0;
    public void Die(nint comp) => ((delegate* unmanaged[Cdecl]<nint, byte, void>)(*(nint*)(*(nint*)comp + GameBuild.VfDie)))(comp, 1);

    public bool Playable()
    {
        nint mgr = ((delegate* unmanaged[Cdecl]<nint>)At(GameBuild.GetFieldManager))();
        return mgr != 0 && ((delegate* unmanaged[Cdecl]<nint, byte>)At(GameBuild.IsFieldPlayable))(mgr) != 0;
    }

    /// <summary>The player component is in its normal "walk around" behaviour (not swinging or entering a battle).</summary>
    public static bool IsFree(nint playerComp) => *(int*)(playerComp + 0x508) == 1;
    public bool IsDashing(nint playerComp) => ((delegate* unmanaged[Cdecl]<nint, byte>)At(GameBuild.IsDashing))(playerComp) != 0;

    /// <summary>World position of a component's actor (actor +0xA0, its root +0x130, translation +0x1D0).</summary>
    public static bool Position(nint comp, out float x, out float y, out float z)
    {
        x = y = z = 0;
        nint actor = *(nint*)(comp + 0xA0); if (actor == 0) return false;
        nint root = *(nint*)(actor + 0x130); if (root == 0) return false;
        x = *(float*)(root + 0x1D0); y = *(float*)(root + 0x1D4); z = *(float*)(root + 0x1D8);
        return true;
    }

    /// <summary>Where a Shadow is on the screen, in pixels, and how big 60 cm looks there. False if it is behind the camera.</summary>
    public bool OnScreen(nint inWorld, nint comp, out float x, out float y, out float size)
    {
        x = y = size = 0; if (!Position(comp, out float wx, out float wy, out float wz)) return false;
        nint pc = ((delegate* unmanaged[Cdecl]<nint, int, nint>)At(GameBuild.PlayerController))(inWorld, 0); if (pc == 0) return false;
        var project = (delegate* unmanaged[Cdecl]<nint, float*, float*, byte, byte>)At(GameBuild.WorldToScreen);
        float* at = stackalloc float[] { wx, wy, wz, 0 }; float* s = stackalloc float[] { 0, 0, 0, 0 };
        if (project(pc, at, s, 0) == 0) return false; x = s[0]; y = s[1];
        at[2] = wz + 60; if (project(pc, at, s, 0) == 0) return false; size = MathF.Sqrt((s[0] - x) * (s[0] - x) + (s[1] - y) * (s[1] - y));
        return float.IsFinite(x + y + size) && size > 1;
    }

    /// <summary>Every Shadow component on the floor (AFldDungeonBase +0x2D0 -> AFldEnemyManager.Enemies +0x278).</summary>
    public int Shadows(Span<nint> into)
    {
        nint dungeon = *(nint*)At(GameBuild.DungeonGlobal); if (dungeon == 0) return 0;
        nint mgr = *(nint*)(dungeon + 0x2D0); if (mgr == 0) return 0;
        nint* list = *(nint**)(mgr + 0x278); int count = *(int*)(mgr + 0x280), n = 0;
        if (list == null || count is < 0 or > 256) return 0;
        for (int i = 0; i < count && n < into.Length; i++)
            if (IsRoaming(list[i * 2 + 1])) into[n++] = list[i * 2 + 1];
        return n;
    }

    /// <summary>
    /// Let the game choose this Shadow's enemy group the way it does when a battle starts. Battles number the types one
    /// higher than the field does (EEncountEnemyType: 1 normal, 2 strong, 3 rare).
    /// </summary>
    public Group? RollGroup(EnemyType type)
    {
        nint dungeon = *(nint*)At(GameBuild.DungeonGlobal); if (dungeon == 0) return null;
        nint list = *(nint*)(dungeon + 0x2E0); if (list == 0 || *(int*)(dungeon + 0x2E8) <= 0x12) return null;
        nint encounters = *(nint*)(list + 0x90);                                        // UFldDungeonEncountController
        if (encounters == 0 || *(nint*)(encounters + 0x108) == 0) return null;          // no table for this floor
        int id = ((delegate* unmanaged[Cdecl]<nint, byte, byte, byte, int>)At(GameBuild.PickEncounter))(encounters, 0, (byte)(type + 1), 0);
        if (id is <= 0 or > 4000) return null;
        return ReadGroup(id, (byte*)((delegate* unmanaged[Cdecl]<int, nint>)At(GameBuild.EncounterRow))(id),
            e => ((delegate* unmanaged[Cdecl]<ushort, nint>)At(GameBuild.EnemyRow))(e));
    }

    public static Group? ReadGroup(int id, byte* row, Func<ushort, nint> enemyRow)
    {
        if (row == null) return null;
        var g = new Group { Id = id };
        for (int i = 0; i < 5; i++)
        {
            ushort enemy = *(ushort*)(row + 8 + i * 2); if (enemy == 0) continue;
            byte* e = (byte*)enemyRow(enemy); if (e == null) return null;
            int level = *(short*)(e + 6); uint exp = *(uint*)(e + 0x28), money = *(uint*)(e + 0x2C);
            if (level is < 1 or > 99 || exp > 5_000_000 || money > 5_000_000) return null;   // not the table we think it is
            g.Count++; g.MaxLevel = Math.Max(g.MaxLevel, level); g.Exp += exp; g.Money += money; g.LevelSum += level;
            for (int k = 0; k < 4; k++)
            {
                ushort item = *(ushort*)(e + 0x30 + k * 4), chance = *(ushort*)(e + 0x32 + k * 4);
                if (item != 0 && chance != 0) g.Drops.Add((item, chance));
            }
        }
        return g.Count > 0 ? g : null;
    }

    private nint Work => ((delegate* unmanaged[Cdecl]<nint>)At(GameBuild.GetGlobalWork))();
    /// <summary>The level of whoever leads: the protagonist, or Aigis in her episode.</summary>
    public int PlayerLevel() => ((delegate* unmanaged[Cdecl]<ushort, ushort>)At(GameBuild.CharacterLevel))((ushort)((delegate* unmanaged[Cdecl]<int>)At(GameBuild.HeroId))());
    public void AddMoney(int amount) { nint w = Work; if (w != 0) ((delegate* unmanaged[Cdecl]<nint, int, int>)At(GameBuild.AddMoney))(w, amount); }
    public bool DashForbidden() { nint w = Work; return w != 0 && ((delegate* unmanaged[Cdecl]<nint, uint, byte>)At(GameBuild.CheckFlag))(w, GameBuild.NoDashFlag) != 0; }
    public float TimeSpeed(nint inWorld) => ((delegate* unmanaged[Cdecl]<nint, float>)At(GameBuild.GetTimeSpeed))(inWorld);
    public void TimeSpeed(nint inWorld, float speed) => ((delegate* unmanaged[Cdecl]<nint, float, void>)At(GameBuild.SetTimeSpeed))(inWorld, speed);
    public int ItemCount(ushort item) => ((delegate* unmanaged[Cdecl]<ushort, byte>)(_exe + (nint)GameBuild.GetItemNum))(item);
    public bool AddItem(ushort item)
    {
        int have = ((delegate* unmanaged[Cdecl]<ushort, byte>)At(GameBuild.GetItemNum))(item);
        if (have >= 99) return false;
        ((delegate* unmanaged[Cdecl]<ushort, byte, byte, void>)At(GameBuild.SetItemNum))(item, (byte)(have + 1), 1);
        return true;
    }
}
