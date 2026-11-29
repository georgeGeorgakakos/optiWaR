using System;
using System.Collections.Generic;
using System.Linq;

namespace Rts.Sim;

/// <summary>
/// Computer opponent. Like a human, it can only issue Commands, so it is deterministic
/// and multiplayer-safe. It builds a base from a build order, keeps power positive,
/// grabs oil wells, keeps factories busy, defends its base and attacks in waves.
/// </summary>
public sealed class BaseAi
{
    public int Team { get; }
    public bool Aggressive { get; }

    private static readonly string[] BuildOrder =
    {
        "power", "refinery", "barracks", "derrick", "factory", "power", "derrick", "airfield",
        "power", "shipyard", "derrick", "power", "refinery", "turret", "derrick", "factory",
    };

    private static readonly Dictionary<string, string[]> UnitMix = new()
    {
        ["Infantry"] = new[] { "rifle", "rifle", "at_infantry" },
        // Roles a faction doesn't have (artillery, helicopter, assault_tank) are skipped.
        ["Vehicle"] = new[] { "light_tank", "heavy_tank", "artillery", "heavy_tank", "aa", "assault_tank", "light_tank", "heavy_tank" },
        ["Aircraft"] = new[] { "fighter", "helicopter", "bomber", "fighter" },
        ["Ship"] = new[] { "patrol", "destroyer", "submarine", "destroyer" },
    };

    private int _wave;
    private readonly Dictionary<string, int> _rotation = new();
    private readonly Dictionary<string, int> _lastBuilt = new();
    private int _lastWaveTick = -100000;
    private int _lastDefenceTick = -100000;
    private int _lastPressureTick = -100000;
    private readonly HashSet<string> _failedRoles = new();
    private readonly HashSet<int> _ralliedProducers = new();

    /// <summary>0 Easy, 1 Normal, 2 Hard, 3 Brutal: how often it thinks and how soon it attacks.</summary>
    public int Difficulty { get; }

    public BaseAi(int team, bool aggressive = true, int difficulty = 1)
    {
        Team = team;
        Aggressive = aggressive;
        Difficulty = Math.Clamp(difficulty, 0, 3);
    }

    /// <summary>Income multiplier that goes with each difficulty level.</summary>
    public static float IncomeFor(int difficulty) => difficulty switch { 0 => 0.7f, 2 => 1.25f, 3 => 1.6f, _ => 1f };

    /// <summary>Call once per tick, before World.Step().</summary>
    public void Update(World w)
    {
        int interval = Difficulty switch { 0 => 20, 3 => 6, _ => 10 }; // Normal: think twice a second
        if ((w.Tick + Team * 7) % interval != 0) return;
        var p = w.Player(Team);
        if (p == null || p.Defeated) return;
        var hq = w.OwnedBy(Team).FirstOrDefault(e => e.IsBuilding && e.Def.Produces.Contains("Structure"));
        var enemy = w.ActivePlayers.FirstOrDefault(x => x.Team != Team);
        if (enemy == null) return;

        if (hq != null) ManageStructures(w, p, hq, enemy);
        ManageProduction(w, p, hq, enemy);
        ManageArmy(w, p, hq, enemy);
    }

    // ------------------------------------------------------------ structures

    private string Role(PlayerState p, string role) => p.Faction.Role(role);

    private void ManageStructures(World w, PlayerState p, Entity hq, PlayerState enemy)
    {
        if (p.StructureReady != null)
        {
            var def = w.Data.Entity(p.StructureReady);
            if (TryFindPlacement(w, def, hq, enemy, out int cx, out int cy))
                w.Issue(new PlaceBuildingCommand(Team, def.Id, cx, cy));
            else
            {
                _failedRoles.Add(p.Faction.Roles.First(kv => kv.Value == def.Id).Key);
                w.Issue(new CancelProduceCommand(Team, 0, def.Id));
            }
            return;
        }
        if (p.StructureInProgress != null) return;

        var (role, _) = NextStructure(w, p, enemy);
        if (role == null) return;
        var next = w.Data.Entity(Role(p, role));
        if (p.Oil >= next.Cost && w.CanBuild(Team, next, out _))
            w.Issue(new ProduceCommand(Team, 0, next.Id));
    }

    /// <summary>Next structure to build, and whether it is part of the core build order (worth saving for).</summary>
    private (string role, bool core) NextStructure(World w, PlayerState p, PlayerState enemy)
    {
        int margin = p.PowerProduced - p.PowerUsed;
        if (margin < 10) return ("power", true);

        var required = new Dictionary<string, int>();
        foreach (var role in BuildOrder)
        {
            required[role] = required.GetValueOrDefault(role) + 1;
            if (_failedRoles.Contains(role)) continue;
            if (role == "derrick" && !FreeWells(w, p, enemy).Any()) continue;
            if (w.CountOwned(Team, Role(p, role)) < required[role]) return (role, true);
        }

        if (FreeWells(w, p, enemy).Any() && w.CountOwned(Team, Role(p, "derrick")) < 8) return ("derrick", false);
        if (margin < 40) return ("power", true);
        if (w.CountOwned(Team, Role(p, "turret")) < 2 && !_failedRoles.Contains("turret")) return ("turret", false);
        if (p.Oil > 4000 && w.CountOwned(Team, Role(p, "factory")) < 2) return ("factory", false);
        return (null, false);
    }

    private IEnumerable<OilWell> FreeWells(World w, PlayerState p, PlayerState enemy)
    {
        var mine = Base(w, Team);
        var theirs = Base(w, enemy.Team);
        // Early on, only wells on our side of the map; contested ones after the first wave.
        float slack = _wave >= 1 ? 6f : -4f;
        return w.Terrain.Wells
            .Where(wl => wl.DerrickId == 0 && Vec2.Distance(wl.Centre, mine) <= Vec2.Distance(wl.Centre, theirs) + slack)
            .OrderBy(wl => Vec2.DistanceSq(wl.Centre, mine)).ThenBy(wl => wl.Index);
    }

    private static Vec2 Base(World w, int team)
    {
        var b = w.Map.Bases.First(x => x.Team == team);
        return new Vec2(b.X, b.Y);
    }

    private bool TryFindPlacement(World w, EntityDef def, Entity hq, PlayerState enemy, out int cx, out int cy)
    {
        cx = cy = 0;
        int fw = def.FootW, fh = def.FootH;
        Vec2 toEnemy = (Base(w, enemy.Team) - hq.Pos).Normalized();

        if (def.Placement == "OilWell")
        {
            foreach (var wl in FreeWells(w, w.Player(Team), enemy))
            for (int oy = -1; oy <= 0; oy++)
            for (int ox = -1; ox <= 0; ox++)
            {
                if (!w.CanPlace(Team, def, wl.X + ox, wl.Y + oy, out _)) continue;
                cx = wl.X + ox;
                cy = wl.Y + oy;
                return true;
            }
            return false;
        }

        bool coast = def.Placement == "Coast";
        bool turret = def.Weapon != null;
        float rMin = coast ? 4f : turret ? 9f : 6f;
        float rMax = coast ? 50f : turret ? 18f : 26f;
        float step = coast ? 1f : 1.5f;
        int angles = coast ? 36 : 20;
        // Mirror-exact layout for both sides: buildings spread toward the coast (south), turrets toward the enemy.
        float baseAngle = turret ? toEnemy.Angle : SimMath.Pi * 0.5f;
        int sign = toEnemy.X >= 0 ? 1 : -1;

        for (float r = rMin; r <= rMax; r += step)
        for (int k = 0; k < angles; k++)
        {
            // Alternate either side of the preferred direction: 0, +1, -1, +2, -2 ...
            int s = (k + 1) / 2 * (k % 2 == 0 ? 1 : -1) * sign;
            float a = baseAngle + s * (SimMath.TwoPi / angles);
            Vec2 c = hq.Pos + Vec2.FromAngle(a) * r;
            int x = (int)MathF.Round(c.X - fw / 2f), y = (int)MathF.Round(c.Y - fh / 2f);
            if (!w.CanPlace(Team, def, x, y, out _)) continue;
            if (!coast && !MarginClear(w, x, y, fw, fh, turret ? 1 : 2)) continue;
            cx = x;
            cy = y;
            return true;
        }
        return false;
    }

    /// <summary>Leave lanes around AI buildings wide enough for tanks and harvesters (about 2 cells across).</summary>
    private static bool MarginClear(World w, int x, int y, int fw, int fh, int margin)
    {
        for (int j = y - margin; j < y + fh + margin; j++)
        for (int i = x - margin; i < x + fw + margin; i++)
        {
            if (i >= x && i < x + fw && j >= y && j < y + fh) continue;
            if (w.LandGrid.IsBlocked(i, j) && w.Terrain.IsBuildable(i, j)) return false; // another building
        }
        return true;
    }

    // ------------------------------------------------------------ units

    private void ManageProduction(World w, PlayerState p, Entity hq, PlayerState enemy)
    {
        float reserve = 0f;
        if (p.StructureInProgress == null && p.StructureReady == null && hq != null)
        {
            var (next, core) = NextStructure(w, p, enemy);
            if (next != null && core) reserve = w.Data.Entity(Role(p, next)).Cost;
        }

        int harvesters = w.OwnedBy(Team).Count(e => e.Def.IsHarvester);
        int refineries = w.OwnedBy(Team).Count(e => e.IsBuilding && e.Def.IsRefinery);
        Vec2 rally = RallyPoint(w, hq, enemy);

        var army = w.OwnedBy(Team).Where(e => !e.IsBuilding && e.Def.WeaponDef != null).ToList();
        int infantry = army.Count(e => e.Def.Category == "Infantry");
        // Heavy hardware gets first call on the money; infantry only fills gaps.
        var producers = w.OwnedBy(Team)
            .Where(e => e.IsBuilding && e.Def.Produces.Count > 0 && !e.Def.Produces.Contains("Structure"))
            .OrderBy(e => e.Def.Produces[0] == "Infantry" ? 1 : 0)
            .ThenBy(e => _lastBuilt.GetValueOrDefault(e.Def.Produces[0], -1)) // take turns: factory, airfield, shipyard
            .ThenBy(e => e.Id).ToList();
        float committed = 0f;
        foreach (var b in producers)
        {
            string category = b.Def.Produces[0];
            if (_ralliedProducers.Add(b.Id) && category != "Ship")
                w.Issue(new RallyCommand(Team, new[] { b.Id }, rally));
            if (b.Queue.Count >= (category == "Infantry" ? 1 : 2)) continue;
            if (category == "Infantry" && infantry >= Math.Max(6, (int)(army.Count * 0.35f))) continue;

            string role;
            if (category == "Vehicle" && harvesters < Math.Min(refineries * 2, 6)) role = "harvester";
            else
            {
                var mix = UnitMix[category];
                role = mix[_rotation.GetValueOrDefault(category) % mix.Length];
                for (int tries = 0; Role(p, role) == null && tries < mix.Length; tries++)
                {
                    _rotation[category] = _rotation.GetValueOrDefault(category) + 1;
                    role = mix[_rotation[category] % mix.Length];
                }
                if (Role(p, role) == null) continue;
            }
            var def = w.Data.Entity(Role(p, role));
            if (!w.CanBuild(Team, def, out _)) continue;
            float need = def.Cost + committed + (role == "harvester" ? 0 : reserve);
            if (p.Oil < need)
            {
                // Save up for the heavy unit instead of letting cheaper producers spend the money.
                if (category != "Infantry") committed += def.Cost;
                continue;
            }
            w.Issue(new ProduceCommand(Team, b.Id, def.Id));
            if (role != "harvester")
            {
                _rotation[category] = _rotation.GetValueOrDefault(category) + 1;
                _lastBuilt[category] = w.Tick;
            }
            committed += def.Cost;
            if (role == "harvester") harvesters++;
            if (category == "Infantry") infantry++;
        }
    }

    private Vec2 RallyPoint(World w, Entity hq, PlayerState enemy)
    {
        Vec2 home = hq?.Pos ?? Base(w, Team);
        Vec2 dir = (Base(w, enemy.Team) - home).Normalized();
        return w.LandGrid.NearestFreePoint(home + dir * 12f);
    }

    // ------------------------------------------------------------ army

    private void ManageArmy(World w, PlayerState p, Entity hq, PlayerState enemy)
    {
        var army = w.OwnedBy(Team).Where(e => !e.IsBuilding && e.Def.WeaponDef != null).ToList();
        if (army.Count == 0) return;
        var myBuildings = w.OwnedBy(Team).Where(e => e.IsBuilding).ToList();
        var enemyAll = w.OwnedBy(enemy.Team).ToList();
        if (enemyAll.Count == 0) return;

        // 1. Defend: any enemy unit close to our buildings gets everyone nearby sent at it.
        if (w.Tick - _lastDefenceTick > 5 * World.TicksPerSecond && myBuildings.Count > 0)
        {
            Entity threat = null;
            foreach (var e in enemyAll)
            {
                if (e.IsBuilding) continue;
                if (myBuildings.Any(b => Vec2.DistanceSq(b.Pos, e.Pos) < 18f * 18f)) { threat = e; break; }
            }
            if (threat != null)
            {
                var defenders = army.Where(u => u.Order != OrderType.AttackMove && u.Order != OrderType.Attack
                                                && Vec2.DistanceSq(u.Pos, threat.Pos) < 45f * 45f && u.Domain != Domain.Sea)
                    .Select(u => u.Id).ToArray();
                if (defenders.Length > 0) w.Issue(new MoveCommand(Team, defenders, threat.Pos, AttackMove: true));
                _lastDefenceTick = w.Tick;
            }
        }

        // 2. Attack in waves once enough units are waiting at home.
        var available = army.Where(u => u.Order is OrderType.Idle or OrderType.Move).ToList();
        int threshold = Aggressive ? Math.Min(8 + 3 * _wave, 22) : Math.Min(12 + 4 * _wave, 26);
        float delayScale = Difficulty switch { 0 => 1.6f, 2 => 0.8f, 3 => 0.6f, _ => 1f };
        int firstWave = (int)((Aggressive ? 4 : 9) * 60 * World.TicksPerSecond * delayScale);
        bool allowed = w.Tick > firstWave;
        if (allowed && available.Count >= threshold && w.Tick - _lastWaveTick > 25 * World.TicksPerSecond)
        {
            SendAttack(w, available, enemyAll);
            _wave++;
            _lastWaveTick = w.Tick;
            return;
        }

        // 3. Keep up the pressure: units that finished an attack move press on to the next target.
        if (_wave > 0 && w.Tick - _lastPressureTick > 12 * World.TicksPerSecond)
        {
            var idleAttackers = army.Where(u => u.Order == OrderType.Idle && !IsHome(u, hq)).ToList();
            if (idleAttackers.Count > 0) SendAttack(w, idleAttackers, enemyAll);
            _lastPressureTick = w.Tick;
        }
    }

    private static bool IsHome(Entity u, Entity hq) => hq != null && Vec2.DistanceSq(u.Pos, hq.Pos) < 24f * 24f;

    private void SendAttack(World w, List<Entity> units, List<Entity> enemies)
    {
        foreach (var group in units.GroupBy(u => u.Domain))
        {
            var list = group.ToList();
            Vec2 centre = list.Aggregate(Vec2.Zero, (a, u) => a + u.Pos) / list.Count;
            // Ships go for the target nearest the water; everyone else for the nearest enemy building.
            Entity target = group.Key == Domain.Sea
                ? enemies.OrderBy(e => MathF.Max(0, w.Terrain.Shore(e.Pos.X, e.Pos.Y)) * 10f + Vec2.Distance(e.Pos, centre))
                    .ThenBy(e => e.Id).First()
                : enemies.Where(e => e.IsBuilding).OrderBy(e => Vec2.DistanceSq(e.Pos, centre)).ThenBy(e => e.Id).FirstOrDefault()
                  ?? enemies.OrderBy(e => Vec2.DistanceSq(e.Pos, centre)).ThenBy(e => e.Id).First();
            w.Issue(new MoveCommand(Team, list.Select(u => u.Id).ToArray(), target.Pos, AttackMove: true));
        }
    }
}
