using System.Collections.Generic;
using Godot;
using Rts.UI;

namespace Rts.Presentation;

/// <summary>
/// Sound effects and music. Effects live in assets/audio/sfx (name.wav/.ogg), music is any
/// .ogg/.mp3/.wav in assets/audio/music, played in a random order. A single host node is
/// kept on the scene tree root so music carries on between the menu and battles.
/// </summary>
public static class Sound
{
    private const string SfxFolder = "res://assets/audio/sfx/";
    private const string MusicFolder = "res://assets/audio/music";
    private static Node _host;
    private static AudioStreamPlayer _music;
    private static readonly List<AudioStreamPlayer> Ui = new();
    private static readonly List<AudioStreamPlayer3D> World = new();
    private static readonly Dictionary<string, AudioStream> Cache = new();
    private static readonly Dictionary<string, ulong> LastPlayed = new();
    private static List<string> _tracks;
    private static int _track = -1;

    /// <summary>The node that owns all players (kept across scenes).</summary>
    public static Node Host => _host;

    public static void Ensure(Node anyNode)
    {
        if (_host != null && GodotObject.IsInstanceValid(_host)) return;
        EnsureBus("Music");
        EnsureBus("Effects");
        EnsureBus("Voice");
        _host = new Node { Name = "SoundHost", ProcessMode = Node.ProcessModeEnum.Always };
        anyNode.GetTree().Root.CallDeferred(Node.MethodName.AddChild, _host);
        _music = new AudioStreamPlayer { Bus = "Music", VolumeDb = -4f };
        _music.Finished += NextTrack;
        _host.AddChild(_music);
        for (int i = 0; i < 6; i++)
        {
            var p = new AudioStreamPlayer { Bus = "Effects" };
            Ui.Add(p);
            _host.AddChild(p);
        }
        for (int i = 0; i < 24; i++)
        {
            var p = new AudioStreamPlayer3D { Bus = "Effects", UnitSize = 18f, MaxDistance = 140f, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance, AttenuationFilterCutoffHz = 3500f, AttenuationFilterDb = -18f, DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled };
            World.Add(p);
            _host.AddChild(p);
        }
        ApplyVolumes();
    }

    private static void EnsureBus(string name)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        AudioServer.AddBus();
        int i = AudioServer.BusCount - 1;
        AudioServer.SetBusName(i, name);
        AudioServer.SetBusSend(i, "Master");
        if (name == "Voice")
        {
            // The announcer comes over a field radio: thin, band-limited, with a touch of grit.
            AudioServer.AddBusEffect(i, new AudioEffectHighPassFilter { CutoffHz = 280f });
            AudioServer.AddBusEffect(i, new AudioEffectLowPassFilter { CutoffHz = 5200f });
            AudioServer.AddBusEffect(i, new AudioEffectCompressor { Threshold = -18f, Ratio = 3f, AttackUs = 50f, ReleaseMs = 120f, Gain = 4f });
        }
        if (name == "Effects")
        {
            // Battlefield acoustics: a short outdoor echo so gunfire carries, and a compressor
            // so a big barrage stays loud without clipping.
            AudioServer.AddBusEffect(i, new AudioEffectReverb { RoomSize = 0.55f, Damping = 0.7f, Wet = 0.12f, Dry = 1f, Spread = 0.8f, PredelayMsec = 45f });
            AudioServer.AddBusEffect(i, new AudioEffectCompressor { Threshold = -14f, Ratio = 4f, AttackUs = 20f, ReleaseMs = 180f });
            AudioServer.AddBusEffect(i, new AudioEffectHardLimiter { CeilingDb = -0.5f });
        }
    }

    public static void ApplyVolumes()
    {
        static float Db(float v) => v <= 0.001f ? -80f : Mathf.LinearToDb(v);
        AudioServer.SetBusVolumeDb(0, Db(Settings.MasterVolume));
        int m = AudioServer.GetBusIndex("Music"), e = AudioServer.GetBusIndex("Effects"), v = AudioServer.GetBusIndex("Voice");
        if (m >= 0) AudioServer.SetBusVolumeDb(m, Db(Settings.MusicVolume));
        if (e >= 0) AudioServer.SetBusVolumeDb(e, Db(Settings.EffectsVolume));
        if (v >= 0) AudioServer.SetBusVolumeDb(v, Db(Settings.VoiceVolume));
    }

    // ------------------------------------------------------------------ music

    public static void PlayMusic()
    {
        if (_music == null || _music.Playing) return;
        if (!_music.IsInsideTree()) { Callable.From(PlayMusic).CallDeferred(); return; }
        NextTrack();
    }

    private static void NextTrack()
    {
        if (_music == null) return;
        _tracks ??= FindTracks();
        if (_tracks.Count == 0) return;
        _track = _tracks.Count == 1 ? 0 : (_track + 1 + (int)(GD.Randi() % (uint)(_tracks.Count - 1))) % _tracks.Count;
        _music.Stream = ResourceLoader.Load<AudioStream>(_tracks[_track]);
        _music.Play();
    }

    private static List<string> FindTracks()
    {
        var list = new List<string>();
        if (!DirAccess.DirExistsAbsolute(MusicFolder)) return list;
        foreach (var f in ResourceLoader.ListDirectory(MusicFolder))
        {
            string l = f.ToLowerInvariant();
            if (l.EndsWith(".ogg") || l.EndsWith(".mp3") || l.EndsWith(".wav")) list.Add($"{MusicFolder}/{f}");
        }
        return list;
    }

    // ---------------------------------------------------------------- effects

    private static AudioStream Load(string name)
    {
        if (Cache.TryGetValue(name, out var s)) return s;
        foreach (var ext in new[] { ".ogg", ".wav", ".mp3" })
        {
            if (!ResourceLoader.Exists(SfxFolder + name + ext)) continue;
            s = ResourceLoader.Load<AudioStream>(SfxFolder + name + ext);
            break;
        }
        Cache[name] = s;
        return s;
    }

    /// <summary>Skip a sound if the same one played very recently (e.g. 20 guns firing at once).</summary>
    private static bool Throttled(string name, ulong minMs)
    {
        ulong now = Time.GetTicksMsec();
        if (LastPlayed.TryGetValue(name, out var last) && now - last < minMs) return true;
        LastPlayed[name] = now;
        return false;
    }

    /// <summary>Interface sound (no position).</summary>
    public static void Ui2D(string name, float volumeDb = 0f)
    {
        if (_host == null || !_host.IsInsideTree() || Throttled(name, 40)) return;
        var stream = Load(name);
        if (stream == null) return;
        foreach (var p in Ui)
        {
            if (p.Playing) continue;
            p.Stream = stream;
            p.VolumeDb = volumeDb;
            p.Play();
            return;
        }
    }

    /// <summary>Sound in the 3D world; quieter the further it is from the camera.</summary>
    /// <summary>Battle sounds are off behind the main menu.</summary>
    public static bool WorldEnabled = true;

    public static void At(string name, Vector3 position, float volumeDb = 0f, ulong throttleMs = 60)
    {
        if (!WorldEnabled || _host == null || !_host.IsInsideTree() || Throttled(name, throttleMs)) return;
        var stream = Load(name);
        if (stream == null) return;
        AudioStreamPlayer3D free = null;
        foreach (var p in World) if (!p.Playing) { free = p; break; }
        if (free == null) return;
        free.Stream = stream;
        free.GlobalPosition = position;
        free.VolumeDb = volumeDb;
        free.PitchScale = 0.92f + GD.Randf() * 0.16f;
        free.Play();
    }
}
