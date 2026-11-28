using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>Conversions between simulation space (X, Y on the ground) and Godot 3D space (X, Z).</summary>
public static class SimConvert
{
    public static Vector3 ToWorld(Vec2 v, float height = 0f) => new(v.X, height, v.Y);
    public static Vec2 ToSim(Vector3 v) => new(v.X, v.Z);

    /// <summary>Sim heading (radians, 0 = +X, counter-clockwise towards +Z) to Godot Y rotation.</summary>
    public static float HeadingToYaw(float heading) => -heading;

    public static Vec2 Lerp(Vec2 a, Vec2 b, float t) => a + (b - a) * t;
}
