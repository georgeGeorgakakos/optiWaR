using System;
using Godot;

namespace Rts.UI;

/// <summary>Skirmish setup: map (with preview), factions, enemy behaviour, difficulty and starting oil.</summary>
public partial class SkirmishPanel : PanelContainer
{
    public static readonly string[] MapFiles =
    {
        "res://data/maps/coastal_front.json",
        "res://data/maps/iron_valley.json",
        "res://data/maps/harbour_strait.json",
        "res://data/maps/twin_lakes.json",
        "res://data/maps/frostfall.json",
        "res://data/maps/canyon_delta.json",
        "res://data/maps/aegean_isles.json",
        "res://data/maps/rhine_valley.json",
        "res://data/maps/jungle_delta.json",
        "res://data/maps/siberian_tundra.json",
        "res://data/maps/volcanic_highlands.json",
        "res://data/maps/savanna_plains.json",
        "res://data/maps/alpine_pass.json",
        "res://data/maps/steppe_crossroads.json",
        "res://data/maps/marshlands.json",
        "res://data/maps/city_siege.json",
    };

    private static readonly (string Id, string Name, string Blurb)[] Factions =
    {
        ("helios", "Helios Directorate", "Fast, precise, high-tech. Strong air power, artillery and a helicopter gunship."),
        ("ferrum", "Ferrum Legion", "Heavy armour, cheap power and brute force. Slow but hard to stop."),
        ("sable", "Sable Front", "Guerrillas: cheap, fast and everywhere. Technicals, rocket buggies and bomb boats; every enemy unit they destroy pays them back in salvaged oil."),
    };

    private static readonly float[] Oils = { 2500, 5000, 10000, 20000 };

    public static SkirmishPanel Create(Action onStart, Action onBack)
    {
        var p = new SkirmishPanel { CustomMinimumSize = new Vector2(860, 0) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        p.AddChild(col);
        col.AddChild(UiTheme.Heading(Lang.T("SKIRMISH"), 46, UiTheme.Gold));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 24);
        col.AddChild(row);

        // Left: map choice with preview.
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(390, 0) };
        left.AddThemeConstantOverride("separation", 8);
        row.AddChild(left);
        left.AddChild(UiTheme.SectionTitle(Lang.T("BATTLEFIELD")));
        var preview = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspect,
            CustomMinimumSize = new Vector2(390, 274),
        };
        var map = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var f in MapFiles) map.AddItem(MapPreview.NameOf(f));
        var mapBlurb = UiTheme.Text("", 17, UiTheme.Muted);
        mapBlurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        mapBlurb.CustomMinimumSize = new Vector2(390, 0);
        OptionButton weather = null;
        void ShowMap(int i)
        {
            GameSession.MapFile = MapFiles[i];
            preview.Texture = MapPreview.For(MapFiles[i], 2);
            mapBlurb.Text = MapPreview.DescriptionOf(MapFiles[i]);
        }
        map.Selected = Math.Max(0, Array.IndexOf(MapFiles, GameSession.MapFile));
        map.ItemSelected += i =>
        {
            ShowMap((int)i);
            // Maps can suggest their own weather (snow on Frostfall); the player can still change it.
            var suggested = MapPreview.WeatherOf(MapFiles[i]);
            GameSession.Weather = suggested != null ? Rts.Presentation.Atmosphere.ParseWeather(suggested) : Rts.Presentation.Weather.Clear;
            if (weather != null) weather.Selected = (int)GameSession.Weather;
        };
        UiTheme.AddSounds(map);
        left.AddChild(map);
        left.AddChild(preview);
        left.AddChild(mapBlurb);
        ShowMap(map.Selected);

        // Conditions: purely visual, but they change the whole look of the battle.
        left.AddChild(UiTheme.SectionTitle(Lang.T("CONDITIONS")));
        var conditions = new HBoxContainer();
        conditions.AddThemeConstantOverride("separation", 10);
        var time = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var t in Rts.Presentation.Atmosphere.TimeNames) time.AddItem(Lang.T(t));
        time.Selected = (int)GameSession.TimeOfDay;
        time.ItemSelected += i => GameSession.TimeOfDay = (Rts.Presentation.TimeOfDay)(int)i;
        weather = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var w in Rts.Presentation.Atmosphere.WeatherNames) weather.AddItem(Lang.T(w));
        weather.Selected = (int)GameSession.Weather;
        weather.ItemSelected += i => GameSession.Weather = (Rts.Presentation.Weather)(int)i;
        UiTheme.AddSounds(time);
        UiTheme.AddSounds(weather);
        conditions.AddChild(time);
        conditions.AddChild(weather);
        left.AddChild(conditions);

        // Right: sides and rules.
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 8);
        row.AddChild(right);

        right.AddChild(UiTheme.SectionTitle(Lang.T("YOUR FACTION")));
        right.AddChild(FactionPicker(GameSession.PlayerFaction, id => GameSession.PlayerFaction = id, out var mineBlurb));
        right.AddChild(mineBlurb);

        right.AddChild(UiTheme.SectionTitle(Lang.T("ENEMY")));
        right.AddChild(FactionPicker(GameSession.EnemyFaction, id => GameSession.EnemyFaction = id, out _));
        var enemy = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        enemy.AddItem(Lang.T("Aggressive — attacks early"));
        enemy.AddItem(Lang.T("Defensive — builds up first"));
        enemy.Selected = GameSession.Enemy == EnemyBehaviour.Aggressive ? 0 : 1;
        enemy.ItemSelected += i => GameSession.Enemy = i == 0 ? EnemyBehaviour.Aggressive : EnemyBehaviour.Defensive;
        UiTheme.AddSounds(enemy);
        right.AddChild(enemy);

        right.AddChild(UiTheme.SectionTitle(Lang.T("DIFFICULTY")));
        var diff = new HBoxContainer();
        diff.AddThemeConstantOverride("separation", 6);
        var group = new ButtonGroup();
        var diffNote = UiTheme.Text("", 16, UiTheme.Muted);
        string[] notes =
        {
            "Enemy earns 30% less and attacks late.",
            "A fair fight.",
            "Enemy earns 25% more, thinks faster and attacks sooner.",
            "Enemy earns 60% more and attacks relentlessly.",
        };
        for (int i = 0; i < GameSession.DifficultyNames.Length; i++)
        {
            int level = i;
            var b = new Button { Text = Lang.T(GameSession.DifficultyNames[i]), ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(100, 42), ButtonPressed = GameSession.Difficulty == i };
            b.AddThemeFontSizeOverride("font_size", 19);
            b.Toggled += on => { if (on) { GameSession.Difficulty = level; diffNote.Text = notes[level]; } };
            UiTheme.AddSounds(b);
            diff.AddChild(b);
        }
        diffNote.Text = notes[GameSession.Difficulty];
        right.AddChild(diff);
        right.AddChild(diffNote);

        right.AddChild(UiTheme.SectionTitle(Lang.T("STARTING OIL")));
        var oil = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var o in Oils) oil.AddItem($"{o:N0}");
        oil.Selected = Math.Max(0, Array.IndexOf(Oils, GameSession.StartingOil));
        oil.ItemSelected += i => GameSession.StartingOil = Oils[i];
        UiTheme.AddSounds(oil);
        right.AddChild(oil);

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 16);
        var start = UiTheme.MenuButton(Lang.T("START BATTLE"), onStart, 300);
        start.AddThemeColorOverride("font_color", UiTheme.Gold);
        buttons.AddChild(start);
        buttons.AddChild(UiTheme.MenuButton(Lang.T("BACK"), onBack, 160));
        col.AddChild(buttons);
        return p;
    }

    private static OptionButton FactionPicker(string current, Action<string> set, out Label blurb)
    {
        var o = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var (_, name, _) in Factions) o.AddItem(name);
        int idx = Math.Max(0, Array.FindIndex(Factions, f => f.Id == current));
        o.Selected = idx;
        var label = UiTheme.Text(Factions[idx].Blurb, 16, UiTheme.Muted);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(380, 0);
        o.ItemSelected += i =>
        {
            set(Factions[i].Id);
            label.Text = Factions[i].Blurb;
        };
        UiTheme.AddSounds(o);
        blurb = label;
        return o;
    }
}
