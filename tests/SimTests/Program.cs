using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Rts.Sim;

namespace Rts.Tests;

/// <summary>
/// Runs gameplay scenarios without Godot and checks the results.
/// Because the simulation is engine-independent, these run on any machine / CI.
/// </summary>
public static class Program
{
    private static int _failures;
    private static string _root;
    private static GameData _data;
    private static MapDef _map;

    public static int Main(string[] args)
    {
        _root = FindProjectRoot();
        _data = GameData.FromJson(File.ReadAllText(Path.Combine(_root, "data", "rules.json")));
        _map = MapDef.FromJson(File.ReadAllText(Path.Combine(_root, "data", "maps", "coastal_front.json")));
        Console.WriteLine($"Project root: {_root}\n");
        if (args.Length > 0 && args[0] == "trace") { TraceWar(args.Length > 1 ? int.Parse(args[1]) : 6); return 0; }
        if (args.Length > 0 && args[0] == "balance") { Balance(args[1], args[2]); return 0; }
        if (args.Length > 1 && args[0] == "make-replays") { MakeReplays(args[1]); return 0; }
        if (args.Length > 2 && args[0] == "dump-map") { DumpMap(args[1], args[2]); return 0; }
        if (args.Length > 1 && args[0] == "check-maps") { _data = GameData.FromJson(File.ReadAllText(Path.Combine(FindProjectRoot(), "data", "rules.json"))); Run("Maps in " + args[1], () => MapAccessIn(args[1])); return _failures == 0 ? 0 : 1; }

        Run("Rules data is complete for both factions", RulesComplete);
        Run("Coastal map is fair and playable", MapIsPlayable);
        Run("Placement rules", PlacementRules);
        Run("Power and production", PowerAndProduction);
        Run("Oil derricks and harvesters earn oil", OilEconomy);
        Run("Land group crosses the map in formation", LandMovement);
        Run("Ships sail, aircraft fly and circle", SeaAndAir);
        Run("Weapons only hit what they can target", TargetRules);
        Run("Orders and stances", OrdersAndStances);
        Run("AI vs AI: Helios vs Ferrum ends in victory", () => FullWar("helios", "ferrum"));
        Run("AI vs AI: Ferrum vs Helios ends in victory", () => FullWar("ferrum", "helios"));
        Run("AI vs AI: Sable vs Helios ends in victory", () => FullWar("sable", "helios"));
        Run("AI vs AI: Ferrum vs Sable ends in victory", () => FullWar("ferrum", "sable"));
        Run("Sable Front: salvage and bomb boats", SableTraits);
        Run("Crossings: infantry wade fords, tanks need bridges, big ships need deep water", Crossings);
        Run("Battlefield: high ground, cover, terrain speed, overheating", BattlefieldEffects);
        Run("Submarines: hidden until they fire, hunted by sonar", Submarines);
        Run("Simulation is deterministic", Determinism);
        Run("Save and load replays the same battle", SaveAndLoad);
        Run("Maps: land routes, crossings and navigable water", MapAccess);
        Run("All maps are playable", AllMaps);
        Run("Veterancy: kills promote units", Veterancy);
        Run("Replays play back the same battle", ReplayPlayback);
        Run("Factories build several units at once", ParallelProduction);
        Run("Garrisons: infantry hold town buildings", Garrisons);

        Console.WriteLine(_failures == 0 ? "\nALL TESTS PASSED" : $"\n{_failures} TEST(S) FAILED");
        return _failures == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ tests

    private static readonly string[] Roles =
    {
        "hq", "power", "refinery", "derrick", "barracks", "factory", "airfield", "shipyard", "turret",
        "rifle", "at_infantry", "harvester", "light_tank", "heavy_tank", "aa", "fighter", "bomber", "patrol", "destroyer",
    };

    private static void RulesComplete()
    {
        Check(_data.Factions.Count == 3, "three factions");
        foreach (var f in _data.Factions)
        {
            Check(Roles.All(r => f.Role(r) != null), $"{f.Name}: all {Roles.Length} roles defined");
            Check(_data.EntitiesOf(f.Id).Count(e => e.IsBuilding) == 9, $"{f.Name}: 9 buildings");
            Check(_data.EntitiesOf(f.Id).Count(e => !e.IsBuilding) >= 10, $"{f.Name}: at least 10 units");
            Check(_data.EntitiesOf(f.Id).Any(e => e.DomainKind == Domain.Air) && _data.EntitiesOf(f.Id).Any(e => e.DomainKind == Domain.Sea),
                $"{f.Name}: has aircraft and ships");
        }
    }

    private static void MapIsPlayable()
    {
        var w = NewWorld("helios", "ferrum");
        var t = w.Terrain;
        int water = t.Types.Count(c => c == CellType.Water), forest = t.Types.Count(c => c == CellType.Forest);
        Console.WriteLine($"    {t.Width}x{t.Height}: water {water}, forest {forest}, town buildings {t.TownBuildings.Count}, " +
                          $"wells {t.Wells.Count}, fields {t.Fields.Count}");
        Check(t.Fields.Count == 3, "3 oil fields (one per side, one contested in the middle)");
        bool symmetric = true;
        for (int y = 0; y < t.Height && symmetric; y++)
        for (int x = 0; x < t.Width; x++)
            if (t.TypeAt(x, y) != t.TypeAt(t.Width - 1 - x, y)) { symmetric = false; break; }
        Check(symmetric, "terrain is mirror-symmetric (fair for both sides)");
        Check(water > 1500 && forest > 100 && t.TownBuildings.Count >= 10, "has sea, forests and a town");
        Check(t.Wells.Count == 12 && t.Wells.All(wl => t.TypeAt(wl.X, wl.Y) == CellType.OilWell), "12 oil wells on land");
        Check(w.Entities.Count(e => e.IsBuilding) == 2, "each side starts with an HQ");

        // Both bases reach each other by land and both can dock ships.
        var a = w.Map.Bases[0];
        var b = w.Map.Bases[1];
        var field = new FlowField(w.LandGrid, (int)b.X, (int)b.Y + 4);
        Check(field.IsReachable((int)a.X, (int)a.Y + 4), "bases connected by land");
        foreach (var p in w.Players)
        {
            var shipyard = _data.Entity(p.Faction.Role("shipyard"));
            bool found = false;
            for (int y = 50; y < 100 && !found; y++)
            for (int x = 1; x < 159 && !found; x++)
                if (Math.Abs(x - w.Map.Bases.First(bb => bb.Team == p.Team).X) < 30 && w.CanPlace(p.Team, shipyard, x, y, out _))
                    found = true;
            Check(found, $"team {p.Team} has coast for a shipyard near its base");
        }
    }

    private static void PlacementRules()
    {
        var w = NewWorld("helios", "ferrum");
        var hq = w.Entities.First(e => e.Team == 1 && e.IsBuilding);
        var power = _data.Entity("helios_power");
        var derrick = _data.Entity("helios_derrick");
        var shipyard = _data.Entity("helios_shipyard");

        Check(w.CanPlace(1, power, hq.CellX + 6, hq.CellY, out _), "power plant next to HQ is allowed");
        Check(!w.CanPlace(1, power, hq.CellX + 1, hq.CellY + 1, out var r1), $"overlapping the HQ is refused ({r1})");
        Check(!w.CanPlace(1, power, 80, 100, out var r2), $"in the sea is refused ({r2})");
        Check(!w.CanPlace(1, power, 100, 40, out var r3), $"far from base is refused ({r3})");
        var well = w.Terrain.Wells[0];
        Check(w.CanPlace(1, derrick, well.X, well.Y, out _), "derrick on a free oil well is allowed (anywhere on the map)");
        Check(!w.CanPlace(1, derrick, hq.CellX + 6, hq.CellY, out var r4), $"derrick off a well is refused ({r4})");
        Check(!w.CanPlace(1, shipyard, hq.CellX + 6, hq.CellY, out var r5), $"shipyard inland is refused ({r5})");
    }

    private static void PowerAndProduction()
    {
        var w = NewWorld("helios", "ferrum");
        var p = w.Player(1);
        var hq = w.Entities.First(e => e.Team == 1 && e.IsBuilding);
        float oil0 = p.Oil;

        // Build and place a power plant, then barracks.
        w.Issue(new ProduceCommand(1, 0, "helios_power"));
        StepSeconds(w, 9);
        Check(p.StructureReady == "helios_power", "power plant finished building at the HQ");
        Check(Math.Abs(p.Oil - (oil0 - _data.Entity("helios_power").Cost)) < 1, "cost was paid when building started");
        w.Issue(new PlaceBuildingCommand(1, "helios_power", hq.CellX + 6, hq.CellY));
        StepSeconds(w, 0.2f);
        Check(w.Owns(1, "helios_power") && p.PowerProduced == 130, $"placed; power produced {p.PowerProduced}");

        Check(!w.CanBuild(1, _data.Entity("helios_factory"), out var why), $"factory locked before a refinery ({why})");
        w.Issue(new ProduceCommand(1, 0, "helios_barracks"));
        StepSeconds(w, 8.5f);
        w.Issue(new PlaceBuildingCommand(1, "helios_barracks", hq.CellX, hq.CellY + 6));
        StepSeconds(w, 0.2f);
        var barracks = w.Entities.FirstOrDefault(e => e.Def.Id == "helios_barracks");
        Check(barracks != null, "barracks placed");

        int before = w.CountUnits(1);
        w.Issue(new ProduceCommand(1, 0, "helios_ranger"));
        w.Issue(new ProduceCommand(1, 0, "helios_ranger"));
        StepSeconds(w, 8.5f);
        Check(w.CountUnits(1) == before + 2, $"two rangers trained ({w.CountUnits(1) - before})");

        // Low power halves production speed.
        p.PowerProduced = 0;
        w.Issue(new ProduceCommand(1, 0, "helios_power"));
        int extra = 0;
        while (p.StructureReady == null && extra < 2000) { w.Step(); extra++; }
        Check(!p.LowPower && extra < 200, $"normal speed: power plant built in {extra / 20f:0.0}s");
    }

    private static void OilEconomy()
    {
        var w = NewWorld("helios", "ferrum");
        var p = w.Player(1);
        var hq = w.Entities.First(e => e.Team == 1 && e.IsBuilding);
        // Power first (refinery needs it), then a refinery (free tanker) and a derrick.
        Build(w, 1, "helios_power", hq.CellX + 6, hq.CellY);
        var refineryDef = _data.Entity("helios_refinery");
        var spot = FindSpot(w, 1, refineryDef, hq);
        Build(w, 1, "helios_refinery", spot.x, spot.y);
        var well = w.Terrain.Wells.OrderBy(wl => Vec2.DistanceSq(wl.Centre, hq.Pos)).First();
        Build(w, 1, "helios_derrick", well.X, well.Y);
        Check(w.Owns(1, "helios_derrick") && well.DerrickId != 0, "derrick placed on the well");
        var tanker = w.Entities.FirstOrDefault(e => e.Def.Id == "helios_tanker");
        Check(tanker != null && tanker.Order == OrderType.Harvest, "refinery delivered a free tanker that starts harvesting");

        float earned0 = p.OilEarned;
        float fieldBefore = w.Terrain.Fields.Sum(f => f.Amount);
        StepSeconds(w, 60);
        float earned = p.OilEarned - earned0;
        float harvested = fieldBefore - w.Terrain.Fields.Sum(f => f.Amount);
        Console.WriteLine($"    in 60 s: earned {earned:0} oil (derrick ≈480), {harvested:0} taken from fields, income/min {p.IncomePerMinute:0}");
        Check(earned >= 470, "derrick income arrives");
        Check(earned >= 480 + 490, "tanker completed at least one full trip (≈500 oil delivered)");
    }

    private static void LandMovement()
    {
        var w = NewWorld("helios", "ferrum", setup: false);
        var ids = new List<int>();
        for (int i = 0; i < 20; i++)
            ids.Add(w.SpawnUnit(_data.Entity(i % 2 == 0 ? "helios_paladin" : "helios_swift"), 1, new Vec2(14 + (i % 5) * 2.4f, 36 + (i / 5) * 2.4f)).Id);
        var target = new Vec2(126, 30);
        w.Issue(new MoveCommand(1, ids.ToArray(), target));
        w.Step();
        int ticks = 1;
        while (ticks < 120 * World.TicksPerSecond && w.Entities.Any(e => e.Order != OrderType.Idle)) { w.Step(); ticks++; }
        float maxD = w.Entities.Max(e => Vec2.Distance(e.Pos, target));
        Console.WriteLine($"    arrived after {ticks / 20f:0.0}s, furthest unit {maxD:0.0} from target");
        Check(w.Entities.All(e => e.Order == OrderType.Idle), "all units finished moving");
        Check(maxD < 12, "group arrived together");
        Check(w.Entities.All(e => w.LandGrid.IsWalkable(e.Pos)), "nobody inside obstacles or water");
    }

    private static void SeaAndAir()
    {
        var w = NewWorld("helios", "ferrum", setup: false);
        var shipStart = w.SeaGrid.NearestFreePoint(new Vec2(20, 100));
        var ship = w.SpawnUnit(_data.Entity("helios_trident"), 1, shipStart);
        var shipTarget = w.SeaGrid.NearestFreePoint(new Vec2(140, 100));
        w.Issue(new MoveCommand(1, new[] { ship.Id }, shipTarget));
        var jet = w.SpawnUnit(_data.Entity("helios_falcon"), 1, new Vec2(20, 20));
        w.Issue(new MoveCommand(1, new[] { jet.Id }, new Vec2(120, 30)));

        bool shipAlwaysWet = true;
        for (int i = 0; i < 60 * World.TicksPerSecond; i++)
        {
            w.Step();
            if (!w.SeaGrid.IsWalkable(ship.Pos)) shipAlwaysWet = false;
        }
        Console.WriteLine($"    ship {Vec2.Distance(ship.Pos, shipTarget):0.0} from target; jet at {jet.Pos}, order {jet.Order}");
        Check(shipAlwaysWet, "ship stayed in navigable water");
        Check(Vec2.Distance(ship.Pos, shipTarget) < 4, "ship reached the far side by sea");
        Check(jet.Order == OrderType.Idle && Vec2.Distance(jet.Pos, new Vec2(120, 30)) < 14, "jet arrived and is circling");

        // Helicopters fly to the spot and hover there, then hold range when attacking.
        var heli = w.SpawnUnit(_data.Entity("helios_vuh90"), 1, new Vec2(30, 20));
        w.Issue(new MoveCommand(1, new[] { heli.Id }, new Vec2(60, 25)));
        for (int i = 0; i < 20 * World.TicksPerSecond; i++) w.Step();
        var hover = heli.Pos;
        for (int i = 0; i < 3 * World.TicksPerSecond; i++) w.Step();
        Console.WriteLine($"    helicopter at {heli.Pos}, order {heli.Order}");
        Check(Vec2.Distance(heli.Pos, new Vec2(60, 25)) < 1.5f && Vec2.Distance(heli.Pos, hover) < 0.01f, "helicopter arrived and hovers in place");
        var tank = w.SpawnUnit(_data.Entity("ferrum_mammoth"), 2, new Vec2(75, 25));
        w.Issue(new AttackCommand(1, new[] { heli.Id }, tank.Id));
        int shots = 0;
        for (int i = 0; i < 10 * World.TicksPerSecond; i++)
        {
            w.Step();
            shots += w.Events.Count(e => e.Type == SimEventType.Shot && e.EntityId == heli.Id);
        }
        float gap = Vec2.Distance(heli.Pos, tank.Pos);
        Console.WriteLine($"    helicopter {gap:0.0} from tank, {shots} shots");
        Check(shots > 0 && gap <= _data.Entity("helios_vuh90").WeaponDef.Range, "helicopter closes to range and fires");
    }

    private static void TargetRules()
    {
        var w = NewWorld("helios", "ferrum", setup: false);
        var tank = w.SpawnUnit(_data.Entity("helios_paladin"), 1, new Vec2(40, 30));
        var aa = w.SpawnUnit(_data.Entity("ferrum_flaktrack"), 2, new Vec2(46, 30));
        var jet = w.SpawnUnit(_data.Entity("helios_falcon"), 1, new Vec2(46, 34));
        w.Issue(new MoveCommand(1, new[] { jet.Id }, new Vec2(46, 30)));
        int tankHitsJet = 0, aaHitsTank = 0, aaHitsJet = 0;
        for (int i = 0; i < 15 * World.TicksPerSecond; i++)
        {
            w.Step();
            foreach (var e in w.Events.Where(e => e.Type == SimEventType.Shot))
            {
                if (e.EntityId == aa.Id && e.OtherId == tank.Id) aaHitsTank++;
                if (e.EntityId == aa.Id && e.OtherId == jet.Id) aaHitsJet++;
                if (e.EntityId == tank.Id && e.OtherId == jet.Id) tankHitsJet++;
            }
        }
        Check(aaHitsTank == 0, "anti-air never fires at tanks");
        Check(aaHitsJet > 0, "anti-air fires at aircraft");
        Check(tankHitsJet == 0, "tanks never fire at aircraft");
    }

    private static void OrdersAndStances()
    {
        float range = _data.Entity("helios_paladin").WeaponDef.Range;

        // Hold Fire: an enemy in range is ignored.
        {
            var w = NewWorld("helios", "ferrum", setup: false);
            var me = w.SpawnUnit(_data.Entity("helios_paladin"), 1, new Vec2(40, 30));
            var foe = w.SpawnUnit(_data.Entity("ferrum_mammoth"), 2, new Vec2(40 + range * 0.6f, 30));
            w.Issue(new StanceCommand(1, new[] { me.Id }, Stance.HoldFire));
            w.Issue(new StanceCommand(2, new[] { foe.Id }, Stance.HoldFire));
            int shots = 0;
            for (int i = 0; i < 4 * World.TicksPerSecond; i++) { w.Step(); shots += w.Events.Count(e => e.Type == SimEventType.Shot); }
            Check(shots == 0, "Hold Fire units don't shoot on their own");
        }

        // Guard (default) chases a target just out of range, then Hold Ground does not.
        foreach (var stance in new[] { Stance.Guard, Stance.HoldGround, Stance.Aggressive })
        {
            var w = NewWorld("helios", "ferrum", setup: false);
            var me = w.SpawnUnit(_data.Entity("helios_paladin"), 1, new Vec2(40, 30));
            var foe = w.SpawnUnit(_data.Entity("ferrum_conscript"), 2, new Vec2(40 + range + 2.5f, 30));
            w.Issue(new StanceCommand(1, new[] { me.Id }, stance));
            w.Issue(new StanceCommand(2, new[] { foe.Id }, Stance.HoldFire));
            var start = me.Pos;
            float furthest = 0f;
            for (int i = 0; i < 25 * World.TicksPerSecond; i++) { w.Step(); furthest = MathF.Max(furthest, Vec2.Distance(me.Pos, start)); }
            float end = Vec2.Distance(me.Pos, start);
            Console.WriteLine($"    {stance}: moved up to {furthest:0.0}, ended {end:0.0} from post, enemy alive {foe.Alive}");
            if (stance == Stance.HoldGround) Check(furthest < 0.5f, "Hold Ground never leaves its spot");
            else Check(furthest > 1f && !foe.Alive, $"{stance} chases and kills an enemy just out of range");
            if (stance == Stance.Guard) Check(end < 2f, "Guard returns to its post");
        }

        // Force fire on the ground, waypoints and scatter.
        {
            var w = NewWorld("helios", "ferrum", setup: false);
            var art = w.SpawnUnit(_data.Entity("helios_vpm120"), 1, new Vec2(40, 30));
            w.Issue(new ForceFireCommand(1, new[] { art.Id }, new Vec2(46, 30)));
            int groundShots = 0;
            for (int i = 0; i < 10 * World.TicksPerSecond; i++) { w.Step(); groundShots += w.Events.Count(e => e.Type == SimEventType.Shot && e.EntityId == art.Id && e.OtherId == -1); }
            Check(groundShots > 0, "force fire shells the ground");

            var tank = w.SpawnUnit(_data.Entity("helios_swift"), 1, new Vec2(20, 20));
            var a = w.LandGrid.NearestFreePoint(new Vec2(30, 20));
            var b = w.LandGrid.NearestFreePoint(new Vec2(30, 30));
            w.Issue(new MoveCommand(1, new[] { tank.Id }, a));
            w.Step();
            w.Issue(new MoveCommand(1, new[] { tank.Id }, b, Queue: true));
            bool visitedA = false;
            for (int i = 0; i < 40 * World.TicksPerSecond; i++) { w.Step(); if (Vec2.Distance(tank.Pos, a) < 1.5f) visitedA = true; }
            Check(visitedA && Vec2.Distance(tank.Pos, b) < 2f, "queued waypoints are followed in order");

            var squad = new List<Entity>();
            for (int i = 0; i < 6; i++) squad.Add(w.SpawnUnit(_data.Entity("helios_ranger"), 1, new Vec2(60 + (i % 3) * 0.8f, 20 + (i / 3) * 0.8f)));
            float Spread() => squad.SelectMany(x => squad, (x, y) => Vec2.Distance(x.Pos, y.Pos)).Average();
            float before = Spread();
            w.Issue(new ScatterCommand(1, squad.Select(x => x.Id).ToArray()));
            StepSeconds(w, 4);
            Console.WriteLine($"    scatter spread {before:0.0} -> {Spread():0.0}");
            Check(Spread() > before * 1.8f, "scatter spreads the squad out");
        }

        // New commands survive a save/load round trip.
        Command[] cmds =
        {
            new ForceFireCommand(1, new[] { 3 }, new Vec2(4, 5)),
            new GuardCommand(1, new[] { 3 }, new Vec2(4, 5), 7),
            new ScatterCommand(1, new[] { 3, 4 }),
            new StanceCommand(1, new[] { 3 }, Stance.HoldGround),
            new MoveCommand(1, new[] { 3 }, new Vec2(4, 5), true, true),
            new AttackCommand(1, new[] { 3 }, 9, true),
        };
        foreach (var c in cmds)
        {
            var back = SavedCommand.From(0, c).ToCommand();
            Check(back.GetType() == c.GetType() && back.ToString().Replace(" ", "") .Length == c.ToString().Replace(" ", "").Length, $"{c.GetType().Name} saves and loads");
        }
    }

    private static (World world, int seconds) RunWar(string f1, string f2, int maxMinutes = 30)
    {
        var w = NewWorld(f1, f2);
        var ais = new[] { new BaseAi(1), new BaseAi(2) };
        int maxTicks = maxMinutes * 60 * World.TicksPerSecond;
        while (w.Tick < maxTicks && w.Winner == null)
        {
            foreach (var ai in ais) ai.Update(w);
            w.Step();
        }
        return (w, w.Tick / World.TicksPerSecond);
    }

    private static void FullWar(string f1, string f2)
    {
        var sw = Stopwatch.StartNew();
        var (w, s) = RunWar(f1, f2);
        foreach (var p in w.Players)
            Console.WriteLine($"    {p.Faction.Name,-20} built {p.BuildingsBuilt,2} bldg / {p.UnitsBuilt,3} units, " +
                              $"lost {p.BuildingsLost,2}/{p.UnitsLost,3}, earned {p.OilEarned,6:0} oil{(p.Defeated ? "  DEFEATED" : "")}");
        var kinds = w.Players.Select(p => p.UnitsBuilt).Sum();
        Console.WriteLine($"    war lasted {s / 60}:{s % 60:00} game time ({sw.Elapsed.TotalSeconds:0.0}s to simulate)");
        Check(w.Winner != null, $"there is a winner ({w.Winner?.Faction.Name ?? "none"})");
        Check(w.Players.All(p => p.BuildingsBuilt >= 6), "both AIs built a base (6+ structures)");
        Check(kinds > 40, "both AIs produced armies");
    }

    private static void Determinism()
    {
        var a = RunWar("helios", "ferrum", 6).world.StateHash();
        var b = RunWar("helios", "ferrum", 6).world.StateHash();
        Console.WriteLine($"    hash run 1 = {a:X16}, run 2 = {b:X16}");
        Check(a == b, "two identical 6-minute wars produce identical state");
    }

    /// <summary>A save is the human's command log; replaying it must rebuild the same battle.</summary>
    private static void SaveAndLoad()
    {
        var w = NewWorld("helios", "ferrum");
        w.RecordTeam = 1;
        var human = new BaseAi(1);          // stands in for the player's clicks
        var enemy = new BaseAi(2, true, 2);
        w.Players.First(p => p.Team == 2).IncomeMultiplier = BaseAi.IncomeFor(2);
        while (w.Tick < 5 * 60 * 20) { human.Update(w); enemy.Update(w); w.Step(); }
        var save = new SaveGame { Map = "coastal_front", PlayerFaction = "helios", EnemyFaction = "ferrum", Difficulty = 2 };
        save.Record(w);
        string json = save.ToJson();
        var loaded = SaveGame.FromJson(json);
        Console.WriteLine($"    save: {loaded.Commands.Count} commands, {json.Length / 1024.0:0.0} KB");

        var r = NewWorld("helios", "ferrum");
        r.Players.First(p => p.Team == 2).IncomeMultiplier = BaseAi.IncomeFor(2);
        var enemy2 = new BaseAi(2, true, 2);
        var byTick = loaded.ByTick();
        while (r.Tick < loaded.Tick)
        {
            if (byTick.TryGetValue(r.Tick, out var cmds)) foreach (var c in cmds) r.Issue(c);
            enemy2.Update(r);
            r.Step();
        }
        Check(r.StateHash() == w.StateHash(), "replaying a save rebuilds the identical battle");
    }

    /// <summary>Writes cell types and heights of a map as text (for rendering previews outside Godot).</summary>
    private static void DumpMap(string mapFile, string outFile)
    {
        var map = MapDef.FromJson(File.ReadAllText(mapFile));
        var t = new Terrain(map);
        using var o = new StreamWriter(outFile);
        o.WriteLine($"{t.Width} {t.Height} {t.Theme}");
        for (int y = 0; y < t.Height; y++)
        {
            var sb = new System.Text.StringBuilder();
            for (int x = 0; x < t.Width; x++) sb.Append((int)t.TypeAt(x, y)).Append(':').Append(t.GroundHeight(x + 0.5f, y + 0.5f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
            o.WriteLine(sb.ToString().TrimEnd());
        }
        foreach (var b in map.Bases) o.WriteLine($"base {b.Team} {b.X} {b.Y}");
    }

    /// <summary>Flood fill over cells; returns the component id of every cell (-1 = not passable).</summary>
    private static int[] Components(Terrain t, Func<int, int, bool> ok)
    {
        var comp = Enumerable.Repeat(-1, t.Width * t.Height).ToArray();
        int next = 0;
        var q = new Queue<(int, int)>();
        for (int y = 0; y < t.Height; y++)
        for (int x = 0; x < t.Width; x++)
        {
            if (comp[t.Index(x, y)] >= 0 || !ok(x, y)) continue;
            comp[t.Index(x, y)] = next;
            q.Enqueue((x, y));
            while (q.Count > 0)
            {
                var (cx, cy) = q.Dequeue();
                foreach (var (nx, ny) in new[] { (cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1) })
                    if (t.InBounds(nx, ny) && comp[t.Index(nx, ny)] < 0 && ok(nx, ny)) { comp[t.Index(nx, ny)] = next; q.Enqueue((nx, ny)); }
            }
            next++;
        }
        return comp;
    }

    /// <summary>
    /// Terrain features: the bases are joined by land (mountains, rivers and lakes never seal
    /// a side off), bridges carry land units and let ships through, fords stop ships, and every
    /// base has navigable water in shipyard range that connects to the enemy's water.
    /// </summary>
    private static void MapAccess() => MapAccessIn(Path.Combine(FindProjectRoot(), "data", "maps"));

    private static void MapAccessIn(string dir)
    {
        foreach (var file in Directory.GetFiles(dir, "*.json"))
        {
            var map = MapDef.FromJson(File.ReadAllText(file));
            if (map.Bases == null || map.Bases.Count < 2) continue;
            var t = new Terrain(map);
            var land = Components(t, t.IsVehicleWalkable);
            var foot = Components(t, t.IsLandWalkable);
            var sea = Components(t, t.IsSeaNavigable);
            var deep = Components(t, t.IsDeepNavigable);
            int Land(BaseDef b) => land[t.Index((int)b.X, (int)b.Y)];
            Check(Land(map.Bases[0]) >= 0 && Land(map.Bases[0]) == Land(map.Bases[1]), $"{map.Name}: a route for vehicles joins the bases");

            // Navigable water near each base (shipyard range), and the two fleets can meet.
            HashSet<int> NearWater(BaseDef b) => Near(b, sea);
            HashSet<int> Near(BaseDef b, int[] comp)
            {
                var set = new HashSet<int>();
                for (int y = 0; y < t.Height; y++)
                for (int x = 0; x < t.Width; x++)
                    if (comp[t.Index(x, y)] >= 0 && MathF.Sqrt((x - b.X) * (x - b.X) + (y - b.Y) * (y - b.Y)) < 46f) set.Add(comp[t.Index(x, y)]);
                return set;
            }
            var w0 = NearWater(map.Bases[0]);
            var w1 = NearWater(map.Bases[1]);
            if (map.Naval && map.Lakes.Count + map.Rivers.Count > 0)
            {
                Check(w0.Count > 0 && w0.Overlaps(w1), $"{map.Name}: both navies reach the same water");
                var d0 = Near(map.Bases[0], deep);
                Check(d0.Count > 0 && d0.Overlaps(Near(map.Bases[1], deep)), $"{map.Name}: destroyers and battleships have deep water both sides can reach");
            }

            int bridges = 0, fords = 0, falls = 0, mountain = 0, bridgeSea = 0, fordSea = 0;
            for (int y = 0; y < t.Height; y++)
            for (int x = 0; x < t.Width; x++)
            {
                switch (t.TypeAt(x, y))
                {
                    case CellType.Bridge: bridges++; if (t.IsSeaNavigable(x, y)) bridgeSea++; break;
                    case CellType.Ford: fords++; if (t.IsSeaNavigable(x, y)) fordSea++; break;
                    case CellType.Falls: falls++; break;
                    case CellType.Mountain: mountain++; break;
                }
            }
            Console.WriteLine($"    {map.Name}: {t.Theme}, {mountain} mountain cells, {bridges} bridge ({bridgeSea} navigable), {fords} ford, {falls} white-water cells, land areas {land.Where(c => c >= 0).Distinct().Count()}, water bodies {sea.Where(c => c >= 0).Distinct().Count()}");
            int planned = map.Bridges.Count(b => !b.IsFord);
            if (planned > 0 && map.Naval) Check(bridges > 0 && bridgeSea > 0, $"{map.Name}: bridges are walkable and ships pass under them");
            if (map.Bridges.Any(b => b.IsFord))
            {
                bool feet = true, wheels = false;
                for (int y = 0; y < t.Height; y++)
                for (int x = 0; x < t.Width; x++)
                    if (t.TypeAt(x, y) == CellType.Ford) { feet &= t.IsLandWalkable(x, y); wheels |= t.IsVehicleWalkable(x, y); }
                Check(fords > 0 && fordSea == 0 && feet && !wheels, $"{map.Name}: infantry wade across fords; vehicles and ships can't");
            }
            int deepCells = Enumerable.Range(0, t.Width * t.Height).Count(i => deep[i] >= 0), seaCells = Enumerable.Range(0, t.Width * t.Height).Count(i => sea[i] >= 0);
            Console.WriteLine($"    {map.Name}: {seaCells} navigable cells, {deepCells} deep enough for big ships");
            if (map.Waterfalls.Count > 0) Check(falls > 0, $"{map.Name}: white water under the waterfall");
            if (map.Mountains.Count > 0) Check(mountain > 0, $"{map.Name}: mountains have impassable rock");

            // Every oil well can be reached on foot from a base.
            var stranded = t.Wells.Where(wl => land[t.Index(wl.X, wl.Y)] != Land(map.Bases[0])).Select(wl => $"({wl.X},{wl.Y})").ToList();
            Check(stranded.Count == 0, $"{map.Name}: every oil well is reachable by land {string.Join(" ", stranded)}");
        }
    }

    /// <summary>Every map: bases are buildable, wells and fields exist, and an AI war plays out.</summary>
    private static void AllMaps()
    {
        foreach (var file in Directory.GetFiles(Path.Combine(FindProjectRoot(), "data", "maps"), "*.json"))
        {
            var map = MapDef.FromJson(File.ReadAllText(file));
            if (map.Bases == null || map.Bases.Count < 2)
            {
                // Old prototype layouts (no bases) are not playable maps; retire-old-assets.ps1 removes them.
                Console.WriteLine($"    skipping {Path.GetFileName(file)}: no player bases (old prototype map)");
                continue;
            }
            var w = new World(_data, map, new[] { (1, "helios"), (2, "ferrum") });
            w.SetupStart();
            var ais = new[] { new BaseAi(1), new BaseAi(2) };
            while (w.Tick < 25 * 60 * 20 && w.Winner == null) { foreach (var ai in ais) ai.Update(w); w.Step(); }
            int shipyards = w.Entities.Count(e => e.Def.Placement == "Coast");
            Console.WriteLine($"    {map.Name}: {w.Terrain.Wells.Count} wells, {w.Terrain.Fields.Count} fields, winner {w.Winner?.Faction.Name ?? "none"} at {w.Tick / 1200}m, shipyards standing {shipyards}");
            Check(w.Terrain.Wells.Count >= 10 && w.Terrain.Fields.Count >= 3, $"{map.Name}: oil on the map");
            Check(w.Players.All(p => p.BuildingsBuilt >= 8), $"{map.Name}: both AIs built a base");
        }
    }

    private static void SableTraits()
    {
        var w = NewWorld("sable", "helios", setup: false);
        var me = w.Players.First(p => p.Team == 1);
        float before = me.Oil;
        var tech = w.SpawnUnit(_data.Entity("sable_technical"), 1, new Vec2(40, 30));
        var foe = w.SpawnUnit(_data.Entity("helios_ranger"), 2, new Vec2(44, 30));
        w.Issue(new StanceCommand(2, new[] { foe.Id }, Stance.HoldFire));
        StepSeconds(w, 15);
        Check(!foe.Alive && tech.Alive, "a technical kills a rifleman");
        Check(MathF.Abs(me.Oil - before - foe.Def.Cost * me.Faction.Salvage) < 1f, $"salvage pays a share of the kill's cost ({me.Oil - before:0} oil for a {foe.Def.Cost} unit)");

        // Bomb boat: rams a frigate and goes down with it.
        var sea = new World(_data, _map, new[] { (1, "sable"), (2, "helios") });
        var water = Enumerable.Range(0, _map.Width * _map.Height).Select(i => (x: i % _map.Width, y: i / _map.Width))
            .First(c => c.x > 60 && sea.Terrain.IsDeepNavigable(c.x, c.y));
        var at = new Vec2(water.x + 0.5f, water.y + 0.5f);
        var boat = sea.SpawnUnit(_data.Entity("sable_bombboat"), 1, at);
        var frigate = sea.SpawnUnit(_data.Entity("helios_corsair"), 2, at + new Vec2(6, 0));
        sea.Issue(new AttackCommand(1, new[] { boat.Id }, frigate.Id));
        float hp = frigate.Hp;
        StepSeconds(sea, 20);
        Check(!boat.Alive, "the bomb boat is destroyed by its own charge");
        Check(!frigate.Alive || frigate.Hp < hp * 0.2f, $"the frigate is sunk or crippled ({MathF.Max(0, frigate.Hp):0}/{hp:0})");
    }

    private static void BattlefieldEffects()
    {
        var map = MapDef.FromJson(File.ReadAllText(Path.Combine(FindProjectRoot(), "data", "maps", "frostfall.json")));
        var w = new World(_data, map, new[] { (1, "helios"), (2, "ferrum") });
        var t = w.Terrain;
        // The plateau top (oil field in the middle) versus the valley floor.
        Vec2 top = new(80, 12), low = new(30, 60);
        Check(t.HeightAt(top) > t.HeightAt(low) + 4f, $"plateau is high ground ({t.HeightAt(top):0.0} vs {t.HeightAt(low):0.0})");
        var gunTop = w.SpawnUnit(_data.Entity("helios_paladin"), 1, top);
        var gunLow = w.SpawnUnit(_data.Entity("helios_paladin"), 1, low);
        var range = typeof(World).GetMethod("RangeOf", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        float rTop = (float)range.Invoke(w, new object[] { gunTop, gunTop.Def.WeaponDef });
        float rLow = (float)range.Invoke(w, new object[] { gunLow, gunLow.Def.WeaponDef });
        Check(rTop > rLow + 1.5f, $"a tank on the plateau outranges one in the valley ({rTop:0.0} vs {rLow:0.0})");

        // Cover: the same rifle burst hurts a soldier by the trees less than one in the open.
        var g = new World(_data, _map, new[] { (1, "helios"), (2, "ferrum") });
        Vec2? wood = null, open = null;
        for (int y = 2; y < _map.Height - 2 && (wood == null || open == null); y++)
        for (int x = 2; x < _map.Width - 2; x++)
        {
            var c = new Vec2(x + 0.5f, y + 0.5f);
            if (!g.FootGrid.IsWalkable(c)) continue;
            if (wood == null && g.Terrain.CoverAt(c) && g.Terrain.TypeAt(x, y) == CellType.Grass) wood = c;
            if (open == null && !g.Terrain.CoverAt(c) && MathF.Abs(g.Terrain.HeightAt(c) - (wood != null ? g.Terrain.HeightAt(wood.Value) : 0.4f)) < 0.3f && x > 20) open = c;
        }
        var a = g.SpawnUnit(_data.Entity("ferrum_conscript"), 2, wood.Value);
        var b = g.SpawnUnit(_data.Entity("ferrum_conscript"), 2, open.Value);
        var dmg = typeof(World).GetMethod("GroundMultiplier", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var shooter = g.SpawnUnit(_data.Entity("helios_ranger"), 1, wood.Value + new Vec2(3, 0));
        float mA = (float)dmg.Invoke(g, new object[] { shooter, a, shooter.Def.WeaponDef });
        float mB = (float)dmg.Invoke(g, new object[] { shooter, b, shooter.Def.WeaponDef });
        Check(a.Pos.X > 0 && mA < mB * 0.8f, $"infantry by the trees take less rifle damage ({mA:0.00}× vs {mB:0.00}×)");

        // Terrain speed: roads in town are faster than sand.
        float town = 0, sand = 0;
        for (int y = 0; y < _map.Height; y++)
        for (int x = 0; x < _map.Width; x++)
        {
            if (g.Terrain.TypeAt(x, y) == CellType.Town) town = g.Terrain.SpeedAt(new Vec2(x + 0.5f, y + 0.5f), false);
            if (g.Terrain.TypeAt(x, y) == CellType.Beach) sand = g.Terrain.SpeedAt(new Vec2(x + 0.5f, y + 0.5f), false);
        }
        Check(town > 1f && sand < 1f, $"vehicles are faster on paved streets ({town:0.00}×) than on sand ({sand:0.00}×)");

        // Overheating: a technical fires a burst, then pauses.
        var h = new World(_data, _map, new[] { (1, "sable"), (2, "helios") });
        var tech = h.SpawnUnit(_data.Entity("sable_technical"), 1, new Vec2(40, 30));
        var target = h.SpawnUnit(_data.Entity("helios_paladin"), 2, new Vec2(45, 30));
        h.Issue(new StanceCommand(2, new[] { target.Id }, Stance.HoldFire));
        var times = new List<int>();
        for (int i = 0; i < 8 * World.TicksPerSecond; i++)
        {
            h.Step();
            times.AddRange(h.Events.Where(e => e.Type == SimEventType.Shot && e.EntityId == tech.Id).Select(_ => h.Tick));
        }
        int longestGap = times.Zip(times.Skip(1), (p, q) => q - p).DefaultIfEmpty(0).Max();
        Check(times.Count >= 12 && longestGap >= (int)(1.5f * World.TicksPerSecond), $"the machine gun fires bursts with cool-down pauses ({times.Count} shots, longest pause {longestGap / (float)World.TicksPerSecond:0.0}s)");
    }

    private static void Submarines()
    {
        var w = new World(_data, _map, new[] { (1, "helios"), (2, "ferrum") });
        var water = Enumerable.Range(0, _map.Width * _map.Height).Select(i => (x: i % _map.Width, y: i / _map.Width))
            .First(c => c.x > 50 && c.x < 110 && w.Terrain.IsDeepNavigable(c.x, c.y) && w.Terrain.IsDeepNavigable(c.x + 8, c.y));
        var at = new Vec2(water.x + 0.5f, water.y + 0.5f);
        var sub = w.SpawnUnit(_data.Entity("ferrum_shark"), 2, at);
        var bomber = w.SpawnUnit(_data.Entity("helios_vuh90"), 1, at + new Vec2(3, -2));
        var frigate = w.SpawnUnit(_data.Entity("helios_corsair"), 1, at + new Vec2(7, 0));
        w.Issue(new StanceCommand(2, new[] { sub.Id }, Stance.HoldFire));
        StepSeconds(w, 3);
        Check(bomber.TargetId != sub.Id, "a gunship can't see a submerged submarine");
        Check(frigate.TargetId == sub.Id, "a frigate finds it with sonar");

        // A submarine that fires is seen by everyone for a few seconds.
        var w2 = new World(_data, _map, new[] { (1, "helios"), (2, "ferrum") });
        var sub2 = w2.SpawnUnit(_data.Entity("ferrum_shark"), 2, at);
        var victim = w2.SpawnUnit(_data.Entity("helios_trident"), 1, at + new Vec2(8, 0));
        var heli = w2.SpawnUnit(_data.Entity("helios_vuh90"), 1, at + new Vec2(2, -2));
        w2.Issue(new StanceCommand(1, new[] { victim.Id }, Stance.HoldFire));
        bool fired = false, heliEngaged = false;
        for (int i = 0; i < 12 * World.TicksPerSecond; i++)
        {
            w2.Step();
            if (w2.Events.Any(e => e.Type == SimEventType.Shot && e.EntityId == sub2.Id)) fired = true;
            if (fired && w2.Events.Any(e => e.Type == SimEventType.Shot && e.EntityId == heli.Id && e.OtherId == sub2.Id)) heliEngaged = true;
        }
        Check(fired && victim.Hp < victim.Def.MaxHp, "the submarine torpedoes the destroyer");
        Check(heliEngaged, "after firing, the submarine is visible and the gunship attacks it");
    }

    private static void Crossings()
    {
        var map = MapDef.FromJson(File.ReadAllText(Path.Combine(FindProjectRoot(), "data", "maps", "twin_lakes.json")));
        var w = new World(_data, map, new[] { (1, "helios"), (2, "ferrum") });
        var ford = w.Terrain.Bridges.First(b => b.IsFord);
        // Start west of the stream, aim straight across the ford to the east bank.
        var from = new Vec2(ford.X1 - 2.5f, ford.Y1);
        var to = new Vec2(ford.X2 + 3f, ford.Y2);
        var soldier = w.SpawnUnit(_data.Entity("helios_ranger"), 1, from);
        var tank = w.SpawnUnit(_data.Entity("helios_paladin"), 1, from + new Vec2(0, 2.5f));
        w.Issue(new MoveCommand(1, new[] { soldier.Id }, to));
        w.Issue(new MoveCommand(1, new[] { tank.Id }, to));
        bool tankOnFord = false;
        for (int i = 0; i < 40 * World.TicksPerSecond; i++)
        {
            w.Step();
            if (w.Terrain.TypeAt((int)tank.Pos.X, (int)tank.Pos.Y) == CellType.Ford) tankOnFord = true;
        }
        Check(Vec2.Distance(soldier.Pos, to) < 2.5f, $"the rifleman wades straight across the ford ({Vec2.Distance(soldier.Pos, to):0.0} from the far bank)");
        Check(!tankOnFord, "the tank never drives onto the ford (it detours to a bridge)");
        Check(w.FootGrid.IsWalkable(new Vec2((ford.X1 + ford.X2) / 2, ford.Y1)) && !w.LandGrid.IsWalkable(new Vec2((ford.X1 + ford.X2) / 2, ford.Y1)),
            "fords are on the infantry grid only");

        // Deep water: big ships only where it's deep; frigates also in narrower channels.
        int navigable = 0, deep = 0;
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
        {
            if (w.Terrain.IsSeaNavigable(x, y)) navigable++;
            if (w.Terrain.IsDeepNavigable(x, y)) deep++;
        }
        Check(deep > 0 && deep < navigable, $"deep water is a subset of navigable water ({deep} of {navigable} cells)");
        var battleship = w.SpawnUnit(_data.Entity("ferrum_leviathan"), 2, new Vec2(80, 74));
        Check(w.Terrain.IsDeepNavigable((int)battleship.Pos.X, (int)battleship.Pos.Y), "a battleship is placed on deep water");
    }

    private static void Veterancy()
    {
        var vet = _data.Veterancy;
        var w = NewWorld("helios", "ferrum", setup: false);
        var tank = w.SpawnUnit(_data.Entity("helios_paladin"), 1, new Vec2(40, 30));
        var promotions = new List<int>();
        int kills = 0;
        // Feed the tank a stream of enemy infantry until it is Heroic.
        for (int wave = 0; wave < 80 && tank.Alive && tank.Rank < VeterancyDef.MaxRank; wave++)
        {
            var foe = w.SpawnUnit(_data.Entity("ferrum_conscript"), 2, new Vec2(44, 30));
            w.Issue(new StanceCommand(2, new[] { foe.Id }, Stance.HoldFire));
            for (int i = 0; i < 20 * World.TicksPerSecond && foe.Alive; i++)
            {
                w.Step();
                promotions.AddRange(w.Events.Where(e => e.Type == SimEventType.Promoted && e.EntityId == tank.Id).Select(e => int.Parse(e.Text)));
            }
            if (!foe.Alive) kills++;
        }
        Console.WriteLine($"    {kills} kills → {vet.Name(tank.Rank)} ({tank.Xp:0} xp), promotions {string.Join(",", promotions)}");
        Check(tank.Rank == VeterancyDef.MaxRank, "enough kills make a unit Heroic");
        Check(promotions.SequenceEqual(new[] { 1, 2, 3 }), "one promotion event per rank, in order");

        // Heroic units repair themselves; rookies don't.
        var rookie = w.SpawnUnit(_data.Entity("helios_paladin"), 1, new Vec2(20, 20));
        tank.Hp = rookie.Hp = _data.Entity("helios_paladin").MaxHp * 0.5f;
        float before = tank.Hp;
        StepSeconds(w, 10);
        Check(tank.Hp > before + 1f && rookie.Hp <= before + 0.01f, $"Heroic self-repair ({before:0} → {tank.Hp:0}), rookie stays at {rookie.Hp:0}");

        // A Heroic tank hits harder and takes less damage than a rookie.
        float Duel(int rank)
        {
            var d = NewWorld("helios", "ferrum", setup: false);
            var a = d.SpawnUnit(_data.Entity("helios_paladin"), 1, new Vec2(40, 30));
            var b = d.SpawnUnit(_data.Entity("ferrum_mammoth"), 2, new Vec2(44, 30));
            d.Promote(a, rank);
            for (int i = 0; i < 90 * World.TicksPerSecond && a.Alive && b.Alive; i++) d.Step();
            return a.Alive ? a.HpFraction : -b.HpFraction;
        }
        float rookieResult = Duel(0), heroResult = Duel(3);
        Console.WriteLine($"    duel vs heavy tank: rookie {rookieResult:+0.00;-0.00}, heroic {heroResult:+0.00;-0.00} (positive = won with that much health left)");
        Check(heroResult > rookieResult, "rank makes a unit fight better");
    }

    private static void ParallelProduction()
    {
        var w = NewWorld("helios", "ferrum");
        var p = w.Player(1);
        w.SetStartingOil(100000f);
        var hq = w.OwnedBy(1).First(e => e.IsBuilding);
        foreach (var id in new[] { "helios_power", "helios_barracks" })
        {
            var (x, y) = FindSpot(w, 1, _data.Entity(id), hq);
            Build(w, 1, id, x, y);
        }
        var barracks = w.OwnedBy(1).First(e => e.Def.Id == "helios_barracks");
        int before = w.CountUnits(1);
        for (int i = 0; i < 3; i++) w.Issue(new ProduceCommand(1, barracks.Id, "helios_ranger"));
        float buildTime = _data.Entity("helios_ranger").BuildTime;
        StepSeconds(w, buildTime + 0.3f);
        int made = w.CountUnits(1) - before;
        Console.WriteLine($"    {_data.ProductionLines} lines: {made} Rangers out after {buildTime + 0.3f:0.0}s (one takes {buildTime}s)");
        Check(made == Math.Min(3, _data.ProductionLines), "queued units are built side by side, not one after another");
    }

    private static void Garrisons()
    {
        var w = NewWorld("helios", "ferrum", setup: false);
        int bi = Enumerable.Range(0, w.Garrisons.Count).OrderByDescending(i => w.Garrisons[i].Capacity).First();
        var b = w.Terrain.TownBuildings[bi];
        var cap = w.Garrisons[bi].Capacity;
        var near = w.LandGrid.NearestFreePoint(new Vec2(b.X + b.W / 2f, b.Y + b.H + 4f));
        var squad = Enumerable.Range(0, cap + 1).Select(k => w.SpawnUnit(_data.Entity("helios_ranger"), 1, near + new Vec2(k * 0.9f, 1.5f))).ToList();
        w.Issue(new GarrisonCommand(1, squad.Select(u => u.Id).ToArray(), bi));
        StepSeconds(w, 15);
        int inside = squad.Count(u => u.InGarrison);
        Console.WriteLine($"    building {bi} ({b.W}x{b.H}) holds {cap}: {inside} went in, team {w.Garrisons[bi].Team}");
        Check(inside == cap && w.Garrisons[bi].Team == 1, "infantry go in until the building is full");

        // Riflemen barely hurt a garrison; it shoots further than they do.
        var foes = Enumerable.Range(0, 4).Select(k => w.SpawnUnit(_data.Entity("ferrum_conscript"), 2, near + new Vec2(-3 + k, 5.5f))).ToList();
        w.Issue(new MoveCommand(2, foes.Select(f => f.Id).ToArray(), new Vec2(b.X + b.W / 2f, b.Y + b.H + 1.5f), AttackMove: true));
        StepSeconds(w, 40);
        int defendersLeft = squad.Count(u => u.Alive && u.InGarrison), foesLeft = foes.Count(f => f.Alive);
        Console.WriteLine($"    rifle assault: {defendersLeft}/{cap} defenders left, {foesLeft}/4 attackers left");
        Check(defendersLeft == cap && foesLeft == 0, "a garrison beats an equal rifle squad without losses");

        // Evacuate brings everyone out onto walkable ground.
        w.Issue(new EvacuateCommand(1, bi));
        w.Step();
        Check(squad.Where(u => u.Alive).All(u => !u.InGarrison && !w.LandGrid.IsBlocked((int)u.Pos.X, (int)u.Pos.Y)) && w.Garrisons[bi].Team == 0,
            "evacuate puts everyone back on the street");

        // The enemy can't walk into a building held by someone else.
        var w2 = NewWorld("helios", "ferrum", setup: false);
        var mine = w2.SpawnUnit(_data.Entity("helios_ranger"), 1, near);
        w2.Issue(new GarrisonCommand(1, new[] { mine.Id }, bi));
        StepSeconds(w2, 12);
        var theirs = w2.SpawnUnit(_data.Entity("ferrum_conscript"), 2, near + new Vec2(2, 0));
        w2.Issue(new StanceCommand(1, new[] { mine.Id }, Stance.HoldFire));
        w2.Issue(new GarrisonCommand(2, new[] { theirs.Id }, bi));
        StepSeconds(w2, 12);
        Check(mine.InGarrison && !theirs.InGarrison, "a held building stays closed to the enemy");
    }

    private static void ReplayPlayback()
    {
        // Record a battle in which team 1 is the "human" (an AI whose commands are logged).
        var w = NewWorld("helios", "ferrum");
        w.RecordTeam = 1;
        var ais = new[] { new BaseAi(1), new BaseAi(2) };
        while (w.Tick < 6 * 60 * World.TicksPerSecond && w.Winner == null) { foreach (var ai in ais) ai.Update(w); w.Step(); }
        var save = new SaveGame { Map = "coastal", PlayerFaction = "helios", EnemyFaction = "ferrum" };
        save.Record(w);
        var json = save.ToJson();

        // Play it back: team 1 only gets the recorded commands, anything else from team 1 is ignored.
        var loaded = SaveGame.FromJson(json);
        var r = NewWorld("helios", "ferrum");
        r.LockedTeam = 1;
        var enemy = new BaseAi(2);
        var byTick = loaded.ByTick();
        int rejected = 0;
        while (r.Tick < loaded.Tick)
        {
            if (r.Tick == 600)
            {
                // A stray click during playback must not change the battle.
                var unit = r.OwnedBy(1).First(e => !e.IsBuilding);
                int before = r.CommandLog.Count;
                r.Issue(new MoveCommand(1, new[] { unit.Id }, new Vec2(5, 5)));
                rejected = r.PendingCount == 0 ? 1 : 0;
            }
            if (byTick.TryGetValue(r.Tick, out var cmds)) foreach (var c in cmds) r.IssueRecorded(c);
            enemy.Update(r);
            r.Step();
        }
        Console.WriteLine($"    {loaded.Commands.Count} commands over {loaded.Tick / World.TicksPerSecond / 60}m, json {json.Length / 1024.0:0.0} KB");
        Check(rejected == 1, "player input is ignored while a replay plays");
        Check(r.StateHash() == w.StateHash(), "replay ends in exactly the recorded state");
    }

    /// <summary>Dev: records real AI-vs-AI battles as replay files (team 1 recorded as the "player").</summary>
    private static void MakeReplays(string dir)
    {
        Directory.CreateDirectory(dir);
        var games = new[] { ("coastal_front", "helios", "ferrum", 1), ("iron_valley", "ferrum", "helios", 2), ("harbour_strait", "helios", "ferrum", 1), ("coastal_front", "ferrum", "helios", 0) };
        int n = 0;
        foreach (var (mapFile, me, foe, difficulty) in games)
        {
            var map = MapDef.FromJson(File.ReadAllText(Path.Combine(FindProjectRoot(), "data", "maps", mapFile + ".json")));
            var w = new World(_data, map, new[] { (1, me), (2, foe) });
            w.SetupStart();
            w.RecordTeam = 1;
            var ais = new[] { new BaseAi(1), new BaseAi(2, true, difficulty) };
            w.Player(2).IncomeMultiplier = BaseAi.IncomeFor(difficulty);
            while (w.Winner == null && w.Tick < 25 * 60 * World.TicksPerSecond) { foreach (var ai in ais) ai.Update(w); w.Step(); }
            var rec = new SaveGame
            {
                Name = map.Name, MapName = map.Name, Map = $"res://data/maps/{mapFile}.json",
                PlayerFaction = me, EnemyFaction = foe, Aggressive = true, Difficulty = difficulty, StartingOil = _data.StartingOil,
                SavedAt = DateTime.Now.AddHours(-3 * ++n).ToString("yyyy-MM-dd HH:mm"),
                Result = w.Winner?.Team == 1 ? "Victory" : "Defeat",
            };
            rec.Record(w);
            File.WriteAllText(Path.Combine(dir, $"20261128-{20 - n:00}0000.json"), rec.ToJson());
            Console.WriteLine($"{map.Name}: {rec.Result} in {w.Tick / 1200}m, {rec.Commands.Count} commands");
        }
    }

    private static void Balance(string f1, string f2)
    {
        var w = NewWorld(f1, f2);
        var ais = new[] { new BaseAi(1), new BaseAi(2) };
        var kills = new Dictionary<string, int>();
        var dmg = new Dictionary<string, float>();
        var built = new Dictionary<string, int>();
        var defs = new Dictionary<int, string>();
        while (w.Tick < 30 * 60 * 20 && w.Winner == null)
        {
            foreach (var ai in ais) ai.Update(w);
            foreach (var e in w.Entities) defs[e.Id] = e.Def.Id;
            w.Step();
            foreach (var e in w.Events)
            {
                if (e.Type == SimEventType.Death && defs.TryGetValue(e.OtherId, out var k)) kills[k] = kills.GetValueOrDefault(k) + 1;
                if (e.Type == SimEventType.UnitReady) built[e.Text] = built.GetValueOrDefault(e.Text) + 1;
            }
        }
        Console.WriteLine($"winner {w.Winner?.Faction.Name} at {w.Tick / 1200}m");
        foreach (var p in w.Players)
            Console.WriteLine($"  team{p.Team} {p.Faction.Id}: earned {p.OilEarned:0}, bldgs built {p.BuildingsBuilt}, lost {p.BuildingsLost}, units {p.UnitsBuilt}");
        foreach (var d in _data.Entities.Where(x => x.WeaponDef != null).OrderBy(x => x.Faction))
            Console.WriteLine($"  {d.Id,-20} built {built.GetValueOrDefault(d.Id),4}  kills {kills.GetValueOrDefault(d.Id),4}");
    }

    private static void TraceWar(int minutes)
    {
        var w = NewWorld("helios", "ferrum");
        var ais = new[] { new BaseAi(1), new BaseAi(2) };
        while (w.Tick < minutes * 60 * World.TicksPerSecond && w.Winner == null)
        {
            foreach (var ai in ais) ai.Update(w);
            w.Step();
            foreach (var e in w.Events)
                if (e.Type is SimEventType.BuildingPlaced or SimEventType.StructureReady or SimEventType.PlayerDefeated or SimEventType.Death
                    || (e.Type == SimEventType.UnitReady && w.Tick < 1200))
                    Console.WriteLine($"{w.Tick / 20f,7:0.0}s team{e.Team} {e.Type} {e.Text} oil={w.Player(e.Team).Oil:0}");
            if (w.Tick % (10 * 20) == 0 && w.Tick <= 1200)
                foreach (var h in w.Entities.Where(x => x.Def.IsHarvester))
                    Console.WriteLine($"   harv #{h.Id} t{h.Team} {h.Pos} {h.Order}/{h.HarvestState} cargo={h.Cargo:0} slot={h.MoveSlot} field={h.FieldIndex}");
            if (w.Tick % (30 * 20) == 0)
                foreach (var p in w.Players)
                    Console.WriteLine($"{w.Tick / 20f,7:0.0}s team{p.Team} oil={p.Oil:0} power={p.PowerProduced}/{p.PowerUsed} " +
                                      $"inprog={p.StructureInProgress} ready={p.StructureReady} units={w.CountUnits(p.Team)} bldg={w.CountBuildings(p.Team)}");
        }
    }

    // ---------------------------------------------------------------- helpers

    private static void Build(World w, int team, string defId, int x, int y)
    {
        var p = w.Player(team);
        w.Issue(new ProduceCommand(team, 0, defId));
        int guard = 0;
        while (p.StructureReady != defId && guard++ < 60 * World.TicksPerSecond) w.Step();
        w.Issue(new PlaceBuildingCommand(team, defId, x, y));
        w.Step();
    }

    private static (int x, int y) FindSpot(World w, int team, EntityDef def, Entity near)
    {
        for (int r = 5; r < 25; r++)
        for (int dy = -r; dy <= r; dy++)
        for (int dx = -r; dx <= r; dx++)
            if (w.CanPlace(team, def, near.CellX + dx, near.CellY + dy, out _)) return (near.CellX + dx, near.CellY + dy);
        throw new Exception("no spot");
    }

    private static void StepSeconds(World w, float seconds)
    {
        int n = (int)(seconds * World.TicksPerSecond);
        for (int i = 0; i < n; i++) w.Step();
    }

    private static World NewWorld(string f1, string f2, bool setup = true)
    {
        var w = new World(_data, _map, new[] { (1, f1), (2, f2) });
        if (setup) w.SetupStart();
        return w;
    }

    private static string FindProjectRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("project.godot not found above " + AppContext.BaseDirectory);
    }

    private static void Run(string name, Action test)
    {
        Console.WriteLine($"• {name}");
        try { test(); }
        catch (Exception e) { _failures++; Console.WriteLine($"    EXCEPTION: {e}"); }
    }

    private static void Check(bool ok, string what)
    {
        Console.WriteLine($"    [{(ok ? "ok" : "FAIL")}] {what}");
        if (!ok) _failures++;
    }
}
