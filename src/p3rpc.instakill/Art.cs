namespace p3rpc.instakill;

/// <summary>The mod's own pictures: the splash and the settings menu, in deep-water blues with moonlight, ripples and clean slanted lettering.</summary>
public static class Art
{
    private const uint Night = 0x04123A, Deep = 0x0A2C8C, Sea = 0x1268E8, Sky = 0x35C4FF, Foam = 0xBDF1FF, White = 0xFFFFFF, Ink = 0x051A52;
    public const int SplashW = 760, SplashH = 330;
    public const float SplashSeconds = 1.35f;
    private const float Italic = .22f;

    private static float Out(float t) { t = Math.Clamp(t, 0, 1); return 1 - (1 - t) * (1 - t) * (1 - t); }

    /// <summary>A ring (or a disc when inner is 0) around the current origin; flat squashes it into a ripple.</summary>
    private static void Ring(Canvas c, float outer, float inner, uint rgb, float alpha, float flat = 1)
    {
        const int N = 56;
        var xy = new float[inner > 0 ? (N + 1) * 4 : N * 2];
        for (int i = 0; i < (inner > 0 ? N + 1 : N); i++)
        {
            float a = i * MathF.Tau / N; (float s, float k) = MathF.SinCos(a);
            xy[2 * i] = k * outer; xy[2 * i + 1] = s * outer * flat;
            if (inner > 0) { int j = (N + 1) * 2 - 1 - i; xy[2 * j] = k * inner; xy[2 * j + 1] = s * inner * flat; }
        }
        c.Poly(rgb, alpha, xy);
    }

    /// <summary>A band with a wavy top edge.</summary>
    private static void Wave(Canvas c, float x0, float x1, float y, float bottom, float height, float phase, uint rgb, float alpha)
    {
        const int N = 40; var xy = new float[(N + 3) * 2];
        for (int i = 0; i <= N; i++)
        {
            float x = x0 + (x1 - x0) * i / N;
            xy[2 * i] = x; xy[2 * i + 1] = y + MathF.Sin(x * .016f + phase) * height + MathF.Sin(x * .037f - phase * 1.6f) * height * .35f;
        }
        xy[2 * N + 2] = x1; xy[2 * N + 3] = bottom; xy[2 * N + 4] = x0; xy[2 * N + 5] = bottom;
        c.Poly(rgb, alpha, xy);
    }

    public static void Splash(Canvas c, float t, string line)
    {
        c.Clear();
        float open = Out(t / .2f), exit = Out((t - 1.08f) / .26f), glide = MathF.Max(0, t - .2f) * 14;

        // Moon, and the ripples it drops into the water
        float moon = Out((t - .03f) / .3f);
        c.Transform(596 + glide * .4f, 66 + 60 * (1 - moon));
        Ring(c, 64, 0, Sky, .25f * moon); Ring(c, 53, 0, Foam, .95f * moon); Ring(c, 48, 0, White, moon);
        for (int i = 0; i < 4; i++)
        {
            float p = (t - .1f - i * .13f) / .9f; if (p <= 0 || p >= 1) continue;
            c.Transform(330, 210, -4);
            float r = 60 + 330 * Out(p);
            Ring(c, r, r - 5 * (1 - p) - 1.2f, i % 2 == 0 ? White : Sky, .85f * (1 - p), .26f);
        }

        // The panel opens from its middle like a sheet of water
        float half = 78 * open, w0 = 380 - 400 * open, w1 = 380 + 372 * open;
        c.Transform(0, 174, -4, 1, .32f);
        c.Poly(Sky, .55f, w0 - 14, -half - 13, w1 - 60, -half - 13, w1 - 60, half - 8, w0 - 14, half - 8);
        c.Poly(Deep, .97f, w0, -half, w1, -half, w1, half, w0, half);
        c.Poly(Sea, .8f, w0, -half, w1, -half, w1, -half * .1f, w0, half * .35f);
        if (open > .5f)
        {
            Wave(c, w0, w1, 26, half, 9, t * 5, Sea, .55f);
            Wave(c, w0, w1, 44, half, 7, 2 - t * 6, Sky, .5f);
            Wave(c, w0, w1, 60, half, 5, 4 + t * 7, Foam, .4f);
        }
        c.Poly(White, 1, w0, -half - 3, w1 + 40, -half - 3, w1 + 40, -half, w0, -half);
        c.Poly(White, 1, w0 - 60, half, w1 - 120, half, w1 - 120, half + 5, w0 - 60, half + 5);

        // Lettering glides in, trailing a pale echo
        const string word = "INSTA-KILL";
        const float h = 78; float tw = Canvas.Measure(word, h), tin = Out((t - .1f) / .22f);
        float tx = 372 - tw / 2 - 90 * (1 - tin) + glide;
        c.Transform(tx, 128, -4, 1, Italic);
        c.Text(word, -26 * (1 - tin) - 9, 5, h, Sky, 1.5f, .55f * tin);
        c.Text(word, 4, 5, h, Night, 1.5f, .75f * tin);
        c.Text(word, 0, 0, h, White, 1.5f, tin);

        // Drops thrown up by the hit
        for (int i = 0; i < 12; i++)
        {
            float p = (t - .12f) / (.55f + i % 3 * .12f); if (p <= 0 || p >= 1) continue;
            float a = -2.9f + i * .24f, d = 130 + i * 37 % 110, q = Out(p);
            c.Transform(380 + MathF.Cos(a) * (180 + d * q), 170 + MathF.Sin(a) * (40 + d * .8f * q) + 90 * p * p);
            Ring(c, (3.5f + i % 4 * 1.8f) * (1 - p * .6f), 0, i % 3 == 0 ? White : Sky, 1 - p);
        }

        // Rewards
        if (line.Length > 0 && t > .26f)
        {
            float s = Out((t - .26f) / .2f), size = MathF.Min(23, 23 * 610 / MathF.Max(1, Canvas.Measure(line, 23))), w = Canvas.Measure(line, size) + 60;
            c.Transform(SplashW - 40 - w + 70 * (1 - s), 262, -4, 1, .32f);
            c.Poly(White, .97f * s, 0, 0, w, 0, w, 42, 0, 42);
            c.Poly(Sky, s, 0, 0, 9, 0, 9, 42, 0, 42);
            c.Transform(SplashW - 40 - w + 70 * (1 - s) + 24, 261, -4, 1, Italic);
            c.Text(line, 0, 9 + (23 - size) / 2, size, Ink, 1.15f, s);
        }
        c.Fade(1 - exit);
    }

    // ---- the circle on a Shadow that is about to be hit ----
    public const int MarkW = 520;
    /// <summary>Radius of the circle for a Shadow on which 60 cm look this many pixels.</summary>
    public static float MarkSize(float sixty) => Math.Clamp(sixty * .62f, 26, 150);

    /// <summary>A brush-thick band whose edge ripples like water; it drops onto the Shadow and tightens.</summary>
    public static void Mark(Canvas c, float t, float r)
    {
        c.Clear(); float s = Out(t / .1f); MarkAt(c, MarkW / 2f, MarkW / 2f, r * (1 + .6f * (1 - s)), t, 0, s);
    }

    /// <param name="burst">0 a plain circle, 1 spikes thrown out all round.</param>
    public static void MarkAt(Canvas c, float x, float y, float r, float t, float burst, float alpha)
    {
        void Band(float grow, uint rgb, float a, float turn)
        {
            const int N = 72; var f = new float[(N + 1) * 4];                              // one shape, out round the rim and back round the hole
            for (int i = 0; i <= N; i++)
            {
                float an = i % N * MathF.Tau / N + turn, w = 1 + .05f * MathF.Sin(an * 3 + t * 9) + .03f * MathF.Sin(an * 5 - t * 13);
                float inner = MathF.Max(1, r * (.74f - .1f * burst) * (2 - w) - grow), outer = r * w + grow; var (sn, cs) = MathF.SinCos(an); int o = (2 * N + 1 - i) * 2;
                f[2 * i] = cs * outer; f[2 * i + 1] = sn * outer; f[o] = cs * inner; f[o + 1] = sn * inner;
            }
            c.Transform(x, y); c.Poly(rgb, a, f);
            if (burst <= 0) return;
            for (int i = 0; i < 11; i++)
            {
                float an = i * MathF.Tau / 11 + turn + .3f * MathF.Sin(i * 2.4f), far = r * (1 + burst * (.35f + .75f * MathF.Abs(MathF.Sin(i * 1.7f + .6f)))) + grow * 2, w = .17f; var (s0, c0) = MathF.SinCos(an - w); var (s1, c1) = MathF.SinCos(an + w); var (s2, c2) = MathF.SinCos(an + .07f);
                c.Transform(x, y); c.Poly(rgb, a, c0 * r * .92f, s0 * r * .92f, c2 * far, s2 * far, c1 * r * .92f, s1 * r * .92f);
            }
        }
        float edge = MathF.Max(2.5f, r * .06f); Band(edge, Ink, alpha, .05f); Band(0, Foam, alpha, 0);
    }

    public const int MenuW = 640, MenuH = 640;

    public static void Menu(Canvas c, (string Name, string Value, bool On)[] rows, int selected, float t)
    {
        c.Clear();
        float s = Out(t / .22f), dx = -70 * (1 - s);
        // Slanted sheet of deep water, lighter toward the surface
        const float lean = .1f;
        c.Transform(dx + 84, 14, 0, 1, lean);
        c.Poly(Sky, .5f, -14, 10, 528, 10, 528, 612, -14, 612);
        c.Poly(Night, .96f, 0, 0, 540, 0, 540, 600, 0, 600);
        for (int i = 0; i < 6; i++) c.Poly(Sea, .13f, 0, 0, 540, 0, 540, 40 + i * 34, 0, 86 + i * 34);
        Wave(c, 0, 540, 470, 600, 13, .4f, Deep, .75f);
        Wave(c, 0, 540, 508, 600, 10, 2.1f, Sea, .45f);
        Wave(c, 0, 540, 548, 600, 8, 4.2f, Sky, .3f);
        c.Poly(White, 1, 0, 0, 540, 0, 540, 4, 0, 4);

        c.Transform(dx + 552, 82);
        Ring(c, 52, 0, Sky, .2f); Ring(c, 38, 0, Foam, .95f); Ring(c, 34, 0, White, 1);
        c.Transform(dx + 552, 82); Ring(c, 60, 58.6f, Foam, .5f); Ring(c, 74, 73, Foam, .25f);

        c.Transform(dx + 104, 48, 0, 1, Italic);
        c.Text("INSTA-KILL", 3.5f, 3.5f, 43, Ink, 1.45f, .9f); c.Text("INSTA-KILL", 0, 0, 43, White, 1.45f);
        c.Transform(dx + 90, 114, 0, 1, lean); c.Poly(Sky, 1, 0, 0, 300, 0, 300, 3, 0, 3);

        for (int i = 0; i < rows.Length; i++)
        {
            float y = 134 + i * 37, ox = dx + 104 - (y - 14) * lean; bool sel = i == selected;
            if (sel)
            {
                c.Transform(ox - 34, y - 9, 0, 1, .32f);
                c.Poly(Sky, .9f, -4, 4, 512, 4, 512, 38, -4, 38);
                c.Poly(White, 1, 8, 1, 520, 1, 520, 34, 8, 34);
            }
            uint text = sel ? Ink : White;
            c.Transform(ox, y, 0, 1, Italic);
            c.Text(rows[i].Name, 0, 0, 19, text, 1.1f, sel ? 1 : .92f);
            float w = Canvas.Measure(rows[i].Value, 19);
            bool off = rows[i].Value == "OFF";
            c.Text(rows[i].Value, 452 - w, 0, 19, sel ? (off ? Deep : Sea) : off ? Sky : Foam, 1.35f, off ? .5f : 1);
            if (rows[i].On) { c.Transform(ox + 470, y + 9.5f); Ring(c, 6, 0, sel ? Sea : Sky, 1); Ring(c, 10, 8.6f, sel ? Sea : Sky, .7f); }
        }
        c.Transform(dx + 58, 584, 0, 1, Italic);
        c.Text("UP/DOWN: PICK   LEFT/RIGHT: CHANGE   F7: CLOSE", 0, 0, 11.5f, White, 1.1f, .9f);
        c.Fade(s);
    }
}
