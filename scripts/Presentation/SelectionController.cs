using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Turns mouse and keyboard input into selections and sim commands.
///   Left click / drag        select units (Shift adds); click a building to select it
///   Double-click             select all visible units of that type
///   Right click ground       move (formation)          Ctrl+right click: attack-move
///   Right click enemy        attack                     A then left click: attack-move
///   Right click oil field    harvesters start collecting
///   Right click (buildings)  set the rally point of selected factories
///   S stop · Ctrl+A all army · Ctrl+1..9 / 1..9 groups · Space centre camera · Esc cancel
/// </summary>
public partial class SelectionController : Node
{
    private const float DragThreshold = 6f;

    private GameRoot _root;
    private readonly HashSet<int> _selected = new();
    private readonly Dictionary<int, int[]> _groups = new();
    private Vector2 _dragStart;
    private bool _leftDown;
    private int _lastGroupKey = -1;
    private ulong _lastGroupTime;
    private PlacementGhost _ghost;
    private int _ghostX, _ghostY;

    public bool IsDragging { get; private set; }
    public Rect2 DragRect { get; private set; }
    public IReadOnlyCollection<int> Selected => _selected;
    /// <summary>Order waiting for a left-click target (A attack-move, G guard, F force fire).</summary>
    public enum ArmedOrder { None, AttackMove, Guard, ForceFire }
    public ArmedOrder Armed { get; private set; }
    public bool AttackMoveArmed => Armed == ArmedOrder.AttackMove;
    public bool IsPlacing => _ghost != null;
    public string PlacementProblem { get; private set; }

    public void Init(GameRoot root) => _root = root;

    private Camera3D Cam => _root.CameraRig.Camera;
    private World World => _root.World;
    private int Me => GameRoot.PlayerTeam;

    public override void _Process(double delta)
    {
        _selected.RemoveWhere(id => World.Get(id) == null);
        foreach (var key in _groups.Keys.ToList())
            _groups[key] = _groups[key].Where(id => World.Get(id) != null).ToArray();
        if (_ghost != null) UpdateGhost();
    }

    // ------------------------------------------------------------------ input

    public override void _UnhandledInput(InputEvent e)
    {
        if (_ghost != null && HandlePlacementInput(e)) return;

        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                OnLeftButton(mb);
                break;
            case InputEventMouseMotion mm when _leftDown:
                if (!IsDragging && mm.Position.DistanceTo(_dragStart) > DragThreshold) IsDragging = true;
                if (IsDragging) DragRect = new Rect2(_dragStart, mm.Position - _dragStart).Abs();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } mb:
                if (Armed != ArmedOrder.None) { Armed = ArmedOrder.None; break; }
                if (mb.CtrlPressed) IssueForceFire(mb.Position);
                else IssueContextCommand(mb.Position, false, mb.ShiftPressed);
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                OnKey(key);
                break;
        }
    }

    /// <summary>Esc handling before the pause menu: cancels placement or attack-move first.</summary>
    public bool HandleEscape()
    {
        if (_ghost != null) { EndPlacement(); return true; }
        if (Armed != ArmedOrder.None) { Armed = ArmedOrder.None; return true; }
        return false;
    }

    // ------------------------------------------------------------- selection

    private void OnLeftButton(InputEventMouseButton mb)
    {
        if (mb.Pressed)
        {
            if (Armed != ArmedOrder.None)
            {
                var armed = Armed;
                // Shift keeps the order armed, for placing several waypoints in a row.
                if (!mb.ShiftPressed) Armed = ArmedOrder.None;
                switch (armed)
                {
                    case ArmedOrder.AttackMove:
                        if (GroundPoint(mb.Position) is { } g) IssueMove(g, attackMove: true, queue: mb.ShiftPressed);
                        break;
                    case ArmedOrder.Guard:
                        IssueGuard(mb.Position);
                        break;
                    case ArmedOrder.ForceFire:
                        IssueForceFire(mb.Position);
                        break;
                }
                return;
            }
            if (mb.DoubleClick)
            {
                SelectSameTypeOnScreen(mb.Position);
                _leftDown = false;
                return;
            }
            _leftDown = true;
            IsDragging = false;
            _dragStart = mb.Position;
            return;
        }

        if (!_leftDown) return;
        _leftDown = false;
        bool additive = mb.ShiftPressed;

        if (IsDragging)
        {
            IsDragging = false;
            var inBox = _root.Views.Values
                .Where(v => v.Team == Me && !v.IsBuilding && v.Visible && OnScreen(v, out var sp) && DragRect.HasPoint(sp))
                .Select(v => v.EntityId).ToList();
            if (inBox.Count > 0 || !additive) SetSelection(inBox, additive);
            return;
        }

        var picked = PickAt(mb.Position);
        if (picked == null && TownBuildingUnder(mb.Position) is var tb && tb >= 0 && World.Garrisons[tb].Team == Me)
        {
            // Clicking one of your garrisoned buildings selects the soldiers inside.
            SetSelection(World.Garrisons[tb].Occupants, additive);
            return;
        }
        if (picked != null)
        {
            bool own = picked.Team == Me;
            if (additive && own && _selected.Contains(picked.EntityId)) _selected.Remove(picked.EntityId);
            else if (additive && own && !picked.IsBuilding) SetSelection(new[] { picked.EntityId }, true);
            else SetSelection(new[] { picked.EntityId }, false);
            RefreshRings();
        }
        else if (!additive)
        {
            SetSelection(Array.Empty<int>(), false);
        }
    }

    private void SelectSameTypeOnScreen(Vector2 screenPos)
    {
        var picked = PickAt(screenPos);
        if (picked == null || picked.Team != Me || picked.IsBuilding) return;
        var rect = GetViewport().GetVisibleRect();
        SetSelection(_root.Views.Values
            .Where(v => v.Team == Me && v.Def == picked.Def && OnScreen(v, out var sp) && rect.HasPoint(sp))
            .Select(v => v.EntityId), false);
    }

    public void SetSelection(IEnumerable<int> ids, bool additive)
    {
        if (!additive) _selected.Clear();
        foreach (var id in ids) _selected.Add(id);
        RefreshRings();
    }

    private void RefreshRings()
    {
        foreach (var v in _root.Views.Values) v.Selected = _selected.Contains(v.EntityId);
    }

    public IReadOnlyCollection<int> SelectedIds => _selected;
    public IEnumerable<Entity> SelectedEntities => _selected.Select(id => World.Get(id)).Where(e => e != null).OrderBy(e => e.Id);

    private int[] SelectedOwnUnits(Func<Entity, bool> filter = null) =>
        SelectedEntities.Where(e => e.Team == Me && !e.IsBuilding && (filter == null || filter(e))).Select(e => e.Id).ToArray();

    // -------------------------------------------------------------- commands

    private void IssueContextCommand(Vector2 screenPos, bool attackMove, bool queue = false)
    {
        var units = SelectedOwnUnits();
        var buildings = SelectedEntities.Where(e => e.Team == Me && e.IsBuilding && e.Def.Produces.Count > 0 && !e.Def.Produces.Contains("Structure")).ToArray();
        var ground = GroundPoint(screenPos);

        if (units.Length == 0)
        {
            if (buildings.Length > 0 && ground is { } rally)
            {
                World.Issue(new RallyCommand(Me, buildings.Select(b => b.Id).ToArray(), SimConvert.ToSim(rally)));
                _root.AddEffect(FadingEffect.Marker(rally, new Color(1f, 0.85f, 0.3f)));
                _root.Notify("Rally point set");
            }
            return;
        }

        var target = PickAt(screenPos);
        int townBuilding = target == null ? TownBuildingUnder(screenPos) : -1;
        if (townBuilding >= 0)
        {
            var gar = World.Garrisons[townBuilding];
            if (gar.Team != 0 && gar.Team != Me && gar.Occupants.Count > 0)
            {
                // Attack an enemy-held building: fire on the soldiers inside.
                World.Issue(new AttackCommand(Me, units, gar.Occupants[0]));
                _root.AddEffect(FadingEffect.Marker(TownBuildingCentre(townBuilding), new Color(1f, 0.25f, 0.2f)));
                return;
            }
            var infantry = SelectedOwnUnits(e => World.CanGarrison(e));
            if (infantry.Length > 0 && World.HasRoomFor(Me, townBuilding))
            {
                World.Issue(new GarrisonCommand(Me, infantry, townBuilding));
                _root.AddEffect(FadingEffect.Marker(TownBuildingCentre(townBuilding), new Color(0.45f, 0.75f, 1f)));
                _root.Notify($"Garrisoning: {System.Math.Min(infantry.Length, gar.Capacity - gar.Occupants.Count)} of {infantry.Length} will fit");
                units = units.Except(infantry).ToArray();
                if (units.Length == 0) return;
            }
        }
        if (target != null && target.Team != Me)
        {
            World.Issue(new AttackCommand(Me, units, target.EntityId));
            _root.AddEffect(FadingEffect.Marker(target.CentrePosition with { Y = target.GlobalPosition.Y }, new Color(1f, 0.25f, 0.2f)));
            return;
        }

        if (ground is not { } g) return;
        var simPoint = SimConvert.ToSim(g);
        var harvesters = SelectedOwnUnits(e => e.Def.IsHarvester);
        var field = World.Terrain.Fields.FirstOrDefault(f => f.Amount > 0 && Vec2.Distance(f.Centre, simPoint) <= f.Radius + 1f);
        if (field != null && harvesters.Length > 0)
        {
            World.Issue(new HarvestCommand(Me, harvesters, field.Index));
            _root.AddEffect(FadingEffect.Marker(g, new Color(1f, 0.8f, 0.2f)));
            units = units.Except(harvesters).ToArray();
            if (units.Length == 0) return;
        }
        IssueMove(g, attackMove, units, queue);
    }

    private void IssueMove(Vector3 ground, bool attackMove, int[] units = null, bool queue = false)
    {
        units ??= SelectedOwnUnits();
        if (units.Length == 0) return;
        World.Issue(new MoveCommand(Me, units, SimConvert.ToSim(ground), attackMove, queue));
        var colour = attackMove ? new Color(1f, 0.45f, 0.2f) : new Color(0.3f, 1f, 0.4f);
        if (queue) colour = colour.Lightened(0.35f);
        _root.AddEffect(FadingEffect.Marker(ground, colour));
    }

    /// <summary>Force fire (Ctrl+right-click or F): shoot anything, even your own, or shell the ground.</summary>
    private void IssueForceFire(Vector2 screenPos)
    {
        var units = SelectedOwnUnits(e => e.Def.WeaponDef != null);
        if (units.Length == 0) return;
        var target = PickAt(screenPos);
        var red = new Color(1f, 0.2f, 0.15f);
        if (target != null && !units.Contains(target.EntityId))
        {
            World.Issue(new AttackCommand(Me, units, target.EntityId, Force: true));
            _root.AddEffect(FadingEffect.Marker(target.CentrePosition with { Y = target.GlobalPosition.Y }, red));
            return;
        }
        if (GroundPoint(screenPos) is not { } g) return;
        World.Issue(new ForceFireCommand(Me, units, SimConvert.ToSim(g)));
        _root.AddEffect(FadingEffect.Marker(g, red));
    }

    /// <summary>Guard (G + click): guard an area, or escort the friendly unit/building clicked.</summary>
    private void IssueGuard(Vector2 screenPos)
    {
        var units = SelectedOwnUnits();
        if (units.Length == 0) return;
        var picked = PickAt(screenPos);
        var blue = new Color(0.35f, 0.7f, 1f);
        if (picked != null && picked.Team == Me && !units.Contains(picked.EntityId))
        {
            World.Issue(new GuardCommand(Me, units, SimConvert.ToSim(picked.GlobalPosition), picked.EntityId));
            _root.AddEffect(FadingEffect.Marker(picked.GlobalPosition, blue));
            _root.Notify($"Escorting {picked.Def.Name}");
            return;
        }
        if (GroundPoint(screenPos) is not { } g) return;
        World.Issue(new GuardCommand(Me, units, SimConvert.ToSim(g)));
        _root.AddEffect(FadingEffect.Marker(g, blue));
    }

    /// <summary>Order buttons on the command bar call these.</summary>
    public void Arm(ArmedOrder order)
    {
        if (SelectedOwnUnits().Length > 0) Armed = order;
    }

    public void StopSelection()
    {
        var ids = SelectedOwnUnits();
        if (ids.Length > 0) World.Issue(new StopCommand(Me, ids));
    }

    public void ScatterSelection()
    {
        var ids = SelectedOwnUnits();
        if (ids.Length > 0) World.Issue(new ScatterCommand(Me, ids));
    }

    public void SetStance(Stance stance)
    {
        var ids = SelectedOwnUnits();
        if (ids.Length == 0) return;
        World.Issue(new StanceCommand(Me, ids, stance));
        _root.Notify(stance switch
        {
            Stance.Aggressive => "Stance: Aggressive — chase enemies",
            Stance.HoldGround => "Stance: Hold Ground — don't move",
            Stance.HoldFire => "Stance: Hold Fire — don't shoot",
            _ => "Stance: Guard — chase a little, then return",
        });
    }

    public bool HasOwnUnitsSelected => SelectedOwnUnits().Length > 0;

    /// <summary>Used by the minimap: right-click there moves the selection.</summary>
    public void MoveSelectionTo(Vec2 point, bool attackMove) => IssueMove(SimConvert.ToWorld(point, _root.Terrain.HeightAt(point)), attackMove);

    private void OnKey(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.S when !key.CtrlPressed:
                StopSelection();
                break;
            case Key.G:
                Arm(ArmedOrder.Guard);
                break;
            case Key.F:
                Arm(ArmedOrder.ForceFire);
                break;
            case Key.X:
                ScatterSelection();
                break;
            case Key.U:
                EvacuateSelection();
                break;
            case >= Key.Key1 and <= Key.Key4 when key.AltPressed:
                SetStance((int)(key.Keycode - Key.Key1) switch { 0 => Stance.Aggressive, 1 => Stance.Guard, 2 => Stance.HoldGround, _ => Stance.HoldFire });
                break;
            case Key.A when key.CtrlPressed:
                SetSelection(_root.Views.Values.Where(v => v.Team == Me && !v.IsBuilding && v.Def.WeaponDef != null).Select(v => v.EntityId), false);
                break;
            case Key.A:
                Arm(ArmedOrder.AttackMove);
                break;
            case Key.Space:
                // Latest alert first (attack, loss, promotion); with none in the last 15 s, the selection.
                if (!_root.JumpToAlert()) CenterOnSelection();
                break;
            case >= Key.Key1 and <= Key.Key9:
            {
                int n = (int)(key.Keycode - Key.Key1) + 1;
                if (key.CtrlPressed)
                {
                    _groups[n] = _selected.ToArray();
                    _root.Notify($"Group {n} assigned");
                }
                else if (_groups.TryGetValue(n, out var group) && group.Length > 0)
                {
                    ulong now = Time.GetTicksMsec();
                    bool doubleTap = _lastGroupKey == n && now - _lastGroupTime < 400;
                    SetSelection(group, key.ShiftPressed);
                    if (doubleTap) CenterOnSelection();
                    _lastGroupKey = n;
                    _lastGroupTime = now;
                }
                break;
            }
        }
    }

    public void CenterOnSelection()
    {
        var views = _selected.Select(id => _root.Views.GetValueOrDefault(id)).Where(v => v != null).ToList();
        if (views.Count == 0) return;
        Vector3 c = Vector3.Zero;
        foreach (var v in views) c += v.GlobalPosition;
        _root.CameraRig.Focus(c / views.Count);
    }

    // ------------------------------------------------------------- placement

    public void BeginPlacement(string defId)
    {
        EndPlacement();
        var def = World.Data.Entity(defId);
        var p = World.Player(Me);
        _ghost = PlacementGhost.Create(def, p.Faction.Style, Materials.TeamColor(Me));
        _root.AddChild(_ghost);
        Armed = ArmedOrder.None;
        UpdateGhost();
    }

    public void EndPlacement()
    {
        _ghost?.QueueFree();
        _ghost = null;
        PlacementProblem = null;
    }

    private void UpdateGhost()
    {
        var mouse = GetViewport().GetMousePosition();
        if (GroundPoint(mouse) is not { } g) return;
        var def = _ghost.Def;
        int cx = Mathf.RoundToInt(g.X - def.FootW / 2f), cy = Mathf.RoundToInt(g.Z - def.FootH / 2f);

        if (def.Placement == "OilWell")
        {
            // Snap to the nearest free oil well under the cursor.
            var well = World.Terrain.Wells.Where(w => w.DerrickId == 0)
                .OrderBy(w => new Vector2(w.X + 0.5f - g.X, w.Y + 0.5f - g.Z).LengthSquared()).FirstOrDefault();
            if (well != null && new Vector2(well.X + 0.5f - g.X, well.Y + 0.5f - g.Z).Length() < 4f)
            {
                cx = well.X - (g.X < well.X + 0.5f ? 1 : 0);
                cy = well.Y - (g.Z < well.Y + 0.5f ? 1 : 0);
            }
        }
        _ghostX = cx;
        _ghostY = cy;
        bool ok = World.CanPlace(Me, def, cx, cy, out var reason);
        PlacementProblem = ok ? null : reason;
        _ghost.SetValid(ok);
        var centre = new Vec2(cx + def.FootW / 2f, cy + def.FootH / 2f);
        _ghost.Position = SimConvert.ToWorld(centre, _root.Terrain.GroundAt(centre) + 0.02f);
        if (def.Placement == "Coast" && World.DockFor(cx, cy, def.FootW, def.FootH) is { } dock)
        {
            float a = Mathf.Atan2(dock.X - centre.X, dock.Y - centre.Y);
            _ghost.Rotation = new Vector3(0, Mathf.Round(a / (Mathf.Pi / 2f)) * (Mathf.Pi / 2f), 0);
        }
    }

    private bool HandlePlacementInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                UpdateGhost();
                if (PlacementProblem == null)
                {
                    World.Issue(new PlaceBuildingCommand(Me, _ghost.Def.Id, _ghostX, _ghostY));
                    EndPlacement();
                }
                else _root.Notify(PlacementProblem, warning: true);
                GetViewport().SetInputAsHandled();
                return true;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }:
                EndPlacement();
                GetViewport().SetInputAsHandled();
                return true;
            case InputEventMouseButton:
                return true;
        }
        return false;
    }

    // --------------------------------------------------------------- picking

    /// <summary>Screen-space picking of units (incl. aircraft in the sky) and buildings.</summary>
    /// <summary>Unload every building that holds a selected soldier (U).</summary>
    public void EvacuateSelection()
    {
        var buildings = SelectedEntities.Where(e => e.Team == Me && e.InGarrison).Select(e => e.GarrisonIndex).Distinct().ToList();
        foreach (var b in buildings) World.Issue(new EvacuateCommand(Me, b));
        if (buildings.Count > 0) _root.Notify("Evacuating");
    }

    public bool HasGarrisonedSelection => SelectedEntities.Any(e => e.Team == Me && e.InGarrison);

    /// <summary>Town building whose box the mouse ray hits first, or -1.</summary>
    public int TownBuildingUnder(Vector2 screenPos)
    {
        var list = World.Terrain.TownBuildings;
        if (list.Count == 0) return -1;
        Vector3 o = Cam.ProjectRayOrigin(screenPos), d = Cam.ProjectRayNormal(screenPos);
        int best = -1;
        float bestT = float.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            var b = list[i];
            float gy = World.Terrain.GroundHeight(b.X + b.W / 2f, b.Y + b.H / 2f);
            var min = new Vector3(b.X, gy - 0.5f, b.Y);
            var max = new Vector3(b.X + b.W, gy + b.Height, b.Y + b.H);
            if (RayBox(o, d, min, max, out float t) && t < bestT) { bestT = t; best = i; }
        }
        return best;
    }

    public Vector3 TownBuildingCentre(int i)
    {
        var b = World.Terrain.TownBuildings[i];
        float cx = b.X + b.W / 2f, cz = b.Y + b.H / 2f;
        return new Vector3(cx, World.Terrain.GroundHeight(cx, cz) + 0.1f, cz);
    }

    private static bool RayBox(Vector3 o, Vector3 d, Vector3 min, Vector3 max, out float t)
    {
        float t0 = 0f, t1 = float.MaxValue;
        for (int a = 0; a < 3; a++)
        {
            float inv = 1f / (Mathf.Abs(d[a]) < 1e-6f ? 1e-6f : d[a]);
            float near = (min[a] - o[a]) * inv, far = (max[a] - o[a]) * inv;
            if (near > far) (near, far) = (far, near);
            t0 = Mathf.Max(t0, near);
            t1 = Mathf.Min(t1, far);
            if (t0 > t1) { t = 0; return false; }
        }
        t = t0;
        return true;
    }

    public EntityView PickAt(Vector2 screenPos)
    {
        EntityView best = null;
        float bestD = float.MaxValue;
        foreach (var v in _root.Views.Values)
        {
            if (!v.Visible) continue;
            Vector3 centre = v.CentrePosition;
            if (Cam.IsPositionBehind(centre)) continue;
            Vector2 sp = Cam.UnprojectPosition(centre);
            float worldRadius = v.IsBuilding ? Mathf.Max(v.Def.FootW, v.Def.FootH) * 0.55f : v.Def.Radius;
            Vector3 edge = centre + Cam.GlobalTransform.Basis.X * worldRadius;
            float pixelRadius = Cam.UnprojectPosition(edge).DistanceTo(sp);
            float d = screenPos.DistanceTo(sp);
            float limit = Mathf.Max(pixelRadius * (v.IsBuilding ? 1.0f : 1.4f), 12f);
            // Units win over the buildings they stand next to.
            float score = d / limit + (v.IsBuilding ? 0.35f : 0f);
            if (d <= limit && score < bestD)
            {
                bestD = score;
                best = v;
            }
        }
        return best;
    }

    private bool OnScreen(EntityView v, out Vector2 screen)
    {
        Vector3 p = v.CentrePosition;
        if (Cam.IsPositionBehind(p))
        {
            screen = default;
            return false;
        }
        screen = Cam.UnprojectPosition(p);
        return true;
    }

    /// <summary>Mouse ray intersected with the ground (marching over the terrain heights).</summary>
    public Vector3? GroundPoint(Vector2 screenPos)
    {
        Vector3 origin = Cam.ProjectRayOrigin(screenPos);
        Vector3 dir = Cam.ProjectRayNormal(screenPos);
        if (dir.Y > -1e-4f) return null;
        // Start at the plane y=3 (above most hills), then step down the ray until below the surface.
        float t = (3f - origin.Y) / dir.Y;
        if (t < 0) t = 0;
        Vector3 p = origin + dir * t;
        for (int i = 0; i < 120; i++)
        {
            float h = _root.Terrain.HeightAt(SimConvert.ToSim(p));
            if (p.Y <= h) return new Vector3(p.X, h, p.Z);
            p += dir * 0.25f;
        }
        float t0 = -origin.Y / dir.Y;
        return origin + dir * t0;
    }
}
