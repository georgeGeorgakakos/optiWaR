using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Scars of earlier fighting, laid on the map before the battle starts: shell craters, old
/// scorch marks and burnt-out vehicle hulks in the open ground between the bases, with the
/// occasional wreck still smoking. Purely cosmetic and seeded from the map, so every game on
/// a map looks the same. Maps set the amount with "battleDamage" (0 = pristine, 1 = heavy;
/// default 0.5). Nothing is placed near bases, oil, towns, water or roads into the bases.
/// </summary>
public static class MapDamage
{
    public static void Apply(World world, TerrainView terrain, Battlefield field)
    {
        var map = world.Map;
        float amount = Mathf.Clamp(map.BattleDamage, 0f, 1f);
        if (amount <= 0f || Rts.UI.Settings.Quality == 0) return;
        var t = world.Terrain;
        var rng = new RandomNumberGenerator { Seed = (ulong)(map.Seed * 7919 + 101) };
        float area = map.Width * map.Height;
        int craters = (int)(area / 420f * amount);
        int scorches = (int)(area / 1500f * amount);
        int wrecks = (int)(area / 2600f * amount);

        var bases = new List<Vector2>();
        foreach (var b in map.Bases)
        {
            bases.Add(new Vector2(b.X, b.Y));
            if (map.Mirror) bases.Add(new Vector2(map.Width - b.X, b.Y));
        }

        bool Clear(float x, float y, float margin, bool forestOk)
        {
            foreach (var b in bases) if (b.DistanceTo(new Vector2(x, y)) < 15f) return false;
            int r = Mathf.CeilToInt(margin);
            for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int cx = (int)x + dx, cy = (int)y + dy;
                if (cx < 1 || cy < 1 || cx >= map.Width - 1 || cy >= map.Height - 1) return false;
                var type = t.TypeAt(cx, cy);
                if (type is CellType.Grass or CellType.Rock or CellType.Beach) continue;
                if (type == CellType.Forest && forestOk) continue;
                return false;
            }
            return true;
        }

        Vector2? Spot(float margin, bool forestOk)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                float x = rng.RandfRange(2f, map.Width - 2f), y = rng.RandfRange(2f, map.Height - 2f);
                if (Clear(x, y, margin, forestOk)) return new Vector2(x, y);
            }
            return null;
        }

        // Craters come in clusters, like a barrage that walked across the field.
        int placed = 0;
        while (placed < craters)
        {
            if (Spot(2f, true) is not { } c) break;
            int n = rng.RandiRange(2, 5);
            for (int i = 0; i < n && placed < craters; i++, placed++)
            {
                var p = c + new Vector2(rng.RandfRange(-4f, 4f), rng.RandfRange(-4f, 4f));
                if (!Clear(p.X, p.Y, 1f, true)) continue;
                field.AddLastingCrater(new Vector3(p.X, 0, p.Y), rng.RandfRange(0.7f, 1.6f), rng.RandfRange(0f, 360f));
            }
        }
        for (int i = 0; i < scorches; i++)
            if (Spot(2f, false) is { } s)
                field.AddLastingScorch(new Vector3(s.X, 0, s.Y), rng.RandfRange(1.4f, 2.6f), rng.RandfRange(0f, 360f));

        // Burnt-out hulks of vehicles from every faction, half sunk into the ground.
        var hulls = world.Data.Entities
            .Where(d => d.Category == "Vehicle" && !d.Submarine && d.DomainKind == Domain.Land)
            .ToList();
        if (hulls.Count == 0) return;
        for (int i = 0; i < wrecks; i++)
        {
            if (Spot(2f, false) is not { } w) continue;
            var def = hulls[rng.RandiRange(0, hulls.Count - 1)];
            string style = world.Data.Factions.FirstOrDefault(f => f.Id == def.Faction)?.Style ?? "rugged";
            var model = ModelFactory.Build(def, style, new Color(0.2f, 0.2f, 0.2f));
            if (model.Root.FindChild("TeamRing", true, false) is Node ring) ring.QueueFree();
            Battlefield.Char(model.Root);
            var hulk = new Node3D { Name = "OldWreck" };
            hulk.AddChild(model.Root);
            float ground = terrain.GroundAt(new Vec2(w.X, w.Y));
            hulk.Position = new Vector3(w.X, ground - 0.06f, w.Y);
            hulk.RotationDegrees = new Vector3(rng.RandfRange(-7f, 7f), rng.RandfRange(0f, 360f), rng.RandfRange(-7f, 7f));
            if (model.Turret != null)
            {
                // Turret knocked askew, or blown off and lying beside the hull.
                if (rng.Randf() < 0.35f)
                {
                    model.Turret.Position += new Vector3(rng.RandfRange(-1.4f, 1.4f), -0.35f, rng.RandfRange(-1.4f, 1.4f));
                    model.Turret.RotationDegrees = new Vector3(rng.RandfRange(-25f, 25f), rng.RandfRange(0f, 360f), rng.RandfRange(60f, 120f));
                }
                else model.Turret.RotationDegrees = new Vector3(0, rng.RandfRange(-70f, 70f), 0);
            }
            if (rng.Randf() < 0.25f)
            {
                var smoke = Effects.Smoke(0.4f, true);
                smoke.Amount = Mathf.Max(4, smoke.Amount / 2);
                smoke.Position = new Vector3(0, 0.4f, 0);
                hulk.AddChild(smoke);
            }
            field.AddLasting(hulk);
            field.AddLastingScorch(new Vector3(w.X, 0, w.Y), def.Radius * 2.4f, rng.RandfRange(0f, 360f));
        }
    }
}
