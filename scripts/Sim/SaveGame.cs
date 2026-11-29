using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Rts.Sim;

/// <summary>
/// A saved game. The simulation is deterministic, so a save is just the settings the game
/// started with plus every command the human player gave (with its tick). Loading replays
/// those commands from the start, which recreates the exact same battle.
/// </summary>
public sealed class SaveGame
{
    /// <summary>4 = v0.8.0 rules (high ground, cover, terrain speed, submarines). Older files may play back differently.</summary>
    public int Version { get; set; } = 4;
    public string Name { get; set; } = "";
    public string SavedAt { get; set; } = "";
    public string Map { get; set; } = "";
    public string PlayerFaction { get; set; } = "";
    public string EnemyFaction { get; set; } = "";
    public bool Aggressive { get; set; } = true;
    public int Difficulty { get; set; } = 1;
    public float StartingOil { get; set; } = 5000;
    public string Mission { get; set; }
    public int Tick { get; set; }
    /// <summary>Replays only: "Victory" or "Defeat" for the player, and the map's display name.</summary>
    public string Result { get; set; }
    /// <summary>Conditions the battle was fought in (visual only): Day/Dusk/Night, Clear/Rain/Fog/Sandstorm.</summary>
    public string TimeOfDay { get; set; }
    public string Weather { get; set; }
    public string MapName { get; set; }
    public List<SavedCommand> Commands { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public string ToJson() => JsonSerializer.Serialize(this, Options);
    public static SaveGame FromJson(string json) => JsonSerializer.Deserialize<SaveGame>(json, Options);

    public void Record(World w)
    {
        Tick = w.Tick;
        Commands.Clear();
        foreach (var (tick, cmd) in w.CommandLog) Commands.Add(SavedCommand.From(tick, cmd));
    }

    /// <summary>Commands grouped by the tick they were given at.</summary>
    public Dictionary<int, List<Command>> ByTick()
    {
        var d = new Dictionary<int, List<Command>>();
        foreach (var c in Commands)
        {
            if (!d.TryGetValue(c.T, out var list)) d[c.T] = list = new List<Command>();
            list.Add(c.ToCommand());
        }
        return d;
    }
}

/// <summary>Flat, JSON-friendly form of any command.</summary>
public sealed class SavedCommand
{
    public int T { get; set; }
    public string K { get; set; } = "";
    public int Team { get; set; }
    public int[] Ids { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public bool B { get; set; }
    /// <summary>Second flag: queued waypoint (move) or force fire (attack).</summary>
    public bool Q { get; set; }
    public int N { get; set; }
    public string Def { get; set; }

    public static SavedCommand From(int tick, Command c) => c switch
    {
        MoveCommand m => new() { T = tick, K = "move", Team = m.Team, Ids = m.UnitIds, X = m.Target.X, Y = m.Target.Y, B = m.AttackMove, Q = m.Queue },
        AttackCommand a => new() { T = tick, K = "attack", Team = a.Team, Ids = a.UnitIds, N = a.TargetId, Q = a.Force },
        ForceFireCommand f => new() { T = tick, K = "forcefire", Team = f.Team, Ids = f.UnitIds, X = f.Point.X, Y = f.Point.Y },
        GuardCommand g => new() { T = tick, K = "guard", Team = g.Team, Ids = g.UnitIds, X = g.Point.X, Y = g.Point.Y, N = g.TargetId },
        ScatterCommand sc => new() { T = tick, K = "scatter", Team = sc.Team, Ids = sc.UnitIds },
        StanceCommand st => new() { T = tick, K = "stance", Team = st.Team, Ids = st.UnitIds, N = (int)st.Stance },
        StopCommand s => new() { T = tick, K = "stop", Team = s.Team, Ids = s.UnitIds },
        GarrisonCommand g => new() { T = tick, K = "garrison", Team = g.Team, Ids = g.UnitIds, N = g.Building },
        EvacuateCommand ev => new() { T = tick, K = "evacuate", Team = ev.Team, N = ev.Building },
        HarvestCommand h => new() { T = tick, K = "harvest", Team = h.Team, Ids = h.UnitIds, N = h.FieldIndex },
        ProduceCommand p => new() { T = tick, K = "produce", Team = p.Team, N = p.ProducerId, Def = p.DefId },
        CancelProduceCommand cp => new() { T = tick, K = "cancel", Team = cp.Team, N = cp.ProducerId, Def = cp.DefId },
        PlaceBuildingCommand pb => new() { T = tick, K = "place", Team = pb.Team, Def = pb.DefId, X = pb.CellX, Y = pb.CellY },
        RallyCommand r => new() { T = tick, K = "rally", Team = r.Team, Ids = r.BuildingIds, X = r.Point.X, Y = r.Point.Y },
        _ => throw new ArgumentException($"Unknown command {c.GetType().Name}"),
    };

    public Command ToCommand() => K switch
    {
        "move" => new MoveCommand(Team, Ids, new Vec2(X, Y), B, Q),
        "attack" => new AttackCommand(Team, Ids, N, Q),
        "forcefire" => new ForceFireCommand(Team, Ids, new Vec2(X, Y)),
        "guard" => new GuardCommand(Team, Ids, new Vec2(X, Y), N),
        "scatter" => new ScatterCommand(Team, Ids),
        "stance" => new StanceCommand(Team, Ids, (Stance)N),
        "stop" => new StopCommand(Team, Ids),
        "garrison" => new GarrisonCommand(Team, Ids, N),
        "evacuate" => new EvacuateCommand(Team, N),
        "harvest" => new HarvestCommand(Team, Ids, N),
        "produce" => new ProduceCommand(Team, N, Def),
        "cancel" => new CancelProduceCommand(Team, N, Def),
        "place" => new PlaceBuildingCommand(Team, Def, (int)X, (int)Y),
        "rally" => new RallyCommand(Team, Ids, new Vec2(X, Y)),
        _ => throw new ArgumentException($"Unknown saved command '{K}'"),
    };
}
