using Godot;
using Rts.Presentation;

namespace Rts.UI;

/// <summary>Oil and electricity readout, sitting just above the command bar on the right.</summary>
public partial class ResourcePanel : Control
{
    private GameRoot _root;

    public void Init(GameRoot root)
    {
        _root = root;
        Size = new Vector2(326, 58);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var p = _root.World.Player(GameRoot.PlayerTeam);
        if (p == null) return;
        var bold = UiTheme.Bold;
        var semi = UiTheme.SemiBold;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.035f, 0.045f, 0.038f, 0.92f));
        DrawRect(new Rect2(0, 0, Size.X, 2), UiTheme.Gold);

        // Oil
        DrawCircle(new Vector2(18, 21), 7, new Color(0.08f, 0.07f, 0.05f));
        DrawCircle(new Vector2(18, 21), 5, UiTheme.Gold);
        DrawString(semi, new Vector2(32, 27), "OIL", HorizontalAlignment.Left, -1, 15, UiTheme.Muted);
        DrawString(bold, new Vector2(64, 29), $"{(int)p.Oil:N0}", HorizontalAlignment.Left, -1, 24, UiTheme.Gold);
        DrawString(semi, new Vector2(170, 27), $"+{p.IncomePerMinute:N0}/min", HorizontalAlignment.Left, -1, 15, UiTheme.Muted);

        // Power
        bool low = p.LowPower;
        var pc = low ? UiTheme.Defeat : new Color(0.45f, 0.9f, 1f);
        DrawString(semi, new Vector2(32, 51), "POWER", HorizontalAlignment.Left, -1, 15, UiTheme.Muted);
        DrawString(bold, new Vector2(84, 52), $"{p.PowerUsed}/{p.PowerProduced}", HorizontalAlignment.Left, -1, 17, pc);
        var bar = new Rect2(170, 41, 146, 9);
        DrawRect(bar, new Color(0.15f, 0.17f, 0.15f));
        float frac = p.PowerProduced > 0 ? Mathf.Clamp(p.PowerUsed / (float)p.PowerProduced, 0, 1) : 1f;
        DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * frac, bar.Size.Y)), pc);
        DrawString(bold, new Vector2(10, 57), "⚡", HorizontalAlignment.Left, -1, 15, pc);
    }
}
