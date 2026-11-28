using Godot;

namespace Rts.UI;

/// <summary>Player settings, saved to user://settings.cfg and applied on startup.</summary>
public static class Settings
{
    private const string Path = "user://settings.cfg";
    private static bool _loaded;

    public static bool Fullscreen;
    public static bool VSync = true;
    public static bool EdgeScroll = true;
    /// <summary>Keep the mouse inside the game window during a battle, so edge scrolling always works.</summary>
    public static bool ConfineMouse = true;
    /// <summary>Middle-button drag: false = the camera moves the way you drag (Generals style), true = grab and pull the map.</summary>
    public static bool GrabDrag;
    public static bool ShowFps;
    public static float PanSpeed = 1f; // multiplier, 0.5 – 2
    /// <summary>0 Low, 1 Medium, 2 High, 3 Ultra.</summary>
    public static int Quality = 2;
    /// <summary>Battle pace: 0.75 slow, 1 normal, 1.5 fast, 2 very fast.</summary>
    public static float GameSpeed = 1f;
    public static string Language = "en";
    public static float MasterVolume = 0.8f, MusicVolume = 0.6f, EffectsVolume = 0.8f;
    /// <summary>Battle announcer voice ("Our base is under attack") and its volume.</summary>
    public static bool Announcer = true;
    public static float VoiceVolume = 0.9f;
    /// <summary>Camera shakes from nearby explosions.</summary>
    public static bool ScreenShake = true;
    /// <summary>Windowed size; ignored in fullscreen.</summary>
    public static Vector2I WindowSize = new(1600, 900);
    public static readonly Vector2I[] WindowSizes = { new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440) };

    public static readonly string[] QualityNames = { "Low", "Medium", "High", "Ultra" };
    public static readonly (string name, float value)[] GameSpeeds = { ("Slow", 0.75f), ("Normal", 1f), ("Fast", 1.5f), ("Very fast", 2f) };

    /// <summary>Raised when graphics quality changes so the battle scene can re-apply it.</summary>
    public static event System.Action QualityChanged;

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        var cfg = new ConfigFile();
        if (cfg.Load(Path) == Error.Ok)
        {
            Fullscreen = (bool)cfg.GetValue("video", "fullscreen", Fullscreen);
            VSync = (bool)cfg.GetValue("video", "vsync", VSync);
            EdgeScroll = (bool)cfg.GetValue("controls", "edge_scroll", EdgeScroll);
            PanSpeed = (float)cfg.GetValue("controls", "pan_speed", PanSpeed);
            ConfineMouse = (bool)cfg.GetValue("controls", "confine_mouse", ConfineMouse);
            GrabDrag = (bool)cfg.GetValue("controls", "grab_drag", GrabDrag);
            ShowFps = (bool)cfg.GetValue("interface", "show_fps", ShowFps);
            Quality = Mathf.Clamp((int)cfg.GetValue("video", "quality", Quality), 0, 3);
            GameSpeed = (float)cfg.GetValue("gameplay", "game_speed", GameSpeed);
            Language = (string)cfg.GetValue("gameplay", "language", Language);
            MasterVolume = (float)cfg.GetValue("audio", "master", MasterVolume);
            MusicVolume = (float)cfg.GetValue("audio", "music", MusicVolume);
            EffectsVolume = (float)cfg.GetValue("audio", "effects", EffectsVolume);
            VoiceVolume = (float)cfg.GetValue("audio", "voice", VoiceVolume);
            Announcer = (bool)cfg.GetValue("audio", "announcer", Announcer);
            ScreenShake = (bool)cfg.GetValue("interface", "screen_shake", ScreenShake);
            WindowSize = (Vector2I)cfg.GetValue("video", "window_size", WindowSize);
        }
        else if (DisplayServer.GetName() != "headless")
        {
            // First run: start lower on built-in (laptop) graphics chips.
            var type = RenderingServer.GetVideoAdapterType();
            Quality = type switch
            {
                RenderingDevice.DeviceType.DiscreteGpu => 2,
                RenderingDevice.DeviceType.IntegratedGpu => 1,
                _ => 0,
            };
        }
        Apply();
    }

    public static void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("video", "fullscreen", Fullscreen);
        cfg.SetValue("video", "vsync", VSync);
        cfg.SetValue("controls", "edge_scroll", EdgeScroll);
        cfg.SetValue("controls", "pan_speed", PanSpeed);
        cfg.SetValue("controls", "confine_mouse", ConfineMouse);
        cfg.SetValue("controls", "grab_drag", GrabDrag);
        cfg.SetValue("interface", "show_fps", ShowFps);
        cfg.SetValue("video", "quality", Quality);
        cfg.SetValue("gameplay", "game_speed", GameSpeed);
        cfg.SetValue("gameplay", "language", Language);
        cfg.SetValue("audio", "master", MasterVolume);
        cfg.SetValue("audio", "music", MusicVolume);
        cfg.SetValue("audio", "effects", EffectsVolume);
        cfg.SetValue("audio", "voice", VoiceVolume);
        cfg.SetValue("audio", "announcer", Announcer);
        cfg.SetValue("interface", "screen_shake", ScreenShake);
        cfg.SetValue("video", "window_size", WindowSize);
        cfg.Save(Path);
    }

    public static void Apply()
    {
        if (DisplayServer.GetName() == "headless") return;
        DisplayServer.WindowSetMode(Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        if (!Fullscreen)
        {
            var screen = DisplayServer.ScreenGetSize();
            var size = new Vector2I(Mathf.Min(WindowSize.X, screen.X), Mathf.Min(WindowSize.Y, screen.Y));
            if (DisplayServer.WindowGetSize() != size)
            {
                DisplayServer.WindowSetSize(size);
                DisplayServer.WindowSetPosition((screen - size) / 2);
            }
        }
        Rts.Presentation.Sound.ApplyVolumes();
    }

    public static void SetQuality(int q)
    {
        Quality = Mathf.Clamp(q, 0, 3);
        Save();
        QualityChanged?.Invoke();
    }
}
