using System;
using Godot;
using Rts.Presentation;
using Rts.Sim;

namespace Rts.UI;

/// <summary>Victory / defeat screen with battle statistics for both sides.</summary>
public partial class EndScreen : CanvasLayer
{
    public override void _Ready()
    {
        Layer = 15;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;
    }

    public void Present(bool victory, PlayerState me, PlayerState enemy, int ticks, Action onPlayAgain, Action onMainMenu,
        Action onNext = null, string nextLabel = null, Action onReplay = null)
    {
        Visible = true;
        var ui = new Control { Theme = UiTheme.Get() };
        ui.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(ui);

        var dim = new ColorRect { Color = new Color(0.01f, 0.015f, 0.01f, 0.55f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        ui.AddChild(dim);
        ui.AddChild(UiTheme.Shade(true, new Color(0, 0, 0, 0.75f), 0.2f));

        var centre = new CenterContainer();
        centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        ui.AddChild(centre);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        centre.AddChild(col);

        var accent = victory ? UiTheme.Victory : UiTheme.Defeat;
        col.AddChild(UiTheme.Heading(victory ? "VICTORY" : "DEFEAT", 120, accent, HorizontalAlignment.Center));
        string line = GameSession.Mission is { } m
            ? (victory ? $"{Lang.T("MISSION")} {m.Number} — {m.LocalTitle}: {Lang.T("Completed")}" : $"{Lang.T("MISSION")} {m.Number} — {m.LocalTitle}")
            : victory ? $"The {enemy.Faction.Name} has been defeated." : $"Your forces have been wiped out by the {enemy.Faction.Name}.";
        col.AddChild(UiTheme.Text(line, 26, UiTheme.Ink, UiTheme.SemiBold, HorizontalAlignment.Center));
        Profile.Load();
        col.AddChild(UiTheme.Text($"{Profile.Rank} {Profile.Name}  ·  {Lang.T("Wins")} {Profile.Wins}  ·  {Lang.T("Losses")} {Profile.Losses}",
            19, UiTheme.Muted, UiTheme.SemiBold, HorizontalAlignment.Center));
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(640, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 40);
        grid.AddThemeConstantOverride("v_separation", 8);
        panel.AddChild(grid);

        void Cell(string text, Color c, int size = 23, FontFile font = null, HorizontalAlignment align = HorizontalAlignment.Right)
        {
            var l = UiTheme.Text(text, size, c, font ?? UiTheme.Bold, align);
            l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            grid.AddChild(l);
        }
        Cell($"Battle time {GameRoot.FormatTime(ticks)}", UiTheme.Muted, 20, UiTheme.SemiBold, HorizontalAlignment.Left);
        Cell("YOU", UiTheme.Gold, 20);
        Cell("ENEMY", UiTheme.Defeat, 20);
        void Row(string label, Func<PlayerState, string> value)
        {
            Cell(label, UiTheme.Muted, 22, UiTheme.SemiBold, HorizontalAlignment.Left);
            Cell(value(me), UiTheme.Gold);
            Cell(value(enemy), UiTheme.Ink);
        }
        Row("Oil earned", p => $"{p.OilEarned:N0}");
        Row("Buildings built", p => p.BuildingsBuilt.ToString());
        Row("Units built", p => p.UnitsBuilt.ToString());
        Row("Enemy units destroyed", p => p.EnemyUnitsDestroyed.ToString());
        Row("Enemy buildings destroyed", p => p.EnemyBuildingsDestroyed.ToString());
        Row("Units lost", p => p.UnitsLost.ToString());
        col.AddChild(panel);

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 20);
        if (onNext != null)
        {
            var next = UiTheme.MenuButton($"NEXT: {(nextLabel == null ? "" : Lang.Upper(nextLabel))}", onNext, 380);
            next.AddThemeColorOverride("font_color", UiTheme.Gold);
            buttons.AddChild(next);
        }
        buttons.AddChild(UiTheme.MenuButton(victory || GameSession.Mission == null ? "PLAY AGAIN" : "RETRY MISSION", onPlayAgain, 250));
        if (onReplay != null) buttons.AddChild(UiTheme.MenuButton(Lang.T("WATCH REPLAY"), onReplay, 250));
        buttons.AddChild(UiTheme.MenuButton("MAIN MENU", onMainMenu, 250));
        col.AddChild(buttons);

        UiTheme.AnimateIn(col, 0f, 0f);
    }
}
