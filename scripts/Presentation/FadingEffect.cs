using Godot;

namespace Rts.Presentation;

/// <summary>Short-lived visual effects. Purely cosmetic — the sim has already applied the damage.</summary>
public partial class FadingEffect : Node3D
{
    private float _life;
    private float _age;
    private StandardMaterial3D _mat;
    private Vector3 _startScale;
    private Vector3 _endScale;
    private Color _color;

    public static FadingEffect Tracer(Vector3 from, Vector3 to, Color color, float thickness, float life)
    {
        var fx = new FadingEffect { _life = life, _color = color };
        fx._mat = Materials.Glow(color);
        float len = from.DistanceTo(to);
        var mi = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(thickness, thickness, len) },
            MaterialOverride = fx._mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        fx.AddChild(mi);
        fx.Position = (from + to) * 0.5f;
        fx._startScale = fx._endScale = Vector3.One;
        fx._lookTarget = to;
        return fx;
    }

    public static FadingEffect Burst(Vector3 at, Color color, float startRadius, float endRadius, float life)
    {
        var fx = new FadingEffect { _life = life, _color = color };
        fx._mat = Materials.Glow(color);
        fx.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 16, Rings = 8 },
            MaterialOverride = fx._mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        fx.Position = at;
        fx._startScale = Vector3.One * startRadius;
        fx._endScale = Vector3.One * endRadius;
        fx.Scale = fx._startScale;
        return fx;
    }

    public static FadingEffect Marker(Vector3 at, Color color)
    {
        var fx = new FadingEffect { _life = 0.55f, _color = color };
        fx._mat = Materials.Glow(color);
        fx.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.85f, OuterRadius = 1f, Rings = 32, RingSegments = 6 },
            MaterialOverride = fx._mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        fx.Position = at + Vector3.Up * 0.06f;
        fx._startScale = new Vector3(1.4f, 0.15f, 1.4f);
        fx._endScale = new Vector3(0.3f, 0.15f, 0.3f);
        fx.Scale = fx._startScale;
        return fx;
    }

    private Vector3? _lookTarget;

    public override void _Ready()
    {
        if (_lookTarget is { } t && !t.IsEqualApprox(GlobalPosition))
            LookAt(t, Mathf.Abs((t - GlobalPosition).Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        float k = Mathf.Clamp(_age / _life, 0f, 1f);
        Scale = _startScale.Lerp(_endScale, k);
        _mat.AlbedoColor = new Color(_color, _color.A * (1f - k));
        if (_age >= _life) QueueFree();
    }
}
