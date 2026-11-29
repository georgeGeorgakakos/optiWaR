using System;
using System.Collections.Generic;
using System.Linq;

namespace Rts.Sim;

/// <summary>Who holds a town building and who is inside.</summary>
public sealed class GarrisonState
{
    public int Index { get; internal set; }
    /// <summary>Team holding the building (0 = empty).</summary>
    public int Team { get; internal set; }
    public int Capacity { get; internal set; }
    public readonly List<int> Occupants = new();
    public bool IsFull => Occupants.Count >= Capacity;
}

/// <summary>
/// Garrisons: infantry ordered into a town building walk to its walls and go inside.
/// From the windows they shoot further and take damage as a building would, so rifle fire
/// barely hurts them while cannon, rockets and bombs clear them out. Any move order brings
/// them back out; Evacuate empties the building.
/// </summary>
public sealed partial class World
{
    private GarrisonState[] _garrisons = Array.Empty<GarrisonState>();
    public IReadOnlyList<GarrisonState> Garrisons => _garrisons;

    private void InitGarrisons()
    {
        var g = Data.Garrison;
        _garrisons = new GarrisonState[Terrain.TownBuildings.Count];
        for (int i = 0; i < _garrisons.Length; i++)
            _garrisons[i] = new GarrisonState { Index = i, Capacity = g.CapacityOf(Terrain.TownBuildings[i]) };
    }

    /// <summary>The town building covering a map position, or -1.</summary>
    public int TownBuildingAt(Vec2 p)
    {
        var list = Terrain.TownBuildings;
        for (int i = 0; i < list.Count; i++)
        {
            var b = list[i];
            if (p.X >= b.X && p.X < b.X + b.W && p.Y >= b.Y && p.Y < b.Y + b.H) return i;
        }
        return -1;
    }

    public bool CanGarrison(Entity u) =>
        Data.Garrison.Enabled && u != null && u.Alive && !u.IsBuilding && u.Def.Category == "Infantry" && u.Def.WeaponDef != null;

    /// <summary>Can this team move (more) soldiers into building i?</summary>
    public bool HasRoomFor(int team, int i) =>
        i >= 0 && i < _garrisons.Length && (_garrisons[i].Team == 0 || _garrisons[i].Team == team) && !_garrisons[i].IsFull;

    /// <summary>Distance from a point to building i's walls (0 inside).</summary>
    private float DistanceToTownBuilding(Vec2 p, int i)
    {
        var b = Terrain.TownBuildings[i];
        float dx = MathF.Max(0, MathF.Max(b.X - p.X, p.X - (b.X + b.W)));
        float dy = MathF.Max(0, MathF.Max(b.Y - p.Y, p.Y - (b.Y + b.H)));
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The walkable point just outside building i that is closest to <paramref name="from"/>.</summary>
    private Vec2 DoorOf(int i, Vec2 from)
    {
        var b = Terrain.TownBuildings[i];
        var inside = new Vec2(SimMath.Clamp(from.X, b.X + 0.5f, b.X + b.W - 0.5f), SimMath.Clamp(from.Y, b.Y + 0.5f, b.Y + b.H - 0.5f));
        return LandGrid.NearestFreePoint(inside);
    }

    /// <summary>Window k of building i: spread around the walls so shots come from all sides.</summary>
    private Vec2 WindowOf(int i, int k, int capacity)
    {
        var b = Terrain.TownBuildings[i];
        float per = 2f * (b.W + b.H);
        float d = per * (k + 0.5f) / Math.Max(1, capacity);
        const float inset = 0.35f;
        if (d < b.W) return new Vec2(b.X + d, b.Y + inset);
        d -= b.W;
        if (d < b.H) return new Vec2(b.X + b.W - inset, b.Y + d);
        d -= b.H;
        if (d < b.W) return new Vec2(b.X + b.W - d, b.Y + b.H - inset);
        d -= b.W;
        return new Vec2(b.X + inset, b.Y + b.H - d);
    }

    private void OrderGarrison(int team, int[] ids, int building)
    {
        if (building < 0 || building >= _garrisons.Length) return;
        var units = OwnUnits(team, ids).Where(CanGarrison).ToList();
        foreach (var u in units)
        {
            if (u.GarrisonIndex == building) continue;
            if (u.InGarrison) ExitGarrison(u);
            ClearStandingOrders(u);
        }
        var walkers = units.Where(u => !u.InGarrison).ToList();
        if (walkers.Count == 0) return;
        var door = DoorOf(building, walkers[0].Pos);
        AssignFormation(walkers, door, false);
        foreach (var u in walkers) u.GarrisonTarget = building;
    }

    private void Evacuate(int team, int building)
    {
        if (building < 0 || building >= _garrisons.Length || _garrisons[building].Team != team) return;
        foreach (var id in _garrisons[building].Occupants.ToList())
            if (Get(id) is { } u) ExitGarrison(u);
    }

    /// <summary>Puts a garrisoned unit back on the street next to its building.</summary>
    private void ExitGarrison(Entity u)
    {
        if (!u.InGarrison) return;
        var g = _garrisons[u.GarrisonIndex];
        g.Occupants.Remove(u.Id);
        if (g.Occupants.Count == 0) g.Team = 0;
        var at = DoorOf(u.GarrisonIndex, u.Pos);
        u.GarrisonIndex = -1;
        u.GarrisonTarget = -1;
        u.Pos = u.PrevPos = at;
        u.TargetId = -1;
        Halt(u);
    }

    /// <summary>Units that reached their building's walls go inside (or give up if it filled up).</summary>
    private void UpdateGarrisons()
    {
        if (_garrisons.Length == 0) return;
        float reach = Data.Garrison.EnterDistance;
        foreach (var u in _entities)
        {
            if (u.GarrisonTarget < 0 || u.InGarrison || !u.Alive) continue;
            int i = u.GarrisonTarget;
            if (!HasRoomFor(u.Team, i)) { u.GarrisonTarget = -1; continue; }
            if (DistanceToTownBuilding(u.Pos, i) > reach + u.Def.Radius)
            {
                // Walked off (new order) or stopped short: keep trying only while heading there.
                if (u.Order == OrderType.Idle) u.GarrisonTarget = -1;
                continue;
            }
            var g = _garrisons[i];
            g.Team = u.Team;
            g.Occupants.Add(u.Id);
            u.GarrisonIndex = i;
            u.GarrisonTarget = -1;
            u.Order = OrderType.Idle;
            u.IsMoving = false;
            u.Field = null;
            u.Waypoints.Clear();
            int k = g.Occupants.Count - 1;
            u.Pos = u.PrevPos = WindowOf(i, k, g.Capacity);
            var b = Terrain.TownBuildings[i];
            u.Heading = u.TurretHeading = (u.Pos - new Vec2(b.X + b.W / 2f, b.Y + b.H / 2f)).Angle;
        }
    }

    /// <summary>Removes the dead from their buildings.</summary>
    private void ForgetGarrison(Entity e)
    {
        if (!e.InGarrison) return;
        var g = _garrisons[e.GarrisonIndex];
        g.Occupants.Remove(e.Id);
        if (g.Occupants.Count == 0) g.Team = 0;
    }

    /// <summary>Weapon range, longer from a building's upper floors.</summary>
    private float RangeOf(Entity e, WeaponDef w)
    {
        float r = w.Range + (e.InGarrison ? Data.Garrison.RangeBonus : 0f);
        var b = Data.Battlefield;
        if (b.Enabled && e.Domain == Domain.Land)
        {
            // High ground: see and shoot further from hills, plateaus and mesas.
            float above = Terrain.HeightAt(e.Pos) - b.HighGroundFrom;
            if (above > 0f) r += MathF.Min(b.MaxRangeBonus, above * b.RangePerHeight);
        }
        return r;
    }

    /// <summary>Can this shooter see and engage this target? Submerged submarines need sonar.</summary>
    private bool CanEngage(Entity shooter, WeaponDef w, Entity target)
    {
        if (!w.CanHit(target)) return false;
        if (target.Def.Submarine && target.Team != shooter.Team && Tick > target.RevealedUntil && !w.AntiSub) return false;
        return true;
    }
}
