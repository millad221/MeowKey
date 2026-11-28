using MeowKey.Core.Audio;

namespace MeowKey.Platform;

public enum LoopSound : byte { None, Purr, Snore }

/// <summary>
/// Plays the cat sounds with PlaySound from memory (no audio engine loaded, ~zero cost
/// when silent). Buffers are pinned because playback is asynchronous. One sound at a time.
/// </summary>
internal sealed unsafe class SoundPlayer : IDisposable
{
    private byte[]? _purr, _snore;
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
        _purr = _snore = null; // rebuilt lazily at the new volume
        for (int i = 0; i < _meows.Length; i++) _meows[i] = null;
        Loop(loop);
    }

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
        _purr = _snore = null;
        for (int i = 0; i < _meows.Length; i++) _meows[i] = null;
        Loop(loop);
    }

    public void Meow()
    {
        if (!Enabled || _volume <= 0f) return;
        int i = _nextMeow++ % _meows.Length;
        _meows[i] ??= Pinned(CatSounds.Meow(_volume, (uint)i));
        _loop = LoopSound.None;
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
        var data = sound == LoopSound.Purr
            ? _purr ??= Pinned(CatSounds.Purr(_volume))
            : _snore ??= Pinned(CatSounds.Snore(_volume * 0.7f));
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
