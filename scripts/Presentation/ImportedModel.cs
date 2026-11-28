using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Turns a downloaded model (.glb, .gltf, .fbx, .tscn) into a unit or building model:
///  - finds the file, with wildcards allowed: "res://assets/models/units/icecube/*Tiger*"
///  - turns it so its long side points forward (+X) and fits it to the unit's size
///  - finds the turret (node named Turret/Tower/Turm) and its gun so they can rotate
///  - adds a team-coloured ring under units so both sides can be told apart
/// "glbYaw" (degrees) in rules.json fixes a model that drives backwards or sideways,
/// "glbScale" makes it bigger or smaller.
/// </summary>
public static class ImportedModel
{
    private static readonly string[] Extensions = { ".glb", ".gltf", ".fbx", ".tscn", ".scn", ".blend", ".obj" };
    private static readonly string[] TurretNames = { "turret", "tower", "turm" };
    private static readonly string[] GunNames = { "barrel", "cannon", "gun", "kanone", "rohr" };
    private static readonly Dictionary<string, string> Resolved = new();
    private static readonly HashSet<string> Warned = new();
    private static readonly Dictionary<string, int> Triangles = new();

    /// <summary>The imported model with the most triangles, for the performance readout.</summary>
    public static string Heaviest { get; private set; }
    private static int _heaviestCount;

    public static ModelFactory.Model Build(EntityDef def, Color team)
    {
        string path = Resolve(def.Glb);
        if (path == null)
        {
            if (Warned.Add(def.Glb)) GD.Print($"{def.Id}: no model at {def.Glb}, using the built-in model");
            return null;
        }
        Node3D scene;
        try
        {
            scene = GD.Load<PackedScene>(path)?.Instantiate<Node3D>();
        }
        catch (Exception e)
        {
            if (Warned.Add(path)) GD.PushWarning($"{def.Id}: cannot load {path}: {e.Message}");
            return null;
        }
        if (scene == null) return null;

        ReportSize(path, scene);

        var root = new Node3D { Name = "Model" };
        var align = new Node3D { Name = "Align" };
        root.AddChild(align);
        align.AddChild(scene);

        Node3D turretPivot = def.IsBuilding && !def.HasTurret ? null : SetUpTurret(align, scene);
        var spinners = def.Hover ? SetUpRotors(scene) : new List<(Node3D, Vector3, float)>();

        var box = Bounds(align);
        if (box.Size == Vector3.Zero)
        {
            root.Free();
            return null;
        }

        // Units face +X. Most exported models face +Z (Blender's front becomes +Z in Godot),
        // so if the long side runs along Z, turn the model a quarter turn.
        // People are wider (arms) than deep, so don't judge them by their long side.
        float yaw = def.Category == "Infantry" || box.Size.Z > box.Size.X * 1.05f ? 90f : 0f;
        yaw += def.GlbYaw;
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(yaw));
        var rotated = RotatedBounds(box, basis);

        float scale;
        if (def.IsBuilding)
            scale = Mathf.Max(def.FootW, def.FootH) * 0.95f * def.BuildingVisualScale / Mathf.Max(Mathf.Max(rotated.Size.X, rotated.Size.Z), 0.001f);
        else if (def.Category == "Infantry")
            scale = (def.DisplayHeight > 0f ? def.DisplayHeight : def.Radius * 3.4f) / Mathf.Max(rotated.Size.Y, 0.001f);
        else if (def.DisplayLength > 0f)
            scale = def.DisplayLength / Mathf.Max(Mathf.Max(rotated.Size.X, rotated.Size.Z), 0.001f); // real proportions
        else
            scale = def.Radius * (def.DomainKind == Domain.Land ? 2.5f : 2.3f) / Mathf.Max(Mathf.Max(rotated.Size.X, rotated.Size.Z), 0.001f);
        scale *= def.GlbScale <= 0f ? 1f : def.GlbScale;

        var centre = rotated.GetCenter();
        float height = rotated.Size.Y * scale;
        float sink = Mathf.Clamp(def.GlbSink, 0f, 0.9f) * height;
        align.Transform = new Transform3D(basis.Scaled(Vector3.One * scale),
            new Vector3(-centre.X * scale, -rotated.Position.Y * scale - sink, -centre.Z * scale));
        height -= sink;
        if (!def.IsBuilding) AddTeamRing(root, def, team);
        else AddTeamFlag(root, def, team);

        var model = new ModelFactory.Model
        {
            Root = root,
            Turret = turretPivot,
            Spinners = spinners,
            MuzzleHeight = Mathf.Max(height * 0.7f, 0.3f),
            BarHeight = height + 0.6f,
        };
        SetUpAnimation(scene, model);
        return model;
    }

    // ---------------------------------------------------------------- rotors & animation

    private static readonly string[] RotorNames = { "rotor", "blade", "propeller", "prop" };

    /// <summary>
    /// Helicopter rotors: the biggest rotor-named part spins flat (main rotor), smaller ones
    /// spin sideways (tail rotor). Each is wrapped in a pivot at its own centre.
    /// </summary>
    private static List<(Node3D, Vector3, float)> SetUpRotors(Node3D scene)
    {
        var found = new List<(Node3D node, float size)>();
        foreach (var n in AllNodes(scene))
        {
            if (!NameMatches(n.Name, RotorNames)) continue;
            bool nested = false;
            foreach (var (other, _) in found) if (IsAncestor(other, n)) nested = true;
            if (nested) continue;
            var b = Bounds(n, n.GetParent<Node3D>());
            found.Add((n, Mathf.Max(b.Size.X, b.Size.Z)));
        }
        var result = new List<(Node3D, Vector3, float)>();
        if (found.Count == 0) return result;
        found.Sort((a, b) => b.size.CompareTo(a.size));
        for (int i = 0; i < found.Count; i++)
        {
            var node = found[i].node;
            var parent = node.GetParent<Node3D>();
            var b = Bounds(node, parent);
            var pivot = new Node3D { Name = "RotorPivot", Position = b.Size == Vector3.Zero ? node.Position : b.GetCenter() };
            parent.AddChild(pivot);
            Reparent(node, pivot);
            bool main = i == 0;
            result.Add((pivot, main ? Vector3.Up : Vector3.Right, main ? 22f : 35f));
            if (main && b.Size != Vector3.Zero)
            {
                float radius = Mathf.Max(b.Size.X, b.Size.Z) * 0.5f;
                parent.AddChild(new MeshInstance3D
                {
                    Name = "RotorBlur",
                    Mesh = new PlaneMesh { Size = new Vector2(radius * 2f, radius * 2f) },
                    MaterialOverride = RotorBlur(),
                    Position = pivot.Position,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }
        }
        return result;
    }

    /// <summary>Plays the model's own idle/run animations (e.g. rigged soldiers).</summary>
    private static void SetUpAnimation(Node3D scene, ModelFactory.Model model)
    {
        AnimationPlayer player = null;
        foreach (var n in scene.FindChildren("*", "AnimationPlayer", true, false))
            if (n is AnimationPlayer ap) { player = ap; break; }
        if (player == null) return;
        var names = player.GetAnimationList();
        if (names.Length == 0) return;
        string Pick(params string[] keys)
        {
            foreach (var k in keys)
                foreach (var a in names)
                    if (a.ToLowerInvariant().Contains(k)) return a;
            return null;
        }
        string idle = Pick("idle", "stand", "aim") ?? names[0];
        string move = Pick("run", "walk", "move", "sprint") ?? idle;
        foreach (var a in new[] { idle, move })
            if (player.GetAnimation(a) is { } clip) clip.LoopMode = Animation.LoopModeEnum.Linear;
        model.Anim = player;
        model.IdleAnim = idle;
        model.MoveAnim = move;
    }

    /// <summary>
    /// Counts a model's triangles once. RTS units need only a few thousand; detailed
    /// download models with hundreds of thousands slow the game down a lot.
    /// </summary>
    private static void ReportSize(string path, Node3D scene)
    {
        if (Triangles.ContainsKey(path)) return;
        long tris = 0;
        var nodes = new List<Node3D> { scene };
        nodes.AddRange(AllNodes(scene));
        foreach (var n in nodes)
        {
            if (n is not MeshInstance3D { Mesh: { } mesh }) continue;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var arrays = mesh.SurfaceGetArrays(s);
                if (arrays[(int)Mesh.ArrayType.Index].Obj is int[] idx && idx.Length > 0) tris += idx.Length / 3;
                else if (arrays[(int)Mesh.ArrayType.Vertex].Obj is Vector3[] v) tris += v.Length / 3;
            }
        }
        int count = (int)Math.Min(tris, int.MaxValue);
        Triangles[path] = count;
        string name = path[(path.LastIndexOf("/models/", StringComparison.Ordinal) + 8)..];
        if (count > 50_000)
            GD.PushWarning($"Heavy model ({count:N0} triangles): {name}. RTS units need ~5,000-20,000; this one slows the game down.");
        if (count > _heaviestCount)
        {
            _heaviestCount = count;
            Heaviest = $"{name} ({count:N0} triangles)";
        }
    }

    /// <summary>Finds a model file; a '*' in the path matches any text, including folders.</summary>
    public static string Resolve(string pattern, string[] extensions = null)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return null;
        extensions ??= Extensions;
        if (Resolved.TryGetValue(pattern, out var cached)) return cached;
        string result = null;
        if (!pattern.Contains('*'))
        {
            result = ResourceLoader.Exists(pattern) ? pattern : null;
        }
        else
        {
            string prefix = pattern[..pattern.IndexOf('*')];
            string dir = prefix.Contains('/') ? prefix[..prefix.LastIndexOf('/')] : "res:/";
            var regex = new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase);
            var files = new List<string>();
            if (DirAccess.DirExistsAbsolute(dir)) Collect(dir, files, 0);
            files.Sort(StringComparer.OrdinalIgnoreCase);
            // Prefer .glb/.gltf, then .fbx, then the rest.
            foreach (var ext in extensions)
            {
                foreach (var f in files)
                    if (f.EndsWith(ext, StringComparison.OrdinalIgnoreCase) && regex.IsMatch(f)) { result = f; break; }
                if (result != null) break;
            }
        }
        Resolved[pattern] = result;
        return result;
    }

    private static void Collect(string dir, List<string> files, int depth)
    {
        if (depth > 8) return;
        foreach (var entry in ResourceLoader.ListDirectory(dir))
        {
            if (entry.EndsWith("/")) Collect($"{dir}/{entry.TrimEnd('/')}", files, depth + 1);
            else files.Add($"{dir}/{entry}");
        }
    }

    // ---------------------------------------------------------------- turret

    /// <summary>
    /// Wraps the turret (and any separate gun barrel) in a pivot placed over the turret's
    /// centre, so turning the pivot spins the turret in place whatever its own origin is.
    /// </summary>
    private static Node3D SetUpTurret(Node3D align, Node3D scene)
    {
        var turret = FindByName(scene, TurretNames);
        if (turret == null) return null;
        var parent = turret.GetParent<Node3D>();
        if (parent == null) return null;

        var guns = new List<Node3D>();
        foreach (var n in AllNodes(scene))
            if (n != turret && !IsAncestor(turret, n) && NameMatches(n.Name, GunNames) && n.GetParent() is Node3D)
                guns.Add(n);

        // Pivot sits in the turret's parent space, at the centre of the turret's meshes.
        var tb = Bounds(turret, parent);
        var origin = tb.Size == Vector3.Zero ? turret.Position : new Vector3(tb.GetCenter().X, turret.Position.Y, tb.GetCenter().Z);
        var pivot = new Node3D { Name = "TurretPivot", Position = origin };
        parent.AddChild(pivot);
        Reparent(turret, pivot);
        foreach (var g in guns) Reparent(g, pivot);
        return pivot;
    }

    private static void Reparent(Node3D node, Node3D newParent)
    {
        // Not in the scene tree yet, so carry the transform over by hand.
        var oldParent = node.GetParent<Node3D>();
        var world = RelativeTransform(oldParent, null) * node.Transform;
        var parentWorld = RelativeTransform(newParent, null);
        node.Owner = null;
        oldParent.RemoveChild(node);
        newParent.AddChild(node);
        node.Transform = parentWorld.AffineInverse() * world;
    }

    private static Node3D FindByName(Node root, string[] names)
    {
        // Breadth-first, so the top-most matching node (the whole turret) wins over its parts.
        var queue = new Queue<Node>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var n = queue.Dequeue();
            if (n != root && n is Node3D n3 && NameMatches(n.Name, names)) return n3;
            foreach (var c in n.GetChildren()) queue.Enqueue(c);
        }
        return null;
    }

    private static bool NameMatches(string name, string[] keys)
    {
        string lower = name.ToLowerInvariant();
        foreach (var k in keys) if (lower.Contains(k)) return true;
        return false;
    }

    private static bool IsAncestor(Node ancestor, Node node)
    {
        for (var p = node.GetParent(); p != null; p = p.GetParent())
            if (p == ancestor) return true;
        return false;
    }

    private static IEnumerable<Node3D> AllNodes(Node root)
    {
        foreach (var c in root.GetChildren())
        {
            if (c is Node3D n) yield return n;
            foreach (var d in AllNodes(c)) yield return d;
        }
    }

    // ---------------------------------------------------------------- bounds

    /// <summary>Transform of a node relative to an ancestor (null = the top of its tree).</summary>
    private static Transform3D RelativeTransform(Node node, Node ancestor)
    {
        var t = Transform3D.Identity;
        for (var n = node; n != null && n != ancestor; n = n.GetParent())
            if (n is Node3D n3) t = n3.Transform * t;
        return t;
    }

    private static Aabb Bounds(Node3D root, Node3D space = null)
    {
        space ??= root;
        bool any = false;
        var box = new Aabb();
        var nodes = new List<Node3D> { root };
        nodes.AddRange(AllNodes(root));
        foreach (var n in nodes)
        {
            if (n is not MeshInstance3D mi || mi.Mesh == null) continue;
            var t = RelativeTransform(space, null).AffineInverse() * RelativeTransform(mi, null);
            var b = t * mi.Mesh.GetAabb();
            box = any ? box.Merge(b) : b;
            any = true;
        }
        return box;
    }

    private static Aabb RotatedBounds(Aabb box, Basis basis)
    {
        var r = new Aabb(basis * box.Position, Vector3.Zero);
        for (int i = 1; i < 8; i++) r = r.Expand(basis * box.GetEndpoint(i));
        return r;
    }

    // ---------------------------------------------------------------- team marker

    private static readonly Dictionary<string, Material> RingMaterials = new();

    /// <summary>A flagpole with a team-coloured flag at a corner of an imported building.</summary>
    private static Shader _flagShader;

    /// <summary>A cloth flag rippling in the wind; the edge at the pole (+X) stays put.</summary>
    private static ShaderMaterial FlagMaterial(Color colour, float phase)
    {
        _flagShader ??= new Shader
        {
            Code = @"
shader_type spatial;
render_mode cull_disabled;
uniform vec3 colour : source_color = vec3(0.2, 0.4, 0.9);
uniform float phase = 0.0;
varying float shade;
void vertex() {
	float free = clamp((0.375 - VERTEX.x) / 0.75, 0.0, 1.0);
	float t = TIME * 5.0 + phase;
	float wave = sin(VERTEX.x * 9.0 + t) * 0.06 + sin(VERTEX.x * 17.0 + t * 1.7 + VERTEX.y * 6.0) * 0.025;
	VERTEX.z += wave * free;
	VERTEX.y -= free * free * 0.05;
	shade = 0.82 + 0.18 * cos(VERTEX.x * 9.0 + t);
	NORMAL = normalize(vec3(-cos(VERTEX.x * 9.0 + t) * 0.5 * free, 0.0, 1.0));
}
void fragment() {
	ALBEDO = colour * shade;
	ROUGHNESS = 0.85;
}",
        };
        var m = new ShaderMaterial { Shader = _flagShader };
        m.SetShaderParameter("colour", new Vector3(colour.R, colour.G, colour.B));
        m.SetShaderParameter("phase", phase);
        return m;
    }

    private static Shader _rotorShader;

    /// <summary>The blur of a spinning rotor: a faint disc with sweeping streaks.</summary>
    private static ShaderMaterial RotorBlur()
    {
        _rotorShader ??= new Shader
        {
            Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float a = atan(p.y, p.x);
	float sweep = pow(0.5 + 0.5 * cos(a * 2.0 - TIME * 40.0), 6.0);
	float ring = smoothstep(1.0, 0.92, r) * smoothstep(0.08, 0.2, r);
	ALBEDO = vec3(0.12, 0.12, 0.13);
	ALPHA = ring * (0.1 + 0.22 * sweep) * (0.6 + 0.4 * r);
}",
        };
        return new ShaderMaterial { Shader = _rotorShader };
    }

    private static void AddTeamFlag(Node3D root, EntityDef def, Color team)
    {
        var corner = new Vector3(def.FootW * 0.45f, 0, def.FootH * 0.45f);
        root.AddChild(new MeshInstance3D
        {
            Name = "FlagPole",
            Mesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.04f, Height = 2.6f, RadialSegments = 6 },
            MaterialOverride = Materials.Lit(new Color(0.6f, 0.6f, 0.62f), 0.4f, 0.8f),
            Position = corner + new Vector3(0, 1.3f, 0),
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "TeamFlag",
            Mesh = new PlaneMesh { Size = new Vector2(0.75f, 0.45f), SubdivideWidth = 12, SubdivideDepth = 3, Orientation = PlaneMesh.OrientationEnum.Z },
            MaterialOverride = FlagMaterial(Materials.Muted(team), def.FootW * 0.37f + def.FootH * 0.61f),
            Position = corner + new Vector3(-0.4f, 2.35f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
        });
    }

    private static void AddTeamRing(Node3D root, EntityDef def, Color team)
    {
        string key = team.ToHtml();
        if (!RingMaterials.TryGetValue(key, out var mat))
        {
            mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(team, 0.75f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
            RingMaterials[key] = mat;
        }
        float r = def.Radius * 1.15f;
        root.AddChild(new MeshInstance3D
        {
            Name = "TeamRing",
            Mesh = new TorusMesh { InnerRadius = r * 0.88f, OuterRadius = r, Rings = 32, RingSegments = 4 },
            MaterialOverride = mat,
            Scale = new Vector3(1f, 0.05f, 1f),
            Position = new Vector3(0, 0.04f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }
}
