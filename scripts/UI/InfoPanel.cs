using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Presentation;
using Rts.Sim;

namespace Rts.UI;

/// <summary>
/// Middle section of the command bar: what's selected. One thing → portrait, health and stats
/// (and its production queue — click an item to cancel it). Several → portraits grouped by
/// type with counts (click a group to select just that type).
/// </summary>
public partial class InfoPanel : Control
{
    private GameRoot _root;
    private IconStudio _icons;
    private readonly List<(Rect2 rect, System.Action click)> _hotspots = new();

    public void Init(GameRoot root, IconStudio icons)
    {
        _root = root;
        _icons = icons;
        MouseFilter = MouseFilterEnum.Stop;
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb) return;
        foreach (var (rect, click) in _hotspots)
            if (rect.HasPoint(mb.Position)) { click(); AcceptEvent(); return; }
    }

    public override void _Draw()
    {
        _hotspots.Clear();
        if (_root?.World == null) return;
        var sel = _root.Selection.SelectedEntities.ToList();
        var ownUnits = sel.Where(e => e.Team == GameRoot.PlayerTeam && !e.IsBuilding).ToList();
        if (sel.Count == 0) DrawNothing();
        else if (sel.Count == 1) DrawSingle(sel[0], ownUnits.Count > 0);
        else DrawGroup(sel, ownUnits.Count > 0);
        if (ownUnits.Count > 0) DrawOrders(ownUnits);
    }

    // ------------------------------------------------------------ order buttons

    /// <summary>
    /// Two rows of buttons for selected units: orders (attack-move, guard, force fire, stop, scatter)
    /// and stances (aggressive, guard, hold ground, hold fire). The current stance is lit.
    /// </summary>
    private void DrawOrders(List<Entity> units)
    {
        var sel = _root.Selection;
        float top = Size.Y - 60;
        (string label, string key, System.Action click, bool lit)[] orders =
        {
            ("ATTACK-MOVE", "A", () => sel.Arm(SelectionController.ArmedOrder.AttackMove), sel.Armed == SelectionController.ArmedOrder.AttackMove),
            ("GUARD", "G", () => sel.Arm(SelectionController.ArmedOrder.Guard), sel.Armed == SelectionController.ArmedOrder.Guard),
            ("FORCE FIRE", "F", () => sel.Arm(SelectionController.ArmedOrder.ForceFire), sel.Armed == SelectionController.ArmedOrder.ForceFire),
            ("STOP", "S", sel.StopSelection, false),
            sel.HasGarrisonedSelection ? ("EVACUATE", "U", sel.EvacuateSelection, false) : ("SCATTER", "X", sel.ScatterSelection, false),
        };
        DrawButtonRow(orders, top, 26);

        Stance? common = units.All(u => u.Stance == units[0].Stance) ? units[0].Stance : null;
        (string, string, System.Action, bool)[] stances =
        {
            ("AGGRESSIVE", "Alt1", () => sel.SetStance(Stance.Aggressive), common == Stance.Aggressive),
            ("GUARD", "Alt2", () => sel.SetStance(Stance.Guard), common == Stance.Guard),
            ("HOLD GROUND", "Alt3", () => sel.SetStance(Stance.HoldGround), common == Stance.HoldGround),
            ("HOLD FIRE", "Alt4", () => sel.SetStance(Stance.HoldFire), common == Stance.HoldFire),
        };
        DrawButtonRow(stances, top + 30, 26);
    }

    private void DrawButtonRow((string label, string key, System.Action click, bool lit)[] buttons, float y, float h)
    {
        float gap = 4f;
        float w = (Size.X - 8 - gap * (buttons.Length - 1)) / buttons.Length;
        var mouse = GetLocalMousePosition();
        for (int i = 0; i < buttons.Length; i++)
        {
            var b = buttons[i];
            var r = new Rect2(4 + i * (w + gap), y, w, h);
            bool hover = r.HasPoint(mouse);
            DrawRect(r, b.lit ? UiTheme.Gold : hover ? new Color(0.17f, 0.2f, 0.13f, 0.95f) : new Color(0.06f, 0.08f, 0.065f, 0.85f));
            DrawRect(r, b.lit || hover ? UiTheme.Gold : UiTheme.GoldDim, false, 1f);
            var text = b.lit ? new Color(0.05f, 0.06f, 0.05f) : hover ? UiTheme.Gold : UiTheme.Ink;
            DrawString(UiTheme.Bold, new Vector2(r.Position.X, r.Position.Y + 13), b.label, HorizontalAlignment.Center, r.Size.X, 11, text);
            DrawString(UiTheme.SemiBold, new Vector2(r.Position.X, r.Position.Y + 24), b.key, HorizontalAlignment.Center, r.Size.X, 9, b.lit ? text : UiTheme.Muted);
            var click = b.click;
            _hotspots.Add((r, click));
        }
    }

    private Texture2D Icon(string id) => _icons?.Get(id);

    private void DrawNothing()
    {
        var p = _root.World.Player(GameRoot.PlayerTeam);
        DrawString(UiTheme.Bold, new Vector2(8, 34), p.Faction.Name.ToUpper(), HorizontalAlignment.Left, -1, 28, UiTheme.Gold);
        DrawMultiline(p.Faction.Tagline, new Vector2(8, 60), 380, 17, UiTheme.Muted);
        string[] help =
        {
            "Build from the tabs on the right, then place near base.",
            "Derricks: gold oil wells · Tankers: black oil fields.",
            "Right-click move · Shift waypoint · Ctrl force fire",
            "A attack-move · G guard · X scatter · Alt+1-4 stance",
        };
        for (int i = 0; i < help.Length; i++)
            DrawString(UiTheme.SemiBold, new Vector2(8, 120 + i * 22), help[i], HorizontalAlignment.Left, 390, 15, UiTheme.Ink);
    }

    private void DrawSingle(Entity e, bool orders = false)
    {
        var d = e.Def;
        bool mine = e.Team == GameRoot.PlayerTeam;
        var portrait = new Rect2(4, 6, 112, 112);
        DrawRect(portrait, new Color(0.1f, 0.13f, 0.1f));
        var icon = Icon(d.Id);
        if (icon != null) DrawTextureRect(icon, portrait, false);
        DrawRect(portrait, Materials.TeamColor(e.Team), false, 2f);

        float x = 128;
        DrawString(UiTheme.Bold, new Vector2(x, 30), d.Name.ToUpper(), HorizontalAlignment.Left, 270, 24, mine ? UiTheme.Gold : UiTheme.Defeat);
        var faction = _root.World.Data.Factions.First(f => f.Id == d.Faction).Name;
        DrawString(UiTheme.SemiBold, new Vector2(x, 50), mine ? faction : $"{faction} · ENEMY", HorizontalAlignment.Left, 270, 15, UiTheme.Muted);

        var bar = new Rect2(x, 58, 262, 10);
        DrawRect(bar, new Color(0.15f, 0.15f, 0.15f));
        float f = e.HpFraction;
        var col = f > 0.6f ? new Color(0.3f, 0.9f, 0.3f) : f > 0.3f ? new Color(0.95f, 0.8f, 0.2f) : new Color(0.95f, 0.25f, 0.2f);
        DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * f, bar.Size.Y)), col);
        DrawString(UiTheme.SemiBold, new Vector2(x, 86), $"{Mathf.Ceil(e.Hp):N0} / {d.MaxHp:N0} HP · {d.Armor}", HorizontalAlignment.Left, 270, 15, UiTheme.Ink);
        if (!d.IsBuilding && d.WeaponDef != null && _root.World.Data.Veterancy.Enabled)
        {
            // Rank badge on the portrait and experience towards the next rank under the health bar.
            var vet = _root.World.Data.Veterancy;
            RankBadge.Draw(this, portrait.Position + new Vector2(portrait.Size.X - 16, 20), 20f, e.Rank);
            float need = e.Rank < VeterancyDef.MaxRank ? vet.XpFor(d, e.Rank + 1) : 0f;
            float prev = e.Rank > 0 ? vet.XpFor(d, e.Rank) : 0f;
            float k = need > prev ? Mathf.Clamp((e.Xp - prev) / (need - prev), 0f, 1f) : 1f;
            DrawRect(new Rect2(x, 69, 262, 3), new Color(1, 1, 1, 0.08f));
            DrawRect(new Rect2(x, 69, 262 * k, 3), RankBadge.Gold);
            string rankText = Lang.T(vet.Name(e.Rank)).ToUpper();
            DrawString(UiTheme.Bold, new Vector2(x + 262, 50), rankText, HorizontalAlignment.Right, 120, 14, e.Rank > 0 ? RankBadge.Gold : UiTheme.Muted);
        }

        var lines = new List<string>();
        if (d.WeaponDef != null)
            lines.Add($"{d.WeaponDef.Name}: {d.WeaponDef.Damage:0} dmg · range {d.WeaponDef.Range:0} · vs {string.Join("/", d.WeaponDef.Targets)}");
        if (d.IsHarvester) lines.Add($"Cargo {e.Cargo:0}/{d.HarvestCapacity} · {e.HarvestState switch { HarvestState.Gathering => "gathering", HarvestState.ToRefinery => "returning", HarvestState.Unloading => "unloading", HarvestState.ToField => "to oil field", _ => "idle" }}");
        if (d.IsBuilding && d.Power != 0) lines.Add(d.Power > 0 ? $"Generates {d.Power} power" : $"Uses {-d.Power} power");
        if (d.OilPerSecond > 0) lines.Add($"Pumps {d.OilPerSecond:0} oil / second");
        if (!d.IsBuilding && d.Speed > 0) lines.Add($"Speed {d.Speed:0.#} · {d.DomainKind}");
        for (int i = 0; i < lines.Count && i < 2; i++)
            DrawString(UiTheme.SemiBold, new Vector2(x, 108 + i * 19), lines[i], HorizontalAlignment.Left, 270, 15, UiTheme.Ink);

        // Production queue
        if (mine && e.IsBuilding && e.Queue.Count > 0)
        {
            // Items on an active production line show their own progress (several build at once).
            int prodLines = System.Math.Max(1, _root.World.Data.ProductionLines);
            float cell = e.Queue.Count > 6 ? 40f : 50f, step = cell + 5f;
            for (int i = 0; i < e.Queue.Count; i++)
            {
                var r = new Rect2(4 + i * step, 140, cell, cell);
                DrawRect(r, new Color(0.1f, 0.13f, 0.1f));
                var qi = Icon(e.Queue[i]);
                if (qi != null) DrawTextureRect(qi, r, false);
                if (i < prodLines)
                {
                    float frac = e.ItemFraction(_root.World.Data, i);
                    DrawRect(new Rect2(r.Position, new Vector2(r.Size.X, r.Size.Y * (1 - frac))), new Color(0, 0, 0, 0.55f));
                    DrawRect(new Rect2(r.Position.X, r.End.Y - 3, r.Size.X * frac, 3), UiTheme.Gold);
                }
                else DrawRect(r, new Color(0, 0, 0, 0.6f));
                DrawRect(r, UiTheme.GoldDim, false, 1f);
                string id = e.Queue[i];
                int producer = e.Id;
                _hotspots.Add((r, () => _root.World.Issue(new CancelProduceCommand(GameRoot.PlayerTeam, producer, id))));
            }
            DrawString(UiTheme.SemiBold, new Vector2(4, 136), $"{System.Math.Min(prodLines, e.Queue.Count)} of {prodLines} production lines busy · click an item to cancel", HorizontalAlignment.Left, -1, 13, UiTheme.Muted);
        }
        else if (mine && e.IsBuilding && e.HasRally)
            DrawString(UiTheme.SemiBold, new Vector2(4, 160), "Rally point set — right-click the map to move it", HorizontalAlignment.Left, 390, 14, UiTheme.Muted);
        else if (mine && e.IsBuilding && e.Def.Produces.Count > 0 && !e.Def.Produces.Contains("Structure"))
            DrawString(UiTheme.SemiBold, new Vector2(4, 160), "Right-click the map to set a rally point", HorizontalAlignment.Left, 390, 14, UiTheme.Muted);
        else if (!orders)
            DrawMultiline(d.Description, new Vector2(4, 150), 390, 14, UiTheme.Muted);
    }

    private void DrawGroup(List<Entity> sel, bool orders = false)
    {
        var groups = sel.GroupBy(e => e.Def.Id).OrderBy(g => g.First().Def.Cost).ToList();
        DrawString(UiTheme.Bold, new Vector2(6, 24), $"{sel.Count} SELECTED", HorizontalAlignment.Left, -1, 20, UiTheme.Gold);
        int max = orders ? 6 : 12; // the order buttons use the second row
        if (groups.Count > max)
            DrawString(UiTheme.SemiBold, new Vector2(300, 24), $"+{groups.Count - max} more types", HorizontalAlignment.Left, -1, 14, UiTheme.Muted);
        for (int i = 0; i < groups.Count && i < max; i++)
        {
            var g = groups[i];
            var r = new Rect2(6 + (i % 6) * 64, 34 + (i / 6) * 80, 58, 58);
            DrawRect(r, new Color(0.1f, 0.13f, 0.1f));
            var icon = Icon(g.Key);
            if (icon != null) DrawTextureRect(icon, r, false);
            float hp = g.Average(e => e.HpFraction);
            DrawRect(new Rect2(r.Position.X, r.End.Y + 2, r.Size.X * hp, 4), hp > 0.6f ? new Color(0.3f, 0.9f, 0.3f) : new Color(0.95f, 0.7f, 0.2f));
            DrawString(UiTheme.Bold, new Vector2(r.Position.X + 3, r.End.Y - 4), $"×{g.Count()}", HorizontalAlignment.Left, -1, 17, Colors.White);
            DrawRect(r, UiTheme.GoldDim, false, 1f);
            var ids = g.Select(e => e.Id).ToArray();
            _hotspots.Add((r, () => _root.Selection.SetSelection(ids, false)));
        }
    }

    private void DrawMultiline(string text, Vector2 pos, float width, int size, Color c)
    {
        var words = text.Split(' ');
        string line = "";
        float y = pos.Y;
        foreach (var w in words)
        {
            string trial = line.Length == 0 ? w : line + " " + w;
            if (UiTheme.SemiBold.GetStringSize(trial, HorizontalAlignment.Left, -1, size).X > width)
            {
                DrawString(UiTheme.SemiBold, new Vector2(pos.X, y), line, HorizontalAlignment.Left, -1, size, c);
                y += size + 4;
                line = w;
            }
            else line = trial;
        }
        if (line.Length > 0) DrawString(UiTheme.SemiBold, new Vector2(pos.X, y), line, HorizontalAlignment.Left, -1, size, c);
    }
}
