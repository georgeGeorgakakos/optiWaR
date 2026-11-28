using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>See-through preview of a building being placed: green where it fits, red where it doesn't.</summary>
public partial class PlacementGhost : Node3D
{
    private static readonly StandardMaterial3D Good = MakeMat(new Color(0.3f, 1f, 0.4f, 0.45f));
    private static readonly StandardMaterial3D Bad = MakeMat(new Color(1f, 0.25f, 0.2f, 0.45f));

    private Node3D _model;
    private MeshInstance3D _pad;
    private bool _valid = true;
    public EntityDef Def { get; private set; }

    private static StandardMaterial3D MakeMat(Color c) => new()
    {
        AlbedoColor = c,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        NoDepthTest = false,
    };

    public static PlacementGhost Create(EntityDef def, string style, Color team)
    {
        var g = new PlacementGhost { Def = def, Name = "PlacementGhost" };
        var m = ModelFactory.Build(def, style, team);
        g._model = m.Root;
        g.AddChild(m.Root);
        g._pad = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(def.FootW, 0.08f, def.FootH) },
            Position = new Vector3(0, 0.2f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        g.AddChild(g._pad);
        g.SetValid(true, force: true);
        return g;
    }

    public void SetValid(bool valid, bool force = false)
    {
        if (valid == _valid && !force) return;
        _valid = valid;
        var mat = valid ? Good : Bad;
        _pad.MaterialOverride = mat;
        Apply(_model, mat);
    }

    private static void Apply(Node n, Material mat)
    {
        if (n is GeometryInstance3D g)
        {
            g.MaterialOverride = mat;
            g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        foreach (var c in n.GetChildren()) Apply(c, mat);
    }
}
