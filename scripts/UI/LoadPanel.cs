using System;
using Godot;
using Rts.Sim;

namespace Rts.UI;

/// <summary>Load game: the autosave and three save slots, each with a map thumbnail.</summary>
public partial class LoadPanel : PanelContainer
{
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    public static LoadPanel Create(Action<SaveGame> onLoad, Action onBack)
    {
        var p = new LoadPanel { CustomMinimumSize = new Vector2(640, 0) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        p.AddChild(col);
        col.AddChild(UiTheme.Heading(Lang.T("LOAD GAME"), 46, UiTheme.Gold));

        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 10);
        col.AddChild(rows);

        void Fill()
        {
            foreach (var c in rows.GetChildren()) c.QueueFree();
            for (int i = 0; i < SaveStore.Slots.Length; i++)
            {
                string slot = SaveStore.Slots[i];
                var save = SaveStore.Read(slot);
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 14);
                var thumb = new TextureRect
                {
                    Texture = save != null ? MapPreview.For(save.Map, 1) : null,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    CustomMinimumSize = new Vector2(120, 70),
                };
                var frame = new PanelContainer();
                frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.4f), BorderColor = UiTheme.GoldDim, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1 });
                frame.AddChild(thumb);
                row.AddChild(frame);

                var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                info.AddThemeConstantOverride("separation", -2);
                string slotName = i == 0 ? Lang.T("Autosave") : $"SLOT {i}";
                info.AddChild(UiTheme.Text(Lang.Upper(slotName), 15, UiTheme.GoldDim, UiTheme.Bold));
                info.AddChild(UiTheme.Text(save?.Name ?? Lang.T("Empty slot"), 23, save != null ? UiTheme.Ink : UiTheme.Muted, UiTheme.Bold));
                if (save != null)
                    info.AddChild(UiTheme.Text($"{save.SavedAt}  ·  {Cap(save.PlayerFaction)} vs {Cap(save.EnemyFaction)}  ·  {Lang.T(GameSession.DifficultyNames[Math.Clamp(save.Difficulty, 0, 3)])}", 16, UiTheme.Muted, UiTheme.SemiBold));
                row.AddChild(info);

                if (save != null)
                {
                    var load = UiTheme.MenuButton(Lang.T("LOAD"), () => onLoad(save), 120);
                    load.AddThemeFontSizeOverride("font_size", 20);
                    load.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                    row.AddChild(load);
                    var del = UiTheme.MenuButton("✕", () => { SaveStore.Delete(slot); Fill(); }, 44);
                    del.AddThemeFontSizeOverride("font_size", 18);
                    del.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                    del.TooltipText = Lang.T("DELETE");
                    row.AddChild(del);
                }
                rows.AddChild(row);
            }
        }
        Fill();

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        col.AddChild(UiTheme.Text("Saving: press Esc during a battle → Save game. The battle also autosaves every two minutes.", 16, UiTheme.Muted));
        col.AddChild(UiTheme.MenuButton(Lang.T("BACK"), onBack, 160));
        return p;
    }
}
