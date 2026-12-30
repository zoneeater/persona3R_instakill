namespace p3rpc.instakill;

/// <summary>What one kill paid, for the pictures. Null means that reward is switched off.</summary>
public sealed record KillInfo(long? Exp, long? Yen, int? Items, bool LevelUp, Cast? Cast = null, (float X, float Y, float Size)? Mark = null)
{
    public string Line()
    {
        var l = new List<string>(); if (LevelUp) l.Add("LEVEL UP!");
        if (Exp > 0) l.Add($"EXP +{Exp}"); if (Yen > 0) l.Add($"${Yen}"); if (Items > 0) l.Add(Items == 1 ? "ITEM" : $"ITEMS +{Items}");
        return string.Join("   ", l);
    }
}

/// <summary>
/// The full-screen kill, played by the game's own figures as filmed by the second camera: the circle on
/// the Shadow bursts, blue water pours over the screen, he
/// sprints clean through the Shadow, it bursts, he lands in close-up, the rewards snap in, and the blue opens on the game again.
/// </summary>
public static class Takeover
{
    // The beats: the circle bursts, the water closes, a held breath, a snap of a lunge, a long still silhouette, the rewards, and it drains.
    public const float Cover = .31f, Lunge = .36f, Through = .46f, Hit = .57f, Name = .87f, Plates = .97f, Part = 1.77f, Seconds = 2.16f;
    private const uint Blue = 0x1560F2, Pale = 0x54D0FF, White = 0xFFFFFF, Ink = 0x040C2C;

    private static float Out(float t) { t = Math.Clamp(t, 0, 1); return 1 - (1 - t) * (1 - t) * (1 - t); }
    private static float Mix(float a, float b, float t) => a + (b - a) * t;
    private static float Rnd(int i) { uint h = (uint)i * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFFFF) / 16777216f; }

    private static void Dot(Canvas c, float x, float y, float r)
    {
        const int N = 28; var p = new float[N * 2]; for (int i = 0; i < N; i++) { var (s, q) = MathF.SinCos(i * MathF.Tau / N); p[2 * i] = q * r; p[2 * i + 1] = s * r; }
        c.Transform(x, y); c.Poly(Ink, 1, p);
    }

    /// <summary>One splash of ink: a thick uneven heart, a few fingers thrown mostly forward, beads flying off their ends.</summary>
    private static void Splat(Canvas c, float x, float y, float size, float open)
    {
        const int N = 90; var p = new float[N * 2];
        for (int i = 0; i < N; i++)
        {
            float a = i * MathF.Tau / N; var (s, q) = MathF.SinCos(a);
            float r = 1 + .13f * MathF.Sin(a * 2 + .7f) + .12f * MathF.Sin(a * 3 + 2.1f) + .09f * MathF.Sin(a * 5 + 4) + .05f * MathF.Sin(a * 9 + 1);
            p[2 * i] = q * r * size * (.75f + .25f * open); p[2 * i + 1] = s * r * size * .86f * (.75f + .25f * open);
        }
        c.Transform(x, y); c.Poly(Ink, 1, p);
        // angle, reach, thickness at the root, bead
        (float A, float R, float W, float B)[] arms = { (-.12f, 2.55f, .30f, .20f), (.38f, 1.9f, .24f, .13f), (-.55f, 2.1f, .22f, .17f), (-1.15f, 1.65f, .30f, .12f), (.95f, 1.75f, .28f, .15f), (1.75f, 1.45f, .22f, .10f), (-2.1f, 1.5f, .24f, .13f), (2.75f, 1.6f, .26f, .11f), (-2.9f, 1.42f, .16f, .07f) };
        foreach (var (a, reach, w, bead) in arms)
        {
            var (s, q) = MathF.SinCos(a); float l = Mix(.8f, reach, open), neck = bead * .42f; const int J = 10; var f = new float[(J + 1) * 4];
            for (int j = 0; j <= J; j++)
            {
                float d = j / (float)J, at = Mix(.5f, l, d), half = Mix(w, neck, 1 - (1 - d) * (1 - d));             // quick taper into a thin neck
                f[2 * j] = (q * at - s * half) * size; f[2 * j + 1] = (s * at + q * half) * size; int o = (2 * J + 1 - j) * 2; f[o] = (q * at + s * half) * size; f[o + 1] = (s * at - q * half) * size;
            }
            c.Transform(x, y); c.Poly(Ink, 1, f);
            Dot(c, x + q * l * size, y + s * l * size, bead * size); if (open > .6f) Dot(c, x + q * (l + bead * 2.6f) * size, y + s * (l + bead * 2.6f) * size, bead * size * .45f * (open - .6f) * 2.5f);
        }
    }

    // Perspective: everything stands on one floor, and its place on the sheet follows from its scale (sheet units per centimetre)
    private static (float X, float Floor) Stand(float scale, float h) => (182 + 140 * scale, h * .372f + 124 * scale);
    private static void Figure(Canvas c, Mask m, float scale, float h, float push = 0) { var (x, floor) = Stand(scale, h); c.Sprite(m, x + push, floor - m.Middle * scale, scale * m.Tall / m.H, Ink); }

    // ---- the liquid the screen is covered with: a height map, blue where it is above zero ----
    private static readonly Mask Dry = new(264, 176);
    private static readonly (float X, float Y, float At, float Speed)[] Tears = { (.50f, .40f, 0, 1.25f), (.62f, .66f, .02f, 1.1f), (.40f, .72f, .10f, 1.0f), (.36f, .28f, .12f, .95f), (.70f, .24f, .10f, 1.05f), (.88f, .90f, .16f, .9f), (.12f, .93f, .20f, .85f), (.55f, .05f, .10f, 1.0f) };

    private static float Soft(float a, float b) { const float K = .045f; float d = MathF.Max(0, K - MathF.Abs(a - b)) / K; return MathF.Min(a, b) - d * d * K * .25f; }   // rounded where edges meet

    /// <summary>How dry a spot is (above 0 = the game shows). Tears open and run together; what is left clings to the sides, slides down and drains.</summary>
    private static float Dryness(float x, float y, float p, float wide)
    {
        float sum = 0;
        foreach (var (tx, ty, at, speed) in Tears)
        {
            float q = p - at; if (q <= 0) continue; float dx = (x - tx) * wide, dy = y - ty, a = MathF.Atan2(dy, dx);
            float r = speed * (.17f * MathF.Min(1, q * 22) + 1.05f * q * (.35f + q)) * (1 + .15f * MathF.Sin(a * 3 + tx * 20 + p * 3) + .08f * MathF.Sin(a * 5 - ty * 17 - p * 4));
            sum += MathF.Exp(15 * (r - MathF.Sqrt(dx * dx + dy * dy)));                      // a soft union, so neighbours flow into one
        }
        float torn = sum <= 1e-9f ? -1 : MathF.Log(sum) / 15;
        // the pool it drains into: slow swells with drawn-up tips, sinking away
        float swell = MathF.Sin(x * 8.6f + .4f + p * 2.6f) + .45f * MathF.Sin(x * 17 - p * 5 + 1), bend = x + .035f * MathF.Sin(y * 16 + p * 6), tip = MathF.Pow(MathF.Abs(MathF.Sin(bend * 5.6f + .35f - p * 1.3f)), 14), sink = Math.Clamp((p - .42f) / .58f, 0, 1);
        float pool = 1.02f - (.30f + .085f * swell + .24f * tip) * (1 - sink * sink) * Math.Clamp(p * 3, 0, 1) + sink * .10f, above = pool - y;
        float side = MathF.Min(x, 1 - x) * wide - .17f * MathF.Max(0, 1 - p * 1.6f) * (1 + .85f * MathF.Sin(y * 9.5f + p * 8 + (x < .5f ? 0 : 2.4f)) + .3f * MathF.Sin(y * 21 - p * 6)) - .02f + p * .07f;   // and what clings to the edges
        return Soft(torn, Soft(above, side));
    }

    /// <summary>The water at p: 0 covers everything, 1 has all gone. Draining, it is what stays when the dry part is wiped out of the blue.</summary>
    private static void Water(Canvas c, float h, float p, bool drain)
    {
        const float Edge = 60; float wide = 1920 / h, sw = 1920 + 2 * Edge, sh = h + 2 * Edge; var m = Dry; float unit = MathF.Max(sw / (m.W - 6), sh / (m.H - 6)), ox = 960 - m.W / 2f * unit, oy = h / 2 - m.H / 2f * unit;
        float sign = drain ? 1 : -1;                                                 // coming in, it is mirrored, so it never looks like a tape run backwards
        m.FillSoft((gx, gy) => { float x = (ox + (gx + .5f) * unit) / 1920; return sign * Dryness(drain ? x : 1 - x, (oy + (gy + .5f) * unit) / h, p, wide) * h / unit * .28f; });
        c.Sprite(m, 960, h / 2, unit, drain ? 0 : Blue, 0, drain);
    }

    public static void Draw(Canvas c, float t, KillInfo k)
    {
        float h = c.SheetH, mid = h * .5f; var cast = k.Cast; const float Meet = 2.9f, Land = 8.2f;
        float part = (t - Part) / (Seconds - Part); var (sx, sfloor) = Stand(Meet, h); float sy = sfloor - 95 * Meet;
        if (t > Hit && t < Hit + .16f) { float q = (1 - (t - Hit) / .16f) * 16; c.ShakeX = MathF.Sin(t * 170) * q; c.ShakeY = MathF.Cos(t * 143) * q * .6f; }

        // 1. The water that will drain at the end pours in the same way: up from below, in from the sides, closing over the last gaps
        if (t < Cover)
        {
            float q = MathF.Max(0, (t - .05f) / (Cover - .05f));
            c.Transform(0, 0); if (q > 0) c.Poly(Blue, .5f * q, -60, -60, 1980, -60, 1980, h + 60, -60, h + 60);              // the whole place turns blue first
            if (q > 0) Water(c, h, 1 - q, false);
            if (k.Mark is { } mk && t < .17f)
            {
                float open = Out(t / .045f), shut = MathF.Max(0, (t - .09f) / .08f); shut *= shut;                              // spikes out, a beat, snaps shut
                Art.MarkAt(c, mk.X * 1920, mk.Y * h, mk.Size * 1920 * (1 + .45f * open) * (1 - .9f * shut), t, open * (1 - .5f * shut), 1);
            }
            c.Paint(); return;
        }
        c.Transform(0, 0); c.Poly(Blue, 1, -60, -60, 1980, -60, 1980, h + 60, -60, h + 60);

        // 2. Speed: white blades out of the place he comes from
        float rush = (t - Lunge) / (Hit + .02f - Lunge);
        if (rush is > 0 and < 1)
            for (int i = 0; i < 30; i++)
            {
                float a = i * MathF.Tau / 30 + Rnd(i) * .19f, near = 560 + 420 * Rnd(i + 90) + 1300 * rush * rush * rush, far = 2200, w = .008f + .019f * Rnd(i + 40);
                if (near >= far) continue;
                var (s, q) = MathF.SinCos(a); var (s1, q1) = MathF.SinCos(a - w); var (s2, q2) = MathF.SinCos(a + w);
                c.Transform(860, mid); c.Poly(White, 1, q * near, s * near, q1 * far, s1 * far, q2 * far, s2 * far);
            }

        // 3. He comes at us from behind the Shadow, through it, and lands filling the right of the screen: one move, no cut.
        //    A steady run toward a lens makes the scale grow as one over the distance left.
        float after = t - Through, burst = Out(after / .12f);
        float go = Mix(1 / 1.95f, 1 / Land, MathF.Pow(Math.Clamp((t - Lunge) / (Hit - Lunge), 0, 1), 1.15f)), scale = t < Lunge ? Mix(1.85f, 1.95f, t / Lunge) : 1 / go;
        if (t > Hit) scale += (t - Hit) * .07f;
        bool stands = after < .02f;
        void Me() { if (cast?.Him(t) is { Empty: false } me) Figure(c, me, scale, h, t > Hit ? (Hit - t) * 6 : 0); }
        if (stands) Me();
        if (stands && cast?.Shadow is { Empty: false } sh)
        {
            float unit = Meet * sh.Tall / sh.H, fit = MathF.Min(unit, MathF.Min(900f / (sh.X1 - sh.X0 + 1), h * .6f / (sh.Y1 - sh.Y0 + 1)));
            c.Sprite(sh, sx - ((sh.X0 + sh.X1) / 2f - sh.W / 2f) * fit, sfloor + 20 - (sh.Y1 - sh.H / 2f) * fit, fit, Ink);
        }
        float px = sx - 60 * Out((t - Hit) / .2f), py = sy + 40;
        void Ink3()
        {
            if (after <= 0) return; float dry = part > 0 ? MathF.Max(0, 1 - MathF.Max(0, part - .3f) / .45f) : 1; if (dry <= .02f) return;      // the last drops go after the water
            Splat(c, px, py, (150 + 40 * burst) * dry, burst);
            for (int i = 0; i < 9; i++)
            {
                float a = -.9f + 1.8f * Rnd(i + 200) + (i % 4 == 0 ? MathF.PI : 0), far = (430 + 520 * Rnd(i + 300)) * (.35f + .65f * burst), r = (8 + 26 * Rnd(i + 400) * Rnd(i + 410)) * dry;
                c.Transform(px + MathF.Cos(a) * far, py + MathF.Sin(a) * far * .8f, a * 57.3f); const int N = 16; var d = new float[(N + 2) * 2];
                for (int j = 0; j <= N; j++) { var (s, q) = MathF.SinCos(-1.9f + 3.8f * j / N); d[2 * j] = q * r; d[2 * j + 1] = s * r; }
                d[2 * N + 2] = -r * (1.8f + 5 * (1 - burst)); d[2 * N + 3] = 0; c.Poly(Ink, 1, d);
            }
        }
        if (part <= 0) Ink3();
        float line = after / .17f;
        if (line is > 0 and < 1) { float w = 15 * (1 - line), l = 1500 * Out(line * 2.5f); c.Transform(sx, sy, -24); c.Poly(White, 1, -l, 0, 0, -w, l, 0, 0, w); }
        if (!stands && part <= 0) Me();                                              // he is gone the moment the water tears

        // 5. The blue tears open and runs off the screen, ink and rewards stay a moment longer
        if (part > 0)
        {
            Water(c, h, MathF.Min(1, part), true);
            Ink3();
        }

        // 6. The name
        float after2 = t - Name;
        float leave = MathF.Max(0, (part - .26f) / .2f), gone = -2200 * leave * leave;
        if (after2 > 0 && leave < 1)
        {
            float s = Out(after2 / .08f), size = 150 * (1 + .55f * (1 - s)), x = 92 + MathF.Max(0, after2 - .12f) * 18 + gone;
            c.Transform(x, h * .135f, -4, 1, .2f); c.Heavy("INSTA-KILL", 9, 11, size, Ink, 2.15f); c.Heavy("INSTA-KILL", 0, 0, size, White, 2.15f);
        }

        // 7. Rewards snap in under it
        var plates = new List<(string Name, string Value, bool None)>();
        if (k.Exp is { } ex) plates.Add(("EXP", ex.ToString(), ex == 0));
        if (k.Yen is { } yen) plates.Add(("YEN", $"${yen}", yen == 0));
        if (k.Items is { } n) plates.Add((n > 1 ? "ITEMS" : "ITEM", n == 0 ? "NONE" : n.ToString(), n == 0));
        for (int i = 0; i < plates.Count && leave < 1; i++)
        {
            float p = (t - (Plates + i * .1f)) / .08f; if (p <= 0) continue;
            var (name, value, none) = plates[i]; float s = Out(p), x = 150 + i * 46 - 900 * (1 - s) + gone, y = h * .60f + i * 98; const float wide = 610, tall = 78;
            c.Transform(x, y, -4, 1, .2f); c.Poly(Ink, 1, 10, 11, wide + 10, 11, wide + 10, tall + 11, 10, tall + 11); c.Poly(none ? Pale : White, 1, 0, 0, wide, 0, wide, tall, 0, tall);
            if (p < .55f) { c.Poly(Ink, 1, 0, 0, wide, 0, wide, tall, 0, tall); continue; }                    // one dark beat, then the figure
            c.Heavy(name, 30, 24, 30, none ? Ink : Blue, 1.6f); float vw = Canvas.HeavyWidth(value, 46, 1.65f); c.Heavy(value, wide - 26 - vw, 16, 46, Ink, 1.65f);
        }
        float lv = (t - Plates - .34f) / .08f;
        if (k.LevelUp && lv > 0 && leave < 1)
        {
            float s = Out(lv), size = 62 * (1 + .8f * (1 - s)), tw = Canvas.HeavyWidth("LEVEL UP!", size, 1.8f);
            c.Transform(118 + gone, h * .60f + plates.Count * 98 + 16, -4, 1, .2f); c.Poly(Ink, 1, -22, -20, tw + 34, -20, tw + 34, size + 20, -22, size + 20); c.Heavy("LEVEL UP!", 6, 0, size, Pale, 1.8f);
        }

        c.Paint();
    }
}
