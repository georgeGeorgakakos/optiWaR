using System;
using System.Collections.Generic;

namespace Rts.Sim;

/// <summary>Target acquisition, firing, damage, death and defeat.</summary>
public sealed partial class World
{
    private void UpdateTargets()
    {
        foreach (var e in _entities)
        {
            if (!e.Alive || e.Def.WeaponDef == null) continue;
            var w = e.Def.WeaponDef;

            if (e.Order == OrderType.Attack)
            {
                var forced = Get(e.TargetId);
                if (forced == null) Halt(e);
                continue;
            }
            if (e.Order == OrderType.ForceFire) { e.TargetId = -1; continue; }

            // Hold Fire: only explicit attack orders (and attack-moves) open fire.
            if (!e.IsBuilding && e.Stance == Stance.HoldFire && e.Order is OrderType.Idle or OrderType.Move)
            {
                e.TargetId = -1;
                continue;
            }

            // Aircraft hunt a little beyond weapon range; everyone else fights what's in range.
            // Idle ground units on Guard or Aggressive also spot enemies a little further out and go after them.
            float search = e.Domain == Domain.Air && !e.IsBuilding ? w.Range * 1.8f : RangeOf(e, w);
            if (!e.IsBuilding && !e.InGarrison && e.Domain != Domain.Air && e.Order == OrderType.Idle && !e.Def.IsHarvester && e.Def.Speed > 0f)
                search += e.Stance switch
                {
                    Stance.Aggressive => 9f,
                    Stance.Guard => e.GuardRadius > 0f ? 6f : 4f,
                    _ => 0f,
                };
            var current = Get(e.TargetId);
            bool valid = current != null && current.Team != e.Team && CanEngage(e, w, current) && EdgeDistance(e, current) <= search * 1.1f;
            // Retaliation: keep answering whoever shot us recently, even from beyond our usual search.
            if (!valid && current != null && current.Id == e.LastAttackerId && current.Team != e.Team && CanEngage(e, w, current)
                && Tick - e.LastHitTick < 8 * TicksPerSecond && e.Order == OrderType.Idle && e.Stance is Stance.Guard or Stance.Aggressive)
                valid = true;
            bool rescan = (Tick + e.Id) % 10 == 0;
            if (valid && !rescan) continue;
            e.TargetId = FindTarget(e, search)?.Id ?? -1;
        }
    }

    private Entity FindTarget(Entity e, float search)
    {
        var w = e.Def.WeaponDef;
        _hash.Query(e.Pos, search + _maxRadius, _scratch);
        Entity best = null;
        float bestScore = float.MaxValue;
        foreach (var o in _scratch)
        {
            if (o.Team == e.Team || !CanEngage(e, w, o)) continue;
            float d = EdgeDistance(e, o);
            if (d > search) continue;
            // Prefer things that shoot back over buildings and harvesters.
            float score = d + (o.IsBuilding ? 4f : 0f) + (o.Def.WeaponDef == null ? 2f : 0f);
            if (score < bestScore)
            {
                bestScore = score;
                best = o;
            }
        }
        return best;
    }

    /// <summary>Distance from a's centre to b's edge (b's footprint for buildings).</summary>
    public static float EdgeDistance(Entity a, Entity b)
    {
        if (b.IsBuilding)
        {
            float dx = MathF.Max(0, MathF.Max(b.CellX - a.Pos.X, a.Pos.X - (b.CellX + b.Def.FootW)));
            float dy = MathF.Max(0, MathF.Max(b.CellY - a.Pos.Y, a.Pos.Y - (b.CellY + b.Def.FootH)));
            return MathF.Sqrt(dx * dx + dy * dy);
        }
        return Vec2.Distance(a.Pos, b.Pos) - b.Def.Radius;
    }

    private void UpdateCombat()
    {
        foreach (var e in _entities)
        {
            if (!e.Alive || e.Def.WeaponDef == null) continue;
            var w = e.Def.WeaponDef;
            e.Cooldown = MathF.Max(0f, e.Cooldown - Dt);

            var t = Get(e.TargetId);
            if (t != null && t.Team == e.Team && !(e.ForceAttack && e.Order == OrderType.Attack)) t = null;
            bool atGround = e.Order == OrderType.ForceFire;
            float aim = atGround ? (e.ForcePoint - e.Pos).Angle
                : t != null ? (t.Pos - e.Pos).Angle : (e.IsBuilding ? e.TurretHeading : e.Heading);

            if (e.Def.HasTurret)
            {
                e.TurretHeading = SimMath.RotateTowards(e.TurretHeading, aim, e.Def.TurretTurnRate * Dt);
            }
            else if (e.Domain != Domain.Air)
            {
                // Infantry turn their whole body to shoot, and only when standing still.
                if ((t != null || atGround) && !e.IsMoving) e.Heading = SimMath.RotateTowards(e.Heading, aim, e.Def.TurnRate * Dt);
                e.TurretHeading = e.Heading;
            }

            if (atGround)
            {
                if (e.Cooldown > 0f || (e.Def.Category == "Infantry" && e.IsMoving)) continue;
                if (Vec2.Distance(e.Pos, e.ForcePoint) > w.Range) continue;
                if (MathF.Abs(SimMath.AngleDiff(e.TurretHeading, aim)) > w.AimTolerance) continue;
                FireAtGround(e, w);
                continue;
            }

            if (t == null || e.Cooldown > 0f) continue;
            if (e.Def.Category == "Infantry" && e.IsMoving) continue;
            if (EdgeDistance(e, t) > RangeOf(e, w)) continue;
            if (!CanEngage(e, w, t)) continue; // the submarine dived again
            if (MathF.Abs(SimMath.AngleDiff(e.TurretHeading, aim)) > w.AimTolerance) continue;
            Fire(e, t, w);
        }
    }

    private void Fire(Entity shooter, Entity target, WeaponDef w)
    {
        _events.Add(new SimEvent(SimEventType.Shot, shooter.Team, shooter.Id, target.Id, shooter.Pos, target.Pos, w.Visual));
        Damage(shooter, target, w, w.Damage);
        shooter.Cooldown = ReloadTime(shooter, w);
        // Guns that overheat fire a burst, then pause.
        if (w.Burst > 0 && ++shooter.BurstShots >= w.Burst)
        {
            shooter.BurstShots = 0;
            shooter.Cooldown = MathF.Max(shooter.Cooldown, w.BurstRest);
        }
        // A submarine gives itself away when it fires.
        if (shooter.Def.Submarine) shooter.RevealedUntil = Tick + (int)(Data.Battlefield.SubmarineRevealSeconds * TicksPerSecond);
        if (w.Splash > 0f)
        {
            _hash.Query(target.Pos, w.Splash + _maxRadius, _scratch);
            foreach (var o in new List<Entity>(_scratch))
            {
                if (o == shooter || o == target || !o.Alive || o.Domain == Domain.Air) continue;
                float d = o.IsBuilding ? EdgeDistanceTo(target.Pos, o) : MathF.Max(0f, Vec2.Distance(target.Pos, o.Pos) - o.Def.Radius);
                if (d <= w.Splash) Damage(shooter, o, w, w.Damage * (1f - 0.5f * d / w.Splash));
            }
        }
        if (w.Suicide && shooter.Alive)
        {
            shooter.Hp = 0;
            Player(shooter.Team).UnitsLost++;
            _events.Add(new SimEvent(SimEventType.Death, shooter.Team, shooter.Id, shooter.Id, shooter.Pos, shooter.Pos, shooter.Def.Id));
        }
    }

    /// <summary>Force fire on the ground: the shot lands on the point and hurts whatever stands there.</summary>
    private void FireAtGround(Entity shooter, WeaponDef w)
    {
        shooter.Cooldown = ReloadTime(shooter, w);
        Vec2 p = shooter.ForcePoint;
        _events.Add(new SimEvent(SimEventType.Shot, shooter.Team, shooter.Id, -1, shooter.Pos, p, w.Visual));
        const float blast = 0.9f;
        _hash.Query(p, blast + _maxRadius, _scratch);
        foreach (var o in new List<Entity>(_scratch))
        {
            if (o == shooter || !o.Alive || o.Domain == Domain.Air) continue;
            float d = o.IsBuilding ? EdgeDistanceTo(p, o) : MathF.Max(0f, Vec2.Distance(p, o.Pos) - o.Def.Radius);
            if (d > blast) continue;
            Damage(shooter, o, w, w.Damage * (1f - 0.5f * d / blast));
        }
    }

    /// <summary>Firing down from high ground hits harder; infantry in cover shrug off small arms.</summary>
    private float GroundMultiplier(Entity shooter, Entity target, WeaponDef w)
    {
        var b = Data.Battlefield;
        if (!b.Enabled) return 1f;
        float m = 1f;
        if (shooter.Domain == Domain.Land && target.Domain == Domain.Land)
        {
            float diff = Terrain.HeightAt(shooter.Pos) - Terrain.HeightAt(target.Pos);
            if (diff > b.HeightDifference) m *= b.DownhillDamage;
            else if (diff < -b.HeightDifference) m *= b.UphillDamage;
        }
        if (target.Def.Category == "Infantry" && !target.InGarrison && w.DamageType is "Bullet" or "Flak" or "Rocket" && Terrain.CoverAt(target.Pos))
            m *= b.CoverDamage;
        return m;
    }

    private static float EdgeDistanceTo(Vec2 p, Entity b)
    {
        float dx = MathF.Max(0, MathF.Max(b.CellX - p.X, p.X - (b.CellX + b.Def.FootW)));
        float dy = MathF.Max(0, MathF.Max(b.CellY - p.Y, p.Y - (b.CellY + b.Def.FootH)));
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private void Damage(Entity shooter, Entity target, WeaponDef w, float amount)
    {
        if (!target.Alive) return;
        var vet = Data.Veterancy;
        float rankMul = vet.Enabled ? vet.At(vet.Damage, shooter.Rank) * vet.At(vet.DamageTaken, target.Rank) : 1f;
        // Inside a building, infantry are as hard to hurt as the building itself.
        string armor = target.InGarrison ? Data.Garrison.Armor : target.Def.Armor;
        target.Hp -= amount * rankMul * Data.Multiplier(armor, w.DamageType) * FacingMultiplier(shooter, target) * GroundMultiplier(shooter, target, w);
        if (target.Team != shooter.Team)
        {
            target.LastHitTick = Tick;
            if (Tick - target.LastAttackedEvent >= AttackedEventInterval)
            {
                target.LastAttackedEvent = Tick;
                _events.Add(new SimEvent(SimEventType.Attacked, target.Team, target.Id, shooter.Id, target.Pos, shooter.Pos, target.Def.Id));
            }
        }
        if (target.Alive)
        {
            // Being shot at: Guard/Aggressive units answer fire they can hit back at.
            if (!target.IsBuilding && target.Team != shooter.Team)
            {
                target.LastAttackerId = shooter.Id;
                var tw = target.Def.WeaponDef;
                if (target.Order == OrderType.Idle && target.TargetId < 0 && tw != null && CanEngage(target, tw, shooter)
                    && target.Stance is Stance.Guard or Stance.Aggressive && !target.Def.IsHarvester)
                    target.TargetId = shooter.Id;
            }
            return;
        }
        if (target.Team == shooter.Team)
        {
            Player(target.Team).UnitsLost += target.IsBuilding ? 0 : 1;
            _events.Add(new SimEvent(SimEventType.Death, target.Team, target.Id, shooter.Id, target.Pos, target.Pos, target.Def.Id));
            return;
        }

        var killer = Player(shooter.Team);
        var victim = Player(target.Team);
        if (target.IsBuilding)
        {
            killer.EnemyBuildingsDestroyed++;
            victim.BuildingsLost++;
        }
        else
        {
            killer.EnemyUnitsDestroyed++;
            victim.UnitsLost++;
            // Guerrillas strip the wreck: a share of its cost comes back as oil.
            if (killer.Faction.Salvage > 0f) killer.Oil += target.Def.Cost * killer.Faction.Salvage * killer.IncomeMultiplier;
        }
        _events.Add(new SimEvent(SimEventType.Death, target.Team, target.Id, shooter.Id, target.Pos, target.Pos, target.Def.Id));
        GainExperience(shooter, target);
    }

    // ------------------------------------------------------------ veterancy

    /// <summary>Minimum gap between two "under attack" events for the same entity.</summary>
    public const int AttackedEventInterval = 3 * TicksPerSecond;

    private float ReloadTime(Entity shooter, WeaponDef w) =>
        w.Cooldown * (Data.Veterancy.Enabled ? Data.Veterancy.At(Data.Veterancy.Reload, shooter.Rank) : 1f);

    /// <summary>The killer earns the value of what it destroyed and may be promoted.</summary>
    private void GainExperience(Entity killer, Entity victim)
    {
        var vet = Data.Veterancy;
        if (!vet.Enabled || !killer.Alive || killer.IsBuilding || killer.Def.WeaponDef == null) return;
        if (killer.Rank >= VeterancyDef.MaxRank) return;
        // Buildings with no cost (the HQ) are still worth a promotion's worth of glory.
        float value = victim.Def.Cost > 0 ? victim.Def.Cost : vet.MinCost * 3f;
        killer.Xp += value * vet.XpPerCost;
        int rank = killer.Rank;
        while (rank < VeterancyDef.MaxRank && killer.Xp >= vet.XpFor(killer.Def, rank + 1)) rank++;
        if (rank == killer.Rank) return;
        Promote(killer, rank);
    }

    /// <summary>Sets a unit's rank (also used by missions that start with veterans).</summary>
    public void Promote(Entity u, int rank)
    {
        rank = Math.Clamp(rank, 0, VeterancyDef.MaxRank);
        if (rank <= u.Rank) return;
        u.Rank = rank;
        _events.Add(new SimEvent(SimEventType.Promoted, u.Team, u.Id, -1, u.Pos, u.Pos, rank.ToString()));
    }

    /// <summary>Elite and Heroic units slowly repair themselves.</summary>
    private void UpdateVeterans()
    {
        var vet = Data.Veterancy;
        if (!vet.Enabled) return;
        foreach (var e in _entities)
        {
            if (e.Rank == 0 || !e.Alive || e.Hp >= e.Def.MaxHp) continue;
            float rate = vet.At(vet.Repair, e.Rank);
            if (rate <= 0f) continue;
            e.Hp = MathF.Min(e.Def.MaxHp, e.Hp + e.Def.MaxHp * rate * Dt);
        }
    }

    /// <summary>Thinner armour on the flanks and rear of vehicles and ships (optional, rules.json "armorFacing").</summary>
    private float FacingMultiplier(Entity shooter, Entity target)
    {
        var f = Data.ArmorFacing;
        if (f == null || !f.Enabled || target.IsBuilding) return 1f;
        if (target.Def.Category != "Vehicle" && target.Def.Category != "Ship") return 1f;
        var toShooter = shooter.Pos - target.Pos;
        if (toShooter.LengthSq < 1e-6f) return 1f;
        float off = MathF.Abs(SimMath.AngleDiff(target.Heading, toShooter.Angle));
        if (off > MathF.PI * 2f / 3f) return f.Rear;
        if (off > MathF.PI / 3f) return f.Side;
        return 1f;
    }

    private void RemoveDead()
    {
        for (int i = _entities.Count - 1; i >= 0; i--)
        {
            var e = _entities[i];
            if (e.Alive) continue;
            ForgetGarrison(e);
            if (e.IsBuilding)
            {
                OccupyLand(e.CellX, e.CellY, e.Def.FootW, e.Def.FootH, -1);
                if (e.WellIndex >= 0) Terrain.Wells[e.WellIndex].DerrickId = 0;
            }
            _byId.Remove(e.Id);
            _entities.RemoveAt(i);
        }
    }

    /// <summary>A player is out when they have no buildings and no armed units left.</summary>
    private void CheckDefeat()
    {
        foreach (var p in _players)
        {
            if (p.Defeated) continue;
            bool alive = false;
            foreach (var e in _entities)
            {
                if (e.Alive && e.Team == p.Team && (e.IsBuilding || e.Def.WeaponDef != null))
                {
                    alive = true;
                    break;
                }
            }
            if (alive) continue;
            p.Defeated = true;
            foreach (var e in _entities)
                if (e.Team == p.Team) e.Hp = 0; // leftover harvesters surrender
            _events.Add(new SimEvent(SimEventType.PlayerDefeated, p.Team, 0, 0, default, default, p.Faction.Name));
        }
    }
}
