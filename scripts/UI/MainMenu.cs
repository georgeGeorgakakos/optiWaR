using System;
using Godot;
using Rts.Presentation;

namespace Rts.UI;

/// <summary>
/// Main menu. A live AI-vs-AI battle plays behind it (like the "shell map" in classic RTS games):
/// title and menu on the left, the commander's profile card top-right, an intel ticker along
/// the bottom, and the chosen screen sliding in on the right.
///
/// Dev options (after "--"): --screenshot=PATH --shot-frame=N
///   --panel=skirmish|campaign|load|replays|encyclopedia|settings|about
/// </summary>
public partial class MainMenu : Node
{
    private Control _ui;
    private Control _card;
    private VBoxContainer _panelHost;
    private Control _current;
    private Label _ticker;
    private int _tickerIndex;

    private static readonly (string en, string el)[] Intel =
    {
        ("INTEL  ·  Ferrum armour spotted moving through Iron Valley", "ΠΛΗΡΟΦΟΡΙΕΣ  ·  Τεθωρακισμένα Ferrum κινούνται στην Κοιλάδα του Σιδήρου"),
        ("INTEL  ·  Helios airbase reports the Hornet gunship ready for service", "ΠΛΗΡΟΦΟΡΙΕΣ  ·  Το ελικόπτερο Hornet είναι έτοιμο για δράση"),
        ("INTEL  ·  Veteran crews report for duty: chevrons mark units that have seen combat", "ΠΛΗΡΟΦΟΡΙΕΣ  ·  Τα σιρίτια δείχνουν τις μονάδες με εμπειρία μάχης"),
        ("INTEL  ·  Oil prices rise as the Coastal Front fields change hands", "ΠΛΗΡΟΦΟΡΙΕΣ  ·  Άνοδος τιμών πετρελαίου στο Παράκτιο Μέτωπο"),
        ("INTEL  ·  Legion fleet sighted in Harbour Strait", "ΠΛΗΡΟΦΟΡΙΕΣ  ·  Ο στόλος της Λεγεώνας εντοπίστηκε στα Στενά"),
        ("TIP  ·  Press A then click to attack-move; Ctrl + number to save a group", "ΣΥΜΒΟΥΛΗ  ·  A και κλικ για επιθετική κίνηση· Ctrl + αριθμός για ομάδα"),
        ("TIP  ·  Press Space to jump to the latest attack", "ΣΥΜΒΟΥΛΗ  ·  Πάτα Space για να δεις την τελευταία επίθεση"),
    };

    public override void _Ready()
    {
        Settings.EnsureLoaded();
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--lang=")) Settings.Language = arg["--lang=".Length..];
        Profile.Load();
        GetTree().Paused = false;
        GameSession.Load = null;
        GameSession.Replay = null;
        GameSession.Mission = null;
        Announcer.Reset();

        AddChild(new GameRoot { Name = "ShellBattle", Mode = GameMode.Shell });

        var layer = new CanvasLayer { Name = "Menu", Layer = 5 };
        AddChild(layer);
        _ui = new Control { Theme = UiTheme.Get(), MouseFilter = Control.MouseFilterEnum.Ignore };
        _ui.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_ui);

        // Cinematic framing: vignette, dark left side for the menu, letterbox bars.
        _ui.AddChild(UiTheme.Shade(true, new Color(0, 0, 0, 0.75f), 0.3f));
        _ui.AddChild(UiTheme.Shade(false, new Color(0.012f, 0.016f, 0.012f, 0.95f), 0.5f));
        foreach (bool top in new[] { true, false })
        {
            var bar = new ColorRect { Color = new Color(0, 0, 0, 0.55f), CustomMinimumSize = new Vector2(0, 34), MouseFilter = Control.MouseFilterEnum.Ignore };
            bar.SetAnchorsPreset(top ? Control.LayoutPreset.TopWide : Control.LayoutPreset.BottomWide);
            if (!top) { bar.GrowVertical = Control.GrowDirection.Begin; bar.OffsetTop = -34; }
            _ui.AddChild(bar);
            var line = new ColorRect { Color = new Color(UiTheme.Gold, 0.35f), CustomMinimumSize = new Vector2(0, 1), MouseFilter = Control.MouseFilterEnum.Ignore };
            line.SetAnchorsPreset(top ? Control.LayoutPreset.TopWide : Control.LayoutPreset.BottomWide);
            if (top) line.OffsetTop = 34; else { line.OffsetTop = -35; line.OffsetBottom = -34; }
            _ui.AddChild(line);
        }

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var (side, px) in new[] { ("left", 90), ("right", 70), ("top", 58), ("bottom", 58) })
            margin.AddThemeConstantOverride($"margin_{side}", px);
        _ui.AddChild(margin);

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddChild(row);
        row.AddChild(BuildMenuColumn());
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _panelHost = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            CustomMinimumSize = new Vector2(620, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        row.AddChild(_panelHost);

        var card = _card = ProfileCard();
        card.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        card.GrowHorizontal = Control.GrowDirection.Begin;
        card.Position = new Vector2(-70 - 380, 52);
        _ui.AddChild(card);
        UiTheme.AnimateIn(card, 0.5f, 0f);

        // Bottom bar: version, intel ticker, live indicator.
        var bottom = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        bottom.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        bottom.OffsetLeft = 90;
        bottom.OffsetRight = -70;
        bottom.OffsetTop = -30;
        bottom.OffsetBottom = -6;
        _ui.AddChild(bottom);
        var footer = UiTheme.Text($"v{GameInfo.Version}   ·   © {GameInfo.Year} {Profile.Name}", 16, UiTheme.Muted, UiTheme.SemiBold);
        footer.CustomMinimumSize = new Vector2(330, 0);
        bottom.AddChild(footer);
        _ticker = UiTheme.Text("", 17, UiTheme.GoldDim, UiTheme.Bold, HorizontalAlignment.Center);
        _ticker.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _ticker.ClipText = true;
        bottom.AddChild(_ticker);
        NextIntel();
        var live = UiTheme.Text("●  " + Lang.T("LIVE BATTLE"), 16, new Color(UiTheme.Defeat, 0.9f), UiTheme.Bold, HorizontalAlignment.Right);
        live.CustomMinimumSize = new Vector2(330, 0);
        bottom.AddChild(live);
        var blink = live.CreateTween().SetLoops();
        blink.TweenProperty(live, "modulate:a", 0.35f, 0.9f);
        blink.TweenProperty(live, "modulate:a", 1f, 0.9f);

        Sound.Ensure(this);
        Sound.PlayMusic();
        HandleDevArgs();
        SceneFader.FadeIn(this, 0.9f);
    }

    private void NextIntel()
    {
        var (en, el) = Intel[_tickerIndex++ % Intel.Length];
        _ticker.Text = Settings.Language == "el" ? el : en;
        _ticker.Modulate = new Color(1, 1, 1, 0);
        var tw = _ticker.CreateTween();
        tw.TweenProperty(_ticker, "modulate:a", 1f, 0.6f);
        tw.TweenInterval(5.5f);
        tw.TweenProperty(_ticker, "modulate:a", 0f, 0.6f);
        tw.TweenCallback(Callable.From(NextIntel));
    }

    private Control BuildMenuColumn()
    {
        var col = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, CustomMinimumSize = new Vector2(520, 0) };
        col.AddThemeConstantOverride("separation", 4);

        var brand = new HBoxContainer();
        brand.AddThemeConstantOverride("separation", 18);
        var emblem = UiTheme.Emblem(96);
        emblem.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        brand.AddChild(emblem);
        var titleBox = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        titleBox.AddThemeConstantOverride("separation", -16);
        titleBox.AddChild(UiTheme.Heading(GameInfo.Title, 92, UiTheme.Gold));
        titleBox.AddChild(UiTheme.Text(Settings.Language == "el" ? Lang.T("REAL-TIME STRATEGY") : SpacedOut(Lang.T("REAL-TIME STRATEGY")), 21, UiTheme.Ink, UiTheme.SemiBold));
        brand.AddChild(titleBox);
        col.AddChild(brand);
        UiTheme.AnimateIn(brand, 0.1f, 0f);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26) });

        var latest = SaveStore.Latest();
        var entries = new System.Collections.Generic.List<(string title, string sub, Action act)>();
        if (latest is { } l)
            entries.Add(("CONTINUE", $"{l.save.Name}  ·  {l.save.SavedAt}", () => StartFromSave(l.save)));
        entries.Add(("CAMPAIGN", "Five missions on the coast", () => Open(CampaignPanel.Create(StartMission, CloseCurrent))));
        entries.Add(("SKIRMISH", "Battle the computer", () => Open(SkirmishPanel.Create(StartBattle, CloseCurrent))));
        entries.Add(("LOAD GAME", "Open a saved battle", () => Open(LoadPanel.Create(StartFromSave, CloseCurrent))));
        entries.Add(("REPLAYS", "Watch your past battles", () => Open(ReplayPanel.Create(StartReplay, CloseCurrent))));
        entries.Add(("ENCYCLOPEDIA", "Every unit and building", () => Open(EncyclopediaPanel.Create(CloseCurrent))));
        entries.Add(("SETTINGS", "Graphics, sound, controls", () => Open(SettingsPanel.Create(CloseCurrent, Rebuild))));
        entries.Add(("ABOUT", "The creator", () => Open(AboutPanel.Create(CloseCurrent))));
        entries.Add(("QUIT", "Leave the game", () => GetTree().Quit()));

        for (int i = 0; i < entries.Count; i++)
        {
            var (title, sub, act) = entries[i];
            var e = MenuEntry(i + 1, Lang.T(title), title == "CONTINUE" ? sub : Lang.T(sub), act, title == "CONTINUE");
            col.AddChild(e);
            UiTheme.AnimateIn(e, 0.2f + i * 0.06f, 0f);
        }
        return col;
    }

    /// <summary>A menu line: number, big title, small subtitle; a gold bar and glow slide in on hover.</summary>
    private static Button MenuEntry(int number, string title, string subtitle, Action action, bool highlight)
    {
        var b = new Button { CustomMinimumSize = new Vector2(480, 64), FocusMode = Control.FocusModeEnum.All, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        foreach (var s in new[] { "normal", "hover", "pressed", "focus", "hover_pressed", "disabled" })
            b.AddThemeStyleboxOverride(s, new StyleBoxEmpty());

        var glowGrad = new Gradient();
        glowGrad.SetColor(0, new Color(UiTheme.Gold, 0.22f));
        glowGrad.SetColor(1, new Color(UiTheme.Gold, 0f));
        var glow = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = glowGrad, Width = 64, Height = 4 },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0),
        };
        glow.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        b.AddChild(glow);
        var bar = new ColorRect { Color = UiTheme.Gold, MouseFilter = Control.MouseFilterEnum.Ignore, Size = new Vector2(4, 64), Scale = new Vector2(1, 0), Position = new Vector2(0, 0) };
        b.AddChild(bar);

        var rowBox = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Position = new Vector2(16, 4) };
        rowBox.AddThemeConstantOverride("separation", 16);
        var num = UiTheme.Text(number.ToString("00"), 18, UiTheme.GoldDim, UiTheme.Bold);
        num.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        num.MouseFilter = Control.MouseFilterEnum.Ignore;
        rowBox.AddChild(num);
        var texts = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        texts.AddThemeConstantOverride("separation", -8);
        var t = UiTheme.Text(title, 33, highlight ? UiTheme.Gold : UiTheme.Ink, UiTheme.Bold);
        t.MouseFilter = Control.MouseFilterEnum.Ignore;
        var st = UiTheme.Text(subtitle, 16, UiTheme.Muted, UiTheme.SemiBold);
        st.MouseFilter = Control.MouseFilterEnum.Ignore;
        texts.AddChild(t);
        texts.AddChild(st);
        rowBox.AddChild(texts);
        b.AddChild(rowBox);

        void Hover(bool on)
        {
            var tw = b.CreateTween().SetParallel();
            tw.TweenProperty(glow, "modulate:a", on ? 1f : 0f, 0.18f);
            tw.TweenProperty(bar, "scale:y", on ? 1f : 0f, 0.18f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tw.TweenProperty(rowBox, "position:x", on ? 30f : 16f, 0.18f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tw.TweenProperty(t, "theme_override_colors/font_color", on ? UiTheme.Gold : highlight ? UiTheme.Gold : UiTheme.Ink, 0.18f);
        }
        b.MouseEntered += () => Hover(true);
        b.MouseExited += () => Hover(false);
        b.FocusEntered += () => Hover(true);
        b.FocusExited += () => Hover(false);
        b.Pressed += action;
        UiTheme.AddSounds(b);
        return b;
    }

    /// <summary>Commander card: initials badge, name, rank, record and campaign progress.</summary>
    private static Control ProfileCard()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(380, 0) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.045f, 0.035f, 0.82f),
            BorderColor = new Color(UiTheme.Gold, 0.5f),
            BorderWidthLeft = 3,
            ContentMarginLeft = 16, ContentMarginRight = 18, ContentMarginTop = 12, ContentMarginBottom = 12,
        });
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        panel.AddChild(row);

        var badge = new PanelContainer { CustomMinimumSize = new Vector2(62, 62), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        badge.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.12f, 0.13f, 0.08f), BorderColor = UiTheme.Gold,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 31, CornerRadiusTopRight = 31, CornerRadiusBottomLeft = 31, CornerRadiusBottomRight = 31,
        });
        var initials = UiTheme.Text(Profile.Initials, 26, UiTheme.Gold, UiTheme.Bold, HorizontalAlignment.Center);
        initials.VerticalAlignment = VerticalAlignment.Center;
        badge.AddChild(initials);
        row.AddChild(badge);

        var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", -2);
        col.AddChild(UiTheme.Text($"{Lang.Upper(Profile.Rank)}", 15, UiTheme.GoldDim, UiTheme.Bold));
        col.AddChild(UiTheme.Text(Profile.Name, 25, UiTheme.Ink, UiTheme.Bold));
        col.AddChild(UiTheme.Text($"{Lang.T("Wins")} {Profile.Wins}   ·   {Lang.T("Losses")} {Profile.Losses}   ·   {Profile.SecondsPlayed / 3600:0.0} h", 16, UiTheme.Muted, UiTheme.SemiBold));
        int total = Math.Max(1, Campaign.Missions.Count);
        int done = Math.Min(Profile.MissionsDone.Count, total);
        var progress = new HBoxContainer();
        progress.AddThemeConstantOverride("separation", 8);
        var bar = new ProgressBar { MinValue = 0, MaxValue = total, Value = done, ShowPercentage = false, CustomMinimumSize = new Vector2(170, 5), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.1f) });
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = UiTheme.Gold });
        progress.AddChild(UiTheme.Text($"{Lang.T("Campaign")} {done}/{total}", 15, UiTheme.Muted, UiTheme.SemiBold));
        progress.AddChild(bar);
        col.AddChild(progress);
        row.AddChild(col);
        return panel;
    }

    private static string SpacedOut(string s) => string.Join(" ", s.ToCharArray()).Replace("   ", "     ");

    private void ShowCard(bool on)
    {
        if (_card == null) return;
        if (on) _card.Visible = true;
        var tw = _card.CreateTween();
        tw.TweenProperty(_card, "modulate:a", on ? 1f : 0f, 0.2f);
        if (!on) tw.TweenCallback(Callable.From(() => _card.Visible = _current == null));
    }

    private void Open(Control panel)
    {
        ShowCard(false);
        _current?.QueueFree();
        _current = panel;
        _panelHost.AddChild(panel);
        // Fade in only: the panel lives in a container, which positions it itself. Sliding it by
        // tweening its position fought the container's layout and could leave it at the bottom.
        UiTheme.AnimateIn(panel, 0f, 0f);
        panel.CreateTween().TweenCallback(Callable.From(() => { if (IsInstanceValid(_panelHost)) _panelHost.QueueSort(); })).SetDelay(0.05f);
        FitToScreen(panel);
    }

    /// <summary>Shrinks a panel that is taller than the window (small screens, the editor's game view).</summary>
    private void FitToScreen(Control panel)
    {
        void Fit()
        {
            if (!IsInstanceValid(panel)) return;
            float room = _ui.Size.Y - 120f;
            float h = panel.GetCombinedMinimumSize().Y;
            float k = h > room && h > 0 ? Mathf.Max(0.6f, room / h) : 1f;
            panel.PivotOffset = new Vector2(panel.Size.X, panel.Size.Y / 2f);
            panel.Scale = new Vector2(k, k);
        }
        Callable.From(Fit).CallDeferred();
    }

    private void CloseCurrent()
    {
        if (_current == null) return;
        ShowCard(true);
        var closing = _current;
        _current = null;
        var tw = closing.CreateTween();
        tw.TweenProperty(closing, "modulate:a", 0f, 0.15f);
        tw.TweenCallback(Callable.From(closing.QueueFree));
    }

    /// <summary>Reload the menu (after a language or name change).</summary>
    private void Rebuild() => GetTree().ReloadCurrentScene();

    private void StartBattle()
    {
        GameSession.Mission = null;
        GameSession.Load = null;
        LoadingScreen.Go(this, GameSession.BattleScene);
    }

    private void StartMission(Mission m)
    {
        GameSession.StartMission(m);
        LoadingScreen.Go(this, GameSession.BattleScene);
    }

    private void StartReplay(Rts.Sim.SaveGame replay)
    {
        GameSession.StartReplay(replay);
        LoadingScreen.Go(this, GameSession.BattleScene);
    }

    private void StartFromSave(Rts.Sim.SaveGame save)
    {
        GameSession.StartSave(save);
        LoadingScreen.Go(this, GameSession.BattleScene);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _current != null)
        {
            CloseCurrent();
            GetViewport().SetInputAsHandled();
        }
    }

    private void HandleDevArgs()
    {
        string shot = null, panel = null;
        int frame = 90;
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--screenshot=")) shot = arg["--screenshot=".Length..];
            else if (arg.StartsWith("--shot-frame=")) frame = arg["--shot-frame=".Length..].ToInt();
            else if (arg.StartsWith("--panel=")) panel = arg["--panel=".Length..];
            else if (arg.StartsWith("--start-mission=")) { var m = Campaign.Find(arg["--start-mission=".Length..]); GetTree().CreateTimer(1.0).Timeout += () => StartMission(m); }
        }
        switch (panel)
        {
            case "skirmish": Open(SkirmishPanel.Create(StartBattle, CloseCurrent)); break;
            case "campaign": Open(CampaignPanel.Create(StartMission, CloseCurrent)); break;
            case "load": Open(LoadPanel.Create(StartFromSave, CloseCurrent)); break;
            case "replays": Open(ReplayPanel.Create(StartReplay, CloseCurrent)); break;
            case "encyclopedia": Open(EncyclopediaPanel.Create(CloseCurrent)); break;
            case "settings": Open(SettingsPanel.Create(CloseCurrent, Rebuild)); break;
            case "about": Open(AboutPanel.Create(CloseCurrent)); break;
        }
        if (shot != null) ScreenshotTaker.Schedule(this, shot, frame);
    }
}
