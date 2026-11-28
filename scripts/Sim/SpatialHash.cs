using System;
using System.Collections.Generic;

namespace Rts.Sim;

/// <summary>
/// Uniform bucket grid for neighbour queries (collisions, target search).
/// Units are inserted in id order and buckets are scanned in a fixed order,
/// so query results are deterministic.
/// </summary>
public sealed class SpatialHash
{
    private readonly float _cellSize;
    private readonly int _cols;
    private readonly int _rows;
    private readonly List<Entity>[] _buckets;

    public SpatialHash(int worldWidth, int worldHeight, float cellSize = 4f)
    {
        _cellSize = cellSize;
        _cols = Math.Max(1, (int)MathF.Ceiling(worldWidth / cellSize));
        _rows = Math.Max(1, (int)MathF.Ceiling(worldHeight / cellSize));
        _buckets = new List<Entity>[_cols * _rows];
        for (int i = 0; i < _buckets.Length; i++) _buckets[i] = new List<Entity>(8);
    }

    public void Rebuild(IReadOnlyList<Entity> entities)
    {
        foreach (var b in _buckets) b.Clear();
        foreach (var e in entities)
        {
            if (!e.Alive) continue;
            _buckets[BucketOf(e.Pos)].Add(e);
        }
    }

    private int BucketOf(Vec2 p)
    {
        int cx = Math.Clamp((int)(p.X / _cellSize), 0, _cols - 1);
        int cy = Math.Clamp((int)(p.Y / _cellSize), 0, _rows - 1);
        return cy * _cols + cx;
    }

    /// <summary>Adds every live unit within radius of p to results (cleared first).</summary>
    public void Query(Vec2 p, float radius, List<Entity> results)
    {
        results.Clear();
        int x0 = Math.Clamp((int)((p.X - radius) / _cellSize), 0, _cols - 1);
        int x1 = Math.Clamp((int)((p.X + radius) / _cellSize), 0, _cols - 1);
        int y0 = Math.Clamp((int)((p.Y - radius) / _cellSize), 0, _rows - 1);
        int y1 = Math.Clamp((int)((p.Y + radius) / _cellSize), 0, _rows - 1);
        float r2 = radius * radius;
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
            foreach (var u in _buckets[y * _cols + x])
                if (u.Alive && Vec2.DistanceSq(u.Pos, p) <= r2)
                    results.Add(u);
    }
}
