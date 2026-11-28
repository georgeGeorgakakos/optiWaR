using Godot;

namespace Rts.UI;

/// <summary>Dev tool: saves a screenshot after N rendered frames, then quits. Runs even while paused.</summary>
public partial class ScreenshotTaker : Node
{
    private string _path;
    private int _framesLeft;

    public static void Schedule(Node parent, string path, int frames)
    {
        parent.AddChild(new ScreenshotTaker { _path = path, _framesLeft = frames, ProcessMode = ProcessModeEnum.Always });
    }

    public override void _Process(double delta)
    {
        if (--_framesLeft > 0) return;
        GetViewport().GetTexture().GetImage().SavePng(_path);
        GD.Print($"[Screenshot] saved {_path}");
        GetTree().Quit();
    }
}
