using System;
using System.Collections.Generic;
using System.Linq;

namespace Rts.Sim;

/// <summary>
/// The authoritative game state, advanced in fixed ticks (20 per second).
/// Everything that affects gameplay happens here; the Godot side only reads
/// state and feeds in Commands (from the player or the AI).
///
/// Split across files: World.cs (setup, tick, commands), World.Movement.cs,
/// World.Combat.cs and World.Economy.cs.
///
/// Tick order: snapshot → commands → economy → targeting → harvesting → movement
///             → collisions → combat → cleanup → defeat check.
/// </summary>
public sealed partial class World
{
    public const int TicksPerSecond = 20;
    public const float Dt = 1f / TicksPerSecond;

    public GameData Data { get; }
    public MapDef Map { get; }
    public Terrain Terrain { get; }
    public NavGrid LandGrid { get; }
    public NavGrid SeaGrid { get; }
    /// <summary>Infantry: like LandGrid but also across fords.</summary>
    public NavGrid FootGrid { get; }
    /// <summary>Destroyers and battleships: deep water only.</summary>
    public NavGrid DeepGrid { get; }
    public int Tick { get; private set; }

    private readonly List<Entity> _entities = new();
    private readonly Dictionary<int, Entity> _byId = new();
    private readonly List<PlayerState> _players = new();
    private readonly List<Command> _pending = new();
    private readonly List<SimEvent> _events = new();
    private readonly SpatialHash _hash;
    private readonly FlowFieldCache _landFields;
    private readonly FlowFieldCache _seaFields;
    private readonly FlowFieldCache _footFields;
    private readonly FlowFieldCache _deepFields;
    private readonly List<Entity> _scratch = new();
    private int _nextId = 1;
    private int _nextGroup = 1;
    private float _maxRadius = 1f;

    public IReadOnlyList<Entity> Entities => _entities;
    public IReadOnlyList<PlayerState> Players => _players;
    /// <summary>Events produced by the most recent Step().</summary>
    public IReadOnlyList<SimEvent> Events => _events;

    public World(GameData data, MapDef map, IReadOnlyList<(int Team, string Faction)> players)
    {
        Data = data;
        Map = map;
        Terrain = new Terrain(map);
        LandGrid = new NavGrid(map.Width, map.Height, Domain.Land, Terrain.IsVehicleWalkable);
        FootGrid = new NavGrid(map.Width, map.Height, Domain.Land, Terrain.IsLandWalkable);
        SeaGrid = new NavGrid(map.Width, map.Height, Domain.Sea, Terrain.IsSeaNavigable);
        DeepGrid = new NavGrid(map.Width, map.Height, Domain.Sea, Terrain.IsDeepNavigable);
        _landFields = new FlowFieldCache(LandGrid);
        _seaFields = new FlowFieldCache(SeaGrid);
        _footFields = new FlowFieldCache(FootGrid);
        _deepFields = new FlowFieldCache(DeepGrid);
        _hash = new SpatialHash(map.Width, map.Height);
        foreach (var (team, faction) in players)
            _players.Add(new PlayerState { Team = team, Faction = data.Faction(faction), Oil = data.StartingOil });
        InitGarrisons();
    }

    /// <summary>Places each player's headquarters and starting army.</summary>
    public void SetupStart()
    {
        foreach (var p in _players)
        {
            var b = Map.Bases.First(x => x.Team == p.Team);
            var hq = Data.Entity(p.Faction.Role("hq"));
            int cx = (int)MathF.Round(b.X - hq.FootW / 2f), cy = (int)MathF.Round(b.Y - hq.FootH / 2f);
            CreateBuilding(hq, p.Team, cx, cy);

            var toCentre = new Vec2(Map.Width / 2f - b.X, 0).Normalized();
            int k = 0;
            foreach (var s in p.Faction.StartUnits)
            {
                var def = Data.Entity(p.Faction.Role(s.Role));
                for (int i = 0; i < s.Count; i++, k++)
                {
                    var pos = new Vec2(b.X, b.Y) + toCentre * (6f + (k / 4) * 2.2f) + new Vec2(0, ((k % 4) - 1.5f) * 2.2f);
                    SpawnUnit(def, p.Team, pos, toCentre.Angle);
                }
            }
        }
    }

    // --------------------------------------------------------------- lookups

    public PlayerState Player(int team) => _players.FirstOrDefault(p => p.Team == team);

    /// <summary>Returns the live entity with this id, or null.</summary>
    public Entity Get(int id) => _byId.TryGetValue(id, out var e) && e.Alive ? e : null;

    public NavGrid GridFor(Domain d) => d == Domain.Sea ? SeaGrid : LandGrid;
    public NavGrid GridFor(NavClass n) => n switch { NavClass.Sea => SeaGrid, NavClass.DeepSea => DeepGrid, NavClass.Foot => FootGrid, _ => LandGrid };
    public NavGrid GridFor(Entity u) => GridFor(u.Def.Nav);
    private FlowFieldCache FieldsFor(NavClass n) => n switch { NavClass.Sea => _seaFields, NavClass.DeepSea => _deepFields, NavClass.Foot => _footFields, _ => _landFields };
    private FlowFieldCache FieldsFor(Entity u) => FieldsFor(u.Def.Nav);

    /// <summary>Buildings block both land grids.</summary>
    private void OccupyLand(int x, int y, int w, int h, int delta)
    {
        LandGrid.Occupy(x, y, w, h, delta);
        FootGrid.Occupy(x, y, w, h, delta);
    }

    public int CountUnits(int team) => _entities.Count(e => e.Alive && e.Team == team && !e.IsBuilding);
    public int CountBuildings(int team) => _entities.Count(e => e.Alive && e.Team == team && e.IsBuilding);
    public IEnumerable<Entity> OwnedBy(int team) => _entities.Where(e => e.Alive && e.Team == team);

    /// <summary>Teams still in the game.</summary>
    public IEnumerable<PlayerState> ActivePlayers => _players.Where(p => !p.Defeated);

    /// <summary>The single remaining player, or null while the war is undecided.</summary>
    public PlayerState Winner => ActivePlayers.Count() == 1 ? ActivePlayers.First() : null;

    // -------------------------------------------------------------- creation

    public Entity SpawnUnit(EntityDef def, int team, Vec2 pos, float heading = 0f)
    {
        if (def.DomainKind != Domain.Air) pos = GridFor(def.Nav).NearestFreePoint(pos);
        var e = new Entity
        {
            Id = _nextId++,
            Team = team,
            Def = def,
            Pos = pos,
            PrevPos = pos,
            Heading = heading,
            PrevHeading = heading,
            TurretHeading = heading,
            PrevTurretHeading = heading,
            Hp = def.MaxHp,
            SpawnTick = Tick,
            LoiterCentre = pos,
        };
        Add(e);
        return e;
    }

    private Entity CreateBuilding(EntityDef def, int team, int cx, int cy)
    {
        var e = new Entity
        {
            Id = _nextId++,
            Team = team,
            Def = def,
            CellX = cx,
            CellY = cy,
            Pos = new Vec2(cx + def.FootW / 2f, cy + def.FootH / 2f),
            Hp = def.MaxHp,
            SpawnTick = Tick,
            Heading = SimMath.Pi * 0.5f,
        };
        e.PrevPos = e.Pos;
        e.PrevHeading = e.TurretHeading = e.PrevTurretHeading = e.Heading;
        OccupyLand(cx, cy, def.FootW, def.FootH, +1);
        Add(e);
        return e;
    }

    private void Add(Entity e)
    {
        _entities.Add(e);
        _byId[e.Id] = e;
        float r = e.IsBuilding ? MathF.Sqrt(e.Def.FootW * e.Def.FootW + e.Def.FootH * e.Def.FootH) * 0.5f : e.Def.Radius;
        _maxRadius = MathF.Max(_maxRadius, r);
    }

    /// <summary>Queue a command; it is applied at the start of the next tick.</summary>
    public void Issue(Command command)
    {
        // During replay playback the recorded player's side only follows the recording.
        if (command.Team == LockedTeam) return;
        _pending.Add(command);
        if (command.Team == RecordTeam) CommandLog.Add((Tick, command));
    }

    /// <summary>Feeds a command from a replay, bypassing the LockedTeam check.</summary>
    public void IssueRecorded(Command command) => _pending.Add(command);

    /// <summary>Replays: commands for this team are only accepted through IssueRecorded (-1 = none).</summary>
    public int LockedTeam { get; set; } = -1;

    /// <summary>Commands waiting for the next tick.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>
    /// Commands from this team (the human player) are logged with their tick. Because the
    /// simulation is deterministic, the log plus the game settings is a complete save game.
    /// </summary>
    public int RecordTeam { get; set; } = -1;
    public List<(int Tick, Command Command)> CommandLog { get; } = new();

    public void SetStartingOil(float oil)
    {
        foreach (var p in _players) p.Oil = oil;
    }

    // ------------------------------------------------------------------ tick

    public void Step()
    {
        _events.Clear();
        foreach (var e in _entities)
        {
            e.PrevPos = e.Pos;
            e.PrevHeading = e.Heading;
            e.PrevTurretHeading = e.TurretHeading;
        }

        ApplyCommands();
        UpdateEconomy();
        _hash.Rebuild(_entities);
        UpdateTargets();
        UpdateHarvesters();
        UpdateMovement();
        UpdateGarrisons();
        ResolveCollisions();
        UpdateCombat();
        UpdateVeterans();
        if (_debugKills.Count > 0) ApplyDebugKills();
        RemoveDead();
        CheckDefeat();
        Tick++;
    }

    // -------------------------------------------------------------- commands

    private void ApplyCommands()
    {
        foreach (var cmd in _pending)
        {
            var player = Player(cmd.Team);
            if (player == null || player.Defeated) continue;
            switch (cmd)
            {
                case MoveCommand m:
                {
                    var units = OwnUnits(cmd.Team, m.UnitIds);
                    foreach (var u in units) ExitGarrison(u);
                    if (m.Queue)
                    {
                        // Shift+click: units that are already on the move get a waypoint; idle ones just go.
                        var busy = units.Where(IsTravelling).ToList();
                        QueueWaypoint(busy, m.Target, m.AttackMove);
                        units = units.Except(busy).ToList();
                    }
                    foreach (var u in units) ClearStandingOrders(u);
                    foreach (var group in units.GroupBy(u => u.Domain))
                        AssignFormation(group.ToList(), m.Target, m.AttackMove);
                    break;
                }

                case AttackCommand a:
                {
                    var target = Get(a.TargetId);
                    if (target == null || (target.Team == cmd.Team && !a.Force)) break;
                    var movers = new List<Entity>();
                    foreach (var u in OwnUnits(cmd.Team, a.UnitIds))
                    {
                        if (u.Id == target.Id) continue;
                        ClearStandingOrders(u);
                        if (u.Def.WeaponDef != null && u.Def.WeaponDef.CanHit(target))
                        {
                            u.Order = OrderType.Attack;
                            u.TargetId = target.Id;
                            u.ForceAttack = target.Team == cmd.Team;
                            u.Field = null;
                            u.HarvestState = HarvestState.None;
                        }
                        else if (!u.InGarrison) movers.Add(u);
                    }
                    if (target.Team != cmd.Team)
                        foreach (var g in movers.GroupBy(u => u.Domain)) AssignFormation(g.ToList(), target.Pos, false);
                    break;
                }

                case ForceFireCommand ff:
                    foreach (var u in OwnUnits(cmd.Team, ff.UnitIds))
                    {
                        var w = u.Def.WeaponDef;
                        if (w == null || u.Domain == Domain.Air || (w.Mask & TargetMask.Ground) == 0) continue;
                        ClearStandingOrders(u);
                        u.Order = OrderType.ForceFire;
                        u.ForcePoint = ff.Point;
                        u.TargetId = -1;
                        u.Field = null;
                        u.HarvestState = HarvestState.None;
                    }
                    break;

                case GuardCommand gc:
                {
                    var ward = gc.TargetId >= 0 ? Get(gc.TargetId) : null;
                    if (ward != null && ward.Team != cmd.Team) ward = null;
                    var units = OwnUnits(cmd.Team, gc.UnitIds).Where(u => u.Id != gc.TargetId && !u.Def.IsHarvester).ToList();
                    foreach (var u in units) { ExitGarrison(u); ClearStandingOrders(u); }
                    Vec2 at = ward?.Pos ?? gc.Point;
                    foreach (var group in units.GroupBy(u => u.Domain))
                        AssignFormation(group.ToList(), at, true);
                    foreach (var u in units)
                    {
                        u.GuardRadius = AreaGuardLeash;
                        u.EscortId = ward?.Id ?? -1;
                    }
                    break;
                }

                case ScatterCommand sc:
                {
                    var units = OwnUnits(cmd.Team, sc.UnitIds);
                    if (units.Count == 0) break;
                    foreach (var u in units) ExitGarrison(u);
                    Vec2 centre = Vec2.Zero;
                    foreach (var u in units) centre += u.Pos;
                    centre /= units.Count;
                    foreach (var u in units)
                    {
                        ClearStandingOrders(u);
                        Vec2 away = u.Pos - centre;
                        // Deterministic spread: away from the group, or a per-unit direction when stacked.
                        Vec2 dir = away.LengthSq > 0.01f ? away.Normalized() : Vec2.FromAngle(u.Id * 2.399f);
                        dir = (dir + Vec2.FromAngle(u.Id * 2.399f) * 0.35f).Normalized();
                        float dist = 2.5f + (u.Id % 3) * 0.6f + u.Def.Radius;
                        AssignFormation(new List<Entity> { u }, u.Pos + dir * dist, false);
                    }
                    break;
                }

                case StanceCommand st:
                    foreach (var u in OwnUnits(cmd.Team, st.UnitIds))
                    {
                        u.Stance = st.Stance;
                        if (st.Stance == Stance.HoldFire && u.Order is OrderType.Idle or OrderType.Move) u.TargetId = -1;
                        if (u.Order == OrderType.Idle) { u.Post = u.Pos; u.HasPost = true; }
                    }
                    break;

                case StopCommand:
                    foreach (var u in OwnUnits(cmd.Team, ((StopCommand)cmd).UnitIds))
                    {
                        ClearStandingOrders(u);
                        Halt(u);
                    }
                    break;

                case GarrisonCommand gar:
                    OrderGarrison(cmd.Team, gar.UnitIds, gar.Building);
                    break;

                case EvacuateCommand ev:
                    Evacuate(cmd.Team, ev.Building);
                    break;

                case HarvestCommand h:
                    foreach (var u in OwnUnits(cmd.Team, h.UnitIds).Where(u => u.Def.IsHarvester))
                        StartHarvest(u, h.FieldIndex);
                    break;

                case ProduceCommand p:
                    Produce(player, p.ProducerId, p.DefId);
                    break;

                case CancelProduceCommand c:
                    CancelProduce(player, c.ProducerId, c.DefId);
                    break;

                case PlaceBuildingCommand pb:
                    PlaceBuilding(player, pb.DefId, pb.CellX, pb.CellY);
                    break;

                case RallyCommand r:
                    foreach (var id in r.BuildingIds)
                    {
                        var b = Get(id);
                        if (b == null || !b.IsBuilding || b.Team != cmd.Team) continue;
                        b.HasRally = true;
                        b.Rally = r.Point;
                    }
                    break;
            }
        }
        _pending.Clear();
    }

    private List<Entity> OwnUnits(int team, int[] ids) =>
        ids.Distinct().OrderBy(id => id)
            .Select(Get)
            .Where(u => u != null && u.Team == team && !u.IsBuilding)
            .ToList();

    private void Halt(Entity u)
    {
        u.Order = OrderType.Idle;
        u.TargetId = -1;
        u.Field = null;
        u.IsMoving = false;
        u.IdleTicks = 0;
        u.HarvestState = HarvestState.None;
        u.LoiterCentre = u.Pos;
        u.ForceAttack = false;
        u.Post = u.Pos;
        u.HasPost = true;
    }

    // ----------------------------------------------------- guard and waypoints

    /// <summary>How far (cells) a Guard-stance unit chases from its post before giving up.</summary>
    public const float GuardLeash = 7f;
    /// <summary>Chase radius after an explicit Guard order (G+click).</summary>
    public const float AreaGuardLeash = 11f;

    /// <summary>A new direct order replaces guard duty, escorts and queued waypoints.</summary>
    private static void ClearStandingOrders(Entity u)
    {
        u.GarrisonTarget = -1;
        u.Waypoints.Clear();
        u.EscortId = -1;
        u.GuardRadius = 0f;
        u.ForceAttack = false;
    }

    private static bool IsTravelling(Entity u) =>
        u.Order is OrderType.Move or OrderType.AttackMove || u.Waypoints.Count > 0;

    /// <summary>Adds a waypoint, keeping each unit's place in the formation it's travelling in.</summary>
    private void QueueWaypoint(List<Entity> units, Vec2 target, bool attackMove)
    {
        if (units.Count == 0) return;
        Vec2 LastDest(Entity u) => u.Waypoints.Count > 0 ? u.Waypoints[^1].Slot : u.MoveSlot;
        Vec2 centre = Vec2.Zero;
        foreach (var u in units) centre += LastDest(u);
        centre /= units.Count;
        foreach (var u in units)
        {
            Vec2 slot = target + (LastDest(u) - centre);
            slot = new Vec2(SimMath.Clamp(slot.X, 1f, Map.Width - 1f), SimMath.Clamp(slot.Y, 1f, Map.Height - 1f));
            var grid = u.Domain == Domain.Air ? null : GridFor(u);
            if (grid != null) slot = grid.NearestFreePoint(slot);
            if (u.Waypoints.Count < 16) u.Waypoints.Add((slot, attackMove));
        }
    }

    /// <summary>Reached the current destination: take the next waypoint, or stop.</summary>
    private void Arrive(Entity u)
    {
        if (u.Waypoints.Count > 0)
        {
            var (slot, attack) = u.Waypoints[0];
            u.Waypoints.RemoveAt(0);
            float guard = u.GuardRadius;
            int escort = u.EscortId;
            AssignFormation(new List<Entity> { u }, slot, attack);
            u.GuardRadius = guard;
            u.EscortId = escort;
            return;
        }
        Halt(u);
    }

    /// <summary>
    /// Gives each unit its own slot in a wide formation centred on the target, facing
    /// the direction of travel. Front-most units take the front row so paths rarely cross.
    /// </summary>
    private void AssignFormation(List<Entity> units, Vec2 target, bool attackMove)
    {
        if (units.Count == 0) return;
        var domain = units[0].Domain;
        // A mixed group plans its route for its least nimble member (tanks avoid fords, battleships keep to deep water).
        var nav = units[0].Def.Nav;
        foreach (var u in units)
            if (u.Def.Nav is NavClass.Vehicle or NavClass.DeepSea) { nav = u.Def.Nav; break; }
        target = new Vec2(SimMath.Clamp(target.X, 1f, Map.Width - 1f), SimMath.Clamp(target.Y, 1f, Map.Height - 1f));
        FlowField field = null;
        NavGrid grid = null;
        if (domain != Domain.Air)
        {
            grid = GridFor(nav);
            target = grid.NearestFreePoint(target);
            var (tx, ty) = grid.CellOf(target);
            field = FieldsFor(nav).Get(tx, ty);
        }

        Vec2 centroid = Vec2.Zero;
        foreach (var u in units) centroid += u.Pos;
        centroid /= units.Count;
        Vec2 fwd = (target - centroid).Normalized();
        if (fwd.LengthSq < 0.5f) fwd = new Vec2(1f, 0f);
        Vec2 right = fwd.Perp;

        float spacing = units.Max(u => u.Def.Radius) * 2f + (domain == Domain.Air ? 2.5f : 0.6f);
        int n = units.Count;
        int cols = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(n) * 1.4f), 1, n);
        int rows = (n + cols - 1) / cols;
        int group = _nextGroup++;

        var byDepth = units.OrderByDescending(u => Vec2.Dot(u.Pos - centroid, fwd)).ThenBy(u => u.Id).ToList();
        for (int r = 0; r < rows; r++)
        {
            var row = byDepth.Skip(r * cols).Take(cols).OrderBy(u => Vec2.Dot(u.Pos, right)).ThenBy(u => u.Id).ToList();
            float depth = ((rows - 1) * 0.5f - r) * spacing;
            for (int c = 0; c < row.Count; c++)
            {
                float side = (c - (row.Count - 1) * 0.5f) * spacing;
                Vec2 slot = n == 1 ? target : target + right * side + fwd * depth;
                slot = new Vec2(SimMath.Clamp(slot.X, 1f, Map.Width - 1f), SimMath.Clamp(slot.Y, 1f, Map.Height - 1f));
                if (grid != null)
                {
                    slot = grid.NearestFreePoint(slot);
                    if (!grid.HasLineOfSight(target, slot, 0.3f)) slot = target;
                }

                var u = row[c];
                u.Order = attackMove ? OrderType.AttackMove : OrderType.Move;
                u.MoveSlot = slot;
                u.Field = field;
                u.BestDist = float.MaxValue;
                u.StuckTicks = 0;
                u.TargetId = -1;
                u.HarvestState = HarvestState.None;
                u.IdleTicks = 0;
            }
        }
        _ = group;
    }

    // ------------------------------------------------------------- dev hooks

    private readonly List<int> _debugKills = new();

    /// <summary>Dev/screenshot tool: set an entity's health as a fraction of its maximum.</summary>
    public void DebugSetHealth(int id, float fraction)
    {
        if (Get(id) is { } e) e.Hp = MathF.Max(1f, e.Def.MaxHp * fraction);
    }

    /// <summary>Dev/screenshot tool: destroy an entity during the next tick (with the usual death event).</summary>
    public void DebugKill(int id) => _debugKills.Add(id);

    /// <summary>Dev/trailers: put a finished building down straight away (no cost, no build time).</summary>
    public Entity DebugPlaceBuilding(int team, string defId, int cx, int cy)
    {
        var p = Player(team);
        if (!Data.TryEntity(defId, out var def) || !CanPlace(team, def, cx, cy, out _)) return null;
        p.StructureReady = defId;
        PlaceBuilding(p, defId, cx, cy);
        return _entities.LastOrDefault(e => e.Alive && e.Def.Id == defId && e.CellX == cx && e.CellY == cy);
    }

    private void ApplyDebugKills()
    {
        foreach (var id in _debugKills)
        {
            if (Get(id) is not { } e) continue;
            e.Hp = 0;
            _events.Add(new SimEvent(SimEventType.Death, e.Team, e.Id, -1, e.Pos, e.Pos, e.Def.Id));
        }
        _debugKills.Clear();
    }

    // ---------------------------------------------------------- determinism

    /// <summary>Hash of the full game state. Multiplayer clients compare this to detect desyncs.</summary>
    public ulong StateHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(int v) { h ^= (uint)v; h *= 1099511628211UL; }
        Mix(Tick);
        foreach (var e in _entities)
        {
            Mix(e.Id);
            Mix(BitConverter.SingleToInt32Bits(e.Pos.X));
            Mix(BitConverter.SingleToInt32Bits(e.Pos.Y));
            Mix(BitConverter.SingleToInt32Bits(e.Heading));
            Mix(BitConverter.SingleToInt32Bits(e.Hp));
            Mix(e.Rank);
            Mix(e.GarrisonIndex);
        }
        foreach (var p in _players) Mix(BitConverter.SingleToInt32Bits(p.Oil));
        return h;
    }
}
