using System;

namespace Rts.Sim;

/// <summary>Ground and sea movement on flow fields, aircraft flight, and collision resolution.</summary>
public sealed partial class World
{
    private void UpdateMovement()
    {
        foreach (var u in _entities)
        {
            if (!u.Alive || u.IsBuilding || u.InGarrison) continue;
            if (u.Domain == Domain.Air)
            {
                UpdateAircraft(u);
                continue;
            }

            Vec2 desired = Vec2.Zero;
            float speedFactor = 1f;

            switch (u.Order)
            {
                case OrderType.Move:
                case OrderType.AttackMove:
                {
                    if (u.Order == OrderType.AttackMove && TargetInRange(u)) break; // engage, hold position

                    Vec2 toSlot = u.MoveSlot - u.Pos;
                    float dist = toSlot.Length;
                    if (dist < 0.2f)
                    {
                        Arrive(u);
                        break;
                    }
                    if (dist < u.BestDist - 0.05f) { u.BestDist = dist; u.StuckTicks = 0; }
                    else u.StuckTicks++;
                    // Blocked by friends already parked near our slot, or jammed: call it arrived.
                    if ((u.StuckTicks > 30 && dist < 3f) || u.StuckTicks > 160)
                    {
                        Arrive(u);
                        break;
                    }
                    desired = SteerTo(u, u.MoveSlot, dist);
                    speedFactor = SimMath.Clamp(dist / 1.5f, 0.3f, 1f);
                    break;
                }
                case OrderType.Attack:
                {
                    var t = Get(u.TargetId);
                    if (t != null && EdgeDistance(u, t) > u.Def.WeaponDef.Range * 0.92f)
                    {
                        var grid = GridFor(u);
                        var (cx, cy) = grid.NearestFree(grid.CellOf(t.Pos).x, grid.CellOf(t.Pos).y);
                        if (u.Field != null && (u.Field.TargetX != cx || u.Field.TargetY != cy)) u.Field = null;
                        desired = SteerTo(u, t.Pos, Vec2.Distance(u.Pos, t.Pos));
                    }
                    break;
                }
                case OrderType.ForceFire:
                {
                    float range = u.Def.WeaponDef?.Range ?? 0f;
                    float dist = Vec2.Distance(u.Pos, u.ForcePoint);
                    if (dist > range * 0.92f) desired = ChaseTo(u, u.ForcePoint);
                    break;
                }
                case OrderType.Idle:
                {
                    if (u.Def.IsHarvester || u.Def.Speed <= 0f) break;
                    desired = IdleBehaviour(u, ref speedFactor);
                    break;
                }
                case OrderType.Harvest:
                {
                    if (u.HarvestState is HarvestState.ToField or HarvestState.ToRefinery)
                    {
                        float dist = Vec2.Distance(u.Pos, u.MoveSlot);
                        if (dist < u.BestDist - 0.05f) { u.BestDist = dist; u.StuckTicks = 0; }
                        else u.StuckTicks++;
                        if (dist > 0.3f)
                        {
                            desired = SteerTo(u, u.MoveSlot, dist);
                            speedFactor = SimMath.Clamp(dist / 1.5f, 0.3f, 1f);
                        }
                    }
                    break;
                }
            }

            if (desired.LengthSq > 0.5f)
            {
                u.Heading = SimMath.RotateTowards(u.Heading, desired.Angle, u.Def.TurnRate * Dt);
                float align = Vec2.Dot(Vec2.FromAngle(u.Heading), desired);
                float throttle = u.Def.Category switch
                {
                    "Infantry" => align > 0.3f ? 1f : 0f,
                    "Ship" => SimMath.Clamp((align + 0.3f) / 1.1f, 0.25f, 1f), // ships can't turn on the spot
                    _ => SimMath.Clamp((align - 0.5f) / 0.5f, 0f, 1f),        // vehicles pivot, then drive
                };
                float speed = u.Def.Speed * speedFactor * throttle;
                if (u.Domain == Domain.Land && Data.Battlefield.Enabled) speed *= Terrain.SpeedAt(u.Pos, u.Def.Category == "Infantry");
                u.Pos += Vec2.FromAngle(u.Heading) * (speed * Dt);
                u.IsMoving = true;
            }
            else
            {
                u.IsMoving = false;
            }
        }
    }

    /// <summary>
    /// Direction to steer towards a point: straight line when it's close and clear,
    /// otherwise follow the (shared, cached) flow field.
    /// </summary>
    private Vec2 SteerTo(Entity u, Vec2 target, float dist)
    {
        var grid = GridFor(u);
        float r = u.Def.Radius;
        if (dist < 1e-3f) return Vec2.Zero;
        if (dist < 14f && grid.HasLineOfSight(u.Pos, target, r)) return (target - u.Pos) / dist;

        if (u.Field == null || u.Field.IsStale)
        {
            var (cx, cy) = u.Field != null
                ? (u.Field.TargetX, u.Field.TargetY)
                : grid.NearestFree(grid.CellOf(target).x, grid.CellOf(target).y);
            u.Field = FieldsFor(u).Get(cx, cy);
        }
        var dir = u.Field.DirectionAt(u.Pos, r);
        return dir.LengthSq < 0.5f ? (target - u.Pos) / dist : dir;
    }

    /// <summary>Steer towards a moving goal, rebuilding the flow field when the goal changes cell.</summary>
    private Vec2 ChaseTo(Entity u, Vec2 goal)
    {
        var grid = GridFor(u);
        var cell = grid.CellOf(goal);
        var (cx, cy) = grid.NearestFree(cell.x, cell.y);
        if (u.Field != null && (u.Field.TargetX != cx || u.Field.TargetY != cy)) u.Field = null;
        return SteerTo(u, goal, Vec2.Distance(u.Pos, goal));
    }

    /// <summary>
    /// What a unit with no orders does, by stance: Guard chases a short way and returns to its post,
    /// Aggressive chases as far as it takes, Hold Ground and Hold Fire never move. Escorts follow their ward.
    /// </summary>
    private Vec2 IdleBehaviour(Entity u, ref float speedFactor)
    {
        if (!u.HasPost) { u.Post = u.Pos; u.HasPost = true; }
        if (u.EscortId >= 0)
        {
            var ward = Get(u.EscortId);
            if (ward == null || ward.Team != u.Team) u.EscortId = -1;
            else u.Post = ward.Pos;
        }

        var w = u.Def.WeaponDef;
        var t = Get(u.TargetId);
        bool chases = u.Stance is Stance.Guard or Stance.Aggressive;
        float leash = u.GuardRadius > 0f ? u.GuardRadius : GuardLeash;

        if (t != null && chases && w != null && t.Team != u.Team)
        {
            if (EdgeDistance(u, t) <= w.Range * 0.92f) return Vec2.Zero; // in range: stand and shoot
            if (u.Stance == Stance.Guard || u.EscortId >= 0)
            {
                // Don't get lured away: give up once the enemy is beyond the leash.
                if (Vec2.Distance(t.Pos, u.Post) > leash + w.Range) { u.TargetId = -1; return Vec2.Zero; }
            }
            u.StuckTicks = 0;
            u.BestDist = float.MaxValue;
            return ChaseTo(u, t.Pos);
        }

        if (u.Stance == Stance.Aggressive && u.EscortId < 0)
        {
            u.Post = u.Pos; // fought its way here: this is the new post
            return Vec2.Zero;
        }
        if (u.Stance is Stance.HoldGround or Stance.HoldFire && u.EscortId < 0) return Vec2.Zero;

        // Walk back to the post (or keep up with the escorted unit).
        float home = Vec2.Distance(u.Pos, u.Post);
        float tolerance = u.EscortId >= 0 ? 2.5f + u.Def.Radius : MathF.Max(1.0f, u.Def.Radius * 1.5f);
        if (home <= tolerance) { u.BestDist = float.MaxValue; u.StuckTicks = 0; return Vec2.Zero; }
        if (home < u.BestDist - 0.05f) { u.BestDist = home; u.StuckTicks = 0; }
        else if (++u.StuckTicks > 60 && u.EscortId < 0)
        {
            // Someone else is parked on our spot: this will do.
            u.Post = u.Pos;
            u.StuckTicks = 0;
            u.BestDist = float.MaxValue;
            return Vec2.Zero;
        }
        speedFactor = SimMath.Clamp(home / 1.5f, 0.3f, 1f);
        return ChaseTo(u, u.Post);
    }

    private bool TargetInRange(Entity u)
    {
        var t = Get(u.TargetId);
        return t != null && u.Def.WeaponDef != null && EdgeDistance(u, t) <= u.Def.WeaponDef.Range;
    }

    /// <summary>
    /// Fixed-wing aircraft never stop: they fly to their destination, circle there,
    /// and make attack runs at targets (overshooting and turning back, like strafing passes).
    /// </summary>
    /// <summary>
    /// Helicopters fly straight to where they're sent and hover there; when attacking they
    /// close to firing range and hold position, turning to face the target.
    /// </summary>
    private void UpdateHelicopter(Entity u, Entity target)
    {
        Vec2 goal;
        float stopAt;
        if (target != null)
        {
            goal = target.Pos;
            stopAt = (u.Def.WeaponDef?.Range ?? 4f) * 0.8f;
        }
        else if (u.Order is OrderType.Move or OrderType.AttackMove)
        {
            goal = u.MoveSlot;
            stopAt = 0.4f;
        }
        else
        {
            if (u.Order == OrderType.Attack) u.Order = OrderType.Idle;
            u.IsMoving = false;
            return;
        }

        Vec2 to = goal - u.Pos;
        float dist = to.Length;
        if (dist > 0.01f)
            u.Heading = SimMath.RotateTowards(u.Heading, to.Angle, u.Def.TurnRate * Dt);
        if (dist > stopAt + 0.05f)
        {
            // Slow down while still turning, like a real helicopter.
            float align = MathF.Max(0f, MathF.Cos(SimMath.AngleDiff(u.Heading, to.Angle)));
            float step = MathF.Min(dist - stopAt, u.Def.Speed * Dt * (0.3f + 0.7f * align));
            u.Pos += Vec2.FromAngle(u.Heading) * step;
            u.IsMoving = true;
        }
        else
        {
            u.IsMoving = false;
            if (target == null && u.Order != OrderType.Idle)
            {
                if (u.Waypoints.Count > 0) Arrive(u);
                else
                {
                    u.Order = OrderType.Idle;
                    u.LoiterCentre = u.Pos;
                }
            }
        }
        u.Pos = new Vec2(SimMath.Clamp(u.Pos.X, 0.5f, Map.Width - 0.5f), SimMath.Clamp(u.Pos.Y, 0.5f, Map.Height - 0.5f));
        u.TurretHeading = u.Heading;
    }

    private void UpdateAircraft(Entity u)
    {
        var t = Get(u.TargetId);
        bool engaging = t != null && (u.Order == OrderType.Attack || u.Order == OrderType.AttackMove || u.Order == OrderType.Idle);
        Vec2 desired;

        if (u.Def.Hover)
        {
            UpdateHelicopter(u, engaging ? t : null);
            return;
        }

        if (engaging)
        {
            desired = (t.Pos - u.Pos).Normalized();
        }
        else if (u.Order is OrderType.Move or OrderType.AttackMove)
        {
            Vec2 to = u.MoveSlot - u.Pos;
            if (to.Length < 3f)
            {
                if (u.Waypoints.Count > 0) Arrive(u);
                else
                {
                    u.Order = OrderType.Idle;
                    u.LoiterCentre = u.MoveSlot;
                }
            }
            desired = to.Normalized();
        }
        else
        {
            if (u.Order == OrderType.Attack) u.Order = OrderType.Idle;
            Vec2 d = u.Pos - u.LoiterCentre;
            float dist = d.Length;
            Vec2 tangent = dist > 0.1f ? d.Perp / dist : Vec2.FromAngle(u.Heading);
            Vec2 radial = dist > 0.1f ? -d / dist * ((dist - 6f) / 6f) : Vec2.Zero;
            desired = (tangent + radial).Normalized();
        }

        // Stay over the battlefield.
        const float margin = 3f;
        if (u.Pos.X < margin || u.Pos.Y < margin || u.Pos.X > Map.Width - margin || u.Pos.Y > Map.Height - margin)
            desired = (new Vec2(Map.Width / 2f, Map.Height / 2f) - u.Pos).Normalized();

        if (desired.LengthSq > 0.5f)
            u.Heading = SimMath.RotateTowards(u.Heading, desired.Angle, u.Def.TurnRate * Dt);
        u.Pos += Vec2.FromAngle(u.Heading) * (u.Def.Speed * Dt);
        u.Pos = new Vec2(SimMath.Clamp(u.Pos.X, 0.5f, Map.Width - 0.5f), SimMath.Clamp(u.Pos.Y, 0.5f, Map.Height - 0.5f));
        u.TurretHeading = u.Heading;
        u.IsMoving = true;
    }

    // ------------------------------------------------------------ collisions

    private void ResolveCollisions()
    {
        _hash.Rebuild(_entities);
        for (int iter = 0; iter < 2; iter++)
        {
            foreach (var a in _entities)
            {
                if (!a.Alive || a.IsBuilding || a.InGarrison) continue;
                _hash.Query(a.Pos, a.Def.Radius + _maxRadius + 0.1f, _scratch);
                foreach (var b in _scratch)
                {
                    if (b.Id <= a.Id || b.IsBuilding || b.InGarrison || b.Domain != a.Domain) continue;
                    Vec2 d = b.Pos - a.Pos;
                    float dist = d.Length;
                    float min = a.Def.Radius + b.Def.Radius + 0.05f;
                    if (dist >= min) continue;
                    Vec2 n = dist > 1e-4f ? d / dist : Vec2.FromAngle(a.Id * 1.7f);
                    float overlap = min - dist;
                    if (a.Domain == Domain.Air) overlap *= 0.15f; // aircraft only gently separate
                    // Heavier units shove lighter ones; parked units yield to moving ones.
                    float ma = a.Def.Radius * a.Def.Radius * (a.IsMoving ? 1f : 0.6f);
                    float mb = b.Def.Radius * b.Def.Radius * (b.IsMoving ? 1f : 0.6f);
                    float shareA = mb / (ma + mb);
                    a.Pos -= n * (overlap * shareA);
                    b.Pos += n * (overlap * (1f - shareA));
                }
            }
            foreach (var u in _entities)
                if (u.Alive && !u.IsBuilding && !u.InGarrison && u.Domain != Domain.Air) PushOutOfWalls(u, GridFor(u));
        }
    }

    private void PushOutOfWalls(Entity u, NavGrid grid)
    {
        float r = u.Def.Radius;
        Vec2 p = new(SimMath.Clamp(u.Pos.X, r, Map.Width - r), SimMath.Clamp(u.Pos.Y, r, Map.Height - r));
        int x0 = (int)MathF.Floor(p.X - r), x1 = (int)MathF.Floor(p.X + r);
        int y0 = (int)MathF.Floor(p.Y - r), y1 = (int)MathF.Floor(p.Y + r);
        for (int cy = y0; cy <= y1; cy++)
        for (int cx = x0; cx <= x1; cx++)
        {
            if (!grid.IsBlocked(cx, cy)) continue;
            var q = new Vec2(SimMath.Clamp(p.X, cx, cx + 1), SimMath.Clamp(p.Y, cy, cy + 1));
            Vec2 d = p - q;
            float dist = d.Length;
            if (dist >= r) continue;
            if (dist > 1e-4f) p = q + d / dist * r;
            else p += (p - NavGrid.CellCenter(cx, cy)).Normalized() * r;
        }
        // Still inside something (e.g. a building placed on top of us)? Jump to the nearest free cell.
        if (!grid.IsWalkable(p)) p = grid.NearestFreePoint(p);
        u.Pos = p;
    }
}
