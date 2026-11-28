using System;
using System.Collections.Generic;

namespace Rts.Sim;

/// <summary>
/// Flow field towards one target cell. Computed once (Dijkstra over the whole
/// grid) and shared by every unit heading to that destination, so a 50-unit
/// group costs the same as one unit.
/// </summary>
public sealed class FlowField
{
    public const int Unreachable = int.MaxValue;

    public readonly int TargetX;
    public readonly int TargetY;
    /// <summary>Grid version this field was computed for; stale once buildings change.</summary>
    public readonly int Version;
    private readonly NavGrid _grid;
    private readonly int[] _cost;
    private readonly int[] _next; // index of next cell towards the target, -1 for target/unreachable

    public FlowField(NavGrid grid, int targetX, int targetY)
    {
        _grid = grid;
        TargetX = targetX;
        TargetY = targetY;
        Version = grid.Version;
        int n = grid.Width * grid.Height;
        _cost = new int[n];
        _next = new int[n];
        Array.Fill(_cost, Unreachable);
        Array.Fill(_next, -1);
        Build();
    }

    private void Build()
    {
        var g = _grid;
        var pq = new PriorityQueue<int, int>();
        int start = g.Index(TargetX, TargetY);
        _cost[start] = 0;
        pq.Enqueue(start, 0);

        while (pq.TryDequeue(out int idx, out int c))
        {
            if (c > _cost[idx]) continue;
            int x = idx % g.Width, y = idx / g.Width;
            foreach (var (dx, dy) in NavGrid.Dirs8)
            {
                int nx = x + dx, ny = y + dy;
                if (g.IsBlocked(nx, ny)) continue;
                bool diagonal = dx != 0 && dy != 0;
                // No corner cutting: both orthogonal neighbours must be open.
                if (diagonal && (g.IsBlocked(x + dx, y) || g.IsBlocked(x, y + dy))) continue;
                int ni = g.Index(nx, ny);
                int nc = c + (diagonal ? 14 : 10) + g.Penalty(nx, ny);
                if (nc < _cost[ni])
                {
                    _cost[ni] = nc;
                    _next[ni] = idx; // integration field: neighbour points back toward where we came from
                    pq.Enqueue(ni, nc);
                }
            }
        }
    }

    public bool IsReachable(int x, int y) => _grid.InBounds(x, y) && _cost[_grid.Index(x, y)] != Unreachable;
    public bool IsStale => Version != _grid.Version;

    /// <summary>
    /// Steering direction from a world position. Looks a few cells ahead and
    /// picks the furthest one still in straight-line reach, which smooths out
    /// the 8-direction grid zig-zag.
    /// </summary>
    public Vec2 DirectionAt(Vec2 pos, float radius)
    {
        var (cx, cy) = _grid.CellOf(pos);
        if (!_grid.InBounds(cx, cy)) return Vec2.Zero;
        int idx = _grid.Index(cx, cy);

        if (_cost[idx] == Unreachable)
        {
            // Unit got pushed into a blocked/unreachable cell: head to the best neighbour.
            int best = -1, bestCost = Unreachable;
            foreach (var (dx, dy) in NavGrid.Dirs8)
            {
                int nx = cx + dx, ny = cy + dy;
                if (!_grid.InBounds(nx, ny)) continue;
                int ni = _grid.Index(nx, ny);
                if (_cost[ni] < bestCost) { bestCost = _cost[ni]; best = ni; }
            }
            if (best < 0) return Vec2.Zero;
            return (NavGrid.CellCenter(best % _grid.Width, best / _grid.Width) - pos).Normalized();
        }

        // Default aim is the target cell (used when we're already standing in it).
        Vec2 aim = NavGrid.CellCenter(TargetX, TargetY);
        int cur = idx;
        for (int step = 0; step < 6; step++)
        {
            int nxt = _next[cur];
            if (nxt < 0) break;
            Vec2 c = NavGrid.CellCenter(nxt % _grid.Width, nxt / _grid.Width);
            if (step > 0 && !_grid.HasLineOfSight(pos, c, radius)) break;
            aim = c;
            cur = nxt;
        }
        return (aim - pos).Normalized();
    }
}

/// <summary>Small cache so repeated orders to the same spot reuse the field.</summary>
public sealed class FlowFieldCache
{
    private readonly NavGrid _grid;
    private readonly int _capacity;
    private readonly Dictionary<int, FlowField> _fields = new();
    private readonly LinkedList<int> _order = new();

    public FlowFieldCache(NavGrid grid, int capacity = 48)
    {
        _grid = grid;
        _version = grid.Version;
        _capacity = capacity;
    }

    public int Count => _fields.Count;
    public NavGrid Grid => _grid;
    private int _version;

    public FlowField Get(int x, int y)
    {
        if (_version != _grid.Version)
        {
            _fields.Clear();
            _order.Clear();
            _version = _grid.Version;
        }
        int key = _grid.Index(x, y);
        if (_fields.TryGetValue(key, out var f))
        {
            _order.Remove(key);
            _order.AddLast(key);
            return f;
        }
        f = new FlowField(_grid, x, y);
        _fields[key] = f;
        _order.AddLast(key);
        if (_fields.Count > _capacity)
        {
            int oldest = _order.First!.Value;
            _order.RemoveFirst();
            _fields.Remove(oldest);
        }
        return f;
    }
}
