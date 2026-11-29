using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Builds every unit and building from primitive shapes, in two faction styles:
///   sleek  (Helios Directorate) — light grey composite panels, glass, glowing cyan tech
///   rugged (Ferrum Legion)      — olive and rust steel, rivets, twin barrels, smokestacks
/// Team colour is applied to big visible panels so sides are easy to tell apart.
///
/// To use real art instead, set "glb" on an entity in rules.json to a .glb/.gltf/.fbx/.tscn
/// path (wildcards allowed); see ImportedModel.
///
/// Units face +X (sim heading 0). Buildings face +Z (south) and span their footprint.
/// </summary>
public static class ModelFactory
{
    public sealed class Model
    {
        public Node3D Root;
        public Node3D Turret;
        public Node3D Animated;          // derrick beam, radar dish, reactor ring
        public string AnimationKind;     // "rock", "spin"
        public List<Vector3> SmokePoints = new();
        public float MuzzleHeight = 0.9f;
        public float BarHeight = 1.8f;
        /// <summary>Parts that spin continuously (helicopter rotors): node, local axis, radians/second.</summary>
        public List<(Node3D node, Vector3 axis, float speed)> Spinners = new();
        /// <summary>Imported skeletal animation (soldiers): player, idle clip, moving clip.</summary>
        public AnimationPlayer Anim;
        public string IdleAnim, MoveAnim;
    }

    private sealed class Palette
    {
        public bool Sleek;
        public Material Body, Body2, Team, Dark, Metal, Glass, Glow, Concrete, Hazard, Skin, TeamGlow;
    }

    private static readonly Dictionary<string, Palette> Palettes = new();
    private static readonly Dictionary<string, Mesh> MeshCache = new();

    private static Palette PaletteFor(string style, Color team)
    {
        string key = style + team.ToHtml();
        if (Palettes.TryGetValue(key, out var p)) return p;
        bool sleek = style == "sleek";
        // Muted military paint with weathering; team colour only on smaller panels.
        p = new Palette
        {
            Sleek = sleek,
            Body = sleek ? Materials.Weathered(new Color(0.60f, 0.60f, 0.56f), 0.6f, 0.2f) : Materials.Weathered(new Color(0.30f, 0.32f, 0.21f), 0.8f, 0.15f),
            Body2 = sleek ? Materials.Weathered(new Color(0.42f, 0.44f, 0.44f), 0.55f, 0.3f) : Materials.Weathered(new Color(0.36f, 0.28f, 0.2f), 0.8f, 0.2f),
            Team = Materials.Weathered(Materials.Muted(team), 0.6f, 0.15f),
            Dark = Materials.Weathered(new Color(0.12f, 0.12f, 0.12f), 0.85f, 0.2f),
            Metal = Materials.Weathered(new Color(0.40f, 0.40f, 0.40f), 0.45f, 0.7f),
            Glass = Materials.Glass(sleek ? new Color(0.18f, 0.3f, 0.38f) : new Color(0.15f, 0.18f, 0.16f)),
            Glow = Materials.Emissive(sleek ? new Color(0.45f, 0.8f, 0.9f) : new Color(1f, 0.6f, 0.25f), 1.2f),
            Concrete = Materials.Weathered(new Color(0.56f, 0.55f, 0.51f), 0.95f, 0f, 0.35f),
            Hazard = Materials.Weathered(new Color(0.75f, 0.6f, 0.15f), 0.7f),
            Skin = Materials.Lit(new Color(0.78f, 0.62f, 0.5f), 0.9f),
            TeamGlow = Materials.Emissive(Materials.Muted(team), 1.0f),
        };
        if (style == "scrappy")
        {
            // Sable Front: sun-bleached sand paint, rust and scrap metal, mismatched panels.
            p.Body = Materials.Weathered(new Color(0.63f, 0.53f, 0.37f), 0.85f, 0.1f, 0.9f);
            p.Body2 = Materials.Weathered(new Color(0.46f, 0.27f, 0.16f), 0.85f, 0.25f, 0.9f);
            p.Glass = Materials.Glass(new Color(0.2f, 0.18f, 0.14f));
            p.Glow = Materials.Emissive(new Color(1f, 0.45f, 0.15f), 1.1f);
        }
        Palettes[key] = p;
        return p;
    }

    public static Model Build(EntityDef def, string style, Color team)
    {
        if (!string.IsNullOrEmpty(def.Glb))
        {
            var imported = ImportedModel.Build(def, team);
            if (imported != null) return imported;
        }

        var p = PaletteFor(style, team);
        var m = new Model { Root = new Node3D { Name = "Model" } };
        switch (def.Model)
        {
            case "tank_light": Tank(m, p, false); break;
            case "technical": Technical(m, p, def.Weapon == "BuggyRockets"); break;
            case "submarine": Submarine(m, p); break;
            case "tank_heavy": Tank(m, p, true); break;
            case "aa_vehicle": AntiAir(m, p); break;
            case "harvester": Harvester(m, p); break;
            case "infantry": Infantry(m, p, false); break;
            case "infantry_at": Infantry(m, p, true); break;
            case "jet_fighter": Fighter(m, p); break;
            case "jet_bomber": Bomber(m, p); break;
            case "boat_patrol": Ship(m, p, false); break;
            case "boat_destroyer": Ship(m, p, true); break;
            case "hq": Hq(m, p, def); break;
            case "power": PowerPlant(m, p, def); break;
            case "refinery": Refinery(m, p, def); break;
            case "derrick": Derrick(m, p, def); break;
            case "barracks": Barracks(m, p, def); break;
            case "factory": Factory(m, p, def); break;
            case "airfield": Airfield(m, p, def); break;
            case "shipyard": Shipyard(m, p, def); break;
            case "turret": Turret(m, p, def); break;
            default: Box(m.Root, new Vector3(1, 1, 1), p.Body, new Vector3(0, 0.5f, 0)); break;
        }

        // Units are designed at a reference size; scale to their actual radius.
        if (!def.IsBuilding)
        {
            float reference = def.Model switch
            {
                "infantry" or "infantry_at" => 0.35f,
                "boat_patrol" or "boat_destroyer" or "submarine" => 1.5f,
                "jet_bomber" => 1.3f,
                _ => 1f,
            };
            float s = def.Radius / reference * 0.88f; // a bit smaller than the hit circle: less toy-like
            m.Root.Scale = Vector3.One * s;
            m.MuzzleHeight *= s;
            m.BarHeight *= s;
        }
        return m;
    }

    // =================================================================== vehicles

    private static void Tank(Model m, Palette p, bool heavy)
    {
        var r = m.Root;
        float len = heavy ? 2.4f : 2.2f;
        // Tracks with road wheels
        foreach (float side in new[] { -1f, 1f })
        {
            Box(r, new Vector3(len + 0.1f, 0.42f, 0.36f), p.Dark, new Vector3(0, 0.21f, side * 0.64f));
            for (int i = 0; i < 5; i++)
                Cyl(r, 0.16f, 0.16f, 0.06f, p.Metal, new Vector3(-0.8f + i * 0.4f, 0.2f, side * 0.83f), new Vector3(90, 0, 0), 10);
        }
        float hullTop;
        if (p.Sleek)
        {
            Box(r, new Vector3(len - 0.1f, 0.34f, 1.05f), p.Body, new Vector3(-0.05f, 0.5f, 0));
            Prism(r, new Vector3(0.5f, 0.34f, 1.05f), p.Body, new Vector3(len / 2f + 0.15f, 0.5f, 0), 0f);
            Box(r, new Vector3(1.5f, 0.14f, 1.3f), p.Body2, new Vector3(-0.2f, 0.73f, 0));
            foreach (float side in new[] { -1f, 1f })
                Box(r, new Vector3(1.7f, 0.2f, 0.04f), p.Team, new Vector3(-0.1f, 0.55f, side * 0.66f));
            hullTop = 0.8f;
        }
        else
        {
            Box(r, new Vector3(len + 0.05f, 0.46f, 1.2f), p.Body, new Vector3(0, 0.56f, 0));
            foreach (float side in new[] { -1f, 1f })
                Box(r, new Vector3(len - 0.2f, 0.26f, 0.05f), p.Body2, new Vector3(0, 0.38f, side * 0.84f));
            Box(r, new Vector3(0.4f, 0.22f, 0.9f), p.Body2, new Vector3(-len / 2f + 0.1f, 0.88f, 0));
            foreach (float side in new[] { -1f, 1f })
                Cyl(r, 0.06f, 0.06f, 0.35f, p.Dark, new Vector3(-len / 2f - 0.05f, 0.8f, side * 0.35f), null, 8);
            hullTop = 0.79f;
        }

        var t = Pivot(r, new Vector3(-0.05f, hullTop, 0));
        m.Turret = t;
        if (p.Sleek)
        {
            float tw = heavy ? 1.15f : 0.95f;
            Box(t, new Vector3(tw, heavy ? 0.34f : 0.3f, tw * 0.85f), p.Body, new Vector3(-0.1f, 0.16f, 0));
            Prism(t, new Vector3(0.35f, heavy ? 0.34f : 0.3f, tw * 0.85f), p.Body, new Vector3(tw / 2f + 0.07f, 0.16f, 0), 0f);
            Box(t, new Vector3(tw + 0.02f, 0.07f, tw * 0.85f + 0.02f), p.Team, new Vector3(-0.1f, 0.3f, 0));
            float bl = heavy ? 1.6f : 1.25f;
            Cyl(t, heavy ? 0.07f : 0.055f, heavy ? 0.08f : 0.06f, bl, p.Metal, new Vector3(0.45f + bl / 2f, 0.17f, 0), new Vector3(0, 0, -90), 10);
            if (heavy) Cyl(t, 0.11f, 0.11f, 0.18f, p.Dark, new Vector3(0.45f + bl, 0.17f, 0), new Vector3(0, 0, -90), 10);
            Box(t, new Vector3(0.2f, 0.05f, 0.25f), p.Glow, new Vector3(-0.35f, 0.33f, 0.2f));
            Cyl(t, 0.015f, 0.015f, 0.9f, p.Metal, new Vector3(-0.5f, 0.75f, -0.25f), null, 4);
        }
        else
        {
            float tr = heavy ? 0.62f : 0.48f;
            Cyl(t, tr * 0.88f, tr, 0.36f, p.Body, new Vector3(0, 0.18f, 0), null, 14);
            Cyl(t, tr * 0.86f, tr * 0.86f, 0.06f, p.Team, new Vector3(0, 0.38f, 0), null, 14);
            Box(t, new Vector3(0.3f, 0.3f, tr * 1.3f), p.Body2, new Vector3(tr * 0.8f, 0.18f, 0));
            float bl = heavy ? 1.5f : 1.2f;
            if (heavy)
            {
                foreach (float side in new[] { -0.13f, 0.13f })
                    Cyl(t, 0.065f, 0.075f, bl, p.Metal, new Vector3(tr + bl / 2f, 0.18f, side), new Vector3(0, 0, -90), 10);
            }
            else Cyl(t, 0.065f, 0.075f, bl, p.Metal, new Vector3(tr + bl / 2f, 0.18f, 0), new Vector3(0, 0, -90), 10);
            Box(t, new Vector3(0.25f, 0.1f, 0.25f), p.Dark, new Vector3(-0.15f, 0.43f, 0.15f));
        }
        m.MuzzleHeight = hullTop + 0.17f;
        m.BarHeight = 2.0f;
    }

    /// <summary>A pickup truck with a gun on the back: machine gun, or a rocket rack for the buggy.</summary>
    private static void Technical(Model m, Palette p, bool rockets)
    {
        var r = m.Root;
        foreach (float x in new[] { -0.62f, 0.62f })
        foreach (float side in new[] { -1f, 1f })
            Cyl(r, 0.22f, 0.22f, 0.16f, p.Dark, new Vector3(x, 0.22f, side * 0.5f), new Vector3(90, 0, 0), 12);
        Box(r, new Vector3(2.0f, 0.22f, 0.92f), p.Body, new Vector3(0, 0.45f, 0));              // chassis
        Box(r, new Vector3(0.55f, 0.18f, 0.9f), p.Body, new Vector3(0.78f, 0.62f, 0));           // bonnet
        Box(r, new Vector3(0.6f, 0.42f, 0.88f), p.Body2, new Vector3(0.2f, 0.77f, 0));           // cab
        Box(r, new Vector3(0.04f, 0.28f, 0.8f), p.Glass, new Vector3(0.51f, 0.82f, 0));          // windscreen
        foreach (float side in new[] { -1f, 1f })
            Box(r, new Vector3(0.95f, 0.18f, 0.04f), p.Body2, new Vector3(-0.55f, 0.65f, side * 0.45f)); // bed sides
        Box(r, new Vector3(0.04f, 0.18f, 0.9f), p.Body2, new Vector3(-1.02f, 0.65f, 0));
        Box(r, new Vector3(0.35f, 0.04f, 0.6f), p.Team, new Vector3(0.2f, 0.99f, 0));             // team-colour roof panel
        Cyl(r, 0.03f, 0.03f, 0.5f, p.Metal, new Vector3(-0.1f, 1.15f, -0.38f), null, 4);          // whip aerial

        var t = Pivot(r, new Vector3(-0.55f, 0.62f, 0));
        m.Turret = t;
        if (rockets)
        {
            Box(t, new Vector3(0.2f, 0.3f, 0.2f), p.Dark, new Vector3(0, 0.15f, 0));
            var rack = Pivot(t, new Vector3(0, 0.35f, 0));
            rack.RotationDegrees = new Vector3(0, 0, 18);
            Box(rack, new Vector3(0.9f, 0.32f, 0.62f), p.Body2, Vector3.Zero);
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 2; j++)
                Cyl(rack, 0.07f, 0.07f, 0.04f, p.Dark, new Vector3(0.46f, -0.08f + j * 0.16f, -0.2f + i * 0.2f), new Vector3(0, 0, -90), 8);
            m.MuzzleHeight = 1.05f;
        }
        else
        {
            Cyl(t, 0.05f, 0.05f, 0.45f, p.Metal, new Vector3(0, 0.22f, 0), null, 6);                 // post
            Box(t, new Vector3(0.36f, 0.14f, 0.12f), p.Dark, new Vector3(0.05f, 0.5f, 0));          // receiver
            Cyl(t, 0.025f, 0.03f, 0.7f, p.Metal, new Vector3(0.55f, 0.5f, 0), new Vector3(0, 0, -90), 6); // barrel
            Box(t, new Vector3(0.04f, 0.3f, 0.4f), p.Body2, new Vector3(0.18f, 0.55f, 0));          // gun shield
            m.MuzzleHeight = 1.1f;
        }
        m.BarHeight = 1.7f;
    }

    private static void AntiAir(Model m, Palette p)
    {
        var r = m.Root;
        if (p.Sleek)
        {
            Box(r, new Vector3(2.2f, 0.4f, 1.1f), p.Body, new Vector3(0, 0.55f, 0));
            foreach (float x in new[] { -0.7f, 0f, 0.7f })
            foreach (float side in new[] { -1f, 1f })
                Cyl(r, 0.26f, 0.26f, 0.2f, p.Dark, new Vector3(x, 0.26f, side * 0.58f), new Vector3(90, 0, 0), 12);
            Box(r, new Vector3(0.55f, 0.35f, 1.05f), p.Body2, new Vector3(0.82f, 0.92f, 0));
            Box(r, new Vector3(0.05f, 0.2f, 0.85f), p.Glass, new Vector3(1.1f, 0.95f, 0));
            Box(r, new Vector3(1.4f, 0.05f, 1.12f), p.Team, new Vector3(-0.3f, 0.77f, 0));
        }
        else
        {
            foreach (float side in new[] { -1f, 1f }) Box(r, new Vector3(2.3f, 0.4f, 0.34f), p.Dark, new Vector3(0, 0.2f, side * 0.6f));
            Box(r, new Vector3(2.2f, 0.44f, 1.1f), p.Body, new Vector3(0, 0.6f, 0));
            Box(r, new Vector3(1.0f, 0.05f, 1.12f), p.Team, new Vector3(0.4f, 0.83f, 0));
        }
        var t = Pivot(r, new Vector3(-0.35f, 0.8f, 0));
        m.Turret = t;
        Cyl(t, 0.38f, 0.42f, 0.2f, p.Body2, new Vector3(0, 0.1f, 0), null, 14);
        if (p.Sleek)
        {
            foreach (float side in new[] { -0.32f, 0.32f })
            {
                var pod = Box(t, new Vector3(0.75f, 0.32f, 0.26f), p.Team, new Vector3(0.1f, 0.42f, side), new Vector3(0, 0, 25));
                for (int i = 0; i < 2; i++)
                    Cyl(pod, 0.06f, 0.06f, 0.05f, p.Glow, new Vector3(0.38f, (i - 0.5f) * 0.14f, 0), new Vector3(0, 0, -90), 8);
            }
        }
        else
        {
            Box(t, new Vector3(0.5f, 0.4f, 0.7f), p.Team, new Vector3(0, 0.38f, 0));
            foreach (float side in new[] { -0.15f, 0.15f })
                Cyl(t, 0.045f, 0.05f, 1.1f, p.Metal, new Vector3(0.5f, 0.75f, side), new Vector3(0, 0, -55), 8);
        }
        m.MuzzleHeight = 1.3f;
        m.BarHeight = 2.0f;
    }

    private static void Harvester(Model m, Palette p)
    {
        var r = m.Root;
        Box(r, new Vector3(2.4f, 0.3f, 1.1f), p.Dark, new Vector3(0, 0.45f, 0));
        foreach (float x in new[] { -0.8f, -0.25f, 0.85f })
        foreach (float side in new[] { -1f, 1f })
            Cyl(r, 0.3f, 0.3f, 0.22f, p.Dark, new Vector3(x, 0.3f, side * 0.56f), new Vector3(90, 0, 0), 12);
        Box(r, new Vector3(0.65f, 0.65f, 1.05f), p.Body, new Vector3(0.85f, 0.92f, 0));
        Box(r, new Vector3(0.05f, 0.28f, 0.85f), p.Glass, new Vector3(1.18f, 1.02f, 0));
        Box(r, new Vector3(0.66f, 0.08f, 1.06f), p.Team, new Vector3(0.85f, 1.28f, 0));
        if (p.Sleek)
        {
            Cyl(r, 0.52f, 0.52f, 1.55f, p.Body2, new Vector3(-0.35f, 1.1f, 0), new Vector3(0, 0, 90), 16);
            foreach (float x in new[] { -0.85f, 0.15f })
                Cyl(r, 0.54f, 0.54f, 0.12f, p.Team, new Vector3(x, 1.1f, 0), new Vector3(0, 0, 90), 16);
            Sphere(r, 0.5f, p.Body2, new Vector3(-1.1f, 1.1f, 0), new Vector3(0.4f, 1, 1));
        }
        else
        {
            Box(r, new Vector3(1.55f, 0.9f, 1.05f), p.Body2, new Vector3(-0.35f, 1.05f, 0));
            Box(r, new Vector3(1.56f, 0.15f, 1.06f), p.Team, new Vector3(-0.35f, 1.3f, 0));
            Cyl(r, 0.07f, 0.07f, 0.5f, p.Dark, new Vector3(0.45f, 1.4f, -0.4f), null, 8);
        }
        m.BarHeight = 2.1f;
    }

    private static void Infantry(Model m, Palette p, bool antiTank)
    {
        var r = m.Root;
        var uniform = p.Sleek ? p.Body2 : p.Body;
        foreach (float side in new[] { -0.08f, 0.08f })
            Box(r, new Vector3(0.12f, 0.42f, 0.11f), p.Dark, new Vector3(0, 0.21f, side));
        Capsule(r, 0.15f, 0.5f, uniform, new Vector3(0, 0.62f, 0));
        Box(r, new Vector3(0.22f, 0.28f, 0.32f), p.Sleek ? p.Team : uniform, new Vector3(0.02f, 0.66f, 0));
        Sphere(r, 0.1f, p.Skin, new Vector3(0, 0.96f, 0));
        Sphere(r, 0.12f, p.Sleek ? p.Body : p.Team, new Vector3(0, 1.0f, 0), new Vector3(1.05f, 0.62f, 1.05f));
        if (p.Sleek) Box(r, new Vector3(0.04f, 0.04f, 0.16f), p.Glow, new Vector3(0.1f, 0.97f, 0));
        if (antiTank)
        {
            Cyl(r, 0.06f, 0.06f, 0.75f, p.Sleek ? p.Body : p.Body2, new Vector3(0.05f, 0.92f, 0.13f), new Vector3(0, 0, -90), 8);
            m.MuzzleHeight = 0.92f;
        }
        else
        {
            Box(r, new Vector3(0.5f, 0.06f, 0.06f), p.Dark, new Vector3(0.22f, 0.66f, 0.1f));
            m.MuzzleHeight = 0.66f;
        }
        m.BarHeight = 1.5f;
    }

    // =================================================================== aircraft

    private static void Fighter(Model m, Palette p)
    {
        var r = m.Root;
        Capsule(r, 0.22f, 2.3f, p.Body, new Vector3(0, 0, 0), new Vector3(0, 0, 90));
        Cyl(r, 0f, 0.2f, 0.5f, p.Body2, new Vector3(1.38f, 0, 0), new Vector3(0, 0, -90), 10);
        Sphere(r, 0.15f, p.Glass, new Vector3(0.55f, 0.15f, 0), new Vector3(1.8f, 0.8f, 0.8f));
        if (p.Sleek)
        {
            Flat(r, new[] { new Vector2(0.55f, 0), new Vector2(-0.75f, 1.3f), new Vector2(-1.05f, 1.3f), new Vector2(-0.95f, 0),
                            new Vector2(-1.05f, -1.3f), new Vector2(-0.75f, -1.3f) }, 0.05f, p.Body, -0.02f);
            Flat(r, new[] { new Vector2(-0.95f, 1.0f), new Vector2(-1.05f, 1.3f), new Vector2(-0.75f, 1.3f) }, 0.06f, p.Team, 0.0f);
            Flat(r, new[] { new Vector2(-0.95f, -1.0f), new Vector2(-0.75f, -1.3f), new Vector2(-1.05f, -1.3f) }, 0.06f, p.Team, 0.0f);
            var fin = Flat(r, new[] { new Vector2(-0.6f, 0), new Vector2(-1.15f, 0.7f), new Vector2(-1.3f, 0.7f), new Vector2(-1.2f, 0) }, 0.04f, p.Team, 0f);
            fin.RotationDegrees = new Vector3(90, 0, 0);
        }
        else
        {
            Box(r, new Vector3(0.6f, 0.06f, 2.7f), p.Body, new Vector3(-0.05f, 0, 0));
            Box(r, new Vector3(0.3f, 0.07f, 0.4f), p.Team, new Vector3(-0.05f, 0, 1.15f));
            Box(r, new Vector3(0.3f, 0.07f, 0.4f), p.Team, new Vector3(-0.05f, 0, -1.15f));
            Box(r, new Vector3(0.35f, 0.05f, 1.2f), p.Body2, new Vector3(-1.05f, 0.05f, 0));
            foreach (float side in new[] { -0.22f, 0.22f })
                Box(r, new Vector3(0.4f, 0.5f, 0.05f), p.Team, new Vector3(-1.05f, 0.3f, side), new Vector3(0, 0, 15));
        }
        Cyl(r, 0.12f, 0.12f, 0.12f, p.Glow, new Vector3(-1.2f, 0, 0), new Vector3(0, 0, 90), 10);
        m.MuzzleHeight = 0f;
        m.BarHeight = 1.0f;
    }

    private static void Bomber(Model m, Palette p)
    {
        var r = m.Root;
        Capsule(r, 0.32f, 3.0f, p.Body, Vector3.Zero, new Vector3(0, 0, 90));
        Sphere(r, 0.2f, p.Glass, new Vector3(1.1f, 0.2f, 0), new Vector3(1.6f, 0.7f, 1.1f));
        if (p.Sleek)
        {
            Flat(r, new[] { new Vector2(0.6f, 0), new Vector2(-0.6f, 2.1f), new Vector2(-1.0f, 2.1f), new Vector2(-0.8f, 0),
                            new Vector2(-1.0f, -2.1f), new Vector2(-0.6f, -2.1f) }, 0.08f, p.Body, -0.05f);
            Flat(r, new[] { new Vector2(-0.4f, 1.3f), new Vector2(-0.6f, 2.1f), new Vector2(-1.0f, 2.1f), new Vector2(-0.75f, 1.3f) }, 0.09f, p.Team, -0.04f);
            Flat(r, new[] { new Vector2(-0.4f, -1.3f), new Vector2(-0.75f, -1.3f), new Vector2(-1.0f, -2.1f), new Vector2(-0.6f, -2.1f) }, 0.09f, p.Team, -0.04f);
        }
        else
        {
            Box(r, new Vector3(0.75f, 0.08f, 4.2f), p.Body, new Vector3(0.05f, 0, 0));
            Box(r, new Vector3(0.76f, 0.09f, 0.6f), p.Team, new Vector3(0.05f, 0, 1.7f));
            Box(r, new Vector3(0.76f, 0.09f, 0.6f), p.Team, new Vector3(0.05f, 0, -1.7f));
        }
        foreach (float z in new[] { -1.2f, -0.6f, 0.6f, 1.2f })
        {
            Cyl(r, 0.13f, 0.13f, 0.6f, p.Body2, new Vector3(0, -0.15f, z), new Vector3(0, 0, 90), 10);
            Cyl(r, 0.1f, 0.1f, 0.05f, p.Glow, new Vector3(-0.32f, -0.15f, z), new Vector3(0, 0, 90), 10);
        }
        Box(r, new Vector3(0.4f, 0.06f, 1.4f), p.Body2, new Vector3(-1.4f, 0.05f, 0));
        Box(r, new Vector3(0.45f, 0.6f, 0.06f), p.Team, new Vector3(-1.4f, 0.32f, 0), new Vector3(0, 0, 18));
        m.MuzzleHeight = -0.2f;
        m.BarHeight = 1.2f;
    }

    // =================================================================== ships

    /// <summary>A submarine: long rounded hull lying low in the water, conning tower, diving planes, prop.</summary>
    private static void Submarine(Model m, Palette p)
    {
        var r = m.Root;
        var hullMat = p.Sleek ? p.Body2 : p.Dark;
        Cyl(r, 0.42f, 0.42f, 3.0f, hullMat, new Vector3(-0.1f, 0.1f, 0), new Vector3(0, 0, 90), 16);
        var bow = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.42f, Height = 0.84f, RadialSegments = 16, Rings = 8 }, MaterialOverride = hullMat };
        bow.Position = new Vector3(1.4f, 0.1f, 0);
        bow.Scale = new Vector3(1.6f, 1f, 1f);
        r.AddChild(bow);
        Cyl(r, 0.42f, 0.08f, 1.1f, hullMat, new Vector3(-2.15f, 0.1f, 0), new Vector3(0, 0, 90), 16); // tapered stern
        Box(r, new Vector3(2.2f, 0.06f, 0.36f), p.Body, new Vector3(0.1f, 0.5f, 0));                         // deck casing
        Box(r, new Vector3(0.75f, 0.62f, 0.3f), p.Body, new Vector3(0.35f, 0.82f, 0));                         // sail
        Box(r, new Vector3(0.6f, 0.05f, 0.9f), p.Body, new Vector3(0.45f, 0.95f, 0));                          // sail planes
        Box(r, new Vector3(0.77f, 0.08f, 0.32f), p.Team, new Vector3(0.35f, 1.12f, 0));
        Cyl(r, 0.025f, 0.025f, 0.5f, p.Metal, new Vector3(0.5f, 1.4f, 0), null, 6);                         // periscope
        Cyl(r, 0.02f, 0.02f, 0.35f, p.Metal, new Vector3(0.25f, 1.32f, 0), null, 6);
        foreach (float s in new[] { -1f, 1f })
            Box(r, new Vector3(0.35f, 0.04f, 0.5f), p.Body, new Vector3(-2.2f, 0.1f, s * 0.35f));                // stern planes
        Box(r, new Vector3(0.35f, 0.7f, 0.04f), p.Body, new Vector3(-2.25f, 0.1f, 0));                         // rudder
        var prop = Pivot(r, new Vector3(-2.65f, 0.1f, 0));
        foreach (float a in new[] { 0f, 72f, 144f, 216f, 288f })
        {
            var blade = Pivot(prop, Vector3.Zero);
            blade.RotationDegrees = new Vector3(a, 0, 0);
            Box(blade, new Vector3(0.04f, 0.3f, 0.08f), p.Metal, new Vector3(0, 0.15f, 0));
        }
        m.Spinners.Add((prop, Vector3.Right, 9f));
        m.Turret = null;
        m.MuzzleHeight = 0.2f;
        m.BarHeight = 1.9f;
    }

    private static void Ship(Model m, Palette p, bool large)
    {
        var r = m.Root;
        float len = large ? 4.4f : 3.2f, beam = large ? 1.4f : 1.15f;
        var hull = new MeshInstance3D { Mesh = HullMesh(len, beam, large ? 0.5f : 0.4f), MaterialOverride = p.Sleek ? p.Body2 : p.Dark };
        r.AddChild(hull);
        Box(r, new Vector3(len * 0.72f, 0.03f, beam * 0.9f), p.Sleek ? p.Body : p.Body2, new Vector3(-len * 0.1f, large ? 0.51f : 0.41f, 0));
        foreach (float side in new[] { -1f, 1f })
            Box(r, new Vector3(len * 0.6f, 0.08f, 0.03f), p.Team, new Vector3(-len * 0.12f, 0.22f, side * beam * 0.5f));

        float deck = large ? 0.52f : 0.42f;
        if (large)
        {
            Box(r, new Vector3(1.3f, 0.45f, 0.9f), p.Body, new Vector3(-0.3f, deck + 0.22f, 0));
            Box(r, new Vector3(0.8f, 0.4f, 0.7f), p.Body, new Vector3(-0.35f, deck + 0.65f, 0));
            Box(r, new Vector3(0.82f, 0.1f, 0.72f), p.Glass, new Vector3(-0.35f, deck + 0.75f, 0));
            Cyl(r, 0.05f, 0.07f, 1.3f, p.Metal, new Vector3(-0.45f, deck + 1.4f, 0), null, 6);
            var dish = Pivot(r, new Vector3(-0.45f, deck + 1.85f, 0));
            Box(dish, new Vector3(0.12f, 0.2f, 0.7f), p.Metal, Vector3.Zero);
            m.Animated = dish;
            m.AnimationKind = "spin";
            Cyl(r, 0.18f, 0.22f, 0.6f, p.Sleek ? p.Body2 : p.Dark, new Vector3(-0.95f, deck + 0.5f, 0), null, 10);
            m.SmokePoints.Add(new Vector3(-0.95f, deck + 0.85f, 0));
            // Rear turret (decorative)
            var rear = Pivot(r, new Vector3(-1.55f, deck, 0));
            Cyl(rear, 0.3f, 0.34f, 0.22f, p.Body, new Vector3(0, 0.11f, 0), null, 12);
            Cyl(rear, 0.05f, 0.05f, 0.8f, p.Metal, new Vector3(-0.5f, 0.15f, 0), new Vector3(0, 0, 90), 8);
        }
        else
        {
            Box(r, new Vector3(0.9f, 0.4f, 0.7f), p.Body, new Vector3(-0.35f, deck + 0.2f, 0));
            Box(r, new Vector3(0.05f, 0.15f, 0.6f), p.Glass, new Vector3(0.11f, deck + 0.28f, 0));
            Cyl(r, 0.03f, 0.04f, 0.7f, p.Metal, new Vector3(-0.45f, deck + 0.7f, 0), null, 6);
        }
        var t = Pivot(r, new Vector3(large ? 1.0f : 0.75f, deck, 0));
        m.Turret = t;
        Cyl(t, large ? 0.36f : 0.26f, large ? 0.4f : 0.3f, 0.24f, p.Sleek ? p.Body : p.Body2, new Vector3(0, 0.12f, 0), null, 12);
        Box(t, new Vector3(0.3f, 0.06f, 0.3f), p.Team, new Vector3(0, 0.26f, 0));
        if (large)
        {
            foreach (float side in new[] { -0.1f, 0.1f })
                Cyl(t, 0.055f, 0.065f, 1.2f, p.Metal, new Vector3(0.75f, 0.15f, side), new Vector3(0, 0, -90), 8);
        }
        else
        {
            foreach (float side in new[] { -0.07f, 0.07f })
                Cyl(t, 0.03f, 0.035f, 0.7f, p.Metal, new Vector3(0.4f, 0.25f, side), new Vector3(0, 0, -70), 6);
        }
        m.MuzzleHeight = deck + 0.2f;
        m.BarHeight = large ? 2.6f : 1.9f;
    }

    /// <summary>A pointed ship hull: flat deck, tapered bow, narrower keel. Waterline is y = 0.</summary>
    private static Mesh HullMesh(float len, float beam, float deckH)
    {
        string key = $"hull:{len}:{beam}:{deckH}";
        if (MeshCache.TryGetValue(key, out var cached)) return cached;
        const int n = 12;
        float stern = -len / 2f, bow = len / 2f, shoulder = len * 0.12f;
        float HalfW(float x) => x <= shoulder ? beam / 2f
            : beam / 2f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((x - shoulder) / (bow - shoulder), 2f)));
        var deckL = new List<Vector3>();
        var deckR = new List<Vector3>();
        var keelL = new List<Vector3>();
        var keelR = new List<Vector3>();
        for (int i = 0; i <= n; i++)
        {
            float x = Mathf.Lerp(stern, bow, i / (float)n);
            float hw = HalfW(x);
            float keelX = Mathf.Lerp(stern + 0.1f, bow - len * 0.12f, i / (float)n);
            float kw = HalfW(keelX) * 0.45f;
            deckL.Add(new Vector3(x, deckH, -hw));
            deckR.Add(new Vector3(x, deckH, hw));
            keelL.Add(new Vector3(keelX, -0.3f, -kw));
            keelR.Add(new Vector3(keelX, -0.3f, kw));
        }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);
        void Tri(Vector3 a, Vector3 b, Vector3 c) { st.AddVertex(a); st.AddVertex(b); st.AddVertex(c); }
        for (int i = 0; i < n; i++)
        {
            // Sides
            Tri(deckL[i], deckL[i + 1], keelL[i]);
            Tri(deckL[i + 1], keelL[i + 1], keelL[i]);
            Tri(deckR[i], keelR[i], deckR[i + 1]);
            Tri(deckR[i + 1], keelR[i], keelR[i + 1]);
            // Deck and bottom
            Tri(deckL[i], deckR[i], deckL[i + 1]);
            Tri(deckR[i], deckR[i + 1], deckL[i + 1]);
            Tri(keelL[i], keelL[i + 1], keelR[i]);
            Tri(keelR[i], keelL[i + 1], keelR[i + 1]);
        }
        // Transom
        Tri(deckL[0], keelL[0], deckR[0]);
        Tri(deckR[0], keelL[0], keelR[0]);
        st.GenerateNormals();
        var mesh = st.Commit();
        MeshCache[key] = mesh;
        return mesh;
    }

    // =================================================================== buildings
    // Built in footprint space: x in [-w/2, w/2], z in [-h/2, h/2], front faces +Z (south).

    private static void Foundation(Node3D r, Palette p, float w, float h)
    {
        Box(r, new Vector3(w + 0.2f, 0.7f, h + 0.2f), p.Concrete, new Vector3(0, -0.2f, 0));
        Box(r, new Vector3(w + 0.22f, 0.05f, 0.12f), p.Hazard, new Vector3(0, 0.15f, h / 2f + 0.05f));
    }

    private static void Hq(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        float w = d.FootW, h = d.FootH;
        Foundation(r, p, w, h);
        if (p.Sleek)
        {
            Box(r, new Vector3(w - 0.6f, 1.4f, h - 0.6f), p.Body, new Vector3(0, 0.85f, 0));
            Box(r, new Vector3(w - 1.5f, 1.1f, h - 1.5f), p.Body2, new Vector3(0, 2.1f, 0));
            Box(r, new Vector3(w - 1.48f, 0.25f, h - 1.48f), p.Glass, new Vector3(0, 2.25f, 0));
            Sphere(r, 0.85f, p.Glass, new Vector3(0, 2.65f, 0), new Vector3(1, 0.55f, 1));
            Box(r, new Vector3(w - 0.58f, 0.12f, h - 0.58f), p.Team, new Vector3(0, 1.5f, 0));
            Box(r, new Vector3(1.4f, 0.6f, 0.05f), p.Team, new Vector3(0, 0.9f, h / 2f - 0.28f));
            Box(r, new Vector3(1.0f, 0.8f, 0.06f), p.Dark, new Vector3(0, 0.55f, h / 2f - 0.27f));
            Cyl(r, 0.03f, 0.05f, 1.6f, p.Metal, new Vector3(0.8f, 3.2f, -0.6f), null, 6);
            Sphere(r, 0.08f, p.Glow, new Vector3(0.8f, 4.0f, -0.6f));
        }
        else
        {
            Box(r, new Vector3(w - 0.5f, 1.6f, h - 0.5f), p.Body, new Vector3(0, 0.9f, 0));
            foreach (var (cx, cz) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
            {
                var c = new Vector3(cx * (w / 2f - 0.4f), 0, cz * (h / 2f - 0.4f));
                Cyl(r, 0.42f, 0.48f, 2.3f, p.Body2, c + new Vector3(0, 1.15f, 0), null, 10);
                Cyl(r, 0.5f, 0.5f, 0.2f, p.Team, c + new Vector3(0, 2.4f, 0), null, 10);
            }
            Box(r, new Vector3(w - 1.6f, 1.2f, h - 1.6f), p.Body2, new Vector3(0, 2.25f, 0));
            for (int i = 0; i < 5; i++)
                Box(r, new Vector3(0.25f, 0.25f, 0.25f), p.Body, new Vector3(-0.9f + i * 0.45f, 2.95f, h / 2f - 0.85f));
            Box(r, new Vector3(1.1f, 0.9f, 0.08f), p.Dark, new Vector3(0, 0.6f, h / 2f - 0.24f));
            Cyl(r, 0.04f, 0.04f, 2.2f, p.Metal, new Vector3(-0.5f, 3.9f, 0), null, 6);
            Box(r, new Vector3(0.7f, 0.45f, 0.03f), p.Team, new Vector3(-0.15f, 4.7f, 0));
        }
        var dish = Pivot(r, new Vector3(-(w / 2f - 0.9f), p.Sleek ? 1.65f : 1.8f, h / 2f - 0.9f));
        Cyl(dish, 0.45f, 0.08f, 0.15f, p.Metal, new Vector3(0, 0.4f, 0), new Vector3(35, 0, 0), 14);
        Cyl(dish, 0.04f, 0.04f, 0.4f, p.Metal, new Vector3(0, 0.2f, 0), null, 6);
        m.Animated = dish;
        m.AnimationKind = "spin";
        m.BarHeight = 4.6f;
    }

    private static void PowerPlant(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        float w = d.FootW, h = d.FootH;
        Foundation(r, p, w, h);
        if (p.Sleek)
        {
            Cyl(r, 1.15f, 1.25f, 0.5f, p.Body, new Vector3(0, 0.25f, 0), null, 20);
            Cyl(r, 0.7f, 0.75f, 1.7f, p.Body2, new Vector3(0, 1.1f, 0), null, 18);
            Sphere(r, 0.7f, p.Body, new Vector3(0, 1.95f, 0), new Vector3(1, 0.5f, 1));
            var ring = Pivot(r, new Vector3(0, 1.25f, 0));
            Torus(ring, 0.82f, 0.98f, p.Glow);
            Box(ring, new Vector3(0.15f, 0.15f, 2.0f), p.Glow, Vector3.Zero);
            m.Animated = ring;
            m.AnimationKind = "spin";
            Box(r, new Vector3(0.8f, 0.5f, 0.06f), p.Team, new Vector3(0, 0.5f, h / 2f - 0.3f));
            foreach (float x in new[] { -1.05f, 1.05f })
                Cyl(r, 0.22f, 0.28f, 0.9f, p.Body, new Vector3(x, 0.45f, -0.95f), null, 10);
        }
        else
        {
            Box(r, new Vector3(w - 0.4f, 1.2f, h - 1.2f), p.Body, new Vector3(0, 0.6f, 0.35f));
            Box(r, new Vector3(w - 0.38f, 0.15f, h - 1.18f), p.Team, new Vector3(0, 1.25f, 0.35f));
            for (int i = 0; i < 4; i++) Box(r, new Vector3(0.45f, 0.5f, 0.05f), p.Dark, new Vector3(-0.9f + i * 0.6f, 0.6f, h / 2f - 0.05f));
            foreach (float x in new[] { -0.7f, 0.7f })
            {
                Cyl(r, 0.2f, 0.26f, 2.8f, p.Body2, new Vector3(x, 1.4f, -0.95f), null, 10);
                Cyl(r, 0.27f, 0.27f, 0.15f, p.Team, new Vector3(x, 2.2f, -0.95f), null, 10);
                m.SmokePoints.Add(new Vector3(x, 2.9f, -0.95f));
            }
        }
        m.BarHeight = 3.4f;
    }

    private static void Refinery(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        float w = d.FootW, h = d.FootH;
        Foundation(r, p, w, h);
        foreach (float x in new[] { -1.25f, 0.05f })
        {
            Cyl(r, 0.6f, 0.6f, 1.2f, p.Sleek ? p.Body : p.Body2, new Vector3(x, 0.6f, -0.55f), null, 16);
            Cyl(r, 0.62f, 0.62f, 0.14f, p.Team, new Vector3(x, 0.95f, -0.55f), null, 16);
            Sphere(r, 0.6f, p.Sleek ? p.Body : p.Body2, new Vector3(x, 1.2f, -0.55f), new Vector3(1, 0.3f, 1));
        }
        Cyl(r, 0.28f, 0.32f, 3.2f, p.Metal, new Vector3(1.35f, 1.6f, -0.6f), null, 10);
        for (int i = 0; i < 3; i++) Cyl(r, 0.36f, 0.36f, 0.08f, p.Dark, new Vector3(1.35f, 0.8f + i * 0.8f, -0.6f), null, 10);
        if (!p.Sleek) m.SmokePoints.Add(new Vector3(1.35f, 3.3f, -0.6f));
        Box(r, new Vector3(2.6f, 0.12f, 0.12f), p.Metal, new Vector3(0, 1.4f, -0.55f));
        Box(r, new Vector3(1.8f, 0.05f, 0.9f), p.Dark, new Vector3(-0.3f, 0.16f, h / 2f - 0.5f));
        for (int i = 0; i < 4; i++) Box(r, new Vector3(0.3f, 0.06f, 0.1f), p.Hazard, new Vector3(-1.0f + i * 0.47f, 0.18f, h / 2f - 0.08f));
        Box(r, new Vector3(0.6f, 0.7f, 0.6f), p.Sleek ? p.Body2 : p.Body, new Vector3(1.4f, 0.35f, h / 2f - 0.45f));
        m.BarHeight = 3.8f;
    }

    private static void Derrick(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        Foundation(r, p, d.FootW, d.FootH);
        Box(r, new Vector3(1.7f, 0.15f, 0.6f), p.Dark, new Vector3(0, 0.2f, 0));
        foreach (float z in new[] { -0.18f, 0.18f })
        {
            Box(r, new Vector3(0.08f, 1.3f, 0.08f), p.Metal, new Vector3(-0.15f, 0.85f, z), new Vector3(0, 0, 10));
            Box(r, new Vector3(0.08f, 1.3f, 0.08f), p.Metal, new Vector3(0.15f, 0.85f, z), new Vector3(0, 0, -10));
        }
        var beam = Pivot(r, new Vector3(0, 1.5f, 0));
        Box(beam, new Vector3(1.7f, 0.14f, 0.14f), p.Team, Vector3.Zero);
        Box(beam, new Vector3(0.22f, 0.5f, 0.18f), p.Sleek ? p.Body : p.Body2, new Vector3(0.88f, -0.15f, 0));
        Cyl(beam, 0.22f, 0.22f, 0.2f, p.Dark, new Vector3(-0.75f, -0.15f, 0), new Vector3(90, 0, 0), 10);
        m.Animated = beam;
        m.AnimationKind = "rock";
        Cyl(r, 0.02f, 0.02f, 1.3f, p.Metal, new Vector3(0.92f, 0.7f, 0), null, 4);
        Cyl(r, 0.28f, 0.28f, 0.6f, p.Sleek ? p.Body : p.Body2, new Vector3(-0.55f, 0.45f, 0.62f), null, 10);
        m.BarHeight = 2.4f;
    }

    private static void Barracks(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        float w = d.FootW, h = d.FootH;
        Foundation(r, p, w, h);
        if (p.Sleek)
        {
            Cyl(r, 1.15f, 1.15f, h - 0.4f, p.Body, new Vector3(0, 0.1f, 0), new Vector3(90, 0, 0), 20);
            Box(r, new Vector3(w, 0.3f, h), p.Concrete, new Vector3(0, -0.3f, 0));
            Box(r, new Vector3(0.9f, 0.85f, 0.06f), p.Dark, new Vector3(0, 0.45f, h / 2f - 0.19f));
            Box(r, new Vector3(2.32f, 0.15f, h - 0.6f), p.Team, new Vector3(0, 1.22f, 0));
            Box(r, new Vector3(0.5f, 0.06f, 0.06f), p.Glow, new Vector3(0, 0.95f, h / 2f - 0.17f));
        }
        else
        {
            Box(r, new Vector3(w - 0.4f, 0.9f, h - 1.0f), p.Body, new Vector3(0, 0.45f, -0.3f));
            Prism(r, new Vector3(w - 0.3f, 0.5f, h - 0.9f), p.Body2, new Vector3(0, 1.15f, -0.3f), 0.5f);
            Box(r, new Vector3(0.7f, 0.65f, 0.06f), p.Dark, new Vector3(0, 0.33f, h / 2f - 0.8f));
            for (int i = 0; i < 6; i++)
                Box(r, new Vector3(0.38f, 0.2f, 0.25f), Materials.Lit(new Color(0.55f, 0.5f, 0.38f), 1f), new Vector3(-1.1f + i * 0.45f, 0.2f, h / 2f - 0.25f));
        }
        Cyl(r, 0.03f, 0.03f, 2.4f, p.Metal, new Vector3(w / 2f - 0.3f, 1.2f, h / 2f - 0.3f), null, 6);
        Box(r, new Vector3(0.6f, 0.38f, 0.03f), p.Team, new Vector3(w / 2f - 0.6f, 2.2f, h / 2f - 0.3f));
        m.BarHeight = 2.8f;
    }

    private static void Factory(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        float w = d.FootW, h = d.FootH;
        Foundation(r, p, w, h);
        Box(r, new Vector3(w - 0.4f, 1.8f, h - 0.8f), p.Body, new Vector3(0, 0.9f, -0.2f));
        for (int i = 0; i < 3; i++)
        {
            Prism(r, new Vector3(1.1f, 0.6f, h - 0.8f), p.Body2, new Vector3(-1.2f + i * 1.2f, 2.1f, -0.2f), 0f, new Vector3(0, 90, 0));
            Box(r, new Vector3(0.05f, 0.5f, h - 0.85f), p.Glass, new Vector3(-1.2f + i * 1.2f - 0.53f, 2.05f, -0.2f));
        }
        Box(r, new Vector3(2.2f, 1.4f, 0.06f), p.Dark, new Vector3(0, 0.75f, h / 2f - 0.58f));
        for (int i = 0; i < 5; i++) Box(r, new Vector3(2.2f, 0.03f, 0.07f), p.Metal, new Vector3(0, 0.25f + i * 0.28f, h / 2f - 0.56f));
        Box(r, new Vector3(w - 0.38f, 0.25f, 0.08f), p.Team, new Vector3(0, 1.65f, h / 2f - 0.58f));
        Cyl(r, 0.22f, 0.26f, 2.4f, p.Body2, new Vector3(w / 2f - 0.5f, 2.2f, -h / 2f + 0.6f), null, 10);
        if (!p.Sleek) m.SmokePoints.Add(new Vector3(w / 2f - 0.5f, 3.45f, -h / 2f + 0.6f));
        else Cyl(r, 0.27f, 0.27f, 0.08f, p.Glow, new Vector3(w / 2f - 0.5f, 3.42f, -h / 2f + 0.6f), null, 10);
        m.BarHeight = 3.4f;
    }

    private static void Airfield(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        float w = d.FootW, h = d.FootH;
        Box(r, new Vector3(w + 0.2f, 0.5f, h + 0.2f), p.Sleek ? p.Concrete : Materials.Lit(new Color(0.48f, 0.42f, 0.32f), 1f), new Vector3(0, -0.12f, 0));
        Box(r, new Vector3(w - 0.2f, 0.03f, 1.3f), p.Dark, new Vector3(0, 0.14f, 0.85f));
        for (int i = 0; i < 6; i++) Box(r, new Vector3(0.4f, 0.04f, 0.1f), Materials.Lit(Colors.White, 0.8f), new Vector3(-2f + i * 0.8f, 0.16f, 0.85f));
        foreach (float x in new[] { -w / 2f + 0.2f, w / 2f - 0.2f })
            Box(r, new Vector3(0.1f, 0.05f, 1.3f), p.Team, new Vector3(x, 0.16f, 0.85f));
        if (p.Sleek)
        {
            Cyl(r, 1.0f, 1.0f, 2.4f, p.Body, new Vector3(-0.6f, 0.0f, -1.0f), new Vector3(0, 0, 90), 16);
            Box(r, new Vector3(2.4f, 0.12f, 0.1f), p.Team, new Vector3(-0.6f, 0.85f, -0.35f));
        }
        else
        {
            Cyl(r, 0.95f, 0.95f, 2.4f, p.Body2, new Vector3(-0.6f, 0.0f, -1.0f), new Vector3(0, 0, 90), 10);
            Box(r, new Vector3(2.4f, 0.1f, 0.1f), p.Team, new Vector3(-0.6f, 0.75f, -0.4f));
        }
        Cyl(r, 0.25f, 0.3f, 2.2f, p.Body2, new Vector3(w / 2f - 0.6f, 1.1f, -h / 2f + 0.6f), null, 10);
        Box(r, new Vector3(0.8f, 0.45f, 0.8f), p.Glass, new Vector3(w / 2f - 0.6f, 2.35f, -h / 2f + 0.6f));
        Box(r, new Vector3(0.9f, 0.1f, 0.9f), p.Team, new Vector3(w / 2f - 0.6f, 2.63f, -h / 2f + 0.6f));
        var radar = Pivot(r, new Vector3(w / 2f - 0.6f, 2.75f, -h / 2f + 0.6f));
        Box(radar, new Vector3(0.08f, 0.16f, 0.7f), p.Metal, new Vector3(0, 0.08f, 0));
        m.Animated = radar;
        m.AnimationKind = "spin";
        m.BarHeight = 3.4f;
    }

    private static void Shipyard(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        float w = d.FootW, h = d.FootH;
        Foundation(r, p, w, h);
        Box(r, new Vector3(w - 0.6f, 1.2f, 1.5f), p.Body, new Vector3(0, 0.6f, -h / 2f + 1.0f));
        Box(r, new Vector3(w - 0.58f, 0.2f, 1.52f), p.Team, new Vector3(0, 1.15f, -h / 2f + 1.0f));
        // Piers reaching out over the water (front, +Z)
        foreach (float x in new[] { -1.2f, 1.2f })
        {
            Box(r, new Vector3(0.7f, 0.2f, h + 2.5f), p.Concrete, new Vector3(x, 0.1f, 1.2f));
            for (int i = 0; i < 4; i++) Cyl(r, 0.08f, 0.08f, 1.4f, p.Dark, new Vector3(x, -0.6f, 0.2f + i * 1.0f), null, 6);
        }
        var crane = Pivot(r, new Vector3(0, 0, 1.0f));
        foreach (float x in new[] { -1.2f, 1.2f }) Box(crane, new Vector3(0.12f, 2.6f, 0.12f), p.Metal, new Vector3(x, 1.4f, 0));
        Box(crane, new Vector3(2.6f, 0.25f, 0.3f), p.Team, new Vector3(0, 2.75f, 0));
        Box(crane, new Vector3(0.3f, 0.3f, 0.4f), p.Hazard, new Vector3(0.3f, 2.45f, 0));
        Cyl(crane, 0.01f, 0.01f, 1.3f, p.Dark, new Vector3(0.3f, 1.65f, 0), null, 4);
        m.BarHeight = 3.4f;
    }

    private static void Turret(Model m, Palette p, EntityDef d)
    {
        var r = m.Root;
        Foundation(r, p, d.FootW, d.FootH);
        if (p.Sleek) Cyl(r, 0.8f, 0.95f, 0.55f, p.Body, new Vector3(0, 0.27f, 0), null, 16);
        else Box(r, new Vector3(1.8f, 0.65f, 1.8f), p.Body, new Vector3(0, 0.32f, 0));
        var t = Pivot(r, new Vector3(0, p.Sleek ? 0.55f : 0.65f, 0));
        m.Turret = t;
        if (p.Sleek)
        {
            Sphere(t, 0.58f, p.Body2, new Vector3(0, 0.15f, 0), new Vector3(1, 0.7f, 1));
            Torus(t, 0.5f, 0.6f, p.Team, new Vector3(0, 0.12f, 0));
            Cyl(t, 0.08f, 0.09f, 1.3f, p.Metal, new Vector3(0.8f, 0.22f, 0), new Vector3(0, 0, -90), 10);
            for (int i = 0; i < 3; i++) Torus(t, 0.1f, 0.15f, p.Glow, new Vector3(0.5f + i * 0.25f, 0.22f, 0), new Vector3(0, 0, 90));
        }
        else
        {
            Box(t, new Vector3(1.0f, 0.5f, 0.95f), p.Team, new Vector3(0, 0.25f, 0));
            Box(t, new Vector3(0.12f, 0.6f, 1.1f), p.Body2, new Vector3(0.5f, 0.3f, 0));
            Cyl(t, 0.1f, 0.12f, 1.5f, p.Metal, new Vector3(1.2f, 0.3f, 0), new Vector3(0, 0, -90), 10);
        }
        m.MuzzleHeight = 0.9f;
        m.BarHeight = 2.2f;
    }

    // =================================================================== primitives

    private static Node3D Pivot(Node3D parent, Vector3 pos)
    {
        var n = new Node3D { Position = pos };
        parent.AddChild(n);
        return n;
    }

    private static MeshInstance3D Add(Node3D parent, Mesh mesh, Material mat, Vector3 pos, Vector3? rotDeg, Vector3? scale = null)
    {
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = pos };
        if (rotDeg is { } r) mi.RotationDegrees = r;
        if (scale is { } s) mi.Scale = s;
        parent.AddChild(mi);
        return mi;
    }

    private static T Cached<T>(string key, Func<T> make) where T : Mesh
    {
        if (MeshCache.TryGetValue(key, out var m)) return (T)m;
        var mesh = make();
        MeshCache[key] = mesh;
        return mesh;
    }

    private static MeshInstance3D Box(Node3D parent, Vector3 size, Material mat, Vector3 pos, Vector3? rotDeg = null) =>
        Add(parent, Cached($"box:{size}", () => new BoxMesh { Size = size }), mat, pos, rotDeg);

    private static MeshInstance3D Cyl(Node3D parent, float top, float bottom, float height, Material mat, Vector3 pos, Vector3? rotDeg = null, int segs = 16) =>
        Add(parent, Cached($"cyl:{top}:{bottom}:{height}:{segs}",
            () => new CylinderMesh { TopRadius = top, BottomRadius = bottom, Height = height, RadialSegments = segs, Rings = 1 }), mat, pos, rotDeg);

    private static MeshInstance3D Sphere(Node3D parent, float radius, Material mat, Vector3 pos, Vector3? scale = null) =>
        Add(parent, Cached($"sph:{radius}", () => new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 16, Rings = 8 }), mat, pos, null, scale);

    private static MeshInstance3D Capsule(Node3D parent, float radius, float height, Material mat, Vector3 pos, Vector3? rotDeg = null) =>
        Add(parent, Cached($"cap:{radius}:{height}", () => new CapsuleMesh { Radius = radius, Height = height, RadialSegments = 12, Rings = 4 }), mat, pos, rotDeg);

    private static MeshInstance3D Prism(Node3D parent, Vector3 size, Material mat, Vector3 pos, float leftToRight, Vector3? rotDeg = null) =>
        Add(parent, Cached($"prism:{size}:{leftToRight}", () => new PrismMesh { Size = size, LeftToRight = leftToRight }), mat, pos, rotDeg);

    private static MeshInstance3D Torus(Node3D parent, float inner, float outer, Material mat, Vector3? pos = null, Vector3? rotDeg = null) =>
        Add(parent, Cached($"torus:{inner}:{outer}", () => new TorusMesh { InnerRadius = inner, OuterRadius = outer, Rings = 24, RingSegments = 8 }), mat, pos ?? Vector3.Zero, rotDeg);

    /// <summary>A flat plate from a polygon in the XZ plane (wings, fins), extruded by thickness.</summary>
    private static MeshInstance3D Flat(Node3D parent, Vector2[] pts, float thickness, Material mat, float y)
    {
        string key = "flat:" + string.Join(";", Array.ConvertAll(pts, v => v.ToString())) + thickness;
        var mesh = Cached(key, () =>
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            st.SetSmoothGroup(uint.MaxValue);
            Vector2 c = Vector2.Zero;
            foreach (var v in pts) c += v;
            c /= pts.Length;
            float t = thickness / 2f;
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2)
            {
                // Both windings, so the plate renders from either side.
                st.AddVertex(p0); st.AddVertex(p1); st.AddVertex(p2);
                st.AddVertex(p0); st.AddVertex(p2); st.AddVertex(p1);
            }
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Length];
                Tri(new Vector3(c.X, t, c.Y), new Vector3(b.X, t, b.Y), new Vector3(a.X, t, a.Y));
                Tri(new Vector3(c.X, -t, c.Y), new Vector3(a.X, -t, a.Y), new Vector3(b.X, -t, b.Y));
                Tri(new Vector3(a.X, t, a.Y), new Vector3(b.X, t, b.Y), new Vector3(b.X, -t, b.Y));
                Tri(new Vector3(a.X, t, a.Y), new Vector3(b.X, -t, b.Y), new Vector3(a.X, -t, a.Y));
            }
            st.GenerateNormals();
            return st.Commit();
        });
        return Add(parent, mesh, mat, new Vector3(0, y, 0), null);
    }
}
