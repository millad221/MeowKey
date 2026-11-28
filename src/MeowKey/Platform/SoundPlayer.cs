using MeowKey.Core.Audio;

namespace MeowKey.Platform;

public enum LoopSound : byte { None, Purr, Snore, Scratch, Eat, Drink }

/// <summary>
/// Plays the cat sounds with PlaySound from memory (no audio engine loaded, ~zero cost
/// when silent). Buffers are pinned because playback is asynchronous. One sound at a time.
/// </summary>
internal sealed unsafe class SoundPlayer : IDisposable
{
    private byte[]? _purr, _snore;
    private readonly Dictionary<LoopSound, byte[]?> _loops = new();
    private readonly Dictionary<string, byte[]?> _effects = new();
    private double _busyUntil;
    private readonly byte[]?[] _meows = new byte[CatSounds.MeowCount][];
    private float _volume = -1f;
    private LoopSound _loop;
    private int _nextMeow;

    public bool Enabled { get; set; }

    public void SetVolume(float volume)
    {
        if (MathF.Abs(volume - _volume) < 0.001f) return;
        var loop = _loop;
        Stop();
        _volume = volume;
        Forget(); // rebuilt lazily at the new volume
        Loop(loop);
    }

    private void Forget()
    {
        _purr = _snore = null;
        _loops.Clear();
        _effects.Clear();
        for (int i = 0; i < _meows.Length; i++) _meows[i] = null;
    }

    private static double Now => Environment.TickCount64 / 1000.0;

    private static byte[] Pinned(byte[] data)
    {
        var p = GC.AllocateArray<byte>(data.Length, pinned: true);
        data.CopyTo(p, 0);
        return p;
    }

    /// <summary>Forgets the prepared sounds so the user's own files are picked up.</summary>
    public void Reload()
    {
        var loop = _loop;
        Stop();
        Forget();
        Loop(loop);
    }

    /// <summary>
    /// A one-off sound by name (see <see cref="CatSounds.Names"/>); does nothing when the cat has
    /// no sound for it. Stops a loop; the caller starts it again once this one is over.
    /// </summary>
    /// <returns>Whether something is playing.</returns>
    public bool Play(string name)
    {
        if (!Enabled || _volume <= 0f) return false;
        if (!_effects.TryGetValue(name, out var data))
        {
            data = CatSounds.Effect(name, _volume) is { } wav ? Pinned(wav) : null;
            _effects[name] = data;
        }
        if (data is null) return false;
        _loop = LoopSound.None;
        int rate = Math.Max(1, BitConverter.ToInt32(data, 24));
        _busyUntil = Now + (data.Length - 44) / 2.0 / rate;
        fixed (byte* p = data) Win32.PlaySound(p, 0, Win32.SND_MEMORY | Win32.SND_ASYNC | Win32.SND_NODEFAULT);
        return true;
    }

    private byte[]? LoopData(LoopSound sound)
    {
        if (_loops.TryGetValue(sound, out var data)) return data;
        data = CatSounds.Effect(sound.ToString().ToLowerInvariant(), _volume) is { } wav ? Pinned(wav) : null;
        _loops[sound] = data;
        return data;
    }

    /// <summary>A one-off sound is still playing (a loop waits for it instead of cutting it off).</summary>
    public bool Busy => Now < _busyUntil;

    public void Meow()
    {
        if (!Enabled || _volume <= 0f) return;
        int i = _nextMeow++ % _meows.Length;
        _meows[i] ??= Pinned(CatSounds.Meow(_volume, (uint)i));
        _loop = LoopSound.None;
        _busyUntil = Now + 1.2;
        fixed (byte* p = _meows[i]) Win32.PlaySound(p, 0, Win32.SND_MEMORY | Win32.SND_ASYNC | Win32.SND_NODEFAULT);
    }

    /// <summary>Starts (or keeps) a looping sound; None stops the current loop.</summary>
    public void Loop(LoopSound sound)
    {
        if (sound == _loop) return;
        if (sound == LoopSound.None || !Enabled || _volume <= 0f)
        {
            if (_loop != LoopSound.None) Stop();
            return;
        }
        if (Busy) return;
        byte[]? data = sound switch
        {
            LoopSound.Purr => _purr ??= Pinned(CatSounds.Purr(_volume)),
            LoopSound.Snore => _snore ??= Pinned(CatSounds.Snore(_volume)),
            _ => LoopData(sound),
        };
        if (data is null) return;
        _loop = sound;
        fixed (byte* p = data) Win32.PlaySound(p, 0, Win32.SND_MEMORY | Win32.SND_ASYNC | Win32.SND_LOOP | Win32.SND_NODEFAULT);
    }

    public void Stop()
    {
        _loop = LoopSound.None;
        Win32.PlaySound(null, 0, 0);
    }

    public void Dispose() => Stop();
}
