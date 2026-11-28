using System;
using Godot;
using Rts.Presentation;

namespace Rts.UI;

/// <summary>
/// Loading screen between the menu and a battle: map preview, mission or map name, a
/// gameplay tip and a progress bar. It sits on the tree root so it stays visible while
/// the battle scene loads and builds, and fades out once the battle is ready.
/// </summary>
public partial class LoadingScreen : CanvasLayer
{
    private static readonly (string en, string el)[] Tips =
    {
        ("Build oil derricks on the gold wells first: they earn oil without needing tankers.", "Χτίσε πρώτα γεωτρήσεις στις χρυσές πηγές: αποδίδουν πετρέλαιο χωρίς βυτιοφόρα."),
        ("Anti-air units protect your derricks from bombers.", "Οι αντιαεροπορικές μονάδες προστατεύουν τις γεωτρήσεις από βομβαρδιστικά."),
        ("Low power halves production speed. Keep a spare power plant.", "Η χαμηλή ενέργεια μειώνει στο μισό την παραγωγή. Κράτα ένα εφεδρικό εργοστάσιο ενέργειας."),
        ("Press A, then left-click, to attack-move: units fight anything on the way.", "Πάτα A και μετά αριστερό κλικ για επιθετική κίνηση: οι μονάδες πολεμούν ό,τι βρουν."),
        ("Ctrl + a number saves a group; the number alone selects it again.", "Ctrl + αριθμός αποθηκεύει ομάδα· ο αριθμός μόνος την επιλέγει ξανά."),
        ("Artillery outranges tanks. Keep it behind your armour.", "Το πυροβολικό έχει μεγαλύτερο βεληνεκές από τα άρματα. Κράτα το πίσω τους."),
        ("Helicopters hover and hold position; jets have to keep moving.", "Τα ελικόπτερα αιωρούνται στη θέση τους· τα αεροσκάφη πρέπει να κινούνται."),
        ("The battle autosaves every two minutes. Continue from the main menu.", "Η μάχη αποθηκεύεται αυτόματα κάθε δύο λεπτά. Συνέχισε από το κύριο μενού."),
        ("Right-click an oil field with a tanker selected to send it harvesting.", "Δεξί κλικ σε κοίτασμα με επιλεγμένο βυτιοφόρο για συλλογή πετρελαίου."),
    };

    private static LoadingScreen _active;
    private string _scene;
    private ProgressBar _bar;
    private Label _status;
    private float _shown;
    private bool _changed;

    /// <summary>Show the loading screen and load the battle (or any scene) behind it.</summary>
    public static void Go(Node from, string scenePath)
    {
        from.GetTree().Paused = false;
        if (_active != null && IsInstanceValid(_active)) return;
        var ls = new LoadingScreen { _scene = scenePath, Layer = 100, ProcessMode = ProcessModeEnum.Always };
        _active = ls;
        from.GetTree().Root.AddChild(ls);
    }

    /// <summary>The battle calls this when it is ready to be seen.</summary>
    public static void BattleReady()
    {
        if (_active == null || !IsInstanceValid(_active)) return;
        var a = _active;
        _active = null;
        var root = a.GetChild<Control>(0);
        var tw = a.CreateTween();
        tw.TweenProperty(root, "modulate:a", 0f, 0.6f).SetDelay(0.2f);
        tw.TweenCallback(Callable.From(a.QueueFree));
    }

    public override void _Ready()
    {
        var ui = new Control { Theme = UiTheme.Get() };
        ui.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(ui);
        var bg = new ColorRect { Color = new Color(0.02f, 0.025f, 0.02f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        ui.AddChild(bg);

        // Map preview as a big, faded backdrop.
        var preview = new TextureRect
        {
            Texture = MapPreview.For(GameSession.MapFile, 6),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Modulate = new Color(1, 1, 1, 0.42f),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        preview.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        ui.AddChild(preview);
        ui.AddChild(UiTheme.Shade(true, new Color(0, 0, 0, 0.92f), 0.15f));
        ui.AddChild(UiTheme.Shade(false, new Color(0.01f, 0.015f, 0.01f, 0.95f), 0.6f));

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var (side, px) in new[] { ("left", 110), ("right", 110), ("top", 90), ("bottom", 80) })
            margin.AddThemeConstantOverride($"margin_{side}", px);
        ui.AddChild(margin);
        var col = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        col.AddThemeConstantOverride("separation", 10);
        margin.AddChild(col);

        string kicker, title, sub;
        if (GameSession.Mission is { } m)
        {
            kicker = $"{Lang.T("MISSION")} {m.Number}";
            title = Lang.Upper(m.LocalTitle);
            sub = $"{Lang.T("OBJECTIVE")}: {m.LocalObjective}";
        }
        else
        {
            kicker = GameSession.Load != null ? GameSession.Load.Name.ToUpperInvariant() : Lang.T("SKIRMISH");
            title = MapPreview.NameOf(GameSession.MapFile).ToUpperInvariant();
            sub = $"{Lang.T(GameSession.DifficultyNames[GameSession.Difficulty])}  ·  {GameSession.PlayerFaction.ToUpperInvariant()} vs {GameSession.EnemyFaction.ToUpperInvariant()}";
        }
        col.AddChild(UiTheme.Text(kicker, 24, UiTheme.GoldDim, UiTheme.Bold));
        col.AddChild(UiTheme.Heading(title, 84, UiTheme.Gold));
        col.AddChild(UiTheme.Text(sub, 24, UiTheme.Ink, UiTheme.SemiBold));
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 30) });

        var tip = Tips[(int)(GD.Randi() % (uint)Tips.Length)];
        var tipLabel = UiTheme.Text((Settings.Language == "el" ? "ΣΥΜΒΟΥΛΗ  " : "TIP  ") + (Settings.Language == "el" ? tip.el : tip.en), 21, UiTheme.Muted, UiTheme.SemiBold);
        tipLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        tipLabel.CustomMinimumSize = new Vector2(900, 0);
        col.AddChild(tipLabel);

        _status = UiTheme.Text(Lang.T(GameSession.Load != null ? "Rebuilding the saved battle" : "Preparing the battlefield"), 18, UiTheme.GoldDim, UiTheme.SemiBold);
        col.AddChild(_status);
        _bar = new ProgressBar { MinValue = 0, MaxValue = 1, Value = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6) };
        _bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.08f) });
        _bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = UiTheme.Gold });
        col.AddChild(_bar);

        ui.Modulate = new Color(1, 1, 1, 0);
        var tw = ui.CreateTween();
        tw.SetPauseMode(Tween.TweenPauseMode.Process);
        tw.TweenProperty(ui, "modulate:a", 1f, 0.35f);

        ResourceLoader.LoadThreadedRequest(_scene);
    }

    public override void _Process(double delta)
    {
        _shown += (float)delta;
        if (_changed) return;
        var progress = new Godot.Collections.Array();
        var status = ResourceLoader.LoadThreadedGetStatus(_scene, progress);
        float p = progress.Count > 0 ? (float)progress[0] : 0f;
        _bar.Value = Mathf.Max((float)_bar.Value, Mathf.Min(p * 0.6f, (float)_bar.Value + (float)delta));
        // Let the screen be seen for a moment before the (blocking) battle build starts.
        if (status == ResourceLoader.ThreadLoadStatus.Loaded && _shown > 0.6f)
        {
            _changed = true;
            _bar.Value = 0.7f;
            var packed = (PackedScene)ResourceLoader.LoadThreadedGet(_scene);
            GetTree().ChangeSceneToPacked(packed);
        }
        else if (status is ResourceLoader.ThreadLoadStatus.Failed or ResourceLoader.ThreadLoadStatus.InvalidResource)
        {
            _changed = true;
            GD.PushError($"Loading {_scene} failed");
            GetTree().ChangeSceneToFile(_scene);
            BattleReady();
        }
    }
}
