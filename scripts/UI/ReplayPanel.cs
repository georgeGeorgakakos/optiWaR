using System;
using Godot;
using Rts.Sim;

namespace Rts.UI;

/// <summary>Replays: every finished battle, newest first, with result, length and map thumbnail.</summary>
public partial class ReplayPanel : PanelContainer
{
    private static string Cap(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s[1..];

    public static ReplayPanel Create(Action<SaveGame> onWatch, Action onBack)
    {
        var p = new ReplayPanel { CustomMinimumSize = new Vector2(640, 0) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        p.AddChild(col);
        col.AddChild(UiTheme.Heading(Lang.T("REPLAYS"), 46, UiTheme.Gold));

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 440), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(rows);
        col.AddChild(scroll);

        void Fill()
        {
            foreach (var c in rows.GetChildren()) c.QueueFree();
            var all = ReplayStore.List();
            if (all.Count == 0)
                rows.AddChild(UiTheme.Text(Lang.T("No replays yet. Every battle you finish is recorded here automatically."), 19, UiTheme.Muted, UiTheme.SemiBold));
            foreach (var (file, r) in all)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 14);
                var frame = new PanelContainer();
                frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.4f), BorderColor = UiTheme.GoldDim, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1 });
                frame.AddChild(new TextureRect
                {
                    Texture = MapPreview.For(r.Map, 1),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    CustomMinimumSize = new Vector2(120, 70),
                });
                row.AddChild(frame);

                var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                info.AddThemeConstantOverride("separation", -2);
                bool won = r.Result == "Victory";
                var result = UiTheme.Text(Lang.Upper(Lang.T(won ? "VICTORY" : r.Result == "Defeat" ? "DEFEAT" : "REPLAY")) + $"  ·  {GameRootTime(r.Tick)}", 15,
                    won ? UiTheme.Victory : UiTheme.Defeat, UiTheme.Bold);
                info.AddChild(result);
                info.AddChild(UiTheme.Text(r.Name + (r.Version < 4 ? "  ·  " + Lang.T("older version, may play differently") : ""), 23, UiTheme.Ink, UiTheme.Bold));
                info.AddChild(UiTheme.Text($"{r.SavedAt}  ·  {Cap(r.PlayerFaction)} vs {Cap(r.EnemyFaction)}  ·  {Lang.T(GameSession.DifficultyNames[Math.Clamp(r.Difficulty, 0, 3)])}", 16, UiTheme.Muted, UiTheme.SemiBold));
                row.AddChild(info);

                var watch = UiTheme.MenuButton(Lang.T("WATCH"), () => onWatch(r), 120);
                watch.AddThemeFontSizeOverride("font_size", 20);
                watch.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(watch);
                string path = file;
                var del = UiTheme.MenuButton("✕", () => { ReplayStore.Delete(path); Fill(); }, 44);
                del.AddThemeFontSizeOverride("font_size", 18);
                del.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                del.TooltipText = Lang.T("DELETE");
                row.AddChild(del);
                rows.AddChild(row);
            }
        }
        Fill();

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        col.AddChild(UiTheme.Text(Lang.T("While watching: click the timeline to jump, P to pause, + and − to change speed."), 16, UiTheme.Muted));
        col.AddChild(UiTheme.MenuButton(Lang.T("BACK"), onBack, 160));
        return p;
    }

    private static string GameRootTime(int ticks)
    {
        int s = ticks / World.TicksPerSecond;
        return $"{s / 60:00}:{s % 60:00}";
    }
}
