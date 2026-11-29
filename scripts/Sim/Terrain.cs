using System;
using System.Collections.Generic;

namespace Rts.Sim;

public enum CellType : byte
{
    Grass,
    Beach,
    Water,
    Forest,
    Rock,
    Town,
    OilField,
    OilWell,
    /// <summary>Cliffs and rocky mountain cores: impassable, unbuildable.</summary>
    Mountain,
    /// <summary>Bridge deck over water: land units cross on top, ships sail underneath.</summary>
    Bridge,
    /// <summary>Shallow crossing: land units wade across, ships can't pass.</summary>
    Ford,
    /// <summary>White water at the foot of a waterfall: nobody passes.</summary>
    Falls,
}

public sealed class TownBuilding
{
    public int X, Y, W, H;
    public float Height;
    public int Variant;
}

public sealed class OilWell
{
    public int Index;
    public int X, Y;           // cell
    public int DerrickId;      // entity id of the derrick on it, 0 if free
    public Vec2 Centre => new(X + 0.5f, Y + 0.5f);
}

public sealed class OilField
{
    public int Index;
    public Vec2 Centre;
    public float Radius;
    public float Amount;
    public float Initial;
}

/// <summary>Deterministic value noise (no engine dependency, identical on every machine).</summary>
public static class Noise
{
    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 144269504);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    public static float Value(float x, float y, int seed)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = Smooth(x - x0), fy = Smooth(y - y0);
        float a = Hash(x0, y0, seed), b = Hash(x0 + 1, y0, seed);
        float c = Hash(x0, y0 + 1, seed), d = Hash(x0 + 1, y0 + 1, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy; // 0..1
    }

    /// <summary>Fractal noise in roughly -1..1.</summary>
    public static float Fbm(float x, float y, int seed, int octaves = 4)
    {
        float sum = 0, amp = 0.5f, freq = 1, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            sum += (Value(x * freq, y * freq, seed + i * 31) * 2f - 1f) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.03f;
        }
        return sum / norm;
    }
}

/// <summary>
/// The battlefield: coastline, hills, forests, rocks, a neutral town, oil wells and oil fields.
/// Generated deterministically from the map file, mirrored left/right so both sides are fair.
/// Heights are for visuals only; gameplay happens on the 2D cell grid.
/// </summary>
public sealed class Terrain
{
    public const float WaterLevel = -0.35f;

    public readonly int Width;
    public readonly int Height;
    public readonly CellType[] Types;
    public readonly List<TownBuilding> TownBuildings = new();
    public readonly List<OilWell> Wells = new();
    public readonly List<OilField> Fields = new();
    /// <summary>Bridges and fords with the mirrored copies included.</summary>
    public readonly List<BridgeDef> Bridges = new();
    /// <summary>Waterfalls with the mirrored copies included (presentation draws them).</summary>
    public readonly List<WaterfallDef> Falls = new();
    private readonly MapDef _map;

    /// <summary>Height of a bridge deck above the water (visual).</summary>
    public const float DeckHeight = 0.55f;

    public string Theme => string.IsNullOrEmpty(_map.Theme) ? "temperate" : _map.Theme;

    /// <summary>Ground height at each cell centre (for high ground).</summary>
    public float[] CellHeights { get; private set; }
    private bool[] _cover;
    private float[] _footSpeed, _wheelSpeed;

    public Terrain(MapDef map)
    {
        _map = map;
        foreach (var b in map.Bridges ?? new())
        {
            Bridges.Add(b);
            if (map.Mirror && MathF.Abs(map.Width - b.X1 - b.X1) + MathF.Abs(map.Width - b.X2 - b.X2) > 2f)
                Bridges.Add(new BridgeDef { X1 = map.Width - b.X1, Y1 = b.Y1, X2 = map.Width - b.X2, Y2 = b.Y2, Width = b.Width, Kind = b.Kind });
        }
        foreach (var f in map.Waterfalls ?? new())
        {
            Falls.Add(f);
            if (map.Mirror && MathF.Abs(map.Width - f.X - f.X) > 2f)
                Falls.Add(new WaterfallDef { X = map.Width - f.X, Y = f.Y, Dir = 180f - f.Dir, Width = f.Width, Height = f.Height });
        }
        Width = map.Width;
        Height = map.Height;
        Types = new CellType[Width * Height];
        Generate();
        BuildFieldTables();
    }

    /// <summary>Ground height at a point (cell-centre value; buildings and water count as their cell).</summary>
    public float HeightAt(Vec2 p) => InBounds((int)p.X, (int)p.Y) ? CellHeights[Index((int)p.X, (int)p.Y)] : 0f;

    /// <summary>Infantry here are in cover: in or next to forest, rocks, buildings or mountain rock.</summary>
    public bool CoverAt(Vec2 p) => InBounds((int)p.X, (int)p.Y) && _cover[Index((int)p.X, (int)p.Y)];

    /// <summary>Speed multiplier for the ground at a point: roads fast, sand, snow and fords slow.</summary>
    public float SpeedAt(Vec2 p, bool infantry)
    {
        if (!InBounds((int)p.X, (int)p.Y)) return 1f;
        int i = Index((int)p.X, (int)p.Y);
        return infantry ? _footSpeed[i] : _wheelSpeed[i];
    }

    private void BuildFieldTables()
    {
        int n = Width * Height;
        CellHeights = new float[n];
        _cover = new bool[n];
        _footSpeed = new float[n];
        _wheelSpeed = new float[n];
        float ground = Theme switch { "snow" or "tundra" => 0.85f, "desert" => 0.92f, "wetland" => 0.88f, "jungle" => 0.94f, _ => 1f };
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int i = Index(x, y);
            CellHeights[i] = GroundHeight(x + 0.5f, y + 0.5f);
            bool cover = false;
            for (int dy = -1; dy <= 1 && !cover; dy++)
            for (int dx = -1; dx <= 1 && !cover; dx++)
                cover = TypeAt(x + dx, y + dy) is CellType.Forest or CellType.Rock or CellType.Town or CellType.Mountain
                        && InBounds(x + dx, y + dy);
            _cover[i] = cover;
            (float foot, float wheel) = Types[i] switch
            {
                CellType.Town => (1.1f, 1.2f),        // paved streets
                CellType.Bridge => (1.05f, 1.15f),
                CellType.Beach => (0.9f, 0.8f),       // soft sand
                CellType.Ford => (0.6f, 0.5f),
                CellType.OilField => (0.9f, 0.85f),
                _ => (MathF.Min(1f, ground + 0.05f), ground),
            };
            _footSpeed[i] = foot;
            _wheelSpeed[i] = wheel;
        }
    }

    public int Index(int x, int y) => y * Width + x;
    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public CellType TypeAt(int x, int y) => InBounds(x, y) ? Types[Index(x, y)] : CellType.Rock;

    // ------------------------------------------------------------ continuous fields

    private float MirrorX(float x) => _map.Mirror ? MathF.Min(x, Width - x) : x;

    /// <summary>Y coordinate of the shoreline at a given x (sea is south, larger y).</summary>
    public float CoastY(float x)
    {
        var c = _map.Coast;
        float xm = MirrorX(x);
        float y = c.BaseY + c.Amplitude * Noise.Fbm(xm * c.Frequency, 3.7f, _map.Seed + 11, 3);
        if (c.BayWidth > 0)
        {
            float t = MathF.Abs(x - c.BayX) / (c.BayWidth * 0.5f);
            if (t < 1f) y -= c.BayDepth * (0.5f + 0.5f * MathF.Cos(t * MathF.PI));
        }
        return y;
    }

    /// <summary>Signed distance-like value: positive on land, negative in the sea, lakes and rivers.</summary>
    public float Shore(float x, float y) => MathF.Min(CoastY(x) - y, InlandShore(x, y));

    /// <summary>Distance-like value to the nearest lake or river (negative inside the water).</summary>
    public float InlandShore(float x, float y)
    {
        float best = 1e6f;
        if (_map.Lakes.Count == 0 && _map.Rivers.Count == 0) return best;
        float xm = MirrorX(x);
        for (int i = 0; i < _map.Lakes.Count; i++)
        {
            var l = _map.Lakes[i];
            float a = l.Rotation * SimMath.Pi / 180f;
            float dx = xm - l.X, dy = y - l.Y;
            float u = dx * MathF.Cos(a) + dy * MathF.Sin(a);
            float v = -dx * MathF.Sin(a) + dy * MathF.Cos(a);
            float q = MathF.Sqrt(u * u / (l.Rx * l.Rx) + v * v / (l.Ry * l.Ry));
            float e = 1f + l.Wobble * Noise.Fbm(xm * 0.11f, y * 0.11f, _map.Seed + 300 + i, 3);
            best = MathF.Min(best, (q - e) * MathF.Min(l.Rx, l.Ry));
        }
        for (int i = 0; i < _map.Rivers.Count; i++) best = MathF.Min(best, RiverShore(i, x, y));
        return best;
    }

    /// <summary>Distance-like value to one river (negative inside it).</summary>
    private float RiverShore(int i, float x, float y)
    {
        var r = _map.Rivers[i];
        if (r.Points.Count < 2) return 1e6f;
        float xm = MirrorX(x);
        float mx = xm + r.Meander * Noise.Fbm(xm * 0.06f, y * 0.06f, _map.Seed + 400 + i, 3);
        float my = y + r.Meander * Noise.Fbm(xm * 0.06f + 7.1f, y * 0.06f, _map.Seed + 410 + i, 3);
        float d = 1e6f;
        for (int k = 0; k + 1 < r.Points.Count; k++)
            d = MathF.Min(d, SegDist(mx, my, r.Points[k].X, r.Points[k].Y, r.Points[k + 1].X, r.Points[k + 1].Y));
        float half = r.Width * 0.5f * (1f + 0.12f * Noise.Fbm(xm * 0.09f, y * 0.09f, _map.Seed + 420 + i, 2));
        return d - half;
    }

    /// <summary>
    /// Downstream direction and speed of the river at a point (zero on lakes and the sea), for drawing
    /// the water. Rivers run in the order their points are listed in the map file.
    /// </summary>
    public (float dx, float dy, float speed) RiverFlow(float x, float y)
    {
        float xm = MirrorX(x);
        bool mirrored = _map.Mirror && x > Width * 0.5f;
        float best = 0.6f, bdx = 0, bdy = 0, speed = 0;
        for (int i = 0; i < _map.Rivers.Count; i++)
        {
            var r = _map.Rivers[i];
            float s = RiverShore(i, x, y);
            if (s > best) continue;
            float mx = xm + r.Meander * Noise.Fbm(xm * 0.06f, y * 0.06f, _map.Seed + 400 + i, 3);
            float my = y + r.Meander * Noise.Fbm(xm * 0.06f + 7.1f, y * 0.06f, _map.Seed + 410 + i, 3);
            float nd = 1e6f;
            for (int k = 0; k + 1 < r.Points.Count; k++)
            {
                var a = r.Points[k]; var b = r.Points[k + 1];
                float d = SegDist(mx, my, a.X, a.Y, b.X, b.Y);
                if (d >= nd) continue;
                nd = d;
                float len = MathF.Max(0.001f, MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)));
                bdx = (b.X - a.X) / len; bdy = (b.Y - a.Y) / len;
            }
            best = s;
            // Narrow streams run faster; the edges of a river are slower than the middle.
            speed = (r.Width < 7f ? 1f : 0.7f) * SimMath.Clamp(-s / (r.Width * 0.5f) + 0.3f, 0.2f, 1f);
        }
        if (mirrored) bdx = -bdx;
        return (bdx, bdy, speed);
    }

    /// <summary>Water cells too shallow for ships (streams marked not navigable).</summary>
    private bool[] _shallow;

    /// <summary>Shore value from the sea, lakes and every river but one.</summary>
    private float InlandShoreExcept(int river, float x, float y)
    {
        float best = CoastY(x) - y;
        float xm = MirrorX(x);
        for (int i = 0; i < _map.Lakes.Count; i++)
        {
            var l = _map.Lakes[i];
            float a = l.Rotation * SimMath.Pi / 180f;
            float dx = xm - l.X, dy = y - l.Y;
            float u = dx * MathF.Cos(a) + dy * MathF.Sin(a);
            float v = -dx * MathF.Sin(a) + dy * MathF.Cos(a);
            float q = MathF.Sqrt(u * u / (l.Rx * l.Rx) + v * v / (l.Ry * l.Ry));
            float e = 1f + l.Wobble * Noise.Fbm(xm * 0.11f, y * 0.11f, _map.Seed + 300 + i, 3);
            best = MathF.Min(best, (q - e) * MathF.Min(l.Rx, l.Ry));
        }
        for (int i = 0; i < _map.Rivers.Count; i++) if (i != river) best = MathF.Min(best, RiverShore(i, x, y));
        return best;
    }

    /// <summary>Raw mountain height (before shore and base flattening). Core = inside a peak's impassable rock.</summary>
    public float MountainHeight(float x, float y, out bool core)
    {
        core = false;
        if (_map.Mountains.Count == 0) return 0f;
        float xm = MirrorX(x);
        float best = 0f;
        for (int i = 0; i < _map.Mountains.Count; i++)
        {
            var m = _map.Mountains[i];
            float dx = (xm - m.X) / MathF.Max(0.2f, m.Stretch), dy = y - m.Y;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d > m.R * 1.2f + m.RampLength + 4f) continue;
            float rn = m.R * (1f + 0.1f * Noise.Fbm(xm * 0.09f, y * 0.09f, _map.Seed + 500 + i, 3));
            float h;
            if (!m.Plateau)
            {
                float t = d / rn;
                if (t >= 1f) continue;
                float ridge = 0.8f + 0.4f * Noise.Value(xm * 0.18f, y * 0.18f, _map.Seed + 520 + i);
                h = m.Height * SmoothStep(1f, 0f, t) * ridge;
                if (t < m.Core * (0.85f + 0.3f * Noise.Value(xm * 0.3f, y * 0.3f, _map.Seed + 530 + i))) core = true;
            }
            else
            {
                h = m.Height * SmoothStep(rn, rn - 3.2f, d);
                foreach (var deg in m.Ramps)
                {
                    float a = deg * SimMath.Pi / 180f;
                    float ax = MathF.Cos(a), ay = MathF.Sin(a);
                    float along = dx * ax + dy * ay, lat = MathF.Abs(-dx * ay + dy * ax);
                    if (along <= 0f) continue;
                    float w = SmoothStep(m.RampWidth * 0.5f + 1.8f, m.RampWidth * 0.5f, lat);
                    h = MathF.Max(h, w * m.Height * SmoothStep(m.R + m.RampLength, m.R - 2.5f, along));
                }
                h *= 1f + 0.05f * Noise.Fbm(xm * 0.2f, y * 0.2f, _map.Seed + 540 + i, 2);
            }
            best = MathF.Max(best, h);
        }
        return best;
    }

    private float BaseFlatten(float x, float y)
    {
        float flatten = 1f;
        foreach (var b in _map.Bases) flatten = MathF.Min(flatten, SmoothStep(13f, 22f, Dist(x, y, b.X, b.Y)));
        return flatten;
    }

    /// <summary>Visual ground height at a world position (land up to ~3, mountains higher, sea floor down to ~-3).</summary>
    public float GroundHeight(float x, float y)
    {
        float s = Shore(x, y);
        if (s < 0f)
        {
            float bed = -0.1f - 2.8f * SmoothStep(0f, 7f, -s);
            foreach (var b in Bridges)
                if (b.IsFord && SegDist(x, y, b.X1, b.Y1, b.X2, b.Y2) < b.Width * 0.5f + 1.5f)
                    bed = MathF.Max(bed, WaterLevel - 0.12f - 0.25f * SmoothStep(b.Width * 0.5f, b.Width * 0.5f + 1.5f, SegDist(x, y, b.X1, b.Y1, b.X2, b.Y2)));
            return bed;
        }

        float xm = MirrorX(x);
        var h = _map.Hills;
        float hill = Noise.Fbm(xm * h.Frequency, y * h.Frequency, _map.Seed + 101, 4);
        hill = MathF.Max(0f, hill + 0.15f) * h.Amplitude * 1.6f;
        float baseFlat = BaseFlatten(x, y);
        float flatten = baseFlat;
        foreach (var w in Wells) flatten = MathF.Min(flatten, SmoothStep(2f, 5f, Dist(x, y, w.X + 0.5f, w.Y + 0.5f)));
        foreach (var f in Fields) flatten = MathF.Min(flatten, SmoothStep(f.Radius, f.Radius + 4f, Dist(x, y, f.Centre.X, f.Centre.Y)));
        foreach (var town in _map.AllTowns)
        {
            float tx = MathF.Max(0, MathF.Max(town.X - xm, xm - (town.X + town.W)));
            float ty = MathF.Max(0, MathF.Max(town.Y - y, y - (town.Y + town.H)));
            flatten = MathF.Min(flatten, SmoothStep(1f, 6f, MathF.Sqrt(tx * tx + ty * ty)));
        }
        float landBase = 0.15f + 0.25f * SmoothStep(0f, 4f, s);
        float mountain = _map.Mountains.Count == 0 ? 0f : MountainHeight(x, y, out _) * baseFlat * SmoothStep(0.2f, 2.2f, s);
        return landBase + hill * flatten * SmoothStep(2f, 10f, s) + mountain;
    }

    /// <summary>Bilinear-free sampling helper for presentation (same as GroundHeight but never below water).</summary>
    public float SurfaceHeight(float x, float y) => MathF.Max(GroundHeight(x, y), WaterLevel);

    // ------------------------------------------------------------------ generation

    private void Generate()
    {
        // 1. Wells and fields first (they flatten terrain and are excluded from other features).
        foreach (var p in MirrorPoints(_map.OilWells))
            Wells.Add(new OilWell { Index = Wells.Count, X = (int)p.X, Y = (int)p.Y });
        foreach (var f in _map.OilFields)
        {
            foreach (var x in MirrorXs(f.X))
                Fields.Add(new OilField { Index = Fields.Count, Centre = new Vec2(x, f.Y), Radius = f.R, Amount = f.Amount, Initial = f.Amount });
        }

        // 2. Base terrain: sea / beach / grass.
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            float s = Shore(x + 0.5f, y + 0.5f);
            Types[Index(x, y)] = s < 0f ? CellType.Water : s < 2.5f ? CellType.Beach : CellType.Grass;
        }

        // 2a. Shallow streams: water, but ships can't use them.
        for (int i = 0; i < _map.Rivers.Count; i++)
        {
            if (_map.Rivers[i].Navigable) continue;
            _shallow ??= new bool[Width * Height];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (Types[Index(x, y)] == CellType.Water && RiverShore(i, x + 0.5f, y + 0.5f) < 0.6f && InlandShoreExcept(i, x + 0.5f, y + 0.5f) > -1.2f)
                    _shallow[Index(x, y)] = true;
        }

        // 2b. Mountains: rocky peak cores and anything too steep to climb (cliffs, ramp sides).
        //     Cliff lines are thickened by a cell so they're solid walls, never diagonal leaks.
        if (_map.Mountains.Count > 0)
        {
            var grad = new float[Width * Height];
            var blocked = new bool[Width * Height];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int i = Index(x, y);
                if (Types[i] == CellType.Water) continue;
                float cx = x + 0.5f, cy = y + 0.5f;
                if (MountainHeight(cx, cy, out bool core) < 0.25f) continue;
                float gx = GroundHeight(cx + 0.5f, cy) - GroundHeight(cx - 0.5f, cy);
                float gy = GroundHeight(cx, cy + 0.5f) - GroundHeight(cx, cy - 0.5f);
                grad[i] = MathF.Sqrt(gx * gx + gy * gy);
                blocked[i] = core || grad[i] > 0.85f;
            }
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int i = Index(x, y);
                if (Types[i] == CellType.Water) continue;
                bool wall = blocked[i];
                if (!wall && grad[i] > 0.4f)
                    foreach (var (dx, dy) in NavGrid.Dirs4)
                        if (InBounds(x + dx, y + dy) && blocked[Index(x + dx, y + dy)]) { wall = true; break; }
                if (wall) Types[i] = CellType.Mountain;
            }
        }

        // 2c. Bridges and fords over water, white water under waterfalls.
        foreach (var b in Bridges)
        {
            int x0 = (int)MathF.Floor(MathF.Min(b.X1, b.X2) - b.Width), x1 = (int)MathF.Ceiling(MathF.Max(b.X1, b.X2) + b.Width);
            int y0 = (int)MathF.Floor(MathF.Min(b.Y1, b.Y2) - b.Width), y1 = (int)MathF.Ceiling(MathF.Max(b.Y1, b.Y2) + b.Width);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (!InBounds(x, y)) continue;
                if (SegDist(x + 0.5f, y + 0.5f, b.X1, b.Y1, b.X2, b.Y2) > b.Width * 0.5f) continue;
                int i = Index(x, y);
                if (Types[i] == CellType.Water) Types[i] = b.IsFord ? CellType.Ford : CellType.Bridge;
                else if (Types[i] == CellType.Mountain) Types[i] = CellType.Beach; // bridge abutments stay open
            }
        }
        foreach (var f in Falls)
        {
            int r = (int)MathF.Ceiling(f.Width * 0.5f + 2f);
            for (int y = (int)f.Y - r; y <= (int)f.Y + r; y++)
            for (int x = (int)f.X - r; x <= (int)f.X + r; x++)
                if (InBounds(x, y) && Types[Index(x, y)] == CellType.Water && Dist(x + 0.5f, y + 0.5f, f.X, f.Y) <= f.Width * 0.5f + 1.5f)
                    Types[Index(x, y)] = CellType.Falls;
        }

        // 3. Forests (noisy edges), rocks, town — only on dry grass, away from bases.
        foreach (var c in MirrorCircles(_map.Forests))
        {
            int r = (int)MathF.Ceiling(c.R + 1);
            for (int y = (int)c.Y - r; y <= (int)c.Y + r; y++)
            for (int x = (int)c.X - r; x <= (int)c.X + r; x++)
            {
                if (!InBounds(x, y) || Types[Index(x, y)] != CellType.Grass) continue;
                float d = Dist(x + 0.5f, y + 0.5f, c.X, c.Y);
                float edge = c.R * (0.75f + 0.45f * Noise.Value(MirrorX(x + 0.5f) * 0.4f, (y + 0.5f) * 0.4f, _map.Seed + 7));
                if (d < edge && !NearBase(x, y, 12f)) Types[Index(x, y)] = CellType.Forest;
            }
        }
        foreach (var rect in MirrorRects(_map.Rocks)) Fill(rect, CellType.Rock);
        int variant = 0;
        foreach (var town in _map.AllTowns) BuildTown(town, ref variant);

        // 4. Oil fields and wells (override features, never on water).
        foreach (var f in Fields)
        {
            int r = (int)MathF.Ceiling(f.Radius);
            for (int y = (int)f.Centre.Y - r; y <= (int)f.Centre.Y + r; y++)
            for (int x = (int)f.Centre.X - r; x <= (int)f.Centre.X + r; x++)
                if (InBounds(x, y) && !IsWaterCell(x, y) && Dist(x + 0.5f, y + 0.5f, f.Centre.X, f.Centre.Y) <= f.Radius)
                    Types[Index(x, y)] = CellType.OilField;
        }
        foreach (var w in Wells)
        {
            // Clear a 4x4 pad around each well so a derrick always fits.
            for (int y = w.Y - 2; y <= w.Y + 2; y++)
            for (int x = w.X - 2; x <= w.X + 2; x++)
                if (InBounds(x, y) && Types[Index(x, y)] is CellType.Forest or CellType.Rock or CellType.Town or CellType.Mountain)
                    Types[Index(x, y)] = CellType.Grass;
            Types[Index(w.X, w.Y)] = CellType.OilWell;
        }

        // 5. Map border is impassable rock so nothing hugs the edge.
        for (int x = 0; x < Width; x++)
        {
            if (!IsWaterCell(x, 0)) Types[Index(x, 0)] = CellType.Rock;
        }
        for (int y = 0; y < Height; y++)
        {
            if (!IsWaterCell(0, y)) Types[Index(0, y)] = CellType.Rock;
            if (!IsWaterCell(Width - 1, y)) Types[Index(Width - 1, y)] = CellType.Rock;
        }
    }

    private void BuildTown(RectDef t, ref int v)
    {
        var buildings = new List<TownBuilding>();
        int block = 7, street = 2;
        for (int by = t.Y; by + block <= t.Y + t.H; by += block + street)
        for (int bx = t.X; bx + block <= t.X + t.W; bx += block + street)
        {
            // Two or three houses per block, deterministic per block.
            float r1 = Noise.Value(bx * 0.37f, by * 0.37f, _map.Seed + 21);
            float r2 = Noise.Value(bx * 0.53f, by * 0.29f, _map.Seed + 22);
            int splitX = 3 + (int)(r1 * 2);
            int splitY = 3 + (int)(r2 * 2);
            buildings.Add(new TownBuilding { X = bx, Y = by, W = splitX, H = splitY, Height = 3f + r1 * 5f, Variant = v++ });
            buildings.Add(new TownBuilding { X = bx + splitX + 1, Y = by, W = block - splitX - 1, H = splitY + 1, Height = 2.5f + r2 * 3f, Variant = v++ });
            buildings.Add(new TownBuilding { X = bx, Y = by + splitY + 1, W = block, H = block - splitY - 1, Height = 2.5f + (1 - r1) * 4f, Variant = v++ });
        }
        foreach (var b in buildings)
        {
            if (b.W <= 0 || b.H <= 0) continue;
            AddTownBuilding(b);
            if (_map.Mirror)
                AddTownBuilding(new TownBuilding { X = Width - b.X - b.W, Y = b.Y, W = b.W, H = b.H, Height = b.Height, Variant = b.Variant + 10000 });
        }
    }

    private void AddTownBuilding(TownBuilding b)
    {
        for (int y = b.Y; y < b.Y + b.H; y++)
        for (int x = b.X; x < b.X + b.W; x++)
            if (!InBounds(x, y) || IsWaterCell(x, y) || Types[Index(x, y)] == CellType.Mountain) return;
        TownBuildings.Add(b);
        Fill(new RectDef { X = b.X, Y = b.Y, W = b.W, H = b.H }, CellType.Town);
    }

    private void Fill(RectDef r, CellType type)
    {
        for (int y = r.Y; y < r.Y + r.H; y++)
        for (int x = r.X; x < r.X + r.W; x++)
            if (InBounds(x, y) && !IsWaterCell(x, y) && !NearBase(x, y, 12f))
                Types[Index(x, y)] = type;
    }

    private bool NearBase(int x, int y, float r)
    {
        foreach (var b in _map.Bases)
            if (Dist(x + 0.5f, y + 0.5f, b.X, b.Y) < r) return true;
        return false;
    }

    // ---------------------------------------------------------------- mirroring

    private IEnumerable<float> MirrorXs(float x)
    {
        yield return x;
        if (_map.Mirror && MathF.Abs(Width - x - x) > 1f) yield return Width - x; // centre features aren't doubled
    }

    private IEnumerable<PointDef> MirrorPoints(IEnumerable<PointDef> pts)
    {
        foreach (var p in pts)
        {
            yield return p;
            if (_map.Mirror && MathF.Abs(Width - 1 - p.X - p.X) >= 1f)
                yield return new PointDef { X = Width - 1 - p.X, Y = p.Y }; // cell-exact mirror
        }
    }

    private IEnumerable<CircleDef> MirrorCircles(IEnumerable<CircleDef> cs)
    {
        foreach (var c in cs)
        foreach (var x in MirrorXs(c.X))
            yield return new CircleDef { X = x, Y = c.Y, R = c.R };
    }

    private IEnumerable<RectDef> MirrorRects(IEnumerable<RectDef> rs)
    {
        foreach (var r in rs)
        {
            yield return r;
            if (_map.Mirror) yield return new RectDef { X = Width - r.X - r.W, Y = r.Y, W = r.W, H = r.H };
        }
    }

    // -------------------------------------------------------------------- helpers

    public static float SmoothStep(float a, float b, float x)
    {
        float t = SimMath.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private bool IsWaterCell(int x, int y) => TypeAt(x, y) is CellType.Water or CellType.Bridge or CellType.Ford or CellType.Falls;

    /// <summary>Distance from a point to a line segment.</summary>
    public static float SegDist(float px, float py, float ax, float ay, float bx, float by)
    {
        float vx = bx - ax, vy = by - ay;
        float len2 = vx * vx + vy * vy;
        float t = len2 < 1e-6f ? 0f : SimMath.Clamp(((px - ax) * vx + (py - ay) * vy) / len2, 0f, 1f);
        return Dist(px, py, ax + vx * t, ay + vy * t);
    }

    private static float Dist(float x0, float y0, float x1, float y1)
    {
        float dx = x0 - x1, dy = y0 - y1;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    public bool IsLandWalkable(int x, int y) =>
        TypeAt(x, y) is CellType.Grass or CellType.Beach or CellType.OilField or CellType.OilWell or CellType.Bridge or CellType.Ford;

    /// <summary>Vehicles: land, bridges, but not fords (stepping stones are for infantry).</summary>
    public bool IsVehicleWalkable(int x, int y) => IsLandWalkable(x, y) && TypeAt(x, y) != CellType.Ford;

    /// <summary>Deep water for destroyers and battleships: the middle of lakes, wide rivers and the sea.</summary>
    public bool IsDeepNavigable(int x, int y) => IsSeaNavigable(x, y) && Shore(x + 0.5f, y + 0.5f) <= DeepWater;

    /// <summary>Shore value at which water counts as deep enough for big ships.</summary>
    public const float DeepWater = -2.2f;

    public bool IsBuildable(int x, int y) => TypeAt(x, y) is CellType.Grass or CellType.Beach;

    /// <summary>Ships need open water a little away from the beach.</summary>
    public bool IsSeaNavigable(int x, int y) =>
        TypeAt(x, y) is CellType.Water or CellType.Bridge && Shore(x + 0.5f, y + 0.5f) <= -1.2f && (_shallow == null || !_shallow[Index(x, y)]);

    /// <summary>True on a bridge deck (land units are drawn on top of it).</summary>
    public bool IsBridge(int x, int y) => TypeAt(x, y) == CellType.Bridge;
}
