using Godot;
using Rts.Presentation;

namespace Rts.UI;

/// <summary>In-game menu on Esc: pauses the battle.</summary>
public partial class PauseMenu : CanvasLayer
{
    private GameRoot _root;
    private Control _ui;
    private CenterContainer _centre;

    public void Init(GameRoot root) => _root = root;

    public override void _Ready()
    {
        Layer = 20;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        _ui = new Control { Theme = UiTheme.Get() };
        _ui.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_ui);

        var dim = new ColorRect { Color = new Color(0.01f, 0.015f, 0.01f, 0.6f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _ui.AddChild(dim);
        _ui.AddChild(UiTheme.Shade(true, new Color(0, 0, 0, 0.7f), 0.25f));

        _centre = new CenterContainer();
        _centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _ui.AddChild(_centre);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        if (_root.EndScreenVisible) return;
        if (!Visible && _root.Selection != null && _root.Selection.HandleEscape())
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (Visible) Close();
        else Open();
        GetViewport().SetInputAsHandled();
    }

    public void Open()
    {
        Visible = true;
        GetTree().Paused = true;
        ShowMain();
    }

    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        GetTree().Paused = false;
    }

    private void ShowMain()
    {
        foreach (var c in _centre.GetChildren()) c.QueueFree();
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(420, 0) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 14);
        panel.AddChild(col);

        col.AddChild(UiTheme.Heading("PAUSED", 54, UiTheme.Gold, HorizontalAlignment.Center));
        col.AddChild(UiTheme.Text($"Battle time {GameRoot.FormatTime(_root.World.Tick)}", 20, UiTheme.Muted, UiTheme.SemiBold,
            HorizontalAlignment.Center));
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        col.AddChild(UiTheme.MenuButton("RESUME", Close, 352));
        if (_root.IsReplay)
        {
            col.AddChild(UiTheme.MenuButton(Lang.T("RESTART REPLAY"), () => _root.SeekReplay(0), 352));
        }
        else
        {
            col.AddChild(UiTheme.MenuButton("SAVE GAME", ShowSave, 352));
            col.AddChild(UiTheme.MenuButton("RESTART BATTLE", () => { GameSession.Load = null; GameSession.Replay = null; LoadingScreen.Go(_root, GameSession.BattleScene); }, 352));
        }
        col.AddChild(UiTheme.MenuButton("SETTINGS", ShowSettings, 352));
        col.AddChild(UiTheme.MenuButton("QUIT TO MAIN MENU", () => SceneFader.FadeTo(_root, GameSession.MenuScene), 352));
        _centre.AddChild(panel);
        UiTheme.AnimateIn(panel, 0f, 0f);
    }

    private void ShowSave()
    {
        foreach (var c in _centre.GetChildren()) c.QueueFree();
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(560, 0) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        panel.AddChild(col);
        col.AddChild(UiTheme.Heading("SAVE GAME", 46, UiTheme.Gold));
        string label = GameSession.Mission != null ? $"{Lang.T("MISSION")} {GameSession.Mission.Number}: {GameSession.Mission.LocalTitle}" : "Skirmish";
        for (int i = 1; i < SaveStore.Slots.Length; i++)
        {
            string slot = SaveStore.Slots[i];
            var existing = SaveStore.Read(slot);
            string text = existing == null ? $"SLOT {i}  ·  {Lang.T("Empty slot")}" : $"SLOT {i}  ·  {existing.Name}  ·  {existing.SavedAt}";
            col.AddChild(UiTheme.MenuButton(text, () =>
            {
                _root.SaveTo(slot, $"{label} · {GameRoot.FormatTime(_root.World.Tick)}");
                _root.Notify("Game saved");
                ShowMain();
            }, 492));
        }
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        col.AddChild(UiTheme.MenuButton(Lang.T("BACK"), ShowMain, 200));
        _centre.AddChild(panel);
        UiTheme.AnimateIn(panel, 0f, 0f);
    }

    private void ShowSettings()
    {
        foreach (var c in _centre.GetChildren()) c.QueueFree();
        var settings = SettingsPanel.Create(ShowMain);
        _centre.AddChild(settings);
        UiTheme.AnimateIn(settings, 0f, 0f);
    }
}
