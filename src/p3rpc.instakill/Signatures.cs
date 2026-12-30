using System.Reflection;

namespace p3rpc.instakill;

/// <summary>
/// Finds the game's functions by what their code looks like, for builds other than the one the mod was made with. Each has a few
/// independent patterns, in its own code or where it is called from. One that matches anything but exactly one place is ignored;
/// the rest must agree, or the mod stays off. Patterns contain the field offsets the code uses, so a match also means that the
/// data they read is still laid out the same way.
/// </summary>
public static unsafe class Signatures
{
    private sealed record Pattern(string Name, bool To, int Offset, int Tail, byte[] Bytes, bool[] Solid);

    // A roaming Shadow is recognised by its table of functions: the one with these two in these places
    private static readonly byte[] Die = { 0x0F, 0xB6, 0xC2, 0x83, 0xF0, 0x01, 0xFF, 0xC0, 0x89, 0x81, 0x98, 0x03, 0, 0, 0xC3 };
    private static readonly byte[] IsDead = { 0x83, 0xB9, 0xAC, 0x01, 0, 0, 0x04, 0x75, 0x17, 0x83, 0xB9, 0x80, 0x01, 0, 0, 0, 0x0F, 0x95, 0xC0, 0x0A, 0x81, 0x11, 0x02, 0, 0, 0x0A, 0x81, 0x10, 0x02, 0, 0, 0xC3 };

    private static IEnumerable<Pattern> Load()
    {
        using var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("signatures.txt")!);
        while (r.ReadLine() is { } line)
        {
            var p = line.Split('|'); if (p.Length != 5) continue; var b = p[4].Split(' ');
            yield return new Pattern(p[0], p[1] == "to", int.Parse(p[2]), int.Parse(p[3]), b.Select(x => x == "??" ? (byte)0 : Convert.ToByte(x, 16)).ToArray(), b.Select(x => x != "??").ToArray());
        }
    }

    /// <summary>Sets every address in GameBuild to where it is in this exe. Returns what went wrong, or null; then nothing was changed.</summary>
    public static string? Locate(byte* exe)
    {
        var (code, codeSize) = Section(exe, s => (s & 0x20000000) != 0); var (data, dataSize) = Section(exe, s => (s & 0xA0000000) == 0 && (s & 0x40) != 0);
        if (codeSize < 0x1000 || dataSize < 0x1000) return "the exe is laid out differently";
        var patterns = Load().ToArray(); var where = new uint[patterns.Length];
        Parallel.For(0, patterns.Length, i =>
        {
            var p = patterns[i]; if (Only(exe + code, codeSize, p.Bytes, p.Solid) is not { } at) return;
            long rva = code + at + p.Offset; if (p.To) rva = rva + 4 + p.Tail + *(int*)(exe + rva);
            if (rva > 0 && rva < ImageSize(exe)) where[i] = (uint)rva;
        });

        var fields = typeof(GameBuild).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => !f.IsLiteral && f.FieldType == typeof(uint)).ToArray();
        var found = new Dictionary<FieldInfo, uint>(); var bad = new List<string>();
        foreach (var f in fields)
        {
            if (f.Name == nameof(GameBuild.NormalCompVtable)) { if (ShadowTable(exe, code, codeSize, data, dataSize) is { } t) found[f] = t; else bad.Add(f.Name); continue; }
            var votes = Enumerable.Range(0, patterns.Length).Where(i => patterns[i].Name == f.Name && where[i] != 0).Select(i => where[i]).Distinct().ToArray();
            if (votes.Length == 1) found[f] = votes[0]; else bad.Add(f.Name + (votes.Length == 0 ? "" : " (unclear)"));
        }
        if (bad.Count > 0) return string.Join(", ", bad);
        if (found.Values.Distinct().Count() != found.Count) return "two functions in one place";
        foreach (var (f, v) in found) f.SetValue(null, v);
        return null;
    }

    private static uint? ShadowTable(byte* exe, uint code, uint codeSize, uint data, uint dataSize)
    {
        if (Only(exe + code, codeSize, Die, null) is not { } d || Only(exe + code, codeSize, IsDead, null) is not { } i) return null;
        long image = *(long*)(GameBuild.Pe(exe) + 24 + 24), die = image + code + d, dead = image + code + i; uint? one = null;
        for (uint at = data; at + GameBuild.VfIsDead + 8 <= data + dataSize; at += 8)
            if (*(long*)(exe + at + GameBuild.VfDie) == die && *(long*)(exe + at + GameBuild.VfIsDead) == dead) { if (one != null) return null; one = at; }
        return one;
    }

    /// <summary>Where the pattern is, if it is in exactly one place.</summary>
    private static uint? Only(byte* from, uint size, byte[] bytes, bool[]? solid)
    {
        int a = 0, n = bytes.Length;                                                    // the longest run without gaps is what to look for
        if (solid != null) { n = 0; for (int i = 0, s = 0; i <= solid.Length; i++) if (i == solid.Length || !solid[i]) { if (i - s > n) { n = i - s; a = s; } s = i + 1; } }
        var key = bytes.AsSpan(a, n); uint? one = null; long at = a, end = size - (bytes.Length - a);
        while (at < end)
        {
            int hit = new ReadOnlySpan<byte>(from + at, (int)(end - at + n > int.MaxValue ? int.MaxValue : Math.Min(end - at + n, size - at))).IndexOf(key); if (hit < 0) break;
            long start = at + hit - a; bool same = start >= 0 && start + bytes.Length <= size;
            for (int i = 0; same && i < bytes.Length; i++) same = solid != null && !solid[i] || from[start + i] == bytes[i];
            if (same) { if (one != null) return null; one = (uint)start; }
            at += hit + 1;
        }
        return one;
    }

    private static uint ImageSize(byte* exe) => *(uint*)(GameBuild.Pe(exe) + 24 + 56);

    /// <summary>The first section of a kind.</summary>
    private static (uint Rva, uint Size) Section(byte* exe, Func<uint, bool> kind)
    {
        byte* pe = GameBuild.Pe(exe); int n = *(ushort*)(pe + 6); byte* s = pe + 24 + *(ushort*)(pe + 20);
        for (int i = 0; i < n; i++, s += 40) if (kind(*(uint*)(s + 36))) return (*(uint*)(s + 12), *(uint*)(s + 8));
        return (0, 0);
    }
}
