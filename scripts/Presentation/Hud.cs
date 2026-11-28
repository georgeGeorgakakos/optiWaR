using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.UI;

namespace Rts.Presentation;

/// <summary>
/// Overlay drawn over the 3D view: health bars, the drag box, placement hints,
/// attack-move cursor hint, low-power warning and short notifications ("Unit ready").
/// </summary>
public partial class Hud : Control
{
    private GameRoot _root;
    private Font _font;
    private readonly List<(string text, double time, bool warning)> _messages = new();

    public void Init(GameRoot root)
    {
        _root = root;
        _font = UiTheme.SemiBold;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    public void Notify(string text, bool warning = false)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        // Don't stack identical messages.
        _messages.RemoveAll(m => m.text == text);
        _messages.Add((text, now, warning));
        if (_messages.Count > 5) _messages.RemoveAt(0);
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (_root?.World == null) return;
        var cam = _root.CameraRig.Camera;
        var sel = _root.Selection;

        // Veterancy chevrons over ranked units, always visible (smaller when zoomed out).
        float zoom = Mathf.Clamp(48f / Mathf.Max(10f, _root.CameraRig.Distance), 0.55f, 1.4f);
        foreach (var v in _root.Views.Values)
        {
            if (v.Rank <= 0 || v.IsBuilding || !v.Visible) continue;
            Vector3 top = v.GlobalPosition + Vector3.Up * v.BarHeight;
            if (cam.IsPositionBehind(top)) continue;
            Vector2 sp = cam.UnprojectPosition(top);
            float bw = v.Def.Category == "Infantry" ? 18f : 34f;
            RankBadge.Draw(this, sp + new Vector2(-bw / 2f - 9f * zoom, -1f), 12f * zoom, v.Rank);
        }

        // Health bars: selected things always, others only when damaged.
        foreach (var v in _root.Views.Values)
        {
            var e = _root.World.Get(v.EntityId);
            if (e == null || !v.Visible) continue;
            if (!v.Selected && e.HpFraction >= 0.999f) continue;
            Vector3 top = v.GlobalPosition + Vector3.Up * v.BarHeight;
            if (cam.IsPositionBehind(top)) continue;
            Vector2 sp = cam.UnprojectPosition(top);
            float w = v.IsBuilding ? 56f : v.Def.Category == "Infantry" ? 18f : 34f;
            DrawRect(new Rect2(sp.X - w / 2f - 1, sp.Y - 3, w + 2, 6), new Color(0, 0, 0, 0.75f));
            float f = e.HpFraction;
            var col = f > 0.6f ? new Color(0.3f, 0.9f, 0.3f) : f > 0.3f ? new Color(0.95f, 0.8f, 0.2f) : new Color(0.95f, 0.25f, 0.2f);
            DrawRect(new Rect2(sp.X - w / 2f, sp.Y - 2, w * f, 4), col);
            if (e.Def.IsHarvester && e.Cargo > 0)
                DrawRect(new Rect2(sp.X - w / 2f, sp.Y + 3, w * e.Cargo / e.Def.HarvestCapacity, 2), new Color(0.95f, 0.75f, 0.2f));
        }

        DrawGarrisons(cam, sel);

        if (sel.IsDragging)
        {
            DrawRect(sel.DragRect, new Color(0.3f, 1f, 0.4f, 0.12f));
            DrawRect(sel.DragRect, new Color(0.3f, 1f, 0.4f, 0.9f), false, 1.5f);
        }

        var mouse = GetViewport().GetMousePosition();
        if (sel.IsPlacing)
        {
            string hint = sel.PlacementProblem ?? "Left-click to place · right-click to cancel";
            DrawLabel(mouse + new Vector2(18, 28), hint, sel.PlacementProblem == null ? UiTheme.Ink : UiTheme.Defeat);
        }
        else if (sel.Armed != SelectionController.ArmedOrder.None)
        {
            var (text, colour) = sel.Armed switch
            {
                SelectionController.ArmedOrder.Guard => ("GUARD: click an area, or a friendly unit to escort", new Color(0.45f, 0.75f, 1f)),
                SelectionController.ArmedOrder.ForceFire => ("FORCE FIRE: click a target or the ground", new Color(1f, 0.3f, 0.25f)),
                _ => ("ATTACK-MOVE: left-click a destination (Shift: add waypoint)", new Color(1f, 0.55f, 0.3f)),
            };
            DrawLabel(mouse + new Vector2(18, 28), text, colour);
        }

        // Campaign objective, top centre.
        if (_root.ObjectiveLine is { } objective)
        {
            var size = _font.GetStringSize(objective, HorizontalAlignment.Left, -1, 18);
            var vp = GetViewportRect().Size;
            DrawLabel(new Vector2((vp.X - size.X) / 2f, _root.IsReplay ? 128 : 34), objective, UiTheme.Gold);
        }

        // Performance readout (Settings → Show FPS counter).
        if (Settings.ShowFps)
        {
            double fps = Performance.GetMonitor(Performance.Monitor.TimeFps);
            double ms = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
            double draws = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
            double tris = Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
            double vram = Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / (1024.0 * 1024.0);
            var colour = fps >= 50 ? new Color(0.5f, 1f, 0.5f) : fps >= 30 ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.4f, 0.3f);
            DrawLabel(new Vector2(16, 30), $"{fps:0} FPS  ·  CPU {ms:0.0} ms  ·  {draws:0} draw calls  ·  {tris / 1_000_000.0:0.00}M triangles  ·  {vram:0} MB video memory  ·  {Settings.QualityNames[Settings.Quality]}", colour);
            if (ImportedModel.Heaviest is { } heavy)
                DrawLabel(new Vector2(16, 58), $"Heaviest model: {heavy}", new Color(0.85f, 0.85f, 0.85f));
        }

        // Low power warning under the resource panel.
        var p = _root.World.Player(GameRoot.PlayerTeam);
        if (p != null && p.LowPower && (Time.GetTicksMsec() / 500) % 2 == 0)
            DrawLabel(new Vector2(Size.X - 330, 92), "LOW POWER — production slowed. Build a power plant.", UiTheme.Defeat);

        // Notifications, top centre, fading after 3 seconds.
        double now = Time.GetTicksMsec() / 1000.0;
        _messages.RemoveAll(m => now - m.time > 3.5);
        float y = _root.IsReplay ? 150 : 74;
        foreach (var (text, time, warning) in _messages)
        {
            float a = (float)Mathf.Clamp(3.5 - (now - time), 0, 1);
            var size = _font.GetStringSize(text, HorizontalAlignment.Left, -1, 22);
            var pos = new Vector2((Size.X - size.X) / 2f, y);
            DrawRect(new Rect2(pos - new Vector2(14, 24), size + new Vector2(28, 12)), new Color(0, 0, 0, 0.55f * a));
            DrawString(_font, pos, text, HorizontalAlignment.Left, -1, 22, new Color(warning ? UiTheme.Defeat : UiTheme.Gold, a));
            y += 38;
        }
    }

    /// <summary>Soldier pips over every occupied town building, and a hint when infantry can go in.</summary>
    private void DrawGarrisons(Camera3D cam, SelectionController sel)
    {
        var world = _root.World;
        var town = world.Terrain.TownBuildings;
        for (int i = 0; i < world.Garrisons.Count; i++)
        {
            var g = world.Garrisons[i];
            if (g.Team == 0) continue;
            var b = town[i];
            float cx = b.X + b.W / 2f, cz = b.Y + b.H / 2f;
            var top = new Vector3(cx, world.Terrain.GroundHeight(cx, cz) + b.Height + 0.8f, cz);
            if (cam.IsPositionBehind(top)) continue;
            var sp = cam.UnprojectPosition(top);
            float pip = 9f, w = g.Capacity * (pip + 3f) + 8f;
            DrawRect(new Rect2(sp.X - w / 2f, sp.Y - 9f, w, 18f), new Color(0, 0, 0, 0.7f));
            var col = Materials.TeamColor(g.Team);
            bool mineSelected = g.Team == GameRoot.PlayerTeam && g.Occupants.Any(id => sel.SelectedIds.Contains(id));
            for (int k = 0; k < g.Capacity; k++)
            {
                var c = new Vector2(sp.X - w / 2f + 4f + k * (pip + 3f) + pip / 2f + 1.5f, sp.Y);
                if (k < g.Occupants.Count) DrawCircle(c, pip / 2f, col);
                else DrawArc(c, pip / 2f - 0.5f, 0, Mathf.Tau, 12, new Color(1, 1, 1, 0.35f), 1.2f);
            }
            if (mineSelected) DrawRect(new Rect2(sp.X - w / 2f, sp.Y - 9f, w, 18f), UiTheme.Gold, false, 1.5f);
        }

        // Hovering a building with infantry selected: can they go in?
        if (sel.IsPlacing || sel.Armed != SelectionController.ArmedOrder.None) return;
        var mouse = GetViewport().GetMousePosition();
        int under = sel.TownBuildingUnder(mouse);
        if (under < 0) return;
        var gs = world.Garrisons[under];
        bool infantry = sel.SelectedEntities.Any(e => e.Team == GameRoot.PlayerTeam && world.CanGarrison(e));
        if (gs.Team != 0 && gs.Team != GameRoot.PlayerTeam && sel.HasOwnUnitsSelected)
            DrawLabel(mouse + new Vector2(18, 28), $"ATTACK GARRISON ({gs.Occupants.Count})", UiTheme.Defeat);
        else if (infantry)
            DrawLabel(mouse + new Vector2(18, 28), world.HasRoomFor(GameRoot.PlayerTeam, under)
                ? $"GARRISON  {gs.Occupants.Count}/{gs.Capacity}  · right-click"
                : $"FULL  {gs.Occupants.Count}/{gs.Capacity}", world.HasRoomFor(GameRoot.PlayerTeam, under) ? new Color(0.45f, 0.75f, 1f) : UiTheme.Muted);
    }

    private void DrawLabel(Vector2 pos, string text, Color color)
    {
        var size = _font.GetStringSize(text, HorizontalAlignment.Left, -1, 18);
        DrawRect(new Rect2(pos - new Vector2(6, 18), size + new Vector2(12, 8)), new Color(0, 0, 0, 0.6f));
        DrawString(_font, pos, text, HorizontalAlignment.Left, -1, 18, color);
    }
}
