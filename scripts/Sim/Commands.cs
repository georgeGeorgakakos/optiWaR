namespace Rts.Sim;

/// <summary>
/// Player commands — the only way anyone (human or AI) changes the game. In lockstep
/// multiplayer these are what gets sent over the network. They reference entities by id.
/// </summary>
public abstract record Command(int Team);

/// <summary>Move (or attack-move). Queue = add a waypoint after the current orders (Shift+click).</summary>
public sealed record MoveCommand(int Team, int[] UnitIds, Vec2 Target, bool AttackMove = false, bool Queue = false) : Command(Team);

/// <summary>Attack a target. Force = force fire (Ctrl+click): may target your own units and buildings.</summary>
public sealed record AttackCommand(int Team, int[] UnitIds, int TargetId, bool Force = false) : Command(Team);

/// <summary>Force fire on a patch of ground (Ctrl+click on the map): artillery shelling a chokepoint.</summary>
public sealed record ForceFireCommand(int Team, int[] UnitIds, Vec2 Point) : Command(Team);

/// <summary>Guard an area (TargetId -1) or escort a friendly unit/building (G+click).</summary>
public sealed record GuardCommand(int Team, int[] UnitIds, Vec2 Point, int TargetId = -1) : Command(Team);

/// <summary>Spread out at once, to dodge bombs and artillery (X).</summary>
public sealed record ScatterCommand(int Team, int[] UnitIds) : Command(Team);

/// <summary>Set how units behave on their own: Aggressive, Guard, Hold Ground or Hold Fire.</summary>
public sealed record StanceCommand(int Team, int[] UnitIds, Stance Stance) : Command(Team);

public sealed record StopCommand(int Team, int[] UnitIds) : Command(Team);

/// <summary>Send infantry into a town building (index into Terrain.TownBuildings).</summary>
public sealed record GarrisonCommand(int Team, int[] UnitIds, int Building) : Command(Team);

/// <summary>Everyone out of a town building.</summary>
public sealed record EvacuateCommand(int Team, int Building) : Command(Team);

public sealed record HarvestCommand(int Team, int[] UnitIds, int FieldIndex) : Command(Team);

/// <summary>Queue a unit at a producer (ProducerId 0 = pick the least busy one), or start a structure.</summary>
public sealed record ProduceCommand(int Team, int ProducerId, string DefId) : Command(Team);

public sealed record CancelProduceCommand(int Team, int ProducerId, string DefId) : Command(Team);

public sealed record PlaceBuildingCommand(int Team, string DefId, int CellX, int CellY) : Command(Team);

public sealed record RallyCommand(int Team, int[] BuildingIds, Vec2 Point) : Command(Team);

public enum SimEventType
{
    Shot,
    Death,
    UnitReady,
    StructureReady,
    BuildingPlaced,
    PlayerDefeated,
    InsufficientFunds,
    /// <summary>A unit earned a rank (Text = rank number).</summary>
    Promoted,
    /// <summary>Something was hit by the enemy; sent at most once every few seconds per entity.</summary>
    Attacked,
}

/// <summary>Things the presentation should show or play a sound for.</summary>
public readonly record struct SimEvent(
    SimEventType Type,
    int Team,
    int EntityId,
    int OtherId,
    Vec2 From,
    Vec2 To,
    string Text);
