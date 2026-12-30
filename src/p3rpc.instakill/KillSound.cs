using System.Reflection;
using System.Runtime.InteropServices;

namespace p3rpc.instakill;

/// <summary>Plays our own kill sound, built into the mod, at the chosen volume. Playing never holds up the game.</summary>
public static unsafe class KillSound
{
    private static readonly object Gate = new();
    private static byte* _ready; private static int _readyVolume = -1; private static string _readyName = "";

    public static void Play(int volume, bool full, Action<string> log)
    {
        if (volume <= 0) return;
        string name = full ? "takeover.wav" : "kill.wav";
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                lock (Gate)
                {
                    if (_readyVolume != volume || _readyName != name)
                    {
                        PlaySoundW(null, 0, 0);                                      // stop before the old copy goes away
                        var wav = Load(volume, name);
                        if (_ready != null) NativeMemory.Free(_ready);
                        _ready = (byte*)NativeMemory.Alloc((nuint)wav.Length);        // must outlive this call: it plays from here
                        wav.CopyTo(new Span<byte>(_ready, wav.Length)); _readyVolume = volume; _readyName = name;
                    }
                    PlaySoundW(_ready, 0, 0x1 | 0x2 | 0x4);                           // in the background, no Windows beep, from memory
                }
            }
            catch (Exception e) { log("Sound: " + e.Message); }
        });
    }

    /// <summary>The WAV with its samples scaled; 10 is full volume.</summary>
    public static byte[] Load(int volume, string name = "kill.wav")
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;
        var b = new byte[s.Length]; s.ReadExactly(b);
        float g = MathF.Pow(Math.Clamp(volume, 0, 10) / 10f, 1.6f);
        var samples = MemoryMarshal.Cast<byte, short>(b.AsSpan(44));
        for (int i = 0; i < samples.Length; i++) samples[i] = (short)(samples[i] * g);
        return b;
    }

    [DllImport("winmm")] private static extern int PlaySoundW(byte* sound, nint module, uint flags);
}
