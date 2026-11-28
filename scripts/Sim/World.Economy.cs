using System;
using System.Collections.Generic;
using System.Linq;

namespace Rts.Sim;

/// <summary>Power, oil income, production queues, building placement and harvesting.</summary>
public sealed partial class World
{
    public const float HarvestRate = 50f;   // oil per second while gathering
    public const float UnloadRate = 200f;   // oil per second while unloading
    public const int MaxQueue = 9;

    // ------------------------------------------------------------ per-tick economy

    private void UpdateEconomy()
    {
        bool newSecond = Tick % TicksPerSecond == 0;
        int bucket = (Tick / TicksPerSecond) % 60;
        foreach (var p in _players)
        {
            p.PowerProduced = 0;
            p.PowerUsed = 0;
            if (newSecond) p.IncomeBuckets[bucket] = 0;
        }

        foreach (var b in _entities)
        {
            if (!b.Alive || !b.IsBuilding) continue;
            var p = Player(b.Team);
            if (b.Def.Power > 0) p.PowerProduced += b.Def.Power;
            else p.PowerUsed -= b.Def.Power;
        }

        // Iterate over a snapshot: finishing units adds entities.
        int count = _entities.Count;
        for (int i = 0; i < count; i++)
        {
            var b = _entities[i];
            if (!b.Alive || !b.IsBuilding) continue;
            var p = Player(b.Team);
            if (p.Defeated) continue;

            if (b.Def.OilPerSecond > 0) Earn(p, b.Def.OilPerSecond * Dt);

            if (b.Queue.Count > 0)
            {
                // Several production lines work at once; each unit rolls out as soon as it's done.
                while (b.QueueProgress.Count < b.Queue.Count) b.QueueProgress.Add(0f);
                int lines = Math.Max(1, Data.ProductionLines);
                float step = Dt * (p.LowPower ? 0.5f : 1f);
                for (int q = 0; q < b.Queue.Count && q < lines; q++) b.QueueProgress[q] += step;
                for (int q = Math.Min(lines, b.Queue.Count) - 1; q >= 0; q--)
                {
                    var def = Data.Entity(b.Queue[q]);
                    if (b.QueueProgress[q] < def.BuildTime) continue;
                    b.Queue.RemoveAt(q);
                    b.QueueProgress.RemoveAt(q);
                    FinishUnit(b, def, p);
                }
            }
        }

        foreach (var p in _players)
        {
            if (p.Defeated || p.StructureInProgress == null || !HasHq(p.Team)) continue;
            p.StructureProgress += Dt * (p.LowPower ? 0.5f : 1f);
            if (p.StructureProgress >= Data.Entity(p.StructureInProgress).BuildTime)
            {
                p.StructureReady = p.StructureInProgress;
                p.StructureInProgress = null;
                p.StructureProgress = 0;
                _events.Add(new SimEvent(SimEventType.StructureReady, p.Team, 0, 0, default, default, p.StructureReady));
            }
        }
    }

    private void Earn(PlayerState p, float amount)
    {
        amount *= p.IncomeMultiplier;
        p.Oil += amount;
        p.OilEarned += amount;
        p.IncomeBuckets[(Tick / TicksPerSecond) % 60] += amount;
    }

    private void FinishUnit(Entity producer, EntityDef def, PlayerState p)
    {
        Vec2 pos = ExitPoint(producer, def);
        float heading = def.DomainKind == Domain.Air
            ? (new Vec2(Map.Width / 2f, Map.Height / 2f) - pos).Angle
            : (pos - producer.Pos).Angle;
        var u = SpawnUnit(def, p.Team, pos, heading);
        p.UnitsBuilt++;
        _events.Add(new SimEvent(SimEventType.UnitReady, p.Team, u.Id, producer.Id, pos, pos, def.Id));

        if (def.IsHarvester) StartHarvest(u, -1);
        else if (producer.HasRally) AssignFormation(new List<Entity> { u }, producer.Rally, false);
    }

    private Vec2 ExitPoint(Entity b, EntityDef unit)
    {
        switch (unit.DomainKind)
        {
            case Domain.Air:
                return b.Pos + new Vec2(0, b.Def.FootH * 0.5f + 1f);
            case Domain.Sea:
                return b.Dock;
            default:
                return LandGrid.NearestFreePoint(new Vec2(b.Pos.X, b.CellY + b.Def.FootH + 0.7f));
        }
    }

    // ------------------------------------------------------------ requirements

    public bool HasHq(int team) =>
        _entities.Any(e => e.Alive && e.Team == team && e.IsBuilding && e.Def.Produces.Contains("Structure"));

    public bool Owns(int team, string defId) =>
        _entities.Any(e => e.Alive && e.Team == team && e.Def.Id == defId);

    public int CountOwned(int team, string defId) =>
        _entities.Count(e => e.Alive && e.Team == team && e.Def.Id == defId);

    public IEnumerable<Entity> ProducersFor(int team, EntityDef def) =>
        _entities.Where(e => e.Alive && e.Team == team && e.IsBuilding && e.Def.Produces.Contains(def.Category));

    /// <summary>Whether a player could start building this right now (ignoring money).</summary>
    public bool CanBuild(int team, EntityDef def, out string reason)
    {
        reason = null;
        var p = Player(team);
        if (p == null || def.Faction != p.Faction.Id) { reason = "Not available to your faction"; return false; }
        foreach (var r in def.Requires)
            if (!Owns(team, r)) { reason = $"Requires {Data.Entity(r).Name}"; return false; }
        if (def.IsBuilding)
        {
            if (def.Cost <= 0) { reason = "Cannot be built"; return false; }
            if (!HasHq(team)) { reason = "Requires a Headquarters"; return false; }
        }
        else if (!ProducersFor(team, def).Any())
        {
            reason = def.Category switch
            {
                "Infantry" => "Requires a barracks",
                "Vehicle" => "Requires a vehicle factory",
                "Aircraft" => "Requires an airfield",
                "Ship" => "Requires a shipyard",
                _ => "No production building",
            };
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------ production commands

    private void Produce(PlayerState p, int producerId, string defId)
    {
        if (!Data.TryEntity(defId, out var def) || !CanBuild(p.Team, def, out _)) return;

        if (def.IsBuilding)
        {
            if (p.StructureInProgress != null || p.StructureReady != null) return;
            if (p.Oil < def.Cost)
            {
                _events.Add(new SimEvent(SimEventType.InsufficientFunds, p.Team, 0, 0, default, default, defId));
                return;
            }
            p.Oil -= def.Cost;
            p.StructureInProgress = defId;
            p.StructureProgress = 0;
            return;
        }

        Entity producer = producerId != 0 ? Get(producerId) : null;
        if (producer == null || producer.Team != p.Team || !producer.Def.Produces.Contains(def.Category))
            producer = ProducersFor(p.Team, def).OrderBy(b => b.Queue.Count).ThenBy(b => b.Id).FirstOrDefault();
        if (producer == null || producer.Queue.Count >= MaxQueue) return;
        if (p.Oil < def.Cost)
        {
            _events.Add(new SimEvent(SimEventType.InsufficientFunds, p.Team, 0, 0, default, default, defId));
            return;
        }
        p.Oil -= def.Cost;
        producer.Queue.Add(defId);
        producer.QueueProgress.Add(0f);
    }

    private void CancelProduce(PlayerState p, int producerId, string defId)
    {
        if (!Data.TryEntity(defId, out var def)) return;
        if (def.IsBuilding)
        {
            if (p.StructureInProgress == defId)
            {
                p.StructureInProgress = null;
                p.StructureProgress = 0;
                p.Oil += def.Cost;
            }
            else if (p.StructureReady == defId)
            {
                p.StructureReady = null;
                p.Oil += def.Cost;
            }
            return;
        }

        var candidates = producerId != 0
            ? new[] { Get(producerId) }.Where(b => b != null && b.Team == p.Team)
            : _entities.Where(b => b.Alive && b.Team == p.Team && b.IsBuilding && b.Queue.Contains(defId)).OrderByDescending(b => b.Id);
        foreach (var b in candidates)
        {
            int idx = b.Queue.LastIndexOf(defId);
            if (idx < 0) continue;
            b.Queue.RemoveAt(idx);
            if (idx < b.QueueProgress.Count) b.QueueProgress.RemoveAt(idx);
            p.Oil += def.Cost;
            return;
        }
    }

    // ------------------------------------------------------------ placement

    private void PlaceBuilding(PlayerState p, string defId, int cx, int cy)
    {
        if (p.StructureReady != defId || !Data.TryEntity(defId, out var def)) return;
        if (!CanPlace(p.Team, def, cx, cy, out _)) return;

        OilWell well = def.Placement == "OilWell" ? FreeWellIn(cx, cy, def.FootW, def.FootH) : null;
        Vec2? dock = def.Placement == "Coast" ? DockFor(cx, cy, def.FootW, def.FootH) : null;

        var b = CreateBuilding(def, p.Team, cx, cy);
        p.StructureReady = null;
        p.BuildingsBuilt++;
        if (well != null)
        {
            well.DerrickId = b.Id;
            b.WellIndex = well.Index;
        }
        if (dock is { } d) b.Dock = d;
        _events.Add(new SimEvent(SimEventType.BuildingPlaced, p.Team, b.Id, 0, b.Pos, b.Pos, def.Id));

        if (def.FreeUnit != null)
        {
            var freeDef = Data.Entity(def.FreeUnit);
            var u = SpawnUnit(freeDef, p.Team, ExitPoint(b, freeDef), SimMath.Pi * 0.5f);
            if (freeDef.IsHarvester) StartHarvest(u, -1);
        }
    }

    /// <summary>Placement rules: inside the map, on buildable ground, near your base (derricks and shipyards excepted).</summary>
    public bool CanPlace(int team, EntityDef def, int cx, int cy, out string reason)
    {
        reason = null;
        int w = def.FootW, h = def.FootH;
        if (cx < 1 || cy < 1 || cx + w > Map.Width - 1 || cy + h > Map.Height - 1)
        {
            reason = "Outside the battlefield";
            return false;
        }

        if (def.Placement == "OilWell")
        {
            if (FreeWellIn(cx, cy, w, h) == null) { reason = "Must be placed on a free oil well"; return false; }
            for (int y = cy; y < cy + h; y++)
            for (int x = cx; x < cx + w; x++)
                if (!Terrain.IsLandWalkable(x, y) || LandGrid.IsBlocked(x, y)) { reason = "Something is in the way"; return false; }
            return true;
        }

        for (int y = cy; y < cy + h; y++)
        for (int x = cx; x < cx + w; x++)
        {
            if (!Terrain.IsBuildable(x, y))
            {
                reason = Terrain.TypeAt(x, y) switch
                {
                    CellType.Water or CellType.Bridge or CellType.Ford or CellType.Falls => "Can't build on water",
                    CellType.Mountain => "Too steep to build here",
                    CellType.Forest => "Can't build in a forest",
                    CellType.OilField => "Can't build on an oil field",
                    CellType.OilWell => "Use an Oil Derrick on oil wells",
                    _ => "Can't build here",
                };
                return false;
            }
            if (LandGrid.IsBlocked(x, y)) { reason = "Something is in the way"; return false; }
        }

        if (def.Placement == "Coast")
        {
            if (DockFor(cx, cy, w, h) == null) { reason = "Must be built on the coast"; return false; }
            return true;
        }

        var centre = new Vec2(cx + w / 2f, cy + h / 2f);
        float half = MathF.Max(w, h) * 0.5f;
        foreach (var b in _entities)
        {
            if (!b.Alive || !b.IsBuilding || b.Team != team || b.Def.BuildRadius <= 0) continue;
            if (Vec2.Distance(centre, b.Pos) <= b.Def.BuildRadius + half) return true;
        }
        reason = "Too far from your base";
        return false;
    }

    public OilWell FreeWellIn(int cx, int cy, int w, int h) =>
        Terrain.Wells.FirstOrDefault(wl => wl.DerrickId == 0 && wl.X >= cx && wl.X < cx + w && wl.Y >= cy && wl.Y < cy + h);

    /// <summary>Closest navigable water point within 5 cells of a footprint, or null.</summary>
    public Vec2? DockFor(int cx, int cy, int w, int h)
    {
        Vec2? best = null;
        float bestD = float.MaxValue;
        for (int y = cy - 5; y < cy + h + 5; y++)
        for (int x = cx - 5; x < cx + w + 5; x++)
        {
            if (SeaGrid.IsBlocked(x, y)) continue;
            float dx = MathF.Max(0, MathF.Max(cx - (x + 0.5f), x + 0.5f - (cx + w)));
            float dy = MathF.Max(0, MathF.Max(cy - (y + 0.5f), y + 0.5f - (cy + h)));
            float d = dx * dx + dy * dy;
            if (d < bestD && d <= 25f)
            {
                bestD = d;
                best = NavGrid.CellCenter(x, y);
            }
        }
        return best;
    }

    // ------------------------------------------------------------ harvesting

    private void StartHarvest(Entity u, int fieldIndex)
    {
        u.Order = OrderType.Harvest;
        u.FieldIndex = fieldIndex;
        u.HarvestState = u.Cargo > 0 ? HarvestState.ToRefinery : HarvestState.ToField;
        u.Field = null;
        u.TargetId = -1;
        u.IdleTicks = 0;
        u.BestDist = float.MaxValue;
        u.StuckTicks = 0;
    }

    private void UpdateHarvesters()
    {
        foreach (var u in _entities)
        {
            if (!u.Alive || !u.Def.IsHarvester) continue;
            if (u.Order != OrderType.Harvest)
            {
                // Idle harvesters go back to work on their own after a few seconds.
                if (u.Order == OrderType.Idle && ++u.IdleTicks > 6 * TicksPerSecond && RefineryFor(u) != null)
                    StartHarvest(u, u.FieldIndex);
                continue;
            }

            var p = Player(u.Team);
            int cap = u.Def.HarvestCapacity;
            switch (u.HarvestState)
            {
                case HarvestState.ToField:
                {
                    var f = u.FieldIndex >= 0 && u.FieldIndex < Terrain.Fields.Count && Terrain.Fields[u.FieldIndex].Amount > 0
                        ? Terrain.Fields[u.FieldIndex]
                        : NearestField(u.Pos);
                    if (f == null)
                    {
                        if (u.Cargo > 0) SetHarvestState(u, HarvestState.ToRefinery);
                        else Halt(u);
                        break;
                    }
                    if (u.FieldIndex != f.Index) u.Field = null;
                    u.FieldIndex = f.Index;
                    u.MoveSlot = GatherPoint(f, u.Id);
                    if (Vec2.Distance(u.Pos, u.MoveSlot) < 1.0f || (Vec2.Distance(u.Pos, f.Centre) < f.Radius + 1f && u.StuckTicks > 20))
                        SetHarvestState(u, HarvestState.Gathering);
                    else if (u.StuckTicks > 120) RecoverStuck(u);
                    break;
                }
                case HarvestState.Gathering:
                {
                    var f = u.FieldIndex >= 0 ? Terrain.Fields[u.FieldIndex] : null;
                    if (f == null || f.Amount <= 0)
                    {
                        SetHarvestState(u, u.Cargo > 0 ? HarvestState.ToRefinery : HarvestState.ToField);
                        break;
                    }
                    float take = MathF.Min(HarvestRate * Dt, MathF.Min(cap - u.Cargo, f.Amount));
                    u.Cargo += take;
                    f.Amount -= take;
                    if (u.Cargo >= cap - 0.01f || f.Amount <= 0) SetHarvestState(u, HarvestState.ToRefinery);
                    break;
                }
                case HarvestState.ToRefinery:
                {
                    var r = RefineryFor(u);
                    if (r == null) break; // wait for a refinery
                    u.RefineryId = r.Id;
                    u.MoveSlot = RefineryDock(r);
                    if (Vec2.Distance(u.Pos, u.MoveSlot) < 1.3f
                        || (EdgeDistance(u, r) < 1.5f && u.StuckTicks > 20)) SetHarvestState(u, HarvestState.Unloading);
                    else if (u.StuckTicks > 120) RecoverStuck(u);
                    break;
                }
                case HarvestState.Unloading:
                {
                    var r = Get(u.RefineryId);
                    if (r == null) { SetHarvestState(u, HarvestState.ToRefinery); break; }
                    float give = MathF.Min(UnloadRate * Dt, u.Cargo);
                    u.Cargo -= give;
                    Earn(p, give);
                    if (u.Cargo <= 0.01f)
                    {
                        u.Cargo = 0;
                        SetHarvestState(u, HarvestState.ToField);
                    }
                    break;
                }
            }
        }
    }

    /// <summary>Jammed for a while: re-plan the path; if that keeps failing, try another field.</summary>
    private void RecoverStuck(Entity u)
    {
        u.Field = null;
        u.StuckTicks = 0;
        u.BestDist = float.MaxValue;
        if (++u.IdleTicks >= 3 && u.HarvestState == HarvestState.ToField)
        {
            u.IdleTicks = 0;
            var other = Terrain.Fields.Where(f => f.Amount > 0 && f.Index != u.FieldIndex)
                .OrderBy(f => Vec2.DistanceSq(f.Centre, u.Pos)).ThenBy(f => f.Index).FirstOrDefault();
            if (other != null) u.FieldIndex = other.Index;
        }
    }

    private void SetHarvestState(Entity u, HarvestState s)
    {
        u.HarvestState = s;
        u.Field = null;
        u.BestDist = float.MaxValue;
        u.StuckTicks = 0;
    }

    private Entity RefineryFor(Entity u)
    {
        var current = Get(u.RefineryId);
        if (current != null && current.Team == u.Team && current.Def.IsRefinery) return current;
        return _entities.Where(e => e.Alive && e.Team == u.Team && e.IsBuilding && e.Def.IsRefinery)
            .OrderBy(e => Vec2.DistanceSq(e.Pos, u.Pos)).ThenBy(e => e.Id).FirstOrDefault();
    }

    private OilField NearestField(Vec2 pos) =>
        Terrain.Fields.Where(f => f.Amount > 0).OrderBy(f => Vec2.DistanceSq(f.Centre, pos)).ThenBy(f => f.Index).FirstOrDefault();

    private Vec2 GatherPoint(OilField f, int id)
    {
        float angle = id * 2.39996f;
        float r = f.Radius * (0.25f + 0.45f * ((id * 0.618034f) % 1f));
        return LandGrid.NearestFreePoint(f.Centre + Vec2.FromAngle(angle) * r);
    }

    public Vec2 RefineryDock(Entity r) => LandGrid.NearestFreePoint(new Vec2(r.Pos.X, r.CellY + r.Def.FootH + 0.7f));
}
