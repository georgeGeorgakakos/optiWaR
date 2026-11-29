using Godot;
using Rts.Presentation;
using Rts.Sim;

namespace Rts.UI;

/// <summary>
/// Minimap: terrain, every unit and building as a coloured dot, and the camera's view.
/// Left-click or drag moves the camera; right-click sends the selected units there.
/// </summary>
public partial class Minimap : Control
{
    private GameRoot _root;
    private ImageTexture _terrainTex;
    private bool _dragging;

    public void Init(GameRoot root)
    {
        _root = root;
        MouseFilter = MouseFilterEnum.Stop;
        var t = root.World.Terrain;
        var img = Image.CreateEmpty(t.Width, t.Height, false, Image.Format.Rgb8);
        for (int y = 0; y < t.Height; y++)
        for (int x = 0; x < t.Width; x++)
        {
            float shade = 0.9f + 0.1f * Rts.Sim.Noise.Value(x * 0.2f, y * 0.2f, 5);
            Color c = MapPreview.CellColour(t, x, y, t.GroundHeight(x + 0.5f, y + 0.5f), shade);
            img.SetPixel(x, y, c);
        }
        _terrainTex = ImageTexture.CreateFromImage(img);
    }

    private Rect2 MapRect()
    {
        var t = _root.World.Terrain;
        float scale = Mathf.Min(Size.X / t.Width, Size.Y / t.Height);
        var size = new Vector2(t.Width, t.Height) * scale;
        return new Rect2((Size - size) / 2f, size);
    }

    private Vector2 ToMini(Vec2 p, Rect2 r) =>
        r.Position + new Vector2(p.X / _root.World.Map.Width * r.Size.X, p.Y / _root.World.Map.Height * r.Size.Y);

    private Vec2 FromMini(Vector2 m, Rect2 r) =>
        new((m.X - r.Position.X) / r.Size.X * _root.World.Map.Width, (m.Y - r.Position.Y) / r.Size.Y * _root.World.Map.Height);

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (_root?.World == null) return;
        var r = MapRect();
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.6f));
        DrawTextureRect(_terrainTex, r, false);

        foreach (var e in _root.World.Entities)
        {
            if (!e.Alive) continue;
            if (e.Def.Submarine && e.Team != Rts.Presentation.GameRoot.PlayerTeam && _root.World.Tick > e.RevealedUntil) continue; // submerged
            var c = Materials.TeamColor(e.Team);
            if (e.IsBuilding)
            {
                var a = ToMini(new Vec2(e.CellX, e.CellY), r);
                var b = ToMini(new Vec2(e.CellX + e.Def.FootW, e.CellY + e.Def.FootH), r);
                DrawRect(new Rect2(a, b - a), c);
                DrawRect(new Rect2(a, b - a), new Color(0, 0, 0, 0.6f), false, 1f);
            }
            else
            {
                var p = ToMini(e.Pos, r);
                float s = e.Domain == Domain.Air ? 2.5f : 2f;
                DrawRect(new Rect2(p - Vector2.One * s / 2f, Vector2.One * s), e.Domain == Domain.Air ? c.Lightened(0.35f) : c);
            }
        }

        // Occupied town buildings, outlined in the holder's colour.
        for (int i = 0; i < _root.World.Garrisons.Count; i++)
        {
            var g = _root.World.Garrisons[i];
            if (g.Team == 0) continue;
            var tb = _root.World.Terrain.TownBuildings[i];
            var a = ToMini(new Vec2(tb.X, tb.Y), r);
            var b = ToMini(new Vec2(tb.X + tb.W, tb.Y + tb.H), r);
            DrawRect(new Rect2(a, b - a), Materials.TeamColor(g.Team), false, 1.5f);
        }

        // Alerts: rings pulsing out from where something happened (red: attack or loss, gold: promotion).
        double now = Time.GetTicksMsec() / 1000.0;
        foreach (var (pos, time, colour) in _root.Alerts.Recent)
        {
            float age = (float)(now - time);
            if (age > 6f) continue;
            var c = ToMini(pos, r);
            for (int k = 0; k < 2; k++)
            {
                float t = (age * 1.2f + k * 0.5f) % 1f;
                float a = (1f - t) * Mathf.Clamp(1f - (age - 4f) / 2f, 0f, 1f);
                DrawArc(c, 3f + t * 16f, 0, Mathf.Tau, 24, new Color(colour, a), 2f, true);
            }
            DrawRect(new Rect2(c - Vector2.One * 2f, Vector2.One * 4f), new Color(colour, 0.9f));
        }

        // Camera view: project the corners of the 3D view (above the command bar) onto the ground.
        var vp = GetViewport().GetVisibleRect().Size;
        float barTop = vp.Y - CommandBar.BarHeight;
        var corners = new[] { new Vector2(0, 0), new Vector2(vp.X, 0), new Vector2(vp.X, barTop), new Vector2(0, barTop) };
        var pts = new Vector2[5];
        bool ok = true;
        for (int i = 0; i < 4; i++)
        {
            var g = _root.Selection.GroundPoint(corners[i]);
            if (g is not { } gp) { ok = false; break; }
            pts[i] = ToMini(SimConvert.ToSim(gp), r);
        }
        if (ok)
        {
            pts[4] = pts[0];
            for (int i = 0; i < 5; i++) pts[i] = pts[i].Clamp(r.Position, r.End);
            DrawPolyline(pts, new Color(1, 1, 1, 0.85f), 1.5f);
        }
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(UiTheme.GoldDim, 0.8f), false, 1.5f);
    }

    public override void _GuiInput(InputEvent e)
    {
        var r = MapRect();
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                _dragging = mb.Pressed;
                if (mb.Pressed) JumpTo(mb.Position, r);
                AcceptEvent();
                break;
            case InputEventMouseMotion mm when _dragging:
                JumpTo(mm.Position, r);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } mb:
                _root.Selection.MoveSelectionTo(FromMini(mb.Position, r), mb.CtrlPressed);
                AcceptEvent();
                break;
        }
    }

    private void JumpTo(Vector2 local, Rect2 r)
    {
        var p = FromMini(local.Clamp(r.Position, r.End), r);
        _root.CameraRig.Focus(SimConvert.ToWorld(p));
    }
}
