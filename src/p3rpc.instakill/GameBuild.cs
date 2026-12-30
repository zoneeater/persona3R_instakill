namespace p3rpc.instakill;

/// <summary>
/// Where the game's functions are. The numbers are for the Steam build linked 2026-04-02; on any other build Signatures looks
/// every one of them up by its code first. All editions run the same exe, Episode Aigis included.
/// </summary>
public static unsafe class GameBuild
{
    public const uint KnownStamp = 0x69CE3439;

    // Functions we hook
    public static uint RequestEncount = 0x11DB770;       // (fieldManager, FFldEnemyHolder*, int EFldOperatorEncountType)
    public static uint StrikeHitTest = 0x11257B0;        // (playerComp, bool* hitShadow, TArray* objects)
    public static uint PlayerDungeonTick = 0x112F370;    // (playerComp, float dt)
    public static uint SetupPartyExp = 0xFE9800;         // (ABtlPhaseResult*): works out each member's EXP
    public static uint SetupStockExp = 0xFE9EE0;         // (ABtlPhaseResult*): and each of the protagonist's Personas'
    public static uint SetEnableDash = 0x113CDF0;        // (playerComp, bool held); too short to be in the exception table
    // The same for Aigis in her episode: her ordinary, dash and Ambush attacks
    public static uint StrikeAigis = 0x1128BE0, StrikeAigisDash = 0x11272F0, StrikeAigisAssault = 0x11259E0;
    public static uint[] Hooked => new[] { StrikeAigis, StrikeAigisDash, StrikeAigisAssault, RequestEncount, StrikeHitTest, PlayerDungeonTick, SetupPartyExp, SetupStockExp };

    // Functions we call
    public static uint IsFieldPlayable = 0x11D9920;      // bool (fieldManager)
    public static uint GetFieldManager = 0x115A590;      // ()
    public static uint IsDashing = 0x1133BA0;            // bool (playerComp): moving and dash or Ambush on
    public static uint PickEncounter = 0x117C320;        // int (encountController, byte kind, byte enemyType, byte 0)
    public static uint EncounterRow = 0x11F30E0;         // FDatEncountDataRecord* (int id)
    public static uint EnemyRow = 0x11F4E60;             // FDatEnemyDataRecord* (ushort id)
    public static uint CharacterLevel = 0x1205DB0;       // ushort (ushort character); 1 = the protagonist
    public static uint GetGlobalWork = 0x122AC90;        // ()
    public static uint AddMoney = 0x121C070;             // int (globalWork, int amount)
    public static uint GetItemNum = 0x11EF210;           // byte (ushort item)
    public static uint SetItemNum = 0x11EF430;           // (ushort item, byte count, byte 1)
    public static uint CheckFlag = 0x122A080;            // bool (globalWork, uint flag)

    // EXP outside battle, as the script command SET_HUMAN_LV does it
    public static uint HeroId = 0xFC83B0;                // int (): 1, or 12 in Episode Aigis
    public static uint IsCharacter = 0xFCA100;           // bool (int id)
    public static uint IsInParty = 0x122D8E0;            // bool (globalWork, ushort id)
    public static uint UnitOf = 0x122B3A0;               // FDatUnitWork* (globalWork, ushort id)
    public static uint IsDown = 0x11EA3E0;               // bool (unit, int 0)
    public static uint HasEquipEffect = 0x1202970;       // bool (unit, int effect)
    public static uint GetHeroExp = 0x1205D70, SetHeroExp = 0x1205DF0, SetHeroLevel = 0x1205E30;
    public static uint HeroExpForLevel = 0x120B770;      // uint (ushort level)
    public static uint PersonaAt = 0x1204900;            // FDatPersona* (ushort id, short slot), null if empty
    public static uint StockSlots = 0x12047B0;           // ushort (ushort id)
    public static uint EquippedPersona = 0x1204640;      // ushort persona id (ushort id)
    public static uint PersonaGrowth = 0x12031E0;        // (growth* out, persona, uint exp)
    public static uint ApplyGrowth = 0x1202EB0;          // (persona, growth*)
    public static uint BattleCalc = 0xFF9100;            // ABtlCalcBase* ()
    public static uint ExpRate = 0x15EBF10;              // float (calc): difficulty
    public static uint LevelExpRatio = 0x15EC050;        // float (calc, int enemyLevel - level)
    public static uint ExpBonusRow = 0x120ADF0;          // float* (int index)
    public const uint ExpBonusFlag = 0x30000011;        // an EXP bonus is running; its row is at globalWork+0x10931 when +0x10947 > 0
    public static uint SetTimeSpeed = 0x312C540;         // (any object in the world, float): the engine's SetGlobalTimeDilation
    public static uint GetTimeSpeed = 0x3118AA0;         // float (any object in the world)

    // A second camera (UE4's ASceneCapture2D)
    public static uint SceneCaptureClass = 0x36D4FE0;    // UClass* ()
    public static uint PlayerBody = 0x11311D0;           // ACharacter* (playerComp); its vtable +0x590 gives the skeletal mesh component
    public static uint AttachedActors = 0x2E8E1D0;       // (actor, TArray<AActor*>*, byte reset)
    public static uint PlayerController = 0x31195A0;     // APlayerController* (inWorld, int)
    public static uint WorldToScreen = 0x33A5B20;        // bool (controller, FVector*, FVector2D*, byte relative): in pixels
    public static uint SpawnDeferred = 0x310D1F0;        // AActor* (inWorld, class, FTransform*, byte collision, owner)
    public static uint SpawnFinish = 0x3116200;          // AActor* (actor, FTransform*)
    public static uint MoveActor = 0x2E96290;            // (actor, FVector*, FRotator*, byte sweep, FHitResult*, byte teleport)
    public static uint ShowOnlyActor = 0x3038790;        // (capture component, actor, byte children)
    public static uint CaptureScene = 0x3023980;         // (capture component)
    public static uint CreateTarget = 0x31B2270;         // UTextureRenderTarget2D* (inWorld, w, h, format, FLinearColor*, mips)
    public static uint ReadTarget = 0x31C8C90;           // pixel format (TArray<FColor>*, TArray<FLinearColor>*, inWorld, target, x, y, w, h)
    public static uint FreeMemory = 0x174D4B0;           // (pointer)
    public const uint NavigatorFlag = 0x40000005;       // the navigator has joined and earns EXP
    public static uint[] Called => new[] { HeroId, IsCharacter, IsDown, HasEquipEffect, GetHeroExp, SetHeroExp, SetHeroLevel, HeroExpForLevel,
        PersonaAt, StockSlots, EquippedPersona, PersonaGrowth, ApplyGrowth, BattleCalc, ExpRate, LevelExpRatio,
        PickEncounter, EncounterRow, EnemyRow, CharacterLevel, IsDashing, AddMoney, SetItemNum,
        GetFieldManager, GetGlobalWork, GetItemNum, CheckFlag, ExpBonusRow, SetTimeSpeed, GetTimeSpeed,
        PlayerBody, AttachedActors, PlayerController, WorldToScreen, SceneCaptureClass, SpawnDeferred, SpawnFinish, MoveActor, ShowOnlyActor, CaptureScene, CreateTarget, ReadTarget, FreeMemory };
    // Functions too small to be in the exception table: recognised by their first bytes instead
    private static (uint Rva, byte[] Bytes)[] Small => new[] {
        (IsFieldPlayable, new byte[] { 0x8B, 0x91, 0x80, 0x02, 0, 0, 0x83, 0xEA }), (IsInParty, new byte[] { 0x45, 0x33, 0xC0, 0x48, 0x8D, 0x81, 0xD4, 0x24 }),
        (UnitOf, new byte[] { 0x0F, 0xB7, 0xC2, 0x48, 0x69, 0xD0, 0xB4, 0x02 }) };

    /// <summary>Addresses that don't hold the function we expect; empty when everything is in place.</summary>
    public static List<uint> Missing(byte* exe)
    {
        var bad = Hooked.Concat(Called).Where(f => !AreFunctionStarts(exe, f)).ToList();
        foreach (var (rva, bytes) in Small) if (!IsHooked(exe + rva) && !new ReadOnlySpan<byte>(exe + rva, bytes.Length).SequenceEqual(bytes)) bad.Add(rva);
        return bad;
    }

    /// <summary>Another mod got here first: the function now starts with one of the jumps hooks are made of. Calling or hooking it still works.</summary>
    private static bool IsHooked(byte* f) => f[0] == 0xE9 || (f[0] == 0xFF && (f[1] == 0x24 || f[1] == 0x25)) || (f[0] == 0x48 && f[1] == 0xFF && f[2] == 0x25) || ((f[0] == 0x48 || f[0] == 0x49) && f[1] >= 0xB8 && f[1] <= 0xBF);

    public const uint NoDashFlag = 0x40000075;
    public static uint DungeonGlobal = 0x5687C10;        // AFldDungeonBase*
    public static uint NormalCompVtable = 0x4297848;     // UFldEnemyNormalComp
    public const int VfDie = 0x440, VfIsDead = 0x4B8;

    public static byte* Pe(byte* exe) => exe + *(int*)(exe + 0x3C);
    public static uint Stamp(byte* exe) => *(uint*)(Pe(exe) + 8);

    /// <summary>True if the exe's exception table lists a function starting exactly at each of these addresses.</summary>
    public static bool AreFunctionStarts(byte* exe, params uint[] rvas)
    {
        byte* dir = Pe(exe) + 24 + 112 + 3 * 8;
        uint table = *(uint*)dir, count = *(uint*)(dir + 4) / 12;
        if (table == 0) return false;
        var left = new HashSet<uint>(rvas);
        for (uint i = 0; i < count && left.Count > 0; i++) left.Remove(*(uint*)(exe + table + i * 12));
        return left.Count == 0;
    }
}
