using Godot;

namespace Rts.Presentation;

/// <summary>
/// Veterancy insignia drawn with lines (no font needed): one gold chevron for Veteran,
/// two for Elite, a star over two chevrons for Heroic. Used over units and in the info panel.
/// </summary>
public static class RankBadge
{
    public static readonly Color Gold = new(1f, 0.82f, 0.32f);
    public static readonly Color HeroicGold = new(1f, 0.92f, 0.55f);

    /// <summary>Draws the insignia centred on <paramref name="centre"/>; size is the chevron width in pixels.</summary>
    public static void Draw(CanvasItem ci, Vector2 centre, float size, int rank, float alpha = 1f)
    {
        if (rank <= 0) return;
        float w = size, h = size * 0.42f, gap = size * 0.32f, thick = Mathf.Max(1.6f, size * 0.17f);
        int chevrons = Mathf.Min(rank, 2);
        var colour = new Color(rank >= 3 ? HeroicGold : Gold, alpha);
        var shadow = new Color(0, 0, 0, 0.75f * alpha);
        float top = centre.Y - (chevrons - 1) * gap * 0.5f - h * 0.5f + (rank >= 3 ? size * 0.35f : 0f);
        for (int i = 0; i < chevrons; i++)
        {
            float y = top + i * gap;
            var pts = new[] { new Vector2(centre.X - w / 2f, y), new Vector2(centre.X, y + h), new Vector2(centre.X + w / 2f, y) };
            ci.DrawPolyline(Offset(pts, new Vector2(1, 1.5f)), shadow, thick + 1.5f, true);
            ci.DrawPolyline(pts, colour, thick, true);
        }
        if (rank >= 3)
        {
            var star = Star(new Vector2(centre.X, top - size * 0.42f), size * 0.42f, size * 0.18f);
            ci.DrawColoredPolygon(Offset(star, new Vector2(1, 1.5f)), shadow);
            ci.DrawColoredPolygon(star, colour);
        }
    }

    private static Vector2[] Offset(Vector2[] pts, Vector2 by)
    {
        var o = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++) o[i] = pts[i] + by;
        return o;
    }

    private static Vector2[] Star(Vector2 c, float outer, float inner)
    {
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = -Mathf.Pi / 2f + i * Mathf.Pi / 5f;
            float r = i % 2 == 0 ? outer : inner;
            pts[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        return pts;
    }

    /// <summary>Gold sparkle and a ring of light rising around a unit that was just promoted.</summary>
    public static Node3D PromotionEffect(Vector3 at, float radius)
    {
        var root = new SelfDestruct { Life = 2.2f, Position = at };
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            VertexColorUseAsAlbedo = true,
        };
        var ramp = new Gradient();
        ramp.SetColor(0, new Color(1f, 0.95f, 0.6f, 1f));
        ramp.SetColor(1, new Color(1f, 0.7f, 0.2f, 0f));
        root.AddChild(new CpuParticles3D
        {
            Amount = 40,
            Lifetime = 1.4f,
            OneShot = true,
            Explosiveness = 0.6f,
            Mesh = new QuadMesh { Size = Vector2.One * 0.14f },
            MaterialOverride = mat,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring,
            EmissionRingAxis = Vector3.Up,
            EmissionRingRadius = radius * 1.2f,
            EmissionRingInnerRadius = radius,
            EmissionRingHeight = 0.1f,
            Direction = Vector3.Up,
            Spread = 8f,
            InitialVelocityMin = 1.2f,
            InitialVelocityMax = 2.6f,
            Gravity = Vector3.Zero,
            ColorRamp = ramp,
            Emitting = true,
        });
        root.AddChild(Effects.Shockwave(Vector3.Up * 0.1f, radius * 2.2f, new Color(1f, 0.85f, 0.4f, 0.8f), 0.7f));
        if (Rts.UI.Settings.Quality >= 2) root.AddChild(Effects.Flash(new Color(1f, 0.85f, 0.45f), 2.5f, radius * 3f + 2f, 0.6f));
        return root;
    }
}
