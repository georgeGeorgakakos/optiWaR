using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Rts.Sim;

public enum Domain
{
    Land,
    Sea,
    Air,
}

[Flags]
public enum TargetMask
{
    None = 0,
    Ground = 1, // land units and buildings
    Air = 2,
    Sea = 4,
}

public sealed class WeaponDef
{
    public string Name { get; set; }
    public float Range { get; set; }
    public float Damage { get; set; }
    public float Cooldown { get; set; }
    public string DamageType { get; set; }
    public float AimToleranceDeg { get; set; } = 10f;
    public List<string> Targets { get; set; } = new() { "Ground" };
    /// <summary>Presentation hint: bullet, shell, rocket, missile, flak, bomb.</summary>
    public string Visual { get; set; } = "shell";
    /// <summary>The weapon is the unit itself (bomb boats): it hits once and is destroyed.</summary>
    public bool Suicide { get; set; }
    /// <summary>Blast radius around the target that also takes damage (falls off to half at the edge).</summary>
    public float Splash { get; set; }
    /// <summary>Sonar/depth charges: can find and hit submerged submarines.</summary>
    public bool AntiSub { get; set; }
    /// <summary>Overheating: after this many shots the gun pauses for BurstRest seconds (0 = fires steadily).</summary>
    public int Burst { get; set; }
    public float BurstRest { get; set; } = 2f;

    public float AimTolerance => AimToleranceDeg * SimMath.Deg2Rad;
    public TargetMask Mask { get; private set; }

    internal void Resolve()
    {
        Mask = TargetMask.None;
        foreach (var t in Targets) Mask |= Enum.Parse<TargetMask>(t, true);
    }

    public bool CanHit(Entity target)
    {
        if (target.IsBuilding) return (Mask & TargetMask.Ground) != 0;
        return target.Def.DomainKind switch
        {
            Domain.Air => (Mask & TargetMask.Air) != 0,
            Domain.Sea => (Mask & TargetMask.Sea) != 0,
            _ => (Mask & TargetMask.Ground) != 0,
        };
    }
}

/// <summary>Definition of a unit or building, loaded from data/rules.json.</summary>
public sealed class EntityDef
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Faction { get; set; }
    public string Kind { get; set; } = "Unit";          // Unit | Building
    public string Domain { get; set; } = "Land";        // Land | Sea | Air (units)
    public string Category { get; set; }                // Infantry | Vehicle | Aircraft | Ship | Structure
    public string Model { get; set; }                   // procedural model archetype
    /// <summary>Optional path to a .glb/.tscn model that replaces the procedural model.</summary>
    public string Glb { get; set; }
    /// <summary>Extra turn (degrees) for an imported model whose front isn't detected correctly; 180 flips it.</summary>
    public float GlbYaw { get; set; }
    /// <summary>Size multiplier for an imported model (1 = fitted to the unit's radius).</summary>
    public float GlbScale { get; set; } = 1f;
    /// <summary>Fraction of an imported model's height to sink below the ground/waterline (ship hulls, docks).</summary>
    public float GlbSink { get; set; }
    public string Description { get; set; } = "";
    public string Armor { get; set; }
    public float MaxHp { get; set; }
    public float Speed { get; set; }
    public float TurnRateDeg { get; set; } = 180f;
    public float TurretTurnRateDeg { get; set; }
    public float Radius { get; set; } = 0.8f;
    public int Cost { get; set; }
    public float BuildTime { get; set; } = 5f;
    public string Weapon { get; set; }
    public List<string> Requires { get; set; } = new();

    // Buildings
    public int[] Footprint { get; set; } = { 2, 2 };
    public int Power { get; set; }
    public List<string> Produces { get; set; } = new();
    /// <summary>Land (default), OilWell or Coast.</summary>
    public string Placement { get; set; } = "Land";
    public float BuildRadius { get; set; }
    public float OilPerSecond { get; set; }
    public bool IsRefinery { get; set; }
    public string FreeUnit { get; set; }

    // Units
    public int HarvestCapacity { get; set; }
    public float Altitude { get; set; } = 9f;
    /// <summary>Helicopters: can stop and hover instead of circling like a jet.</summary>
    public bool Hover { get; set; }
    /// <summary>Real size in metres (longest horizontal side incl. gun/rotor/wingspan, and width). Drives model size.</summary>
    public float RealLength { get; set; }
    public float RealWidth { get; set; }

    // Resolved
    public WeaponDef WeaponDef { get; internal set; }
    public bool IsBuilding => Kind == "Building";
    public Domain DomainKind { get; private set; }
    /// <summary>Ships: needs deep water (wide rivers and lakes), not just any navigable channel.</summary>
    public bool DeepDraft { get; set; }
    /// <summary>Submarines: hidden from the enemy while submerged; seen briefly after firing, or by anti-sub weapons.</summary>
    public bool Submarine { get; set; }
    /// <summary>Which navigation grid the unit moves on.</summary>
    public NavClass Nav => DomainKind switch
    {
        Rts.Sim.Domain.Air => NavClass.Air,
        Rts.Sim.Domain.Sea => DeepDraft ? NavClass.DeepSea : NavClass.Sea,
        _ => Category == "Infantry" ? NavClass.Foot : NavClass.Vehicle,
    };
    public int FootW => Footprint[0];
    public int FootH => Footprint[1];
    public float TurnRate => TurnRateDeg * SimMath.Deg2Rad;
    public float TurretTurnRate => (TurretTurnRateDeg > 0 ? TurretTurnRateDeg : TurnRateDeg) * SimMath.Deg2Rad;
    public bool HasTurret => TurretTurnRateDeg > 0;
    public bool IsHarvester => HarvestCapacity > 0;
    /// <summary>On-screen length of the model in map cells (0 = fit to Radius as before).</summary>
    public float DisplayLength { get; internal set; }
    /// <summary>On-screen height of infantry models in map cells (0 = from Radius).</summary>
    public float DisplayHeight { get; internal set; }
    /// <summary>Buildings: model drawn this much larger than the footprint (1 = exactly the footprint).</summary>
    public float BuildingVisualScale { get; internal set; } = 1f;

    internal void Resolve()
    {
        DomainKind = Enum.Parse<Domain>(Domain, true);
        if (IsBuilding) Radius = MathF.Max(FootW, FootH) * 0.5f;
    }
}

public sealed class StartUnit
{
    public string Role { get; set; }
    public int Count { get; set; } = 1;
}

public sealed class FactionDef
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Tagline { get; set; }
    /// <summary>Visual style: sleek | rugged | scrappy.</summary>
    public string Style { get; set; }
    /// <summary>Share of an enemy unit's cost paid out as oil to whoever destroys it (Sable Front: 0.25).</summary>
    public float Salvage { get; set; }
    public Dictionary<string, string> Roles { get; set; } = new();
    public List<StartUnit> StartUnits { get; set; } = new();

    public string Role(string role) => Roles.TryGetValue(role, out var id) ? id : null;
}

/// <summary>
/// Every gameplay number lives in data/rules.json, so balancing means editing data, not code.
/// </summary>
public sealed class GameData
{
    public float StartingOil { get; set; } = 5000;
    /// <summary>How many units a factory builds at the same time (1 = one after another).</summary>
    public int ProductionLines { get; set; } = 3;
    /// <summary>Infantry inside town buildings ("garrison").</summary>
    public GarrisonDef Garrison { get; set; } = new();
    /// <summary>High ground, cover and terrain speed.</summary>
    public BattlefieldDef Battlefield { get; set; } = new();
    /// <summary>Realistic armour: vehicles and ships take more damage from the side and rear.</summary>
    public ArmorFacingDef ArmorFacing { get; set; } = new();
    /// <summary>How real-world sizes map to the battlefield ("unitScale").</summary>
    public UnitScaleDef UnitScale { get; set; } = new();
    /// <summary>Units earn ranks from kills: Veteran, Elite, Heroic ("veterancy").</summary>
    public VeterancyDef Veterancy { get; set; } = new();
    public Dictionary<string, Dictionary<string, float>> ArmorTable { get; set; } = new();
    public Dictionary<string, WeaponDef> Weapons { get; set; } = new();
    public List<FactionDef> Factions { get; set; } = new();
    public List<EntityDef> Entities { get; set; } = new();

    private readonly Dictionary<string, EntityDef> _byId = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static GameData FromJson(string json)
    {
        var data = JsonSerializer.Deserialize<GameData>(json, JsonOptions)
                   ?? throw new InvalidOperationException("rules.json is empty");
        data.Resolve();
        return data;
    }

    private void Resolve()
    {
        foreach (var (key, w) in Weapons)
        {
            w.Name ??= key;
            w.Resolve();
        }
        foreach (var e in Entities)
        {
            e.Resolve();
            UnitScale.Apply(e);
            if (e.Weapon != null)
            {
                if (!Weapons.TryGetValue(e.Weapon, out var w))
                    throw new InvalidOperationException($"'{e.Id}' references unknown weapon '{e.Weapon}'");
                e.WeaponDef = w;
            }
            _byId[e.Id] = e;
        }
        foreach (var e in Entities)
        {
            foreach (var r in e.Requires)
                if (!_byId.ContainsKey(r)) throw new InvalidOperationException($"'{e.Id}' requires unknown '{r}'");
            if (e.FreeUnit != null && !_byId.ContainsKey(e.FreeUnit))
                throw new InvalidOperationException($"'{e.Id}' free unit '{e.FreeUnit}' unknown");
        }
        foreach (var f in Factions)
        foreach (var (role, id) in f.Roles)
            if (!_byId.ContainsKey(id)) throw new InvalidOperationException($"Faction '{f.Id}' role '{role}' → unknown '{id}'");
    }

    public EntityDef Entity(string id) =>
        _byId.TryGetValue(id, out var d) ? d : throw new KeyNotFoundException($"Unknown entity '{id}'");

    public bool TryEntity(string id, out EntityDef def) => _byId.TryGetValue(id, out def);

    public FactionDef Faction(string id) =>
        Factions.FirstOrDefault(f => f.Id == id) ?? throw new KeyNotFoundException($"Unknown faction '{id}'");

    public IEnumerable<EntityDef> EntitiesOf(string faction) => Entities.Where(e => e.Faction == faction);

    public float Multiplier(string armor, string damageType)
    {
        if (armor != null && damageType != null &&
            ArmorTable.TryGetValue(armor, out var row) && row.TryGetValue(damageType, out var m))
            return m;
        return 1f;
    }
}

// ------------------------------------------------------------------- map data

public sealed class CoastDef
{
    public float BaseY { get; set; } = 80;
    public float Amplitude { get; set; } = 4;
    public float Frequency { get; set; } = 0.06f;
    public float BayX { get; set; }
    public float BayWidth { get; set; }
    public float BayDepth { get; set; }
}

public sealed class HillDef
{
    public float Amplitude { get; set; } = 2f;
    public float Frequency { get; set; } = 0.05f;
}

public sealed class PointDef
{
    public float X { get; set; }
    public float Y { get; set; }
}

public sealed class CircleDef
{
    public float X { get; set; }
    public float Y { get; set; }
    public float R { get; set; }
}

public sealed class RectDef
{
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
}

public sealed class OilFieldDef
{
    public float X { get; set; }
    public float Y { get; set; }
    public float R { get; set; } = 4;
    public float Amount { get; set; } = 15000;
}

/// <summary>An inland lake: a (rotated) ellipse with a noisy shoreline. Deep enough for ships.</summary>
public sealed class LakeDef
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Rx { get; set; } = 10;
    public float Ry { get; set; } = 8;
    /// <summary>Rotation in degrees.</summary>
    public float Rotation { get; set; }
    /// <summary>How ragged the shoreline is (0 = perfect ellipse).</summary>
    public float Wobble { get; set; } = 0.18f;
}

/// <summary>A river along a polyline. Wide rivers (7+) have a navigable channel for ships.</summary>
public sealed class RiverDef
{
    public List<PointDef> Points { get; set; } = new();
    public float Width { get; set; } = 8;
    /// <summary>Meander strength in cells.</summary>
    public float Meander { get; set; } = 1.5f;
    /// <summary>False for shallow streams: ships can't sail them.</summary>
    public bool Navigable { get; set; } = true;
}

/// <summary>
/// A mountain. Peaks have an impassable rocky core and walkable slopes; plateaus have a flat,
/// walkable top ringed by cliffs and are reached by ramps (directions in degrees, 0 = east, 90 = south).
/// </summary>
public sealed class MountainDef
{
    public float X { get; set; }
    public float Y { get; set; }
    public float R { get; set; } = 12;
    public float Height { get; set; } = 6;
    /// <summary>Fraction of the radius that is impassable rock (peaks only).</summary>
    public float Core { get; set; } = 0.4f;
    public bool Plateau { get; set; }
    public List<float> Ramps { get; set; } = new();
    public float RampWidth { get; set; } = 7;
    public float RampLength { get; set; } = 12;
    /// <summary>Elliptical stretch along X (1 = round).</summary>
    public float Stretch { get; set; } = 1;
}

/// <summary>A crossing over water: "bridge" (ships pass underneath) or "ford" (shallow, blocks ships).</summary>
public sealed class BridgeDef
{
    public float X1 { get; set; }
    public float Y1 { get; set; }
    public float X2 { get; set; }
    public float Y2 { get; set; }
    public float Width { get; set; } = 3;
    public string Kind { get; set; } = "bridge";
    public bool IsFord => Kind == "ford";
}

/// <summary>A waterfall pouring off high ground into the water at (X, Y). Dir = flow direction in degrees.</summary>
public sealed class WaterfallDef
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Dir { get; set; } = 90;
    public float Width { get; set; } = 4;
    public float Height { get; set; } = 5;
}

public sealed class BaseDef
{
    public int Team { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
}

public sealed class MapDef
{
    public string Name { get; set; }
    public string Description { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int Seed { get; set; } = 1;
    /// <summary>When true, features listed for the west half are mirrored to the east half.</summary>
    public bool Mirror { get; set; } = true;
    public CoastDef Coast { get; set; } = new();
    public HillDef Hills { get; set; } = new();
    public List<BaseDef> Bases { get; set; } = new();
    public List<CircleDef> Forests { get; set; } = new();
    public List<RectDef> Rocks { get; set; } = new();
    public RectDef Town { get; set; }
    public List<PointDef> OilWells { get; set; } = new();
    public List<OilFieldDef> OilFields { get; set; } = new();
    /// <summary>False for land maps: lakes and streams are scenery, not a naval front.</summary>
    public bool Naval { get; set; } = true;
    /// <summary>More towns and villages (in addition to "town").</summary>
    public List<RectDef> Towns { get; set; } = new();
    /// <summary>Every town rectangle on the map (west half when mirrored).</summary>
    public IEnumerable<RectDef> AllTowns => Town == null ? Towns : new[] { Town }.Concat(Towns);
    /// <summary>Look of the ground: temperate, snow, desert, mediterranean, autumn, jungle, tundra,
    /// volcanic, savanna, alpine, steppe, wetland or urban (see Presentation/ThemeLook.cs).</summary>
    public string Theme { get; set; } = "temperate";
    /// <summary>Old craters, scorch marks and wrecks laid on the map before the battle (0..1, cosmetic).</summary>
    public float BattleDamage { get; set; } = 0.5f;
    /// <summary>Weather the map is played in when the player picks "Map default".</summary>
    public string Weather { get; set; }
    public List<LakeDef> Lakes { get; set; } = new();
    public List<RiverDef> Rivers { get; set; } = new();
    public List<MountainDef> Mountains { get; set; } = new();
    public List<BridgeDef> Bridges { get; set; } = new();
    public List<WaterfallDef> Waterfalls { get; set; } = new();

    public static MapDef FromJson(string json) =>
        JsonSerializer.Deserialize<MapDef>(json, GameData.JsonOptions)
        ?? throw new InvalidOperationException("map file is empty");
}

/// <summary>Directional armour settings from data/rules.json ("armorFacing").</summary>
/// <summary>
/// Garrisons: infantry can occupy the town's buildings. Inside, they take damage as the
/// armour class given here (so rifles barely scratch them while cannon, rockets and bombs
/// clear them out) and shoot further from the upper floors.
/// </summary>
public sealed class GarrisonDef
{
    public bool Enabled { get; set; } = true;
    /// <summary>Building floor area (cells) per soldier; capacity is clamped to MinCapacity..MaxCapacity.</summary>
    public float CellsPerSoldier { get; set; } = 4f;
    public int MinCapacity { get; set; } = 2;
    public int MaxCapacity { get; set; } = 6;
    /// <summary>Extra weapon range from the upper floors.</summary>
    public float RangeBonus { get; set; } = 2f;
    /// <summary>Armour class garrisoned infantry take damage as (from armorTable).</summary>
    public string Armor { get; set; } = "Structure";
    /// <summary>How close (cells) infantry must get to the walls to go in.</summary>
    public float EnterDistance { get; set; } = 1.6f;

    public int CapacityOf(TownBuilding b) => Math.Clamp((int)(b.W * b.H / MathF.Max(1f, CellsPerSoldier)), MinCapacity, MaxCapacity);
}

/// <summary>
/// Veterancy, Generals style. A unit earns experience equal to the cost of what it destroys
/// (times XpPerCost); it is promoted when its experience reaches a multiple of its own cost.
/// Each rank (index 0 = Rookie, 1 = Veteran, 2 = Elite, 3 = Heroic) changes damage dealt,
/// damage taken, reload time and self-repair.
/// </summary>
/// <summary>How the ground affects a fight (data/rules.json "battlefield").</summary>
public sealed class BattlefieldDef
{
    public bool Enabled { get; set; } = true;
    /// <summary>Ground height (above the lowland) that starts to count as high ground.</summary>
    public float HighGroundFrom { get; set; } = 1.2f;
    /// <summary>Extra weapon range per unit of height above that, up to MaxRangeBonus.</summary>
    public float RangePerHeight { get; set; } = 0.4f;
    public float MaxRangeBonus { get; set; } = 2.5f;
    /// <summary>Height difference that counts as firing down (or up) at someone.</summary>
    public float HeightDifference { get; set; } = 1.5f;
    public float DownhillDamage { get; set; } = 1.15f;
    public float UphillDamage { get; set; } = 0.85f;
    /// <summary>Damage infantry take from bullets, flak and rockets when in cover (forest, rocks, town, mountains).</summary>
    public float CoverDamage { get; set; } = 0.7f;
    /// <summary>Seconds a submarine stays visible after firing.</summary>
    public float SubmarineRevealSeconds { get; set; } = 4f;
}

public sealed class VeterancyDef
{
    public bool Enabled { get; set; } = true;
    /// <summary>Experience per oil of enemy value destroyed.</summary>
    public float XpPerCost { get; set; } = 1f;
    /// <summary>Experience needed for Veteran, Elite and Heroic, as multiples of the unit's own cost.</summary>
    public float[] Thresholds { get; set; } = { 1f, 2.5f, 5f };
    /// <summary>Lowest cost used for thresholds, so cheap infantry still need a few kills.</summary>
    public float MinCost { get; set; } = 300f;
    public string[] Names { get; set; } = { "Rookie", "Veteran", "Elite", "Heroic" };
    public float[] Damage { get; set; } = { 1f, 1.15f, 1.3f, 1.5f };
    public float[] DamageTaken { get; set; } = { 1f, 0.9f, 0.8f, 0.7f };
    public float[] Reload { get; set; } = { 1f, 0.95f, 0.9f, 0.8f };
    /// <summary>Self-repair, fraction of max health per second.</summary>
    public float[] Repair { get; set; } = { 0f, 0f, 0.005f, 0.015f };

    public const int MaxRank = 3;
    public float At(float[] table, int rank) => table == null || table.Length == 0 ? 1f : table[Math.Clamp(rank, 0, table.Length - 1)];
    public string Name(int rank) => Names != null && rank < Names.Length ? Names[rank] : $"Rank {rank}";

    /// <summary>Experience a unit of this cost needs to reach the given rank (1..3).</summary>
    public float XpFor(EntityDef def, int rank) => Thresholds[Math.Clamp(rank - 1, 0, Thresholds.Length - 1)] * Math.Max(def.Cost, MinCost);
}

public sealed class ArmorFacingDef
{
    public bool Enabled { get; set; }
    /// <summary>Damage multiplier for hits from the side (60-120 degrees off the nose).</summary>
    public float Side { get; set; } = 1.25f;
    /// <summary>Damage multiplier for hits from behind (more than 120 degrees off the nose).</summary>
    public float Rear { get; set; } = 1.6f;
}

/// <summary>
/// Real-world proportions, compressed so the battlefield stays playable: on-screen length =
/// Factor × metres^Exponent (ships use a flatter curve). A 1.8 m soldier, a 10 m tank and a
/// 250 m cruiser keep their order and look clearly different without the cruiser filling the map.
/// </summary>
public sealed class UnitScaleDef
{
    public bool Enabled { get; set; } = true;
    public float Factor { get; set; } = 0.9f;
    public float Exponent { get; set; } = 0.62f;
    public float ShipExponent { get; set; } = 0.5f;
    public float InfantryHeight { get; set; } = 0.8f;
    public float BuildingScale { get; set; } = 1.4f;
    /// <summary>Upper limit for ship collision radius, so big ships still fit through straits.</summary>
    public float MaxShipRadius { get; set; } = 2.0f;

    public float Display(float metres, bool ship) =>
        metres <= 0f ? 0f : Factor * MathF.Pow(metres, ship ? ShipExponent : Exponent);

    internal void Apply(EntityDef e)
    {
        if (!Enabled) return;
        if (e.IsBuilding)
        {
            e.BuildingVisualScale = BuildingScale;
            return;
        }
        if (e.Category == "Infantry")
        {
            e.DisplayHeight = InfantryHeight;
            return;
        }
        if (e.RealLength <= 0f) return;
        bool ship = e.DomainKind == Domain.Sea;
        e.DisplayLength = Display(e.RealLength, ship);
        float width = Display(e.RealWidth, ship);
        // Bigger models need a little more room: grow (never shrink) the collision radius.
        switch (e.DomainKind)
        {
            case Domain.Air:
                e.Radius = MathF.Max(e.Radius, e.DisplayLength * 0.2f);
                break;
            case Domain.Sea:
                e.Radius = MathF.Min(MathF.Max(e.Radius, width * 0.45f), MathF.Max(e.Radius, MaxShipRadius));
                break;
            default:
                e.Radius = MathF.Max(e.Radius, width * 0.45f);
                break;
        }
    }
}

/// <summary>
/// Movement classes: infantry can wade across fords that stop vehicles; big ships need deep water.
/// </summary>
public enum NavClass { Foot, Vehicle, Sea, DeepSea, Air }
