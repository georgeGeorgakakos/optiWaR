using System;
using System.Collections.Generic;

namespace Rts.Sim;

public enum OrderType
{
    Idle,
    Move,
    AttackMove,
    Attack,
    Harvest,
    /// <summary>Shelling a point on the ground (force fire).</summary>
    ForceFire,
}

/// <summary>How a unit behaves when it has no orders.</summary>
public enum Stance
{
    /// <summary>Default: chase enemies a short way, then return to its post.</summary>
    Guard,
    /// <summary>Chase enemies as far as it takes.</summary>
    Aggressive,
    /// <summary>Never move on its own; only shoot what is already in range.</summary>
    HoldGround,
    /// <summary>Never shoot unless ordered (ambushes, sneaking past).</summary>
    HoldFire,
}

public enum HarvestState
{
    None,
    ToField,
    Gathering,
    ToRefinery,
    Unloading,
}

/// <summary>A unit or a building. Plain data: all behaviour lives in World.</summary>
public sealed class Entity
{
    public int Id { get; internal set; }
    public int Team { get; internal set; }
    public EntityDef Def { get; internal set; }
    public bool IsBuilding => Def.IsBuilding;
    public Domain Domain => Def.DomainKind;

    // Current state and the state at the start of the last tick (presentation interpolates between them).
    public Vec2 Pos { get; internal set; }
    public Vec2 PrevPos { get; internal set; }
    public float Heading { get; internal set; }
    public float PrevHeading { get; internal set; }
    public float TurretHeading { get; internal set; }
    public float PrevTurretHeading { get; internal set; }

    public float Hp { get; internal set; }
    public bool Alive => Hp > 0f;
    public float HpFraction => Def.MaxHp > 0 ? Hp / Def.MaxHp : 0f;
    public int SpawnTick { get; internal set; }
    /// <summary>Submarines: visible to the enemy until this tick (set when they fire).</summary>
    public int RevealedUntil { get; internal set; } = -1;
    /// <summary>Shots fired in the current burst (weapons that overheat).</summary>
    public int BurstShots { get; internal set; }

    // ---- Orders (units)
    public OrderType Order { get; internal set; } = OrderType.Idle;
    public Vec2 MoveSlot { get; internal set; }
    internal FlowField Field;
    internal float BestDist;
    internal int StuckTicks;
    internal int IdleTicks;
    internal Vec2 LoiterCentre;
    public bool IsMoving { get; internal set; }

    // ---- Stance, guard and waypoints
    public Stance Stance { get; internal set; } = Stance.Guard;
    /// <summary>Where a guarding unit returns to after a chase.</summary>
    public Vec2 Post { get; internal set; }
    internal bool HasPost;
    /// <summary>Friendly unit/building this one escorts (-1 = none).</summary>
    public int EscortId { get; internal set; } = -1;
    /// <summary>Chase radius around the post for an explicit Guard order (0 = default leash).</summary>
    internal float GuardRadius;
    /// <summary>Queued waypoints (Shift+click): destination slot and whether it's an attack-move.</summary>
    public readonly List<(Vec2 Slot, bool AttackMove)> Waypoints = new();
    /// <summary>Force fire: target may be friendly.</summary>
    internal bool ForceAttack;
    public Vec2 ForcePoint { get; internal set; }
    internal int LastAttackerId = -1;
    internal int LastHitTick = -1000;
    internal int LastAttackedEvent = -1000;

    // ---- Combat
    public int TargetId { get; internal set; } = -1;
    internal float Cooldown;

    // ---- Garrison
    /// <summary>Town building this unit is inside (-1 = outside).</summary>
    public int GarrisonIndex { get; internal set; } = -1;
    public bool InGarrison => GarrisonIndex >= 0;
    /// <summary>Town building this unit is walking to, to go inside (-1 = none).</summary>
    public int GarrisonTarget { get; internal set; } = -1;

    // ---- Veterancy
    /// <summary>Experience from kills (value of enemies destroyed).</summary>
    public float Xp { get; internal set; }
    /// <summary>0 Rookie, 1 Veteran, 2 Elite, 3 Heroic.</summary>
    public int Rank { get; internal set; }

    // ---- Harvesting
    public HarvestState HarvestState { get; internal set; }
    public float Cargo { get; internal set; }
    public int FieldIndex { get; internal set; } = -1;
    public int RefineryId { get; internal set; }

    // ---- Buildings
    public int CellX { get; internal set; }
    public int CellY { get; internal set; }
    public readonly List<string> Queue = new();
    /// <summary>Build progress (seconds) of each queued item; the first ProductionLines items advance together.</summary>
    public readonly List<float> QueueProgress = new();
    public float Progress => QueueProgress.Count > 0 ? QueueProgress[0] : 0f;
    public bool HasRally { get; internal set; }
    public Vec2 Rally { get; internal set; }
    /// <summary>Shipyards: the water point where new ships appear.</summary>
    public Vec2 Dock { get; internal set; }
    public int WellIndex { get; internal set; } = -1;

    /// <summary>Production progress of the unit at the front of the queue, 0..1.</summary>
    public float QueueFraction(GameData data) => ItemFraction(data, 0);

    /// <summary>Production progress of queue item i, 0..1.</summary>
    public float ItemFraction(GameData data, int i) =>
        i < 0 || i >= Queue.Count || i >= QueueProgress.Count ? 0f
            : SimMath.Clamp(QueueProgress[i] / MathF.Max(0.01f, data.Entity(Queue[i]).BuildTime), 0f, 1f);

    public override string ToString() => $"#{Id} {Def.Id} t{Team} {Pos} hp={Hp:0}";
}

/// <summary>Per-player economy, structure production and statistics.</summary>
public sealed class PlayerState
{
    public int Team { get; internal set; }
    public FactionDef Faction { get; internal set; }
    public float Oil { get; internal set; }
    /// <summary>Difficulty handicap/bonus on everything this player earns (1 = normal).</summary>
    public float IncomeMultiplier { get; set; } = 1f;
    public int PowerProduced { get; internal set; }
    public int PowerUsed { get; internal set; }
    public bool LowPower => PowerUsed > PowerProduced;

    /// <summary>Structure being built at the HQ (one at a time, then placed on the map).</summary>
    public string StructureInProgress { get; internal set; }
    public float StructureProgress { get; internal set; }
    public string StructureReady { get; internal set; }
    public bool Defeated { get; internal set; }

    // Statistics
    public int UnitsBuilt { get; internal set; }
    public int BuildingsBuilt { get; internal set; }
    public int UnitsLost { get; internal set; }
    public int BuildingsLost { get; internal set; }
    public int EnemyUnitsDestroyed { get; internal set; }
    public int EnemyBuildingsDestroyed { get; internal set; }
    public float OilEarned { get; internal set; }

    // Rolling income over the last minute (one bucket per second).
    internal readonly float[] IncomeBuckets = new float[60];
    public float IncomePerMinute
    {
        get
        {
            float s = 0;
            foreach (var b in IncomeBuckets) s += b;
            return s;
        }
    }

    public float StructureFraction(GameData data) =>
        StructureInProgress == null ? 0f
            : SimMath.Clamp(StructureProgress / MathFMax(0.01f, data.Entity(StructureInProgress).BuildTime), 0f, 1f);

    private static float MathFMax(float a, float b) => a > b ? a : b;
}
