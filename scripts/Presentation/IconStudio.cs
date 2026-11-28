using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Renders a portrait of every unit and building once (each in its own small off-screen
/// 3D scene) and keeps the textures for the command bar buttons. When you swap in real
/// .glb models, the icons update automatically.
/// </summary>
public partial class IconStudio : Node
{
    public const int IconSize = 160;
    private readonly Dictionary<string, Texture2D> _icons = new();

    public void Init(GameData data, string faction, string style, Color team)
    {
        foreach (var def in data.EntitiesOf(faction))
            _icons[def.Id] = Render(def, style, team);
    }

    public Texture2D Get(string defId) => _icons.TryGetValue(defId, out var t) ? t : null;

    private Texture2D Render(EntityDef def, string style, Color team)
    {
        var vp = new SubViewport
        {
            Size = new Vector2I(IconSize, IconSize),
            TransparentBg = true,
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
            Msaa3D = Viewport.Msaa.Msaa4X,
        };
        AddChild(vp);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.75f, 0.78f, 0.85f),
            AmbientLightEnergy = 0.6f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
        };
        vp.AddChild(new WorldEnvironment { Environment = env });
        vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 35, 0), LightEnergy = 1.4f });

        var model = ModelFactory.Build(def, style, team);
        vp.AddChild(model.Root);
        if (model.Turret != null && def.IsBuilding) model.Turret.Rotation = new Vector3(0, -Mathf.Pi / 2f, 0); // guns face the viewer

        float extent, centreY;
        if (def.IsBuilding)
        {
            extent = Mathf.Max(def.FootW, def.FootH) * 0.72f + 0.6f;
            centreY = 1.0f;
            if (def.Placement == "Coast") extent += 1.0f;
        }
        else
        {
            extent = def.Radius * (def.DomainKind == Domain.Air ? 2.3f : 2.0f) + (def.Category == "Infantry" ? 0.35f : 0f);
            centreY = def.DomainKind == Domain.Air ? 0f : def.Category == "Infantry" ? 0.55f : def.Radius * 0.55f;
        }
        var target = new Vector3(0, centreY, 0);
        var dir = new Vector3(0.75f, 0.62f, 0.95f).Normalized();
        var cam = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = extent * 2.1f,
            Near = 0.1f,
            Far = 200f,
            Current = true,
        };
        vp.AddChild(cam);
        cam.Position = target + dir * 40f;
        cam.LookAt(target, Vector3.Up);
        return vp.GetTexture();
    }
}
