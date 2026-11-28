using System;
using Godot;
using Rts.Sim;

namespace Rts.UI;

/// <summary>
/// One button in the build palette: rendered portrait, name, cost, and its state —
/// locked, building (progress), ready to place (pulsing), or queued (count badge).
/// Left-click builds/queues/places, right-click cancels.
/// </summary>
public partial class BuildButton : Control
{
    public const float W = 92f, H = 112f;

    public EntityDef Def { get; private set; }
    public Action<BuildButton> OnLeft;
    public Action<BuildButton> OnRight;
    public Action<BuildButton> OnShiftLeft;

    // State, refreshed by the command bar every frame.
    public bool Locked;
    public bool Affordable = true;
    public bool Busy;
    public float Progress = -1f;   // 0..1 while building
    public bool IsReady;
    public int Queued;

    private Texture2D _icon;
    private bool _hover;

    public static BuildButton Create(EntityDef def, Texture2D icon)
    {
        var b = new BuildButton
        {
            Def = def,
            _icon = icon,
            CustomMinimumSize = new Vector2(W, H),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        b.MouseEntered += () => b._hover = true;
        b.MouseExited += () => b._hover = false;
        return b;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.ShiftPressed) OnShiftLeft?.Invoke(this);
            else OnLeft?.Invoke(this);
        }
        else if (mb.ButtonIndex == MouseButton.Right) OnRight?.Invoke(this);
        AcceptEvent();
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var font = UiTheme.SemiBold;
        var bold = UiTheme.Bold;
        var rect = new Rect2(Vector2.Zero, Size);
        bool pulse = IsReady && (Time.GetTicksMsec() / 350) % 2 == 0;

        DrawRect(rect, new Color(0.05f, 0.07f, 0.055f, 0.95f));
        var iconRect = new Rect2(4, 4, Size.X - 8, Size.X - 8);
        DrawRect(iconRect, new Color(0.12f, 0.15f, 0.12f));
        if (_icon != null) DrawTextureRect(_icon, iconRect, false, Locked ? new Color(0.35f, 0.35f, 0.35f) : Colors.White);

        // Progress: a dark shade that recedes as the item completes.
        if (Progress >= 0f)
        {
            float h = iconRect.Size.Y * (1f - Progress);
            DrawRect(new Rect2(iconRect.Position, new Vector2(iconRect.Size.X, h)), new Color(0, 0, 0, 0.6f));
            DrawString(bold, new Vector2(iconRect.Position.X, iconRect.Position.Y + iconRect.Size.Y / 2f + 9),
                $"{(int)(Progress * 100)}%", HorizontalAlignment.Center, iconRect.Size.X, 24, UiTheme.Gold);
        }
        if (IsReady)
        {
            DrawRect(new Rect2(iconRect.Position.X, iconRect.End.Y - 22, iconRect.Size.X, 22), new Color(UiTheme.Gold, pulse ? 0.95f : 0.75f));
            DrawString(bold, new Vector2(iconRect.Position.X, iconRect.End.Y - 5), "READY", HorizontalAlignment.Center, iconRect.Size.X, 19,
                new Color(0.08f, 0.07f, 0.03f));
        }
        if (Locked)
            DrawString(bold, new Vector2(iconRect.Position.X, iconRect.Position.Y + iconRect.Size.Y / 2f + 6), "LOCKED",
                HorizontalAlignment.Center, iconRect.Size.X, 17, new Color(0.85f, 0.85f, 0.85f, 0.85f));
        if (Queued > 0)
        {
            var badge = new Rect2(iconRect.End.X - 26, iconRect.Position.Y + 2, 24, 20);
            DrawRect(badge, new Color(UiTheme.Gold, 0.95f));
            DrawString(bold, new Vector2(badge.Position.X, badge.End.Y - 4), Queued.ToString(), HorizontalAlignment.Center, badge.Size.X, 17,
                new Color(0.08f, 0.07f, 0.03f));
        }

        // Name and cost
        float ty = iconRect.End.Y + 14;
        DrawString(font, new Vector2(3, ty), Def.Name, HorizontalAlignment.Center, Size.X - 6, 14,
            Locked ? UiTheme.Muted : UiTheme.Ink);
        DrawString(bold, new Vector2(3, ty + 16), $"{Def.Cost:N0}", HorizontalAlignment.Center, Size.X - 6, 16,
            Affordable ? UiTheme.Gold : UiTheme.Defeat);

        var border = IsReady ? UiTheme.Gold : _hover && !Locked ? UiTheme.Gold : new Color(UiTheme.GoldDim, 0.6f);
        DrawRect(rect, border, false, IsReady || _hover ? 2f : 1f);
        if (Busy && !IsReady && Progress < 0) DrawRect(rect, new Color(0, 0, 0, 0.35f));
    }
}
