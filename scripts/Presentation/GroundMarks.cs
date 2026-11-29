using System;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// A battle-long record of what happened to the ground, painted into one small texture
/// (4 pixels per cell) that the terrain and grass shaders read:
///   R = tank tracks and worn ground (fades over a couple of minutes),
///   G = scorch from explosions and fires (fades slowly),
///   B = flattened grass (under buildings, where vehicles drove; grass springs back).
/// Painting happens on the CPU a few times a second and costs one small upload.
/// </summary>
public partial class GroundMarks : Node
{
    public static GroundMarks Instance { get; private set; }

    private const int PerCell = 4;
    private int _w, _h;
    private byte[] _px;            // RGB8
    private Image _image;
    public ImageTexture Texture { get; private set; }
    private World _world;
    private float _stampTimer, _fadeTimer;
    private bool _dirty;

    public static GroundMarks Create(World world)
    {
        var g = new GroundMarks { Name = "GroundMarks", _world = world };
        g._w = world.Map.Width * PerCell;
        g._h = world.Map.Height * PerCell;
        g._px = new byte[g._w * g._h * 3];
        g._image = Image.CreateFromData(g._w, g._h, false, Image.Format.Rgb8, g._px);
        g.Texture = ImageTexture.CreateFromImage(g._image);
        return g;
    }

    public override void _Ready() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>A blackened patch from an explosion or fire.</summary>
    public void Scorch(Vector3 at, float radius, float strength = 1f)
    {
        Disc(at.X, at.Z, radius, 1, strength, soft: true);
        Disc(at.X, at.Z, radius * 1.3f, 2, 1f, soft: true); // blast flattens the grass too
    }

    public override void _Process(double delta)
    {
        if (_world == null) return;
        float dt = (float)delta;
        _stampTimer += dt;
        _fadeTimer += dt;
        if (_stampTimer >= 0.2f)
        {
            _stampTimer = 0f;
            foreach (var e in _world.Entities)
            {
                if (!e.Alive) continue;
                if (e.IsBuilding)
                {
                    // Keep grass down under buildings (cheap: only every few stamps).
                    if (Engine.GetProcessFrames() % 5 == 0)
                        Rect(e.CellX, e.CellY, e.Def.FootW, e.Def.FootH, 2, 255);
                    continue;
                }
                if (e.Domain != Domain.Land || !e.IsMoving) continue;
                if (e.Def.Category == "Infantry")
                {
                    Disc(e.Pos.X, e.Pos.Y, 0.25f, 2, 0.25f, soft: false);
                    continue;
                }
                // Two ruts, one under each track/wheel line.
                float h = e.Heading;
                float sx = -MathF.Sin(h), sy = MathF.Cos(h);
                float half = e.Def.Radius * 0.55f;
                Disc(e.Pos.X + sx * half, e.Pos.Y + sy * half, 0.18f, 0, 0.3f, soft: false);
                Disc(e.Pos.X - sx * half, e.Pos.Y - sy * half, 0.18f, 0, 0.3f, soft: false);
                Disc(e.Pos.X, e.Pos.Y, e.Def.Radius * 0.9f, 2, 0.6f, soft: false);
            }
        }
        if (_fadeTimer >= 2f)
        {
            _fadeTimer = 0f;
            Fade();
        }
        if (_dirty)
        {
            _dirty = false;
            _image.SetData(_w, _h, false, Image.Format.Rgb8, _px);
            Texture.Update(_image);
        }
    }

    private void Fade()
    {
        // Tracks fade in ~2 minutes, scorch in ~6, flattened grass recovers in ~1.
        var px = _px;
        for (int i = 0; i < px.Length; i += 3)
        {
            if (px[i] > 0) px[i] = (byte)Math.Max(0, px[i] - 4);
            if (px[i + 1] > 0 && (i / 3 + (int)Engine.GetProcessFrames()) % 3 == 0) px[i + 1] = (byte)Math.Max(0, px[i + 1] - 4);
            if (px[i + 2] > 0) px[i + 2] = (byte)Math.Max(0, px[i + 2] - 8);
        }
        _dirty = true;
    }

    private void Disc(float cx, float cy, float r, int channel, float strength, bool soft)
    {
        int x0 = (int)((cx - r) * PerCell), x1 = (int)((cx + r) * PerCell);
        int y0 = (int)((cy - r) * PerCell), y1 = (int)((cy + r) * PerCell);
        float rr = r * PerCell;
        for (int y = Math.Max(0, y0); y <= Math.Min(_h - 1, y1); y++)
        for (int x = Math.Max(0, x0); x <= Math.Min(_w - 1, x1); x++)
        {
            float dx = x + 0.5f - cx * PerCell, dy = y + 0.5f - cy * PerCell;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d > rr + 0.5f) continue;
            float k = soft ? Math.Clamp(1f - d / MathF.Max(rr, 0.5f), 0f, 1f) : 1f;
            int i = (y * _w + x) * 3 + channel;
            int v = _px[i] + (int)(255 * strength * k);
            _px[i] = (byte)Math.Min(255, v);
        }
        _dirty = true;
    }

    private void Rect(int cx, int cy, int w, int h, int channel, byte value)
    {
        for (int y = Math.Max(0, cy * PerCell); y < Math.Min(_h, (cy + h) * PerCell); y++)
        for (int x = Math.Max(0, cx * PerCell); x < Math.Min(_w, (cx + w) * PerCell); x++)
            _px[(y * _w + x) * 3 + channel] = value;
        _dirty = true;
    }
}
