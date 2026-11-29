using Godot;

namespace Rts.UI;

/// <summary>Player settings, saved to user://settings.cfg and applied on startup.</summary>
public static class Settings
{
    private const string Path = "user://settings.cfg";
    private static bool _loaded;

    /// <summary>0 Windowed, 1 Fullscreen (borderless, instant Alt+Tab), 2 Exclusive fullscreen
    /// (the game owns the screen: can be a little faster, slower to Alt+Tab). F11 or Alt+Enter toggle.</summary>
    public static int DisplayMode = 1;
    public static readonly string[] DisplayModes = { "Windowed", "Fullscreen", "Exclusive fullscreen" };
    public static bool Fullscreen => DisplayMode != 0;
    /// <summary>The last fullscreen kind used, so F11 returns to it.</summary>
    private static int _lastFullscreen = 1;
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

    // Advanced graphics. 0 = "Auto": follow the quality preset.
    /// <summary>Anti-aliasing: Auto, Off, FXAA, SMAA, MSAA 2×, MSAA 4×, TAA.</summary>
    public static int AntiAliasing;
    public static readonly string[] AntiAliasingNames = { "Auto", "Off", "FXAA (fastest)", "SMAA (sharp)", "MSAA 2×", "MSAA 4×", "TAA (smoothest)" };
    /// <summary>Upscaling: Auto, Native, FSR 1, FSR 2.</summary>
    public static int Upscaler;
    public static readonly string[] UpscalerNames = { "Auto", "Native resolution", "AMD FSR 1", "AMD FSR 2 (better)" };
    /// <summary>3D render scale for FSR (0 = Auto).</summary>
    public static float RenderScale;
    public static readonly (string name, float value)[] RenderScales = { ("Auto", 0f), ("50%", 0.5f), ("67%", 0.67f), ("77%", 0.77f), ("85%", 0.85f), ("100%", 1f) };
    /// <summary>Reflections on water and wet ground (Auto = High and Ultra).</summary>
    public static int Reflections;
    /// <summary>Global illumination: sunlight bouncing off the ground (opt-in; Auto = off).</summary>
    public static int GlobalIllumination;
    public static readonly string[] AutoOnOff = { "Auto", "On", "Off" };
    /// <summary>HDR output on HDR monitors (Windows, Godot 4.7+).</summary>
    public static bool Hdr;
    /// <summary>Colour grading: a look per map and time of day.</summary>
    public static bool ColourGrading = true;
    /// <summary>Picture style. Classic: punchy colours, warm sun, blue-tinted shadows, crisp
    /// shadows, little haze and a steeper camera, in the spirit of 2000s RTS games.
    /// Natural: softer, photographic light.</summary>
    public static int VisualStyle;
    public static readonly string[] VisualStyles = { "Classic", "Natural" };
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
            // Older settings files only had a fullscreen on/off switch.
            DisplayMode = cfg.HasSectionKey("video", "display_mode")
                ? Mathf.Clamp((int)cfg.GetValue("video", "display_mode", DisplayMode), 0, 2)
                : (bool)cfg.GetValue("video", "fullscreen", true) ? 1 : 0;
            VSync = (bool)cfg.GetValue("video", "vsync", VSync);
            EdgeScroll = (bool)cfg.GetValue("controls", "edge_scroll", EdgeScroll);
            PanSpeed = (float)cfg.GetValue("controls", "pan_speed", PanSpeed);
            ConfineMouse = (bool)cfg.GetValue("controls", "confine_mouse", ConfineMouse);
            GrabDrag = (bool)cfg.GetValue("controls", "grab_drag", GrabDrag);
            ShowFps = (bool)cfg.GetValue("interface", "show_fps", ShowFps);
            Quality = Mathf.Clamp((int)cfg.GetValue("video", "quality", Quality), 0, 3);
            AntiAliasing = Mathf.Clamp((int)cfg.GetValue("video", "anti_aliasing", AntiAliasing), 0, AntiAliasingNames.Length - 1);
            Upscaler = Mathf.Clamp((int)cfg.GetValue("video", "upscaler", Upscaler), 0, UpscalerNames.Length - 1);
            RenderScale = (float)cfg.GetValue("video", "render_scale", RenderScale);
            Reflections = Mathf.Clamp((int)cfg.GetValue("video", "reflections", Reflections), 0, 2);
            GlobalIllumination = Mathf.Clamp((int)cfg.GetValue("video", "global_illumination", GlobalIllumination), 0, 2);
            Hdr = (bool)cfg.GetValue("video", "hdr", Hdr);
            ColourGrading = (bool)cfg.GetValue("video", "colour_grading", ColourGrading);
            VisualStyle = Mathf.Clamp((int)cfg.GetValue("video", "visual_style", VisualStyle), 0, 1);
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
        // Command line: --fullscreen or --windowed for this run only (not saved).
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--fullscreen") DisplayMode = 1;
            else if (arg == "--windowed") DisplayMode = 0;
        }
        if (DisplayMode != 0) _lastFullscreen = DisplayMode;
        Apply();
    }

    /// <summary>F11 / Alt+Enter: switch between a window and fullscreen, and remember it.</summary>
    public static void ToggleFullscreen()
    {
        if (DisplayMode != 0) { _lastFullscreen = DisplayMode; DisplayMode = 0; }
        else DisplayMode = _lastFullscreen;
        Save();
        Apply();
    }

    public static void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("video", "display_mode", DisplayMode);
        cfg.SetValue("video", "fullscreen", Fullscreen);
        cfg.SetValue("video", "vsync", VSync);
        cfg.SetValue("controls", "edge_scroll", EdgeScroll);
        cfg.SetValue("controls", "pan_speed", PanSpeed);
        cfg.SetValue("controls", "confine_mouse", ConfineMouse);
        cfg.SetValue("controls", "grab_drag", GrabDrag);
        cfg.SetValue("interface", "show_fps", ShowFps);
        cfg.SetValue("video", "quality", Quality);
        cfg.SetValue("video", "anti_aliasing", AntiAliasing);
        cfg.SetValue("video", "upscaler", Upscaler);
        cfg.SetValue("video", "render_scale", RenderScale);
        cfg.SetValue("video", "reflections", Reflections);
        cfg.SetValue("video", "global_illumination", GlobalIllumination);
        cfg.SetValue("video", "hdr", Hdr);
        cfg.SetValue("video", "colour_grading", ColourGrading);
        cfg.SetValue("video", "visual_style", VisualStyle);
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
        var mode = DisplayMode switch
        {
            2 => DisplayServer.WindowMode.ExclusiveFullscreen,
            1 => DisplayServer.WindowMode.Fullscreen,
            _ => DisplayServer.WindowMode.Windowed,
        };
        if (DisplayServer.WindowGetMode() != mode) DisplayServer.WindowSetMode(mode);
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

    /// <summary>Save and re-apply after changing one of the advanced graphics options.</summary>
    public static void GraphicsChanged()
    {
        Save();
        QualityChanged?.Invoke();
    }

    /// <summary>HDR output is available on this display (Windows, Forward+ renderer, HDR monitor).</summary>
    public static bool HdrSupported =>
        DisplayServer.HasFeature(DisplayServer.Feature.HdrOutput) && DisplayServer.WindowIsHdrOutputSupported();
}
