using System.Numerics;
using MeowKey.Core.Audio;
using MeowKey.Core.Roam;
using MeowKey.Core.Settings;
using MeowKey.Core.Vision;
using MeowKey.Platform;

namespace MeowKey.App;

/// <summary>
/// The cat's ears and eyes on the real world, both off unless the user turns them on: the
/// microphone hears its name (learned from the owner's own voice) and sudden bangs; the camera
/// sees a hand waving, stroking (petting), lifting, or a sudden big movement.
/// </summary>
internal sealed partial class CatApp
{
    public const int NameExamples = 3;

    private readonly string _voicePath = Path.Combine(SettingsStore.DefaultDirectory, "voice.json");
    private Microphone? _mic;
    private readonly VoiceListener _listener = new();
    private readonly List<Heard> _heard = new();
    private VoiceProfile? _voice;
    private List<float[][]>? _teaching;
    private float _teachSeconds;
    private double _heardNameAt = double.NegativeInfinity;

    private Webcam? _cam;
    private readonly GestureDetector _gestures = new();
    private bool _camPetting;
    private double _liftStart = -1;
    private Vector2 _liftFrom;

    public VoiceProfile? Voice => _voice;
    public bool MicrophoneFailed { get; private set; }
    public bool CameraFailed => _cam?.Failed == true;
    public bool CameraOn => _cam?.Running == true;
    public float CameraMotion => _gestures.Motion;
    /// <summary>Examples recorded so far while teaching the name, or -1 when not teaching.</summary>
    public int TeachingCount => _teaching?.Count ?? -1;
    public bool HeardNameRecently => _clock.Elapsed.TotalSeconds - _heardNameAt < 3;

    /// <summary>Petting by mouse on the head, or by slow strokes in front of the camera.</summary>
    private bool Petted => _petHeld || _camPetting;

    private void ApplySenses()
    {
        _mood.CanBeScared = _s.Fear;
        _mood.Timidity = _s.Timidity;
        _voice ??= VoiceProfile.Load(_voicePath);

        if (_s.Microphone && _mic is null && !_s.Hidden)
        {
            try { _mic = Microphone.Open(); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { _mic = null; }
            MicrophoneFailed = _mic is null;
        }
        else if ((!_s.Microphone || _s.Hidden) && _mic is not null)
        {
            _mic.Dispose();
            _mic = null;
            _teaching = null;
        }
        if (!_s.Microphone) MicrophoneFailed = false;

        if (_s.Camera && !_s.Hidden)
        {
            _cam ??= new Webcam();
            if (!_cam.Running && !_cam.Failed) _cam.Start();
        }
        else if (_cam is not null)
        {
            _cam.Dispose();
            _cam = null;
            _camPetting = false;
        }
    }

    /// <summary>Starts recording examples of the name: the next few words heard are the owner saying it.</summary>
    public void TeachName()
    {
        _teaching = new List<float[][]>();
        _teachSeconds = 0f;
    }

    /// <summary>Shows a fright right away, whatever the rules say.</summary>
    public void ShowFright() => _mood.Scare(1f, 0f, force: true);

    public void ForgetName()
    {
        _teaching = null;
        _voice = null;
        try { File.Delete(_voicePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private void UpdateSenses(double now)
    {
        if (_mic is not null)
        {
            _heard.Clear();
            _mic.Poll(pcm => _listener.Feed(pcm, _heard));
            foreach (var h in _heard)
            {
                if (h.Kind == HeardKind.Loud) _mood.Scare(h.Strength);
                else if (h.Features is { Length: > 0 } f)
                {
                    if (_teaching is not null)
                    {
                        _teaching.Add(f);
                        _teachSeconds += h.Seconds;
                        if (_teaching.Count >= NameExamples)
                        {
                            _voice = VoiceProfile.Learn(_teaching, _teachSeconds / _teaching.Count);
                            try { _voice.Save(_voicePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                            _teaching = null;
                        }
                        _settingsWindow?.Refresh();
                    }
                    else if (_voice?.Matches(f, h.Seconds) == true)
                    {
                        _heardNameAt = now;
                        _mood.HearName();
                        _settingsWindow?.Refresh();
                    }
                }
            }
        }

        if (_cam?.TakeNewest() is { } frame)
        {
            switch (_gestures.Feed(frame, Webcam.Width, Webcam.Height, now))
            {
                case Gesture.Wave: _mood.SeeWave(); break;
                case Gesture.Startle: _mood.Scare(0.85f); break;
                case Gesture.Lift:
                    if (_roaming && _roam.IsGrounded) { _liftStart = now; _liftFrom = _roam.Feet; }
                    _mood.Uppies();
                    break;
            }
            _camPetting = _gestures.Petting;
            _fullRate = true;
        }
    }

    /// <summary>Lifted by a hand in front of the camera: up into the air for a moment, then down again.</summary>
    private void UpdateLift(double now, float dt, float ppu)
    {
        if (_liftStart < 0) return;
        double t = now - _liftStart;
        if (t > 1.3 || _window.IsDragging)
        {
            _liftStart = -1;
            _roam.Release();
            return;
        }
        float up = (float)Math.Min(1.0, t / 0.45) * 150f * ppu;
        _roam.Hold(_liftFrom - new Vector2(0f, up), dt);
    }

    private void DisposeSenses()
    {
        _mic?.Dispose();
        _mic = null;
        _cam?.Dispose();
        _cam = null;
    }
}
