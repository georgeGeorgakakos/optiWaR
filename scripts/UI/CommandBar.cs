using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Presentation;
using Rts.Sim;

namespace Rts.UI;

/// <summary>
/// The bottom command bar: minimap · selection info · build palette with tabs
/// (Structures, Infantry, Vehicles, Aircraft, Navy), plus the oil/power readout above it.
/// </summary>
public partial class CommandBar : Control
{
    public const float BarHeight = 214f;

    private static readonly (string Tab, string Category)[] Tabs =
    {
        ("STRUCTURES", "Structure"), ("INFANTRY", "Infantry"), ("VEHICLES", "Vehicle"), ("AIRCRAFT", "Aircraft"), ("NAVY", "Ship"),
    };

    private static readonly string[] RoleOrder =
    {
        "power", "refinery", "derrick", "barracks", "factory", "airfield", "shipyard", "turret",
        "rifle", "at_infantry", "harvester", "light_tank", "heavy_tank", "assault_tank", "artillery", "aa",
        "fighter", "helicopter", "bomber", "patrol", "destroyer",
    };

    private GameRoot _root;
    private Minimap _minimap;
    private InfoPanel _info;
    private HBoxContainer _tabBar;
    private HFlowContainer _grid;
    private readonly List<Button> _tabButtons = new();
    private readonly Dictionary<string, List<BuildButton>> _buttons = new();
    private string _tab = "Structure";
    private ResourcePanel _resources;

    private int Me => GameRoot.PlayerTeam;
    private World World => _root.World;
    private PlayerState Player => World.Player(Me);

    public void Init(GameRoot root, IconStudio icons)
    {
        _root = root;
        Theme = UiTheme.Get();
        AnchorLeft = 0; AnchorRight = 1; AnchorTop = 1; AnchorBottom = 1;
        OffsetTop = -BarHeight; OffsetBottom = 0; OffsetLeft = 0; OffsetRight = 0;
        MouseFilter = MouseFilterEnum.Stop;

        _minimap = new Minimap { Position = new Vector2(14, 12), Size = new Vector2(BarHeight - 24, BarHeight - 24) };
        _minimap.Init(root);
        AddChild(_minimap);

        _info = new InfoPanel { Position = new Vector2(BarHeight, 10), Size = new Vector2(400, BarHeight - 20) };
        _info.Init(root, icons);
        AddChild(_info);

        float px = BarHeight + 414;
        _tabBar = new HBoxContainer { Position = new Vector2(px, 10) };
        _tabBar.AddThemeConstantOverride("separation", 4);
        AddChild(_tabBar);
        foreach (var (label, category) in Tabs)
        {
            var b = new Button { Text = label, ToggleMode = true, CustomMinimumSize = new Vector2(0, 30), FocusMode = FocusModeEnum.None };
            b.AddThemeFontSizeOverride("font_size", 16);
            b.Pressed += () => SelectTab(category);
            _tabBar.AddChild(b);
            _tabButtons.Add(b);
        }

        _grid = new HFlowContainer { Position = new Vector2(px, 48) };
        _grid.AddThemeConstantOverride("h_separation", 6);
        _grid.AddThemeConstantOverride("v_separation", 6);
        AddChild(_grid);

        var faction = Player.Faction;
        foreach (var (_, category) in Tabs) _buttons[category] = new List<BuildButton>();
        foreach (var role in RoleOrder)
        {
            var id = faction.Role(role);
            if (id == null) continue;
            var def = World.Data.Entity(id);
            var btn = BuildButton.Create(def, icons.Get(id));
            btn.OnLeft = b => OnBuild(b, 1);
            btn.OnShiftLeft = b => OnBuild(b, 5);
            btn.OnRight = OnCancel;
            btn.TooltipText = Tooltip(def);
            _buttons[def.Category].Add(btn);
            _grid.AddChild(btn);
        }

        _resources = new ResourcePanel();
        _resources.Init(root);
        AddChild(_resources);

        SelectTab("Structure");
        Layout();
    }

    public override void _Ready() => Resized += Layout;

    private void Layout()
    {
        if (_grid == null || _resources == null) return;
        float px = BarHeight + 414;
        _grid.Size = new Vector2(Mathf.Max(200, Size.X - px - 14), BarHeight - 56);
        _resources.Position = new Vector2(Size.X - 340, -66);
    }

    private void SelectTab(string category)
    {
        _tab = category;
        for (int i = 0; i < Tabs.Length; i++) _tabButtons[i].ButtonPressed = Tabs[i].Category == category;
        foreach (var (cat, list) in _buttons)
        foreach (var b in list)
            b.Visible = cat == category;
    }

    public void ShowTabFor(EntityDef producer)
    {
        if (producer.Produces.Count > 0) SelectTab(producer.Produces[0]);
    }

    private static string Tooltip(EntityDef d)
    {
        var lines = new List<string> { d.Name.ToUpper(), $"Cost {d.Cost:N0} oil · build time {d.BuildTime:0}s" };
        if (d.IsBuilding && d.Power != 0) lines.Add(d.Power > 0 ? $"Power +{d.Power}" : $"Uses {-d.Power} power");
        if (d.WeaponDef != null)
            lines.Add($"Weapon: {d.WeaponDef.Damage:0} dmg · range {d.WeaponDef.Range:0} · hits {string.Join(", ", d.WeaponDef.Targets)}");
        if (!d.IsBuilding) lines.Add($"Armour {d.Armor} · {d.MaxHp:0} HP · speed {d.Speed:0.#}");
        lines.Add(d.Description);
        lines.Add("Left-click: build · Shift: ×5 · Right-click: cancel");
        return string.Join("\n", lines);
    }

    // ------------------------------------------------------------ actions

    private void OnBuild(BuildButton b, int count)
    {
        var def = b.Def;
        var p = Player;
        if (!World.CanBuild(Me, def, out var why))
        {
            _root.Notify(why, warning: true);
            return;
        }
        if (def.IsBuilding)
        {
            if (p.StructureReady == def.Id)
            {
                _root.Selection.BeginPlacement(def.Id);
                return;
            }
            if (p.StructureReady != null)
            {
                _root.Notify($"Place your {World.Data.Entity(p.StructureReady).Name} first", warning: true);
                return;
            }
            if (p.StructureInProgress != null)
            {
                _root.Notify($"Already building {World.Data.Entity(p.StructureInProgress).Name}", warning: true);
                return;
            }
        }
        if (p.Oil < def.Cost)
        {
            _root.Notify("Insufficient oil", warning: true);
            return;
        }
        // Prefer a selected producer of the right type, otherwise the least busy one.
        int producer = _root.Selection.SelectedEntities
            .FirstOrDefault(e => e.Team == Me && e.IsBuilding && e.Def.Produces.Contains(def.Category))?.Id ?? 0;
        for (int i = 0; i < count; i++) World.Issue(new ProduceCommand(Me, producer, def.Id));
    }

    private void OnCancel(BuildButton b)
    {
        if (_root.Selection.IsPlacing) _root.Selection.EndPlacement();
        World.Issue(new CancelProduceCommand(Me, 0, b.Def.Id));
    }

    // ------------------------------------------------------------ refresh

    public override void _Process(double delta)
    {
        if (_root?.World == null) return;
        var p = Player;
        var producers = World.OwnedBy(Me).Where(e => e.IsBuilding && e.Queue.Count > 0).ToList();
        foreach (var list in _buttons.Values)
        foreach (var b in list)
        {
            var d = b.Def;
            b.Locked = !World.CanBuild(Me, d, out var why);
            b.Affordable = p.Oil >= d.Cost;
            if (d.IsBuilding)
            {
                b.IsReady = p.StructureReady == d.Id;
                b.Progress = p.StructureInProgress == d.Id ? p.StructureFraction(World.Data) : -1f;
                b.Busy = (p.StructureInProgress != null || p.StructureReady != null) && !b.IsReady && b.Progress < 0;
                b.Queued = 0;
            }
            else
            {
                b.IsReady = false;
                b.Queued = producers.Sum(pr => pr.Queue.Count(q => q == d.Id));
                // The most advanced unit of this type on any active production line.
                int lines = System.Math.Max(1, World.Data.ProductionLines);
                float front = -1f;
                foreach (var pr in producers)
                    for (int q = 0; q < pr.Queue.Count && q < lines; q++)
                        if (pr.Queue[q] == d.Id) front = Mathf.Max(front, pr.ItemFraction(World.Data, q));
                b.Progress = front;
                b.Busy = false;
            }
            b.TooltipText = Tooltip(d) + (b.Locked ? $"\n⚠ {why}" : "");
        }

        // Tab labels show when something is ready or building there.
        for (int i = 0; i < Tabs.Length; i++)
        {
            var cat = Tabs[i].Category;
            bool active = _buttons[cat].Any(b => b.IsReady || b.Progress >= 0);
            bool ready = _buttons[cat].Any(b => b.IsReady);
            _tabButtons[i].Text = Tabs[i].Tab + (ready ? " ★" : active ? " •" : "");
            _tabButtons[i].Disabled = _buttons[cat].All(b => b.Locked);
        }
    }

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        DrawRect(r, new Color(0.035f, 0.045f, 0.038f, 0.96f));
        DrawRect(new Rect2(0, 0, Size.X, 3), UiTheme.Gold);
        DrawRect(new Rect2(BarHeight - 4, 12, 1, BarHeight - 24), new Color(UiTheme.GoldDim, 0.5f));
        DrawRect(new Rect2(BarHeight + 404, 12, 1, BarHeight - 24), new Color(UiTheme.GoldDim, 0.5f));
    }
}
