using Godot;

namespace Rts.Presentation;

/// <summary>Frees itself after Life seconds.</summary>
public partial class SelfDestruct : Node3D
{
    public float Life = 1f;
    private float _age;

    public override void _Process(double delta)
    {
        _age += (float)delta;
        if (_age >= Life) QueueFree();
    }
}
