using System;
using System.Collections.Generic;

namespace Rts.Sim;

/// <summary>
/// Walkability grid for one movement domain (land or sea), 1 cell = 1 world unit.
/// Static blocking comes from the terrain; dynamic blocking from buildings.
/// Cells next to obstacles carry an extra path cost so big units keep some distance from walls.
/// </summary>
public sealed class NavGrid
{
    public readonly int Width;
    public readonly int Height;
    public readonly Domain Domain;
    private readonly bool[] _static;
    private readonly int[] _dynamic;
    private readonly int[] _clearancePenalty;

    /// <summary>Changes whenever buildings are added/removed; cached flow fields compare against it.</summary>
    public int Version { get; private set; }

    public NavGrid(int width, int height, Domain domain, Func<int, int, bool> walkable)
    {
        Width = width;
        Height = height;
        Domain = domain;
        _static = new bool[width * height];
        _dynamic = new int[width * height];
        _clearancePenalty = new int[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            _static[Index(x, y)] = !walkable(x, y);
        BuildClearance();
    }

    public int Index(int x, int y) => y * Width + x;
    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public bool IsBlocked(int x, int y) => !InBounds(x, y) || _static[Index(x, y)] || _dynamic[Index(x, y)] > 0;
    public bool IsStaticBlocked(int x, int y) => !InBounds(x, y) || _static[Index(x, y)];
    public int Penalty(int x, int y) => _clearancePenalty[Index(x, y)];

    public (int x, int y) CellOf(Vec2 p) => ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));
    public static Vec2 CellCenter(int x, int y) => new(x + 0.5f, y + 0.5f);

    public bool IsWalkable(Vec2 p)
    {
        var (x, y) = CellOf(p);
        return !IsBlocked(x, y);
    }

    /// <summary>Marks a rectangle as occupied (+1) or freed (-1) by a building.</summary>
    public void Occupy(int x, int y, int w, int h, int delta)
    {
        for (int j = y; j < y + h; j++)
        for (int i = x; i < x + w; i++)
            if (InBounds(i, j)) _dynamic[Index(i, j)] = Math.Max(0, _dynamic[Index(i, j)] + delta);
        Version++;
    }

    private void BuildClearance()
    {
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            if (_static[Index(x, y)]) continue;
            int penalty = 0;
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                if (!IsStaticBlocked(x + dx, y + dy)) continue;
                int ring = Math.Max(Math.Abs(dx), Math.Abs(dy));
                penalty = Math.Max(penalty, ring == 1 ? 12 : 4);
            }
            _clearancePenalty[Index(x, y)] = penalty;
        }
    }

    /// <summary>Breadth-first search for the closest unblocked cell.</summary>
    public (int x, int y) NearestFree(int x, int y)
    {
        x = Math.Clamp(x, 0, Width - 1);
        y = Math.Clamp(y, 0, Height - 1);
        if (!IsBlocked(x, y)) return (x, y);
        var seen = new bool[Width * Height];
        var q = new Queue<(int, int)>();
        q.Enqueue((x, y));
        seen[Index(x, y)] = true;
        while (q.Count > 0)
        {
            var (cx, cy) = q.Dequeue();
            if (!IsBlocked(cx, cy)) return (cx, cy);
            foreach (var (dx, dy) in Dirs4)
            {
                int nx = cx + dx, ny = cy + dy;
                if (!InBounds(nx, ny) || seen[Index(nx, ny)]) continue;
                seen[Index(nx, ny)] = true;
                q.Enqueue((nx, ny));
            }
        }
        return (x, y);
    }

    public Vec2 NearestFreePoint(Vec2 p)
    {
        var (cx, cy) = CellOf(p);
        if (!IsBlocked(cx, cy)) return p;
        var (fx, fy) = NearestFree(cx, cy);
        return CellCenter(fx, fy);
    }

    /// <summary>
    /// True if a circle of the given radius can travel in a straight line from a to b
    /// without touching blocked cells (sampled along the centre line and both edges).
    /// </summary>
    public bool HasLineOfSight(Vec2 a, Vec2 b, float radius)
    {
        Vec2 d = b - a;
        float len = d.Length;
        if (len < 1e-4f) return IsWalkable(a);
        Vec2 dir = d / len;
        Vec2 side = dir.Perp * (radius * 0.9f);
        int steps = (int)MathF.Ceiling(len / 0.4f);
        for (int i = 0; i <= steps; i++)
        {
            Vec2 p = a + dir * (len * i / steps);
            if (!IsWalkable(p) || !IsWalkable(p + side) || !IsWalkable(p - side)) return false;
        }
        return true;
    }

    public static readonly (int dx, int dy)[] Dirs4 = { (1, 0), (-1, 0), (0, 1), (0, -1) };
    public static readonly (int dx, int dy)[] Dirs8 =
        { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) };
}
