using System;
using Godot;

namespace Rts.UI;

/// <summary>
/// The game's visual style, built in code: dark olive panels, gold accents,
/// angled (skewed) buttons and the Rajdhani typeface. Every menu uses this.
/// </summary>
public static class UiTheme
{
    public static readonly Color Gold = new(0.96f, 0.77f, 0.34f);
    public static readonly Color GoldDim = new(0.62f, 0.49f, 0.22f);
    public static readonly Color Ink = new(0.93f, 0.94f, 0.89f);
    public static readonly Color Muted = new(0.66f, 0.69f, 0.62f);
    public static readonly Color PanelBg = new(0.04f, 0.055f, 0.045f, 0.92f);
    public static readonly Color Victory = new(0.45f, 0.95f, 0.5f);
    public static readonly Color Defeat = new(1f, 0.36f, 0.3f);

    private static Theme _theme;
    private static FontFile _bold, _semi, _medium;
    private static string _fontLanguage;

    public static FontFile Bold => Font(ref _bold, "Bold");
    public static FontFile SemiBold => Font(ref _semi, "SemiBold");
    public static FontFile Medium => Font(ref _medium, "Medium");

    /// <summary>
    /// Rajdhani for English. It has no proper Greek letters, so Greek uses Fira Sans
    /// Condensed (same narrow, technical feel); Fira is also the fallback for stray Greek text.
    /// </summary>
    private static FontFile Font(ref FontFile cache, string weight)
    {
        if (_fontLanguage != Settings.Language)
        {
            _fontLanguage = Settings.Language;
            _bold = _semi = _medium = null;
            _theme = null;
        }
        if (cache != null) return cache;
        bool greek = Settings.Language == "el";
        cache = (FontFile)GD.Load<FontFile>(greek ? $"res://assets/fonts/FiraSansCondensed-{weight}.ttf" : $"res://assets/fonts/Rajdhani-{weight}.ttf").Duplicate();
        var fira = GD.Load<FontFile>($"res://assets/fonts/FiraSansCondensed-{weight}.ttf");
        cache.Fallbacks = greek
            ? new Godot.Collections.Array<Font> { ThemeDB.FallbackFont }
            : new Godot.Collections.Array<Font> { fira, ThemeDB.FallbackFont };
        return cache;
    }

    public static Theme Get()
    {
        _ = Medium; // resets the cached theme if the language (and so the font) changed
        if (_theme != null) return _theme;
        var t = new Theme { DefaultFont = Medium, DefaultFontSize = 21 };

        // ---- Buttons: angled plates with a gold edge that thickens on hover.
        StyleBoxFlat Plate(Color bg, Color border, int left) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = left,
            BorderWidthBottom = 1,
            Skew = new Vector2(0.22f, 0f),
            ContentMarginLeft = 26,
            ContentMarginRight = 26,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
            AntiAliasing = true,
        };
        t.SetStylebox("normal", "Button", Plate(new Color(0.06f, 0.08f, 0.065f, 0.82f), GoldDim, 3));
        t.SetStylebox("hover", "Button", Plate(new Color(0.17f, 0.2f, 0.13f, 0.95f), Gold, 7));
        t.SetStylebox("pressed", "Button", Plate(Gold, Gold, 7));
        t.SetStylebox("focus", "Button", Plate(new Color(0, 0, 0, 0), Gold, 7));
        t.SetStylebox("disabled", "Button", Plate(new Color(0.06f, 0.07f, 0.06f, 0.5f), new Color(0.3f, 0.3f, 0.3f), 3));
        t.SetFont("font", "Button", Bold);
        t.SetFontSize("font_size", "Button", 27);
        t.SetColor("font_color", "Button", Ink);
        t.SetColor("font_hover_color", "Button", Gold);
        t.SetColor("font_focus_color", "Button", Gold);
        t.SetColor("font_pressed_color", "Button", new Color(0.08f, 0.08f, 0.05f));
        t.SetColor("font_hover_pressed_color", "Button", new Color(0.08f, 0.08f, 0.05f));
        t.SetColor("font_disabled_color", "Button", new Color(0.45f, 0.45f, 0.45f));
        t.SetConstant("h_separation", "Button", 10);

        // ---- Dropdowns: same plates, smaller text.
        t.SetFontSize("font_size", "OptionButton", 22);
        t.SetFont("font", "OptionButton", SemiBold);

        // ---- Toggles: no plate, just the switch and label.
        var empty = new StyleBoxEmpty { ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 4, ContentMarginBottom = 4 };
        foreach (var s in new[] { "normal", "hover", "pressed", "focus", "hover_pressed", "disabled" })
            t.SetStylebox(s, "CheckButton", empty);
        t.SetFont("font", "CheckButton", SemiBold);
        t.SetFontSize("font_size", "CheckButton", 22);
        t.SetColor("font_color", "CheckButton", Ink);
        t.SetColor("font_hover_color", "CheckButton", Gold);
        t.SetColor("font_pressed_color", "CheckButton", Ink);
        t.SetColor("font_hover_pressed_color", "CheckButton", Gold);
        t.SetColor("font_focus_color", "CheckButton", Gold);

        // ---- Panels
        t.SetStylebox("panel", "PanelContainer", new StyleBoxFlat
        {
            BgColor = PanelBg,
            BorderColor = new Color(Gold, 0.45f),
            BorderWidthTop = 3,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 34,
            ContentMarginRight = 34,
            ContentMarginTop = 28,
            ContentMarginBottom = 28,
            ShadowColor = new Color(0, 0, 0, 0.5f),
            ShadowSize = 18,
        });

        // ---- Popups (dropdown lists)
        t.SetStylebox("panel", "PopupMenu", new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.065f, 0.98f),
            BorderColor = GoldDim,
            BorderWidthTop = 1, BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6,
        });
        t.SetStylebox("hover", "PopupMenu", new StyleBoxFlat { BgColor = new Color(0.2f, 0.24f, 0.15f) });
        t.SetFont("font", "PopupMenu", SemiBold);
        t.SetFontSize("font_size", "PopupMenu", 21);
        t.SetColor("font_hover_color", "PopupMenu", Gold);

        // ---- Sliders
        t.SetStylebox("slider", "HSlider", new StyleBoxFlat
        {
            BgColor = new Color(0.2f, 0.22f, 0.18f),
            ContentMarginTop = 3, ContentMarginBottom = 3,
        });
        t.SetStylebox("grabber_area", "HSlider", new StyleBoxFlat { BgColor = GoldDim, ContentMarginTop = 3, ContentMarginBottom = 3 });
        t.SetStylebox("grabber_area_highlight", "HSlider", new StyleBoxFlat { BgColor = Gold, ContentMarginTop = 3, ContentMarginBottom = 3 });

        // ---- Text
        t.SetColor("font_color", "Label", Ink);
        t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = new Color(Gold, 0.35f), Thickness = 1 });
        t.SetConstant("separation", "HSeparator", 18);

        // ---- Tabs
        StyleBoxFlat Tab(Color bg, Color edge, int bottom) => new()
        {
            BgColor = bg, BorderColor = edge, BorderWidthBottom = bottom,
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 6, ContentMarginBottom = 6,
        };
        t.SetStylebox("tab_selected", "TabBar", Tab(new Color(0.17f, 0.2f, 0.13f, 0.95f), Gold, 3));
        t.SetStylebox("tab_unselected", "TabBar", Tab(new Color(0, 0, 0, 0), GoldDim, 1));
        t.SetStylebox("tab_hovered", "TabBar", Tab(new Color(0.12f, 0.14f, 0.1f, 0.9f), Gold, 1));
        t.SetFont("font", "TabBar", Bold);
        t.SetFontSize("font_size", "TabBar", 19);
        t.SetColor("font_selected_color", "TabBar", Gold);
        t.SetColor("font_unselected_color", "TabBar", Muted);
        t.SetColor("font_hovered_color", "TabBar", Ink);
        t.SetStylebox("tab_selected", "TabContainer", Tab(new Color(0.17f, 0.2f, 0.13f, 0.95f), Gold, 3));
        t.SetStylebox("tab_unselected", "TabContainer", Tab(new Color(0, 0, 0, 0), GoldDim, 1));
        t.SetStylebox("tab_hovered", "TabContainer", Tab(new Color(0.12f, 0.14f, 0.1f, 0.9f), Gold, 1));
        t.SetStylebox("panel", "TabContainer", new StyleBoxEmpty { ContentMarginTop = 12 });
        t.SetFont("font", "TabContainer", Bold);
        t.SetFontSize("font_size", "TabContainer", 19);
        t.SetColor("font_selected_color", "TabContainer", Gold);
        t.SetColor("font_unselected_color", "TabContainer", Muted);
        t.SetColor("font_hovered_color", "TabContainer", Ink);

        // ---- Lists and text fields
        t.SetStylebox("panel", "ItemList", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.25f), ContentMarginLeft = 6, ContentMarginTop = 6, ContentMarginRight = 6, ContentMarginBottom = 6 });
        t.SetStylebox("selected", "ItemList", new StyleBoxFlat { BgColor = new Color(0.22f, 0.25f, 0.15f), BorderColor = Gold, BorderWidthLeft = 3 });
        t.SetStylebox("selected_focus", "ItemList", new StyleBoxFlat { BgColor = new Color(0.22f, 0.25f, 0.15f), BorderColor = Gold, BorderWidthLeft = 3 });
        t.SetStylebox("hovered", "ItemList", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.05f) });
        t.SetFont("font", "ItemList", SemiBold);
        t.SetFontSize("font_size", "ItemList", 20);
        t.SetColor("font_selected_color", "ItemList", Gold);
        t.SetConstant("v_separation", "ItemList", 6);
        t.SetStylebox("normal", "LineEdit", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.35f), BorderColor = GoldDim, BorderWidthBottom = 1, ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 4 });
        t.SetStylebox("focus", "LineEdit", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = Gold, BorderWidthBottom = 2 });
        t.SetFont("font", "LineEdit", SemiBold);
        t.SetFontSize("font_size", "LineEdit", 21);

        _theme = t;
        return t;
    }

    // ------------------------------------------------------------- builders

    public static Label Text(string text, int size = 21, Color? color = null, FontFile font = null,
        HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = new Label { Text = text, HorizontalAlignment = align };
        l.AddThemeFontSizeOverride("font_size", size);
        if (font != null) l.AddThemeFontOverride("font", font);
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        return l;
    }

    /// <summary>Big heading with outline and drop shadow.</summary>
    public static Label Heading(string text, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        return new Label
        {
            Text = text,
            HorizontalAlignment = align,
            LabelSettings = new LabelSettings
            {
                Font = Bold,
                FontSize = size,
                FontColor = color,
                OutlineSize = Math.Max(2, size / 18),
                OutlineColor = new Color(0.05f, 0.04f, 0.02f, 0.9f),
                ShadowSize = 6,
                ShadowColor = new Color(0, 0, 0, 0.55f),
                ShadowOffset = new Vector2(3, 4),
            },
        };
    }

    public static Button MenuButton(string text, Action onPressed, float minWidth = 320f)
    {
        var b = new Button
        {
            Text = text,
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(minWidth, 56f),
            FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
        };
        b.Pressed += onPressed;
        AddSounds(b);
        return b;
    }

    /// <summary>Hover and click sounds for any button.</summary>
    public static void AddSounds(BaseButton b)
    {
        b.MouseEntered += () => Rts.Presentation.Sound.Ui2D("ui_hover", -14f);
        b.Pressed += () => Rts.Presentation.Sound.Ui2D("ui_click", -6f);
    }

    /// <summary>Thin gold line with a label, used to head sections inside panels.</summary>
    public static Control SectionTitle(string text)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 2);
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        box.AddChild(Text(text, 17, GoldDim, Bold));
        box.AddChild(new HSeparator());
        return box;
    }

    public static TextureRect Emblem(float size)
    {
        return new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://icon.svg"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(size, size),
        };
    }

    /// <summary>Full-screen gradient overlay (vignette or side shade) to make text readable over the 3D scene.</summary>
    public static TextureRect Shade(bool radial, Color edge, float start = 0.35f)
    {
        var g = new Gradient();
        g.SetColor(0, radial ? new Color(edge, 0f) : edge);
        g.SetOffset(0, radial ? start : 0f);
        g.SetColor(1, radial ? edge : new Color(edge, 0f));
        g.SetOffset(1, radial ? 1f : start);
        var tex = new GradientTexture2D
        {
            Gradient = g,
            Width = 256,
            Height = 256,
            Fill = radial ? GradientTexture2D.FillEnum.Radial : GradientTexture2D.FillEnum.Linear,
            FillFrom = radial ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0.5f),
            FillTo = radial ? new Vector2(1.05f, 1.05f) : new Vector2(1f, 0.5f),
        };
        var rect = new TextureRect
        {
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        return rect;
    }

    /// <summary>Fade + slide a control in.</summary>
    public static void AnimateIn(Control c, float delay = 0f, float slide = 40f)
    {
        c.Modulate = new Color(1, 1, 1, 0);
        var tween = c.CreateTween().SetParallel();
        tween.SetPauseMode(Tween.TweenPauseMode.Process);
        tween.TweenProperty(c, "modulate:a", 1f, 0.35f).SetDelay(delay);
        if (slide != 0f)
        {
            var target = c.Position;
            c.Position = target + new Vector2(slide, 0);
            tween.TweenProperty(c, "position", target, 0.4f).SetDelay(delay)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }
}
