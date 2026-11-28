using System;
using System.Linq;
using Godot;
using Rts.Presentation;
using Rts.Sim;

namespace Rts.UI;

/// <summary>Unit encyclopedia: pick a faction and an entry, see it turning in 3D with its stats.</summary>
public partial class EncyclopediaPanel : PanelContainer
{
    private static GameData _data;
    private Node3D _turntable;
    private Camera3D _camera;

    public static EncyclopediaPanel Create(Action onBack)
    {
        _data ??= GameData.FromJson(FileAccess.GetFileAsString(GameRoot.RulesFile));
        var p = new EncyclopediaPanel { CustomMinimumSize = new Vector2(880, 0) };
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        p.AddChild(col);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 12);
        head.AddChild(UiTheme.Heading(Lang.T("ENCYCLOPEDIA"), 46, UiTheme.Gold));
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var factionPick = new OptionButton { SizeFlagsVertical = SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(250, 0) };
        foreach (var f in _data.Factions) factionPick.AddItem(f.Name);
        head.AddChild(factionPick);
        col.AddChild(head);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 18);
        col.AddChild(row);

        var list = new ItemList { CustomMinimumSize = new Vector2(270, 470), SelectMode = ItemList.SelectModeEnum.Single };
        row.AddChild(list);

        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 6);
        row.AddChild(right);

        // 3D viewer in its own little world.
        var viewerFrame = new PanelContainer { CustomMinimumSize = new Vector2(540, 250) };
        viewerFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.05f, 0.07f, 0.06f), BorderColor = UiTheme.GoldDim, BorderWidthBottom = 1, BorderWidthTop = 1 });
        var container = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(540, 250) };
        var vp = new SubViewport { OwnWorld3D = true, TransparentBg = false, Msaa3D = Viewport.Msaa.Msaa4X, Size = new Vector2I(540, 250) };
        container.AddChild(vp);
        viewerFrame.AddChild(container);
        right.AddChild(viewerFrame);
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.07f, 0.09f, 0.08f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.55f, 0.58f, 0.6f),
            AmbientLightEnergy = 0.6f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
        };
        vp.AddChild(new WorldEnvironment { Environment = env });
        vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-45, -35, 0), LightEnergy = 1.8f, ShadowEnabled = true });
        vp.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 6, BottomRadius = 6, Height = 0.1f, RadialSegments = 48 }, MaterialOverride = Materials.Weathered(new Color(0.22f, 0.23f, 0.2f), 0.9f, 0f), Position = new Vector3(0, -0.05f, 0) });
        p._turntable = new Node3D();
        vp.AddChild(p._turntable);
        p._camera = new Camera3D { Fov = 35f };
        vp.AddChild(p._camera);

        var name = UiTheme.Heading("", 36, UiTheme.Ink);
        right.AddChild(name);
        var desc = UiTheme.Text("", 18, UiTheme.Muted);
        desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        desc.CustomMinimumSize = new Vector2(540, 0);
        right.AddChild(desc);
        var stats = new GridContainer { Columns = 4 };
        stats.AddThemeConstantOverride("h_separation", 24);
        stats.AddThemeConstantOverride("v_separation", 2);
        right.AddChild(stats);

        EntityDef[] entries = Array.Empty<EntityDef>();
        string style = "sleek";

        void ShowEntry(int i)
        {
            if (i < 0 || i >= entries.Length) return;
            var d = entries[i];
            name.Text = d.Name.ToUpperInvariant();
            desc.Text = d.Description;
            foreach (var c in stats.GetChildren()) c.QueueFree();
            void Stat(string label, string value)
            {
                stats.AddChild(UiTheme.Text(Lang.T(label), 17, UiTheme.GoldDim, UiTheme.Bold));
                stats.AddChild(UiTheme.Text(value, 19, UiTheme.Ink, UiTheme.SemiBold));
            }
            Stat("Cost", $"{d.Cost:N0}");
            Stat("Health", $"{d.MaxHp:0}");
            Stat("Armour", d.Armor ?? "—");
            Stat("Build time", $"{d.BuildTime:0} s");
            if (!d.IsBuilding) Stat("Speed", $"{d.Speed:0.#}");
            if (d.IsBuilding && d.Power != 0) Stat("Power", d.Power > 0 ? $"+{d.Power}" : d.Power.ToString());
            if (d.WeaponDef is { } w)
            {
                Stat("Range", $"{w.Range:0.#}");
                Stat("Damage", $"{w.Damage:0} / {w.Cooldown:0.#} s");
                Stat("Targets", string.Join(", ", w.Targets));
            }

            foreach (var c in p._turntable.GetChildren()) c.QueueFree();
            var model = ModelFactory.Build(d, style, Materials.TeamColor(1));
            p._turntable.AddChild(model.Root);
            float size = d.IsBuilding ? Mathf.Max(d.FootW, d.FootH) : d.Radius * 2.6f;
            float lift = d.DomainKind == Domain.Air ? 0.6f : 0f;
            model.Root.Position = new Vector3(0, lift, 0);
            float dist = size * 1.9f + 2f;
            var camPos = new Vector3(0, dist * 0.45f + lift, dist);
            var target = new Vector3(0, size * 0.22f + lift, 0);
            p._camera.Transform = Transform3D.Identity.LookingAt(target - camPos, Vector3.Up) with { Origin = camPos };
        }

        void ShowFaction(int fi)
        {
            var f = _data.Factions[fi];
            style = f.Style;
            entries = _data.EntitiesOf(f.Id).OrderBy(e => e.IsBuilding).ThenBy(e => e.Cost).ToArray();
            list.Clear();
            foreach (var e in entries) list.AddItem((e.IsBuilding ? "▣  " : "▸  ") + e.Name);
            list.Select(0);
            ShowEntry(0);
        }
        factionPick.ItemSelected += i => ShowFaction((int)i);
        list.ItemSelected += i => ShowEntry((int)i);
        ShowFaction(0);

        col.AddChild(UiTheme.MenuButton(Lang.T("BACK"), onBack, 160));
        return p;
    }

    public override void _Process(double delta)
    {
        if (_turntable != null) _turntable.RotateY((float)delta * 0.5f);
    }
}
