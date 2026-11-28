using Godot;
using Rts.Presentation;
using Rts.Sim;

namespace Rts.UI;

/// <summary>
/// Playback controls shown while watching a replay: time and a timeline you can click to jump
/// to any moment, pause, ±30 seconds and speeds from ½× to 8×. The camera stays free.
/// Keys: P pause · + / − speed · , and . jump 30 s back / ahead · Home restart.
/// </summary>
public partial class ReplayBar : Control
{
    private static readonly float[] Speeds = { 0.5f, 1f, 2f, 4f, 8f };
    private GameRoot _root;
    private Label _time, _title, _status;
    private Timeline _timeline;
    private Button _play;
    private readonly Button[] _speedButtons = new Button[Speeds.Length];
    private HBoxContainer _controls, _finished;
    private float _lastSpeed = 1f;

    public void Init(GameRoot root)
    {
        _root = root;
        Theme = UiTheme.Get();
        SetAnchorsPreset(LayoutPreset.CenterTop);
        GrowHorizontal = GrowDirection.Both;
        OffsetLeft = -400;
        OffsetRight = 400;
        OffsetTop = 8;
        MouseFilter = MouseFilterEnum.Ignore;

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(800, 0) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.02f, 0.03f, 0.025f, 0.86f),
            BorderColor = new Color(UiTheme.Gold, 0.55f),
            BorderWidthBottom = 2,
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 8, ContentMarginBottom = 10,
        });
        AddChild(panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        panel.AddChild(col);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 12);
        var tag = UiTheme.Text("● " + Lang.T("REPLAY"), 18, UiTheme.Defeat, UiTheme.Bold);
        head.AddChild(tag);
        var blink = tag.CreateTween().SetLoops();
        blink.TweenProperty(tag, "modulate:a", 0.4f, 0.8f);
        blink.TweenProperty(tag, "modulate:a", 1f, 0.8f);
        var r = root.ReplayData;
        var me = root.World.Player(GameRoot.PlayerTeam);
        var foe = root.World.Player(GameRoot.EnemyTeam);
        _title = UiTheme.Text($"{r.Name}  ·  {me.Faction.Name} vs {foe.Faction.Name}  ·  {r.SavedAt}", 17, UiTheme.Ink, UiTheme.SemiBold);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title.ClipText = true;
        head.AddChild(_title);
        _time = UiTheme.Text("00:00 / 00:00", 18, UiTheme.Gold, UiTheme.Bold, HorizontalAlignment.Right);
        head.AddChild(_time);
        col.AddChild(head);

        _timeline = new Timeline { CustomMinimumSize = new Vector2(0, 14), Bar = this };
        col.AddChild(_timeline);

        _controls = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _controls.AddThemeConstantOverride("separation", 6);
        col.AddChild(_controls);
        _controls.AddChild(Small(Lang.T("RESTART"), () => _root.SeekReplay(0), 92));
        _controls.AddChild(Small("−30s", () => Jump(-30), 64));
        _play = Small("PAUSE", TogglePause, 86);
        _controls.AddChild(_play);
        _controls.AddChild(Small("+30s", () => Jump(30), 64));
        _controls.AddChild(new Control { CustomMinimumSize = new Vector2(14, 0) });
        for (int i = 0; i < Speeds.Length; i++)
        {
            float s = Speeds[i];
            _speedButtons[i] = Small(s < 1f ? "½×" : $"{s:0}×", () => SetSpeed(s), 48);
            _controls.AddChild(_speedButtons[i]);
        }
        _controls.AddChild(new Control { CustomMinimumSize = new Vector2(14, 0) });
        _controls.AddChild(Small(Lang.T("EXIT"), Exit, 76));

        _finished = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, Visible = false };
        _finished.AddThemeConstantOverride("separation", 10);
        _status = UiTheme.Text("", 22, UiTheme.Gold, UiTheme.Bold);
        _status.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _finished.AddChild(_status);
        _finished.AddChild(Small(Lang.T("WATCH AGAIN"), () => _root.SeekReplay(0), 150));
        _finished.AddChild(Small(Lang.T("MAIN MENU"), Exit, 130));
        col.AddChild(_finished);
        UpdateButtons();
    }

    private static Button Small(string text, System.Action act, float width)
    {
        var b = UiTheme.MenuButton(text, act, width);
        b.AddThemeFontSizeOverride("font_size", 16);
        b.CustomMinimumSize = new Vector2(width, 30);
        return b;
    }

    public override void _Process(double delta)
    {
        if (_root?.World == null) return;
        int total = _root.ReplayData.Tick;
        _time.Text = $"{GameRoot.FormatTime(_root.World.Tick)} / {GameRoot.FormatTime(total)}";
        _timeline.Fraction = total > 0 ? Mathf.Clamp(_root.World.Tick / (float)total, 0f, 1f) : 1f;
        _timeline.QueueRedraw();
        bool done = _root.ReplayFinished;
        if (done && !_finished.Visible)
        {
            _finished.Visible = true;
            _controls.Visible = false;
            string result = _root.ReplayData.Result == "Victory" ? Lang.T("VICTORY") : _root.ReplayData.Result == "Defeat" ? Lang.T("DEFEAT") : "";
            _status.Text = $"{Lang.T("REPLAY FINISHED")}{(result.Length > 0 ? "  ·  " + result : "")}";
            _status.AddThemeColorOverride("font_color", _root.ReplayData.Result == "Defeat" ? UiTheme.Defeat : UiTheme.Gold);
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.Keycode)
        {
            case Key.P or Key.Pause: TogglePause(); break;
            case Key.Equal or Key.Plus or Key.KpAdd: Step(+1); break;
            case Key.Minus or Key.KpSubtract: Step(-1); break;
            case Key.Period: Jump(30); break;
            case Key.Comma: Jump(-30); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    private void Step(int dir)
    {
        int i = System.Array.IndexOf(Speeds, _root.ReplaySpeed <= 0f ? _lastSpeed : _root.ReplaySpeed);
        if (i < 0) i = 1;
        SetSpeed(Speeds[Mathf.Clamp(i + dir, 0, Speeds.Length - 1)]);
    }

    private void TogglePause()
    {
        if (_root.ReplaySpeed > 0f) { _lastSpeed = _root.ReplaySpeed; _root.ReplaySpeed = 0f; }
        else _root.ReplaySpeed = _lastSpeed;
        UpdateButtons();
    }

    private void SetSpeed(float s)
    {
        _root.ReplaySpeed = s;
        _lastSpeed = s;
        UpdateButtons();
    }

    private void Jump(int seconds) => _root.SeekReplay(_root.World.Tick + seconds * World.TicksPerSecond);

    /// <summary>Clicked the timeline.</summary>
    public void SeekFraction(float f) => _root.SeekReplay((int)(f * _root.ReplayData.Tick));

    private void Exit()
    {
        GameSession.Replay = null;
        SceneFader.FadeTo(_root, GameSession.MenuScene);
    }

    private void UpdateButtons()
    {
        bool paused = _root.ReplaySpeed <= 0f;
        _play.Text = paused ? "PLAY" : "PAUSE";
        for (int i = 0; i < Speeds.Length; i++)
        {
            bool on = !paused && Mathf.IsEqualApprox(Speeds[i], _root.ReplaySpeed);
            _speedButtons[i].AddThemeColorOverride("font_color", on ? UiTheme.Gold : UiTheme.Ink);
            _speedButtons[i].AddThemeColorOverride("font_hover_color", UiTheme.Gold);
        }
    }

    /// <summary>The timeline: played part in gold, the rest dim; click to jump.</summary>
    private partial class Timeline : Control
    {
        public float Fraction;
        public ReplayBar Bar;
        private float _hover = -1f;

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Stop;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            MouseExited += () => _hover = -1f;
        }

        public override void _Draw()
        {
            var r = new Rect2(0, Size.Y / 2f - 3f, Size.X, 6f);
            DrawRect(r, new Color(1, 1, 1, 0.12f));
            DrawRect(new Rect2(r.Position, new Vector2(r.Size.X * Fraction, r.Size.Y)), UiTheme.Gold);
            var knob = new Vector2(r.Size.X * Fraction, Size.Y / 2f);
            DrawCircle(knob, 6.5f, UiTheme.Gold);
            DrawCircle(knob, 3f, new Color(0.05f, 0.05f, 0.04f));
            if (_hover >= 0f) DrawLine(new Vector2(_hover * Size.X, 0), new Vector2(_hover * Size.X, Size.Y), new Color(1, 1, 1, 0.6f), 1.5f);
        }

        public override void _GuiInput(InputEvent e)
        {
            switch (e)
            {
                case InputEventMouseMotion mm:
                    _hover = Mathf.Clamp(mm.Position.X / Size.X, 0f, 1f);
                    QueueRedraw();
                    break;
                case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb:
                    Bar.SeekFraction(Mathf.Clamp(mb.Position.X / Size.X, 0f, 1f));
                    AcceptEvent();
                    break;
            }
        }
    }
}
