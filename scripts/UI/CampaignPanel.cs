using System;
using Godot;

namespace Rts.UI;

/// <summary>Campaign screen: mission list on the left, map preview and briefing on the right.</summary>
public partial class CampaignPanel : PanelContainer
{
    public static CampaignPanel Create(Action<Mission> onStart, Action onBack)
    {
        Profile.Load();
        var p = new CampaignPanel { CustomMinimumSize = new Vector2(860, 0) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        p.AddChild(col);
        col.AddChild(UiTheme.Heading(Lang.T("CAMPAIGN"), 46, UiTheme.Gold));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 22);
        col.AddChild(row);

        var list = new VBoxContainer { CustomMinimumSize = new Vector2(320, 0), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        list.AddThemeConstantOverride("separation", 6);
        row.AddChild(list);

        var detail = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(480, 0) };
        detail.AddThemeConstantOverride("separation", 8);
        row.AddChild(detail);

        Mission selected = null;
        void Show(Mission m)
        {
            selected = m;
            foreach (var c in detail.GetChildren()) c.QueueFree();
            var preview = new TextureRect
            {
                Texture = MapPreview.For(m.Map, 2),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                CustomMinimumSize = new Vector2(480, 200),
            };
            detail.AddChild(preview);
            detail.AddChild(UiTheme.Text($"{Lang.T("MISSION")} {m.Number}  ·  {MapPreview.NameOf(m.Map)}  ·  {Lang.T(GameSession.DifficultyNames[m.Difficulty])}", 17, UiTheme.GoldDim, UiTheme.Bold));
            detail.AddChild(UiTheme.Heading(Lang.Upper(m.LocalTitle), 40, UiTheme.Ink));
            var brief = UiTheme.Text(m.LocalBriefing, 19, UiTheme.Muted);
            brief.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            brief.CustomMinimumSize = new Vector2(480, 0);
            detail.AddChild(brief);
            detail.AddChild(UiTheme.SectionTitle(Lang.T("OBJECTIVE")));
            var obj = UiTheme.Text(m.LocalObjective, 21, UiTheme.Gold, UiTheme.SemiBold);
            obj.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            obj.CustomMinimumSize = new Vector2(480, 0);
            detail.AddChild(obj);
        }

        foreach (var m in Campaign.Missions)
        {
            bool unlocked = m.Number <= Profile.CampaignUnlocked;
            bool done = Profile.MissionsDone.Contains(m.Id);
            string status = done ? "✓" : unlocked ? "" : "·  " + Lang.Upper(Lang.T("Locked"));
            var b = UiTheme.MenuButton($"{m.Number:00}  {Lang.Upper(m.LocalTitle)}  {status}", () => Show(m), 320);
            b.AddThemeFontSizeOverride("font_size", 19);
            b.ClipText = true;
            b.CustomMinimumSize = new Vector2(320, 50);
            b.SizeFlagsHorizontal = SizeFlags.Fill;
            b.Disabled = !unlocked;
            b.TooltipText = unlocked ? (done ? Lang.T("Completed") : "") : Lang.T("Locked");
            list.AddChild(b);
        }
        list.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        list.AddChild(UiTheme.Text($"{Lang.T("Campaign")}: {Profile.MissionsDone.Count}/{Campaign.Missions.Count}", 18, UiTheme.Muted, UiTheme.SemiBold));

        var first = Campaign.Missions.FindLast(m => m.Number <= Profile.CampaignUnlocked) ?? Campaign.Missions[0];
        Show(first);

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 16);
        var start = UiTheme.MenuButton(Lang.T("START MISSION"), () => onStart(selected), 300);
        start.AddThemeColorOverride("font_color", UiTheme.Gold);
        buttons.AddChild(start);
        buttons.AddChild(UiTheme.MenuButton(Lang.T("BACK"), onBack, 160));
        col.AddChild(buttons);
        return p;
    }
}
