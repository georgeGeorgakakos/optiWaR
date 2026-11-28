using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace Rts.UI;

/// <summary>About screen: the creator's profile (data/about.json), engine and art credits.</summary>
public partial class AboutPanel : PanelContainer
{
    private sealed class AboutData
    {
        public string Name { get; set; } = GameInfo.Author;
        public string NativeName { get; set; } = GameInfo.AuthorNative;
        public string Headline { get; set; } = "";
        public string Role { get; set; } = "Game design · Programming";
        public string Location { get; set; } = "";
        public string Linkedin { get; set; } = "";
        public List<string> Professional { get; set; } = new();
        public List<string> Research { get; set; } = new();
        public List<string> Education { get; set; } = new();
    }

    public static AboutPanel Create(Action onBack)
    {
        AboutData about;
        try
        {
            about = JsonSerializer.Deserialize<AboutData>(FileAccess.GetFileAsString("res://data/about.json"),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? new AboutData();
        }
        catch (Exception) { about = new AboutData(); }

        var p = new AboutPanel { CustomMinimumSize = new Vector2(660, 0) };
        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 8);
        p.AddChild(outer);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 640), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        outer.AddChild(scroll);
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(col);

        // Game header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 16);
        header.AddChild(UiTheme.Emblem(64));
        var titles = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        titles.AddThemeConstantOverride("separation", -6);
        titles.AddChild(UiTheme.Heading(GameInfo.Title, 34, UiTheme.Gold));
        titles.AddChild(UiTheme.Text($"Version {GameInfo.Version}", 17, UiTheme.Muted, UiTheme.SemiBold));
        header.AddChild(titles);
        col.AddChild(header);

        // Creator card
        col.AddChild(UiTheme.SectionTitle(Lang.T("CREATED BY")));
        var card = new HBoxContainer();
        card.AddThemeConstantOverride("separation", 16);
        var badge = new PanelContainer { CustomMinimumSize = new Vector2(78, 78), SizeFlagsVertical = SizeFlags.ShrinkBegin };
        badge.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.12f, 0.13f, 0.08f), BorderColor = UiTheme.Gold,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 39, CornerRadiusTopRight = 39, CornerRadiusBottomLeft = 39, CornerRadiusBottomRight = 39,
        });
        var initials = UiTheme.Text(Initials(about.Name), 32, UiTheme.Gold, UiTheme.Bold, HorizontalAlignment.Center);
        initials.VerticalAlignment = VerticalAlignment.Center;
        badge.AddChild(initials);
        card.AddChild(badge);
        var who = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        who.AddThemeConstantOverride("separation", -2);
        who.AddChild(UiTheme.Heading(about.Name, 38, UiTheme.Ink));
        who.AddChild(UiTheme.Text(about.NativeName, 21, UiTheme.Muted));
        if (about.Headline.Length > 0) who.AddChild(Wrap(about.Headline, 19, UiTheme.Gold, UiTheme.SemiBold));
        string meta = string.Join("  ·  ", new[] { about.Role, about.Location }).Trim(' ', '·');
        if (meta.Length > 0) who.AddChild(UiTheme.Text(meta, 17, UiTheme.GoldDim, UiTheme.SemiBold));
        if (about.Linkedin.Length > 0)
        {
            var link = new LinkButton { Text = about.Linkedin, Uri = about.Linkedin.StartsWith("http") ? about.Linkedin : "https://" + about.Linkedin };
            link.AddThemeColorOverride("font_color", UiTheme.Gold);
            who.AddChild(link);
        }
        card.AddChild(who);
        col.AddChild(card);

        void Section(string title, List<string> lines)
        {
            if (lines.Count == 0) return;
            col.AddChild(UiTheme.SectionTitle(Lang.T(title)));
            foreach (var l in lines) col.AddChild(Wrap("▸  " + l, 18, UiTheme.Ink));
        }
        Section("PROFESSIONAL", about.Professional);
        Section("RESEARCH", about.Research);
        Section("EDUCATION", about.Education);

        col.AddChild(UiTheme.SectionTitle(Lang.T("BUILT WITH")));
        col.AddChild(UiTheme.Text("Godot Engine 4.7 — MIT licence, godotengine.org/license", 17, UiTheme.Muted));
        col.AddChild(UiTheme.Text("Rajdhani typeface — SIL Open Font Licence 1.1", 17, UiTheme.Muted));

        const string credits = "res://data/credits.txt";
        if (FileAccess.FileExists(credits))
        {
            var lines = new List<string>();
            foreach (var line in FileAccess.GetFileAsString(credits).Split('\n'))
            {
                var t = line.Trim();
                if (t.Length > 0 && !t.StartsWith("#")) lines.Add(t);
            }
            if (lines.Count > 0)
            {
                col.AddChild(UiTheme.SectionTitle(Lang.T("3D MODELS & ART")));
                foreach (var l in lines) col.AddChild(UiTheme.Text(l, 15, UiTheme.Muted));
            }
        }
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        col.AddChild(UiTheme.Text($"© {GameInfo.Year} {about.Name}. All rights reserved.", 16, UiTheme.Muted, UiTheme.SemiBold));

        outer.AddChild(UiTheme.MenuButton(Lang.T("BACK"), onBack, 200));
        return p;
    }

    private static Label Wrap(string text, int size, Color color, FontFile font = null)
    {
        var l = UiTheme.Text(text, size, color, font);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(540, 0);
        return l;
    }

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "?" : parts.Length == 1 ? parts[0][..1] : $"{parts[0][0]}{parts[^1][0]}";
    }
}
