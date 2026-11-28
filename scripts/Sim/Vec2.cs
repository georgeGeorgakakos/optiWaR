using System;

namespace Rts.Sim;

/// <summary>
/// 2D vector used by the simulation (X = world X, Y = world Z).
/// The simulation never touches Godot types so it can run headless, in tests,
/// or on a dedicated server. Before adding lockstep multiplayer, swap the float
/// maths here for fixed-point to guarantee cross-machine determinism.
/// </summary>
public readonly struct Vec2 : IEquatable<Vec2>
{
    public readonly float X;
    public readonly float Y;

    public Vec2(float x, float y) { X = x; Y = y; }

    public static readonly Vec2 Zero = new(0f, 0f);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator -(Vec2 a) => new(-a.X, -a.Y);
    public static Vec2 operator *(Vec2 a, float s) => new(a.X * s, a.Y * s);
    public static Vec2 operator *(float s, Vec2 a) => new(a.X * s, a.Y * s);
    public static Vec2 operator /(Vec2 a, float s) => new(a.X / s, a.Y / s);

    public float LengthSq => X * X + Y * Y;
    public float Length => MathF.Sqrt(LengthSq);
    public float Angle => MathF.Atan2(Y, X);

    public Vec2 Normalized()
    {
        float l = Length;
        return l > 1e-6f ? new Vec2(X / l, Y / l) : Zero;
    }

    /// <summary>Perpendicular (rotated +90°).</summary>
    public Vec2 Perp => new(-Y, X);

    public static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
    public static float DistanceSq(Vec2 a, Vec2 b) => (a - b).LengthSq;
    public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;
    public static Vec2 FromAngle(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));

    public bool Equals(Vec2 o) => X == o.X && Y == o.Y;
    public override bool Equals(object obj) => obj is Vec2 v && Equals(v);
    public override int GetHashCode() => HashCode.Combine(X, Y);
    public override string ToString() => $"({X:0.00}, {Y:0.00})";
}

public static class SimMath
{
    public const float Pi = MathF.PI;
    public const float TwoPi = MathF.PI * 2f;
    public const float Deg2Rad = MathF.PI / 180f;

    /// <summary>Wraps an angle to (-PI, PI].</summary>
    public static float WrapAngle(float a)
    {
        while (a > Pi) a -= TwoPi;
        while (a <= -Pi) a += TwoPi;
        return a;
    }

    public static float AngleDiff(float from, float to) => WrapAngle(to - from);

    public static float RotateTowards(float current, float target, float maxDelta)
    {
        float d = AngleDiff(current, target);
        if (MathF.Abs(d) <= maxDelta) return WrapAngle(target);
        return WrapAngle(current + MathF.Sign(d) * maxDelta);
    }

    public static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
}
