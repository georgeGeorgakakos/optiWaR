using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Dev/trailers (<c>--stage=NAME</c>): short staged scenes that show off one thing each, for
/// recording clips with Godot's Movie Maker. The camera is scripted; nothing here affects play.
///   tanks      — armour duel at a treeline: recoil, hull rock, turrets thrown, trees falling
///   naval      — a squadron sails lake to lake under a bridge, aircraft and birds overhead
///   build      — a base goes up in scaffolding, then tanks roll out of the factory
///   waterfall  — Frostfall's falls in the snow, ships in the river, armour on the bridge
/// </summary>
public sealed class Stage
{
    private readonly string _name;
    private float _time;
    private bool _started;
    private Vector3 _focus;
    private float _yaw, _dist = 26f, _yawSpeed = 0.04f;
    private int _follow = -1;
    private readonly List<(float at, System.Action act)> _cues = new();

    public Stage(string name) => _name = name;

    public void Update(GameRoot root, float dt)
    {
        var cam = root.CameraRig;
        if (cam == null) return;
        if (!_started)
        {
            _started = true;
            switch (_name)
            {
                case "tanks": Tanks(root); break;
                case "naval": Naval(root); break;
                case "build": Build(root); break;
                case "waterfall": Waterfall(root); break;
                default: GD.PushWarning($"[Stage] unknown stage '{_name}'"); break;
            }
        }
        _time += dt;
        foreach (var c in _cues.Where(c => c.at <= _time).ToList())
        {
            _cues.Remove(c);
            c.act();
        }
        if (_follow >= 0 && root.Views.TryGetValue(_follow, out var v))
            _focus = _focus.Lerp(new Vector3(v.Position.X, 0, v.Position.Z), Mathf.Min(1f, dt * 1.5f));
        _yaw += dt * _yawSpeed;
        cam.Focus(_focus);
        cam.SetView(_dist, _yaw);
    }

    private static int Player => GameRoot.PlayerTeam;
    private static int Enemy => GameRoot.EnemyTeam;

    private static Entity Spawn(World w, string id, int team, Vec2 at, float heading)
        => w.Data.TryEntity(id, out var def) ? w.SpawnUnit(def, team, at, heading) : null;

    private static int[] Ids(IEnumerable<Entity> es) => es.Where(e => e != null).Select(e => e.Id).ToArray();

    /// <summary>Spiral search for a spot where a building fits.</summary>
    private static Entity PlaceNear(World w, int team, string id, Vec2 near)
    {
        if (!w.Data.TryEntity(id, out var def)) return null;
        for (int r = 0; r < 14; r++)
        for (int k = 0; k < 16; k++)
        {
            float a = k * Mathf.Tau / 16f;
            int cx = (int)(near.X + Mathf.Cos(a) * r - def.FootW / 2f), cy = (int)(near.Y + Mathf.Sin(a) * r - def.FootH / 2f);
            if (w.CanPlace(team, def, cx, cy, out _)) return w.DebugPlaceBuilding(team, id, cx, cy);
        }
        return null;
    }

    // ------------------------------------------------------------ scenes

    private void Tanks(GameRoot root)
    {
        var w = root.World;
        // The forest nearest the middle of the west half; the fight happens just in front of it.
        Vec2 target = new(w.Map.Width * 0.38f, w.Map.Height * 0.3f);
        Vec2 edge = target;
        float best = float.MaxValue;
        for (int y = 0; y < w.Map.Height; y++)
        for (int x = 0; x < w.Map.Width; x++)
            if (w.Terrain.TypeAt(x, y) == CellType.Forest && w.Terrain.TypeAt(x + 3, y) == CellType.Grass)
            {
                float d = Vec2.Distance(new Vec2(x, y), target);
                if (d < best) { best = d; edge = new Vec2(x + 1, y); }
            }
        var foes = new List<Entity>();
        var mine = new List<Entity>();
        string[] theirs = { "ferrum_mammoth", "ferrum_raam", "ferrum_mammoth", "ferrum_boar" };
        string[] ours = { "helios_paladin", "helios_paladin", "helios_swift", "helios_paladin" };
        for (int i = 0; i < 4; i++)
        {
            foes.Add(Spawn(w, theirs[i], Enemy, edge + new Vec2(2.5f, (i - 1.5f) * 2.6f), 0f));
            mine.Add(Spawn(w, ours[i], Player, edge + new Vec2(14f, (i - 1.5f) * 2.6f), SimMath.Pi));
        }
        var gun = Spawn(w, "helios_vpm120", Player, edge + new Vec2(20f, 0f), SimMath.Pi);
        foreach (var e in foes.Concat(mine)) if (e != null) e.Hp = e.Def.MaxHp * 0.55f;
        w.IssueRecorded(new MoveCommand(Player, Ids(mine), edge + new Vec2(7f, 0), AttackMove: true));
        w.IssueRecorded(new MoveCommand(Enemy, Ids(foes), edge + new Vec2(8f, 0), AttackMove: true));
        // The howitzer shells the treeline, so the trees come down.
        if (gun != null)
        {
            _cues.Add((1.0f, () => w.IssueRecorded(new ForceFireCommand(Player, new[] { gun.Id }, edge + new Vec2(-1.5f, -2f)))));
            _cues.Add((5.5f, () => w.IssueRecorded(new ForceFireCommand(Player, new[] { gun.Id }, edge + new Vec2(-1.5f, 2.5f)))));
        }
        // An air strike on the treeline, and two enemy tanks brewing up early.
        foreach (var (at, p) in new[] { (2.0f, edge + new Vec2(-1.2f, -2.2f)), (3.4f, edge + new Vec2(-1.5f, 2.4f)) })
            _cues.Add((at, () =>
            {
                var world = SimConvert.ToWorld(p, root.Terrain.GroundAt(p));
                root.AddEffect(Effects.Explosion(world, 1.3f));
                root.Shake(world, 0.22f);
                TerrainView.Instance?.KnockTrees(world, 2.8f);
            }));
        var victims = foes.Where(f => f != null && f.Id % 3 != 0).Take(2).ToList();
        for (int i = 0; i < victims.Count; i++)
        {
            int id = victims[i].Id;
            _cues.Add((2.8f + i * 1.6f, () => w.DebugKill(id)));
        }
        _focus = new Vector3(edge.X + 5f, 0, edge.Y);
        _dist = 19f;
        _yaw = 0.25f;
        GD.Print($"[Stage] tanks at {edge}");
    }

    private void Naval(GameRoot root)
    {
        var w = root.World;
        var map = w.Map;
        Vec2 from = map.Lakes.Count > 0 ? new Vec2(map.Lakes[0].X - 4f, map.Lakes[0].Y) : new Vec2(map.Width * 0.3f, map.Height * 0.85f);
        Vec2 to = new(map.Width - from.X + 6f, from.Y);
        var ships = new List<Entity>
        {
            Spawn(w, "helios_corsair", Player, from + new Vec2(4f, -1f), 0f),
            Spawn(w, "helios_trident", Player, from, 0f),
            Spawn(w, "helios_corsair", Player, from + new Vec2(-4f, 1.5f), 0f),
            Spawn(w, "helios_seawolf", Player, from + new Vec2(1f, 3.5f), 0f),
        };
        w.IssueRecorded(new MoveCommand(Player, Ids(ships), to));
        _follow = ships[1]?.Id ?? -1;
        _focus = new Vector3(from.X + 6f, 0, from.Y);
        // Aircraft pass overhead along the river a little later.
        _cues.Add((2.5f, () =>
        {
            var air = new List<Entity>
            {
                Spawn(w, "helios_vuh90", Player, from + new Vec2(-12f, -6f), 0f),
                Spawn(w, "helios_falcon", Player, from + new Vec2(-30f, -3f), 0f),
                Spawn(w, "helios_falcon", Player, from + new Vec2(-33f, 1f), 0f),
            };
            w.IssueRecorded(new MoveCommand(Player, Ids(air), to + new Vec2(30f, 0)));
        }));
        _cues.Add((1f, () => BirdFlocks.Instance?.SpawnAcross(new Vector3(from.X - 20f, 11f, from.Y - 14f), new Vector3(to.X, 11f, to.Y - 10f))));
        _dist = 32f;
        _yaw = -0.35f;
        _yawSpeed = 0.025f;
    }

    private void Build(GameRoot root)
    {
        var w = root.World;
        var hq = w.OwnedBy(Player).First(e => e.IsBuilding);
        var f = w.Player(Player).Faction;
        var at = hq.Pos + new Vec2(9f, 4f);
        _focus = new Vector3(at.X, 0, at.Y);
        _dist = 25f;
        _yaw = 0.5f;
        _cues.Add((0.4f, () => PlaceNear(w, Player, f.Role("power"), hq.Pos + new Vec2(6f, -4f))));
        _cues.Add((2.2f, () => PlaceNear(w, Player, f.Role("barracks"), hq.Pos + new Vec2(12f, -1f))));
        _cues.Add((3.6f, () =>
        {
            var fac = PlaceNear(w, Player, f.Role("factory"), hq.Pos + new Vec2(9f, 7f));
            if (fac == null) return;
            // Tanks start rolling once it's up.
            _cues.Add((_time + 2.8f, () =>
            {
                for (int i = 0; i < 3; i++) w.IssueRecorded(new ProduceCommand(Player, fac.Id, f.Role("light_tank")));
                w.IssueRecorded(new RallyCommand(Player, new[] { fac.Id }, fac.Pos + new Vec2(2f, 8f)));
            }));
        }));
    }

    private void Waterfall(GameRoot root)
    {
        var w = root.World;
        var map = w.Map;
        var fall = w.Terrain.Falls.FirstOrDefault();
        Vec2 foot = fall != null ? new Vec2(fall.X, fall.Y) : new Vec2(map.Width / 2f, map.Height / 2f);
        _focus = new Vector3(foot.X, 0, foot.Y + 9f);
        _dist = 30f;
        _yaw = -0.55f;
        _yawSpeed = 0.035f;
        // Ships come up the river towards the falls; a column of armour crosses the bridge.
        var ships = new List<Entity>
        {
            Spawn(w, "helios_corsair", Player, foot + new Vec2(0f, 26f), -SimMath.Pi / 2),
            Spawn(w, "helios_corsair", Player, foot + new Vec2(0.5f, 31f), -SimMath.Pi / 2),
        };
        w.IssueRecorded(new MoveCommand(Player, Ids(ships), foot + new Vec2(0f, 9f)));
        var bridge = w.Terrain.Bridges.FirstOrDefault(b => !b.IsFord);
        if (bridge != null)
        {
            var a = new Vec2(bridge.X1 - 7f, bridge.Y1);
            var b = new Vec2(bridge.X2 + 9f, bridge.Y2);
            var column = new List<Entity>();
            string[] ids = { "helios_paladin", "helios_swift", "helios_skyguard", "helios_paladin" };
            for (int i = 0; i < ids.Length; i++) column.Add(Spawn(w, ids[i], Player, a + new Vec2(-i * 2.6f, 0), 0f));
            w.IssueRecorded(new MoveCommand(Player, Ids(column), b));
        }
    }
}
