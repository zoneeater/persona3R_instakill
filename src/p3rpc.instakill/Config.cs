using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace p3rpc.instakill;

public enum KillEffect { Off, Small, Full }

/// <summary>Everything the player can change, in Reloaded-II's "Configure Mod" window or the in-game menu (F7).</summary>
public class Config
{
    [Category("Main"), DisplayName("Insta-kill"), Description("Master switch. Off = every Shadow starts a normal battle."), DefaultValue(true)]
    public bool Enabled { get; set; } = true;

    [Category("Main"), DisplayName("Sprint into Shadows"), Description("Sprinting into a weak ordinary Shadow defeats it, no button press."), DefaultValue(true)]
    public bool SprintContact { get; set; } = true;

    [Category("Main"), DisplayName("Rare Shadows"), Description("The rare Shadows that run from you die the same way and pay what their battle would. Off = they start a normal battle."), DefaultValue(true)]
    public bool RareShadows { get; set; } = true;

    [Category("Main"), DisplayName("Strong Shadows"), Description("The strong Shadows with a dark glow die the same way and pay what their battle would, if you are enough levels above them. Off = they start a normal battle."), DefaultValue(true)]
    public bool StrongShadows { get; set; } = true;

    [Category("Main"), DisplayName("Ambush attack kills"), Description("Attacking a weak Shadow with Ambush (blue trails) also defeats it."), DefaultValue(true)]
    public bool AmbushKills { get; set; } = true;

    [Category("Main"), DisplayName("Hits from behind kill"), Description("Any attack from behind also defeats a weak Shadow."), DefaultValue(false)]
    public bool BackHitKills { get; set; } = false;

    [Category("Main"), DisplayName("Levels above the Shadow"), Description("How many levels above the strongest enemy in the group you must be."), DefaultValue(10)]
    public int LevelGap { get; set; } = 10;

    [Category("Rewards"), DisplayName("EXP"), Description("EXP is paid the moment the Shadow dies, with the game's own scaling and level-ups."), DefaultValue(true)]
    public bool GiveExp { get; set; } = true;

    [Category("Rewards"), DisplayName("Yen"), DefaultValue(true)]
    public bool GiveMoney { get; set; } = true;

    [Category("Rewards"), DisplayName("Items"), DefaultValue(true)]
    public bool GiveItems { get; set; } = true;

    [Category("Movement"), DisplayName("Sprint toggle"), Description("Press sprint once to start and again to stop, instead of holding it."), DefaultValue(true)]
    public bool SprintToggle { get; set; } = true;

    [Category("Visuals"), DisplayName("Kill effect"), Description("Full = the whole screen, and the game holds still while it plays. Small = a banner at the side."), DefaultValue(KillEffect.Full)]
    public KillEffect Effect { get; set; } = KillEffect.Full;

    [Category("Sound"), DisplayName("Kill sound volume"), Description("0 is off, 10 is full."), DefaultValue(6)]
    public int SoundVolume { get; set; } = 6;

    [Browsable(false), JsonIgnore]
    public string? FilePath { get; set; }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static Config Load(string path) => TryLoad(path) ?? new Config { FilePath = path };

    /// <summary>Null if the file is missing or only half written.</summary>
    public static Config? TryLoad(string path)
    {
        Config? c;
        try { c = JsonSerializer.Deserialize<Config>(File.ReadAllText(path)); } catch { return null; }
        if (c == null) return null;
        c.LevelGap = Math.Clamp(c.LevelGap, 0, 98);
        if (!Enum.IsDefined(c.Effect)) c.Effect = KillEffect.Full;
        c.SoundVolume = Math.Clamp(c.SoundVolume, 0, 10);
        c.FilePath = path;
        return c;
    }

    public void Write()
    {
        if (FilePath == null) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options)); } catch { }
    }
}
