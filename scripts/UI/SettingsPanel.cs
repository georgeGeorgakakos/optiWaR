using System;
using Godot;
using Rts.Presentation;

namespace Rts.UI;

/// <summary>Settings screen with tabs, shared by the main menu and the pause menu. Changes apply and save immediately.</summary>
public partial class SettingsPanel : PanelContainer
{
    /// <param name="onRebuild">Called after a change that needs the menu redrawn (language, name); null in battle.</param>
    public static SettingsPanel Create(Action onBack, Action onRebuild = null)
    {
        Settings.EnsureLoaded();
        Profile.Load();
        var p = new SettingsPanel { CustomMinimumSize = new Vector2(640, 0) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        p.AddChild(col);
        col.AddChild(UiTheme.Heading(Lang.T("SETTINGS"), 46, UiTheme.Gold));

        var tabs = new TabContainer { CustomMinimumSize = new Vector2(0, 380) };
        col.AddChild(tabs);

        // ---- Video
        var video = Page(tabs, Lang.T("VIDEO"));
        video.AddChild(Choice(Lang.T("Display mode") + "  (F11)", Array.ConvertAll(Settings.DisplayModes, Lang.T), Settings.DisplayMode,
            i => { Settings.DisplayMode = i; Settings.Save(); Settings.Apply(); }));
        video.AddChild(Toggle(Lang.T("Vertical sync"), Settings.VSync, v => { Settings.VSync = v; Settings.Apply(); }));
        int sizeIndex = Math.Max(0, Array.IndexOf(Settings.WindowSizes, Settings.WindowSize));
        video.AddChild(Choice(Lang.T("Window size"), Array.ConvertAll(Settings.WindowSizes, s => $"{s.X} × {s.Y}"), sizeIndex,
            i => { Settings.WindowSize = Settings.WindowSizes[i]; Settings.Save(); Settings.Apply(); }));
        video.AddChild(Choice(Lang.T("Graphics quality"), Array.ConvertAll(Settings.QualityNames, Lang.T), Settings.Quality, i => Settings.SetQuality(i)));
        video.AddChild(Note("Low and Medium draw the 3D scene at a lower resolution and sharpen it (FSR): much faster, slightly softer."));
        video.AddChild(Note("Advanced (\"Auto\" follows the quality setting):"));
        video.AddChild(Choice(Lang.T("Anti-aliasing"), Array.ConvertAll(Settings.AntiAliasingNames, Lang.T), Settings.AntiAliasing,
            i => { Settings.AntiAliasing = i; Settings.GraphicsChanged(); }));
        video.AddChild(Choice(Lang.T("Upscaling"), Array.ConvertAll(Settings.UpscalerNames, Lang.T), Settings.Upscaler,
            i => { Settings.Upscaler = i; Settings.GraphicsChanged(); }));
        int scaleIndex = Math.Max(0, Array.FindIndex(Settings.RenderScales, r => Mathf.IsEqualApprox(r.value, Settings.RenderScale)));
        video.AddChild(Choice(Lang.T("Render scale"), Array.ConvertAll(Settings.RenderScales, r => Lang.T(r.name)), scaleIndex,
            i => { Settings.RenderScale = Settings.RenderScales[i].value; Settings.GraphicsChanged(); }));
        video.AddChild(Choice(Lang.T("Reflections"), Array.ConvertAll(Settings.AutoOnOff, Lang.T), Settings.Reflections,
            i => { Settings.Reflections = i; Settings.GraphicsChanged(); }));
        video.AddChild(Choice(Lang.T("Global illumination"), Array.ConvertAll(Settings.AutoOnOff, Lang.T), Settings.GlobalIllumination,
            i => { Settings.GlobalIllumination = i; Settings.GraphicsChanged(); }));
        video.AddChild(Choice(Lang.T("Picture style"), Array.ConvertAll(Settings.VisualStyles, Lang.T), Settings.VisualStyle,
            i => { Settings.VisualStyle = i; Settings.GraphicsChanged(); }));
        video.AddChild(Toggle(Lang.T("Colour grading"), Settings.ColourGrading, v => { Settings.ColourGrading = v; Settings.GraphicsChanged(); }));
        if (Settings.HdrSupported)
            video.AddChild(Toggle(Lang.T("HDR output"), Settings.Hdr, v => { Settings.Hdr = v; Settings.GraphicsChanged(); }));

        // ---- Audio
        var audio = Page(tabs, Lang.T("AUDIO"));
        audio.AddChild(Slider(Lang.T("Master volume"), Settings.MasterVolume, v => Settings.MasterVolume = v));
        audio.AddChild(Slider(Lang.T("Music volume"), Settings.MusicVolume, v => Settings.MusicVolume = v));
        audio.AddChild(Slider(Lang.T("Effects volume"), Settings.EffectsVolume, v => Settings.EffectsVolume = v));
        audio.AddChild(Slider(Lang.T("Announcer volume"), Settings.VoiceVolume, v => Settings.VoiceVolume = v));
        audio.AddChild(Toggle(Lang.T("Battle announcer"), Settings.Announcer, v => Settings.Announcer = v));
        audio.AddChild(Note("Add your own music: put .ogg or .mp3 files in assets/audio/music."));

        // ---- Gameplay
        var game = Page(tabs, Lang.T("GAMEPLAY"));
        int speedIndex = Array.FindIndex(Settings.GameSpeeds, g => Mathf.IsEqualApprox(g.value, Settings.GameSpeed));
        game.AddChild(Choice(Lang.T("Game speed"), Array.ConvertAll(Settings.GameSpeeds, g => Lang.T(g.name)), speedIndex < 0 ? 1 : speedIndex,
            i => { Settings.GameSpeed = Settings.GameSpeeds[i].value; Settings.Save(); }));
        game.AddChild(Choice(Lang.T("Language"), new[] { "English", "Ελληνικά" }, Settings.Language == "el" ? 1 : 0, i =>
        {
            Settings.Language = i == 1 ? "el" : "en";
            Settings.Save();
            onRebuild?.Invoke();
        }));
        var nameRow = Row(Lang.T("Your name"));
        var nameEdit = new LineEdit { Text = Profile.Name, SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 32 };
        nameEdit.TextSubmitted += t => { Profile.Name = t.Trim().Length > 0 ? t.Trim() : Profile.Name; Profile.Save(); onRebuild?.Invoke(); };
        nameEdit.FocusExited += () => { if (nameEdit.Text.Trim().Length > 0) { Profile.Name = nameEdit.Text.Trim(); Profile.Save(); } };
        nameRow.AddChild(nameEdit);
        game.AddChild(nameRow);
        game.AddChild(Note("Language applies to the menus; the battle interface follows in the next update."));

        // ---- Controls
        var controls = Page(tabs, Lang.T("CONTROLS"));
        controls.AddChild(Toggle(Lang.T("Scroll at screen edges"), Settings.EdgeScroll, v => Settings.EdgeScroll = v));
        controls.AddChild(Toggle(Lang.T("Keep the mouse inside the window"), Settings.ConfineMouse, v => Settings.ConfineMouse = v));
        controls.AddChild(Toggle(Lang.T("Middle-drag pulls the map (instead of moving the camera)"), Settings.GrabDrag, v => Settings.GrabDrag = v));
        controls.AddChild(Slider(Lang.T("Camera speed"), (Settings.PanSpeed - 0.5f) / 1.5f, v => Settings.PanSpeed = 0.5f + v * 1.5f, v => $"{0.5f + v * 1.5f:0.0}×"));
        var keys = new GridContainer { Columns = 2 };
        keys.AddThemeConstantOverride("h_separation", 26);
        foreach (var (k, what) in new[]
        {
            ("Left click / drag", "Select"), ("Right click", "Move, attack, harvest"), ("A + left click", "Attack-move"),
            ("S", "Stop"), ("Ctrl + 1–9", "Save group"), ("1–9", "Select group"),
            ("Arrows / screen edges", "Move camera"), ("Middle drag / Q, E", "Rotate camera"), ("Wheel", "Zoom"), ("Space", "Centre on selection"), ("Home", "Reset camera"), ("Esc", "Menu"),
        })
        {
            keys.AddChild(UiTheme.Text(k, 17, UiTheme.Gold, UiTheme.Bold));
            keys.AddChild(UiTheme.Text(what, 17, UiTheme.Muted, UiTheme.SemiBold));
        }
        controls.AddChild(keys);

        // ---- Interface
        var iface = Page(tabs, Lang.T("INTERFACE"));
        iface.AddChild(Toggle(Lang.T("Show FPS counter"), Settings.ShowFps, v => Settings.ShowFps = v));
        iface.AddChild(Toggle(Lang.T("Screen shake from explosions"), Settings.ScreenShake, v => Settings.ScreenShake = v));
        iface.AddChild(Note("The FPS readout also shows triangles drawn and the heaviest imported model."));

        col.AddChild(UiTheme.MenuButton(Lang.T("BACK"), onBack, 200));
        return p;
    }

    private static VBoxContainer Page(TabContainer tabs, string title)
    {
        var scroll = new ScrollContainer { Name = title, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        page.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(page);
        tabs.AddChild(scroll);
        return page;
    }

    private static Label Note(string text)
    {
        var l = UiTheme.Text(text, 15, UiTheme.Muted);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(560, 0);
        return l;
    }

    private static HBoxContainer Row(string label)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        var l = UiTheme.Text(label, 21, UiTheme.Ink, UiTheme.SemiBold);
        l.CustomMinimumSize = new Vector2(200, 0);
        row.AddChild(l);
        return row;
    }

    private static HBoxContainer Choice(string label, string[] options, int selected, Action<int> onChanged)
    {
        var row = Row(label);
        var pick = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        pick.AddThemeFontSizeOverride("font_size", 20);
        foreach (var o in options) pick.AddItem(o);
        pick.Selected = selected;
        pick.ItemSelected += i => onChanged((int)i);
        UiTheme.AddSounds(pick);
        row.AddChild(pick);
        return row;
    }

    private static HBoxContainer Slider(string label, float value, Action<float> set, Func<float, string> format = null)
    {
        format ??= v => $"{v * 100:0}%";
        var row = Row(label);
        var readout = UiTheme.Text(format(value), 20, UiTheme.Gold, UiTheme.Bold);
        readout.CustomMinimumSize = new Vector2(64, 0);
        var slider = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = value, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        slider.ValueChanged += v =>
        {
            set((float)v);
            readout.Text = format((float)v);
            Settings.Save();
            Sound.ApplyVolumes();
        };
        slider.DragEnded += _ => Sound.Ui2D("ui_click", -6f);
        row.AddChild(slider);
        row.AddChild(readout);
        return row;
    }

    private static CheckButton Toggle(string label, bool initial, Action<bool> onChanged)
    {
        var t = new CheckButton { Text = label, ButtonPressed = initial, MouseDefaultCursorShape = CursorShape.PointingHand };
        t.Toggled += v =>
        {
            onChanged(v);
            Settings.Save();
        };
        UiTheme.AddSounds(t);
        return t;
    }
}
