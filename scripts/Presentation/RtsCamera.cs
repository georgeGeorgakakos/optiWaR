using Godot;
using Rts.UI;

namespace Rts.Presentation;

/// <summary>
/// Classic RTS camera: a pivot on the ground with a pitched camera on a boom.
///   Arrow keys / screen edges / middle-mouse drag  pan
///   Mouse wheel                                    zoom
///   Q / E                                          rotate
///   Home                                           reset rotation and zoom
/// </summary>
public partial class RtsCamera : Node3D
{
    public Camera3D Camera { get; private set; }

    [Export] public float PanSpeed = 1.1f;       // multiplied by zoom distance
    [Export] public float EdgeMargin = 18f;      // pixels
    [Export] public float MinDistance = 7f;
    [Export] public float MaxDistance = 110f;
    [Export] public float PitchDegrees = 56f;
    [Export] public float RotateSpeed = 1.8f;    // radians per second

    private float _distance = 48f;
    private float _yaw;
    private Vector2 _min = new(-1000, -1000);
    private Vector2 _max = new(1000, 1000);
    private bool _middleDragging;
    private bool _edgeScroll = true;

    /// <summary>False for the menu background battle: no player control.</summary>
    public bool InputEnabled { get; set; } = true;
    private float _orbitSpeed;

    // Screen shake ("trauma" decays over time; the offset grows with its square).
    private float _trauma, _shakeTime;

    /// <summary>Shake the camera; amount 0..1 (1 = a building blowing up next to the camera).</summary>
    public void AddShake(float amount)
    {
        if (!Settings.ScreenShake || !InputEnabled) return;
        _trauma = Mathf.Min(1f, _trauma + amount);
    }

    /// <summary>Classic: a steeper, narrower view, so units and buildings read big and chunky.</summary>
    public void ApplyStyle(bool classic)
    {
        PitchDegrees = classic ? 60f : 56f;
        if (Camera != null) Camera.Fov = classic ? 37f : 42f;
        if (Camera != null) UpdateBoom();
    }

    /// <summary>Dev/cinematic: set zoom distance and rotation directly.</summary>
    public void SetView(float distance, float yaw)
    {
        _distance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        _yaw = yaw;
        UpdateBoom();
    }

    public float Yaw => _yaw;

    /// <summary>Where the camera is looking on the ground.</summary>
    public Vector3 FocusPoint => new(Position.X, 0f, Position.Z);
    public float Distance => _distance;

    public override void _Ready()
    {
        Camera = new Camera3D { Name = "Camera", Fov = 42f, Near = 0.5f, Far = 600f, Current = true };
        AddChild(Camera);
        ApplyStyle(Rts.UI.Settings.VisualStyle == 0);
        // No edge scrolling when running headless (the mouse sits at 0,0).
        _edgeScroll = DisplayServer.GetName() != "headless";
        UpdateBoom();
    }

    public void Setup(Vector2 boundsMin, Vector2 boundsMax, Vector3 focus)
    {
        _min = boundsMin;
        _max = boundsMax;
        Focus(focus);
    }

    public void Focus(Vector3 groundPoint)
    {
        Position = new Vector3(groundPoint.X, 0f, groundPoint.Z);
        Clamp();
    }

    /// <summary>Slowly circle a point (used behind the main menu).</summary>
    public void StartOrbit(Vector3 centre, float distance, float radiansPerSecond)
    {
        InputEnabled = false;
        _distance = distance;
        _orbitSpeed = radiansPerSecond;
        Focus(centre);
        UpdateBoom();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _shakeTime += dt;
        _trauma = Mathf.Max(0f, _trauma - dt * 1.5f);
        if (!InputEnabled)
        {
            ReleaseMouse();
            _yaw += _orbitSpeed * dt;
            UpdateBoom();
            return;
        }
        ConfineMouse();
        Vector2 pan = Vector2.Zero;
        if (Input.IsKeyPressed(Key.Left)) pan.X -= 1;
        if (Input.IsKeyPressed(Key.Right)) pan.X += 1;
        if (Input.IsKeyPressed(Key.Up)) pan.Y += 1;
        if (Input.IsKeyPressed(Key.Down)) pan.Y -= 1;

        if (_edgeScroll && Settings.EdgeScroll && GetWindow().HasFocus() && !_middleDragging)
        {
            var vp = GetViewport();
            Vector2 m = vp.GetMousePosition();
            Vector2 size = vp.GetVisibleRect().Size;
            // A little past the edge still counts (windowed mode, or the pointer just slipped out),
            // but not when the mouse is far away on another screen.
            const float slack = 60f;
            bool near = m.X >= -slack && m.Y >= -slack && m.X <= size.X + slack && m.Y <= size.Y + slack;
            if (near)
            {
                if (m.X < EdgeMargin) pan.X -= 1;
                if (m.X > size.X - EdgeMargin) pan.X += 1;
                if (m.Y < EdgeMargin) pan.Y += 1;
                if (m.Y > size.Y - EdgeMargin) pan.Y -= 1;
            }
        }

        if (pan != Vector2.Zero) Pan(pan.Normalized() * PanSpeed * Settings.PanSpeed * _distance * dt);

        if (Input.IsKeyPressed(Key.Q)) _yaw += RotateSpeed * dt;
        if (Input.IsKeyPressed(Key.E)) _yaw -= RotateSpeed * dt;
        UpdateBoom();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!InputEnabled) return;
        switch (e)
        {
            case InputEventMouseButton mb when mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed:
                _distance = Mathf.Max(MinDistance, _distance * 0.9f);
                break;
            case InputEventMouseButton mb when mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed:
                _distance = Mathf.Min(MaxDistance, _distance * 1.1f);
                break;
            case InputEventMouseButton mb when mb.ButtonIndex == MouseButton.Middle:
                _middleDragging = mb.Pressed;
                break;
            case InputEventMouseMotion mm when _middleDragging:
            {
                // Default: the camera travels the way the mouse moves (mouse up = scroll north).
                // "Grab" mode instead pulls the map along with the mouse.
                var d = new Vector2(mm.Relative.X, -mm.Relative.Y) * (_distance * 0.0025f);
                Pan(Settings.GrabDrag ? -d : d);
                break;
            }
            case InputEventKey { Pressed: true, Keycode: Key.Home }:
                _yaw = 0f;
                _distance = 48f;
                break;
        }
    }

    private bool _confined;

    /// <summary>During a battle the pointer stays in the window, so pushing it against an edge always scrolls.</summary>
    private void ConfineMouse()
    {
        bool want = Settings.ConfineMouse && _edgeScroll && GetWindow().HasFocus() && !GetTree().Paused;
        if (want == _confined) return;
        _confined = want;
        Input.MouseMode = want ? Input.MouseModeEnum.Confined : Input.MouseModeEnum.Visible;
    }

    private void ReleaseMouse()
    {
        if (!_confined) return;
        _confined = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public override void _ExitTree() => ReleaseMouse();

    /// <summary>Pan in screen-relative directions: x = right, y = forward (up the screen).</summary>
    private void Pan(Vector2 amount)
    {
        Vector3 right = GlobalTransform.Basis.X;
        Vector3 forward = -GlobalTransform.Basis.Z;
        right.Y = 0;
        forward.Y = 0;
        Position += right.Normalized() * amount.X + forward.Normalized() * amount.Y;
        Clamp();
    }

    private void Clamp()
    {
        Position = new Vector3(Mathf.Clamp(Position.X, _min.X, _max.X), 0f, Mathf.Clamp(Position.Z, _min.Y, _max.Y));
    }

    private void UpdateBoom()
    {
        if (Camera == null) return;
        Rotation = new Vector3(0f, _yaw, 0f);
        float p = Mathf.DegToRad(PitchDegrees);
        Camera.Position = new Vector3(0f, Mathf.Sin(p) * _distance, Mathf.Cos(p) * _distance);
        Camera.Rotation = new Vector3(-p, 0f, 0f);
        if (_trauma > 0.001f)
        {
            float s = _trauma * _trauma;
            float n(float f, float o) => Mathf.Sin(_shakeTime * f + o) * 0.6f + Mathf.Sin(_shakeTime * f * 2.3f + o * 1.7f) * 0.4f;
            Camera.Position += new Vector3(n(31f, 0f), n(27f, 2f), 0f) * s * (0.25f + _distance * 0.012f);
            Camera.Rotation += new Vector3(n(23f, 4f) * 0.012f, n(19f, 1f) * 0.012f, n(29f, 3f) * 0.02f) * s;
        }
    }
}
