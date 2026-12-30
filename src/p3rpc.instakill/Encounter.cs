namespace p3rpc.instakill;

public enum EnemyType : byte { Normal, Strong, Rare, Death, Gatekeeper, ForbiddenDoor }

// EFldOperatorEncountType
public enum EncountType { None, Normal, Chance, Assault, AssaultChance, Pinch }

/// <summary>What a group of enemies is worth.</summary>
public sealed class Group
{
    public int Id, MaxLevel, Count, LevelSum;
    public long Exp, Money;
    public readonly List<(ushort Id, ushort Chance)> Drops = new();
    public int AverageLevel => Count > 0 ? LevelSum / Count : MaxLevel;
}
