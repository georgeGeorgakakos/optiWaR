using Godot;

namespace Rts.UI;

/// <summary>Black fade between scenes. Works while the game is paused.</summary>
public partial class SceneFader : CanvasLayer
{
    private ColorRect _rect;

    private static SceneFader Create(Node parent, float startAlpha)
    {
        var f = new SceneFader { Layer = 100, ProcessMode = ProcessModeEnum.Always };
        f._rect = new ColorRect { Color = new Color(0, 0, 0, startAlpha), MouseFilter = Control.MouseFilterEnum.Stop };
        f._rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        f.AddChild(f._rect);
        parent.AddChild(f);
        return f;
    }

    /// <summary>Call from a scene's _Ready to fade in from black.</summary>
    public static void FadeIn(Node scene, float seconds = 0.6f)
    {
        var f = Create(scene, 1f);
        f._rect.MouseFilter = Control.MouseFilterEnum.Ignore;
        var tw = f.CreateTween();
        tw.TweenProperty(f._rect, "color:a", 0f, seconds);
        tw.TweenCallback(Callable.From(f.QueueFree));
    }

    /// <summary>Fade to black, then switch scene.</summary>
    public static void FadeTo(Node from, string scenePath, float seconds = 0.4f)
    {
        var f = Create(from, 0f);
        var tree = from.GetTree();
        var tw = f.CreateTween();
        tw.TweenProperty(f._rect, "color:a", 1f, seconds);
        tw.TweenCallback(Callable.From(() =>
        {
            tree.Paused = false;
            tree.ChangeSceneToFile(scenePath);
        }));
    }
}
