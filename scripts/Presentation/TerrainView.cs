using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Draws the battlefield from the simulation's Terrain: a shaded height mesh (extending past
/// the playable area so the world doesn't end at the map edge), an animated sea, forests,
/// rocks, the neutral town, oil wells and oil-field pools.
/// </summary>
public partial class TerrainView : Node3D
{
    public const int Margin = 40;

    private Terrain _terrain;
    private MapDef _map;
    private readonly List<(OilField field, List<Node3D> pools)> _pools = new();
    private readonly Dictionary<int, Node3D> _wellHeads = new();
    private static NoiseTexture2D _noise;

    public static NoiseTexture2D SharedNoise => _noise ??= new NoiseTexture2D
    {
        Width = 256,
        Height = 256,
        Seamless = true,
        GenerateMipmaps = true,
        Noise = new FastNoiseLite { Frequency = 0.035f, FractalOctaves = 4, Seed = 11 },
    };

    public static TerrainView Create(Terrain terrain, MapDef map)
    {
        var v = new TerrainView { Name = "Terrain", _terrain = terrain, _map = map };
        Instance = v;
        v.BuildGround();
        v.BuildSea();
        v.BuildForests();
        v.BuildRocks();
        v.BuildScrub();
        v.BuildTown();
        v.BuildOil();
        v.BuildBridges();
        v.BuildWaterfalls();
        v.BuildIce();
        v.BuildVolcano();
        return v;
    }

    /// <summary>Visual height of the ground (or sea surface) at a sim position.</summary>
    public float HeightAt(Vec2 p) => _terrain.SurfaceHeight(p.X, p.Y);

    /// <summary>Where land units stand: the ground, or the deck when they're on a bridge.</summary>
    public float GroundAt(Vec2 p)
    {
        float g = _terrain.GroundHeight(p.X, p.Y);
        return _terrain.IsBridge((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y)) ? MathF.Max(g, Terrain.DeckHeight) : g;
    }

    /// <summary>Theme family for older code paths: 0 temperate, 1 snow, 2 dry.</summary>
    public int ThemeIndex => Look.Family;

    /// <summary>The full look of this map's terrain theme.</summary>
    public ThemeLook Look => ThemeLook.For(_terrain.Theme);

    // ---------------------------------------------------------------- ground

    private void BuildGround()
    {
        int w = _terrain.Width, h = _terrain.Height;
        int x0 = -Margin, z0 = -Margin, x1 = w + Margin, z1 = h + Margin;
        int nx = x1 - x0 + 1, nz = z1 - z0 + 1;

        var heights = new float[nx * nz];
        for (int j = 0; j < nz; j++)
        for (int i = 0; i < nx; i++)
            heights[j * nx + i] = _terrain.GroundHeight(x0 + i, z0 + j);

        var verts = new Vector3[nx * nz];
        var normals = new Vector3[nx * nz];
        for (int j = 0; j < nz; j++)
        for (int i = 0; i < nx; i++)
        {
            float hl = heights[j * nx + Math.Max(i - 1, 0)], hr = heights[j * nx + Math.Min(i + 1, nx - 1)];
            float hd = heights[Math.Max(j - 1, 0) * nx + i], hu = heights[Math.Min(j + 1, nz - 1) * nx + i];
            verts[j * nx + i] = new Vector3(x0 + i, heights[j * nx + i], z0 + j);
            normals[j * nx + i] = new Vector3(hl - hr, 2f, hd - hu).Normalized();
        }
        var indices = new int[(nx - 1) * (nz - 1) * 6];
        int k = 0;
        for (int j = 0; j < nz - 1; j++)
        for (int i = 0; i < nx - 1; i++)
        {
            int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1;
            indices[k++] = a; indices[k++] = b; indices[k++] = c;
            indices[k++] = b; indices[k++] = d; indices[k++] = c;
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/terrain.gdshader") };
        mat.SetShaderParameter("type_map", BuildTypeMap());
        mat.SetShaderParameter("noise_tex", SharedNoise);
        mat.SetShaderParameter("map_size", new Vector2(w, h));
        mat.SetShaderParameter("water_level", Terrain.WaterLevel);
        mat.SetShaderParameter("theme", ThemeIndex);
        var look = Look;
        mat.SetShaderParameter("dunes", look.Key == "desert");
        mat.SetShaderParameter("grass_lo", look.GrassLow);
        mat.SetShaderParameter("grass_hi", look.GrassHigh);
        mat.SetShaderParameter("dirt_col", look.Dirt);
        mat.SetShaderParameter("sand_col", look.Sand);
        mat.SetShaderParameter("rock_col", look.Rock);
        mat.SetShaderParameter("rock_theme_tint", look.RockTint);
        mat.SetShaderParameter("snow_line", look.SnowLine);
        mat.SetShaderParameter("dryness", look.Dryness);
        mat.SetShaderParameter("dry_col", look.DryColour);
        mat.SetShaderParameter("wetness", look.Wetness);
        mat.SetShaderParameter("lava", look.Lava);
        _groundMat = mat;
        TerrainTextures.Apply(mat, look.Key);
        AddChild(new MeshInstance3D { Name = "Ground", Mesh = mesh, MaterialOverride = mat });
    }

    private ImageTexture BuildTypeMap()
    {
        int w = _terrain.Width, h = _terrain.Height;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        var town = TownRects();
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var t = _terrain.TypeAt(x, y);
            float sand = t is CellType.Beach or CellType.Water or CellType.Bridge or CellType.Ford or CellType.Falls ? 1f : 0f;
            float oil = t is CellType.OilField or CellType.OilWell ? 1f : 0f;
            // Pavement = 1, rocky ground = 0.5 (decoded in the shader).
            float pave = t == CellType.Town ? 1f : t is CellType.Rock or CellType.Mountain ? 0.5f : 0f;
            foreach (var r in town)
                if (x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H) pave = 1f;
            float forest = t == CellType.Forest ? 1f : 0f;
            img.SetPixel(x, y, new Color(sand, oil, pave, forest));
        }
        return ImageTexture.CreateFromImage(img);
    }

    private List<RectDef> TownRects()
    {
        var list = new List<RectDef>();
        foreach (var t in _map.AllTowns)
        {
            list.Add(t);
            if (_map.Mirror)
                list.Add(new RectDef { X = _terrain.Width - t.X - t.W, Y = t.Y, W = t.W, H = t.H });
        }
        return list;
    }

    // ---------------------------------------------------------------- sea

    private ShaderMaterial _waterMat, _groundMat;

    /// <summary>Hooks up the painted battle marks (tracks, scorch) and the drifting cloud shadows.</summary>
    public void SetGroundEffects(Texture2D marks, float cloudStrength)
    {
        if (_groundMat == null) return;
        _groundMat.SetShaderParameter("marks_map", marks);
        _groundMat.SetShaderParameter("has_marks", marks != null);
        _groundMat.SetShaderParameter("cloud_strength", cloudStrength);
        _groundMat.SetShaderParameter("cloud_wind", new Vector2(Effects.Wind.X, Effects.Wind.Z));
    }

    /// <summary>The terrain type under a point (for dust, splashes and so on).</summary>
    public CellType CellAt(Vec2 p) => _terrain.TypeAt((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));

    /// <summary>Refraction and real depth cost a screen copy: on from Medium up.</summary>
    public void ApplyWaterQuality() => _waterMat?.SetShaderParameter("use_screen", Rts.UI.Settings.Quality >= 1);

    private void BuildSea()
    {
        int w = _terrain.Width, h = _terrain.Height;
        float ox = -Margin, oz = -Margin, sx = w + 2 * Margin, sz = h + 2 * Margin;

        int res = 2; // depth texels per cell
        int iw = (int)sx * res / 2, ih = (int)sz * res / 2;
        var img = Image.CreateEmpty(iw, ih, false, Image.Format.R8);
        for (int y = 0; y < ih; y++)
        for (int x = 0; x < iw; x++)
        {
            float wx = ox + (x + 0.5f) * sx / iw, wz = oz + (y + 0.5f) * sz / ih;
            float depth = Mathf.Clamp((Terrain.WaterLevel - _terrain.GroundHeight(wx, wz)) / 2.4f, 0f, 1f);
            img.SetPixel(x, y, new Color(depth, 0, 0));
        }

        // Flow map: river direction (RG) and speed (B), at the same resolution as the depth map.
        var flow = Image.CreateEmpty(iw, ih, false, Image.Format.Rgb8);
        for (int y = 0; y < ih; y++)
        for (int x = 0; x < iw; x++)
        {
            float wx = ox + (x + 0.5f) * sx / iw, wz = oz + (y + 0.5f) * sz / ih;
            var (dx, dy, sp) = _terrain.RiverFlow(wx, wz);
            flow.SetPixel(x, y, new Color(dx * 0.5f + 0.5f, dy * 0.5f + 0.5f, sp));
        }

        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/water.gdshader") };
        _waterMat = mat;
        mat.SetShaderParameter("depth_map", ImageTexture.CreateFromImage(img));
        mat.SetShaderParameter("flow_map", ImageTexture.CreateFromImage(flow));
        mat.SetShaderParameter("theme", ThemeIndex);
        mat.SetShaderParameter("shallow_col", Look.WaterShallow);
        mat.SetShaderParameter("deep_col", Look.WaterDeep);
        mat.SetShaderParameter("lava", Look.LavaLakes ? 1f : 0f);
        mat.SetShaderParameter("wind", new Vector2(Effects.Wind.X, Effects.Wind.Z));
        mat.SetShaderParameter("night", Atmosphere.Time == TimeOfDay.Night ? 1f : Atmosphere.Time == TimeOfDay.Dusk ? 0.35f : 0f);
        ApplyWaterQuality();
        mat.SetShaderParameter("noise_tex", SharedNoise);
        mat.SetShaderParameter("area_origin", new Vector2(ox, oz));
        mat.SetShaderParameter("area_size", new Vector2(sx, sz));

        AddChild(new MeshInstance3D
        {
            Name = "Sea",
            Mesh = new PlaneMesh { Size = new Vector2(sx, sz), SubdivideWidth = 120, SubdivideDepth = 96 },
            MaterialOverride = mat,
            Position = new Vector3(ox + sx / 2f, Terrain.WaterLevel, oz + sz / 2f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        });
    }

    // ---------------------------------------------------------------- forests

    private void BuildForests()
    {
        var look = Look;
        var trees = new List<Transform3D>();
        var colours = new List<Color>();
        var rng = new RandomNumberGenerator { Seed = (ulong)(_map.Seed * 7 + 3) };

        void AddTree(float x, float z, float scale)
        {
            float y = _terrain.GroundHeight(x, z);
            if (y < Terrain.WaterLevel + 0.15f) return;
            var basis = Basis.FromEuler(new Vector3(0, rng.RandfRange(0, Mathf.Tau), 0)).Scaled(Vector3.One * scale);
            trees.Add(new Transform3D(basis, new Vector3(x, y, z)));
            colours.Add(new Color(rng.Randf(), rng.Randf(), rng.Randf())); // random picks, resolved per kind below
        }

        for (int y = 0; y < _terrain.Height; y++)
        for (int x = 0; x < _terrain.Width; x++)
        {
            if (_terrain.TypeAt(x, y) != CellType.Forest) continue;
            AddTree(x + rng.RandfRange(0.15f, 0.85f), y + rng.RandfRange(0.15f, 0.85f), rng.RandfRange(0.8f, 1.35f));
            if (rng.Randf() < 0.35f) AddTree(x + rng.Randf(), y + rng.Randf(), rng.RandfRange(0.6f, 1.0f));
        }

        // Framing woods outside the playable area (north, west and east edges).
        for (int i = 0; i < 1400; i++)
        {
            float x = rng.RandfRange(-Margin, _terrain.Width + Margin);
            float z = rng.RandfRange(-Margin, _terrain.Height + Margin);
            bool outside = x < -1 || z < -1 || x > _terrain.Width + 1;
            if (!outside || _terrain.Shore(x, z) < 3f) continue;
            if (Rts.Sim.Noise.Value(x * 0.08f, z * 0.08f, 99) < 0.45f) continue;
            AddTree(x, z, rng.RandfRange(0.9f, 1.6f));
        }

        // Two tree kinds: layered conifers and round broadleaf trees, shaded darker underneath.
        var conifers = new List<Transform3D>(); var coniferCol = new List<Color>();
        var broadleaf = new List<Transform3D>(); var broadCol = new List<Color>();
        for (int i = 0; i < trees.Count; i++)
        {
            // Groves rather than salt-and-pepper: the kind follows a slow noise field.
            float kind = Rts.Sim.Noise.Value(trees[i].Origin.X * 0.15f, trees[i].Origin.Z * 0.15f, 7) * 0.7f + colours[i].B * 0.3f;
            bool broad = kind < look.BroadShare;
            var shape = broad ? look.BroadShape : look.ConiferShape;
            float sc = look.TreeScale;
            trees[i] = new Transform3D(trees[i].Basis.Scaled(new Vector3(shape.X * sc, shape.Y * sc, shape.X * sc)), trees[i].Origin);
            _trees.Add(new TreeRecord { Base = trees[i], Broad = broad, Index = broad ? broadleaf.Count : conifers.Count, Trunk = i });
            (broad ? broadleaf : conifers).Add(trees[i]);
            var r = colours[i];
            var pal = broad ? look.BroadColours : look.ConiferColours;
            var col = pal[Mathf.Min((int)(r.R * pal.Length), pal.Length - 1)];
            col = col.Lerp(pal[Mathf.Min((int)(r.G * pal.Length), pal.Length - 1)], 0.35f) * (0.88f + 0.24f * r.G);
            if (look.TreeSnow > 0f) col = col.Lerp(new Color(0.86f, 0.9f, 0.95f), look.TreeSnow * (0.6f + 0.6f * r.B));
            (broad ? broadCol : coniferCol).Add(col);
        }
        var foliage = FoliageMaterial();
        var bark = Materials.Lit(look.Bark, 1f);
        var trunkMesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.1f, Height = 0.9f, RadialSegments = 6 };
        _trunkMM = AddMulti("Trunks", trunkMesh, bark, trees, null, new Vector3(0, 0.45f, 0));
        _coniferMM = AddMulti("Conifers", ConiferMesh(), foliage, conifers, coniferCol, Vector3.Zero);
        _broadMM = AddMulti("Broadleaf", BroadleafMesh(), foliage, broadleaf, broadCol, Vector3.Zero);
        for (int i = 0; i < _trees.Count; i++)
        {
            var o = _trees[i].Base.Origin;
            var key = ((int)Mathf.Floor(o.X), (int)Mathf.Floor(o.Z));
            if (!_treeGrid.TryGetValue(key, out var list)) _treeGrid[key] = list = new List<int>();
            list.Add(i);
        }
    }

    /// <summary>A spruce: stacked, drooping, ragged-edged tiers.</summary>
    private static Mesh ConiferMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var rng = new RandomNumberGenerator { Seed = 5 };
        const int tiers = 6, seg = 14;
        for (int t = 0; t < tiers; t++)
        {
            float f = t / (float)(tiers - 1);
            float baseY = 0.55f + t * 0.36f;
            float radius = Mathf.Lerp(0.72f, 0.16f, f);
            float apexY = baseY + Mathf.Lerp(0.62f, 0.45f, f);
            var apex = new Vector3(0, apexY, 0);
            var under = new Vector3(0, baseY + 0.12f, 0);
            var rim = new Vector3[seg];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.Tau / seg + t * 0.4f;
                float r = radius * rng.RandfRange(0.8f, 1.12f);
                rim[i] = new Vector3(Mathf.Cos(a) * r, baseY - rng.RandfRange(0f, 0.08f), Mathf.Sin(a) * r);
            }
            var light = new Color(1.1f, 1.1f, 1.05f) * Mathf.Lerp(0.85f, 1.05f, f);
            var mid = new Color(0.8f, 0.82f, 0.8f);
            var dark = new Color(0.35f, 0.38f, 0.38f);
            for (int i = 0; i < seg; i++)
            {
                var a = rim[i]; var b = rim[(i + 1) % seg];
                st.SetColor(light); st.AddVertex(apex);
                st.SetColor(mid); st.AddVertex(b);
                st.SetColor(mid); st.AddVertex(a);
                st.SetColor(dark); st.AddVertex(under);
                st.SetColor(dark * 1.2f); st.AddVertex(a);
                st.SetColor(dark * 1.2f); st.AddVertex(b);
            }
        }
        st.GenerateNormals();
        return st.Commit();
    }

    /// <summary>A broadleaf tree: a few lumpy foliage clusters.</summary>
    private static Mesh BroadleafMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var noise = new FastNoiseLite { Seed = 3, Frequency = 2.2f };
        var lumps = new[] { (new Vector3(0, 1.45f, 0), 0.62f), (new Vector3(0.32f, 1.25f, 0.15f), 0.45f), (new Vector3(-0.28f, 1.3f, -0.2f), 0.48f), (new Vector3(0.05f, 1.85f, -0.05f), 0.42f) };
        var sphere = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 9, Rings = 5 };
        var arrays = sphere.GetMeshArrays();
        var verts = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
        var idx = (int[])arrays[(int)Mesh.ArrayType.Index];
        foreach (var (centre, r) in lumps)
        {
            foreach (int k in idx)
            {
                var n = verts[k].Normalized();
                float d = 1f + 0.22f * noise.GetNoise3D(n.X + centre.X * 3f, n.Y + centre.Y * 3f, n.Z + centre.Z * 3f);
                var p = centre + n * r * d;
                float shade = Mathf.Lerp(0.4f, 1.1f, Mathf.Clamp((n.Y + 1f) * 0.5f + (p.Y - 1.2f) * 0.4f, 0f, 1f));
                st.SetColor(new Color(shade, shade, shade * 0.95f));
                st.AddVertex(p);
            }
        }
        st.GenerateNormals();
        return st.Commit();
    }

    private MultiMesh AddMulti(string name, Mesh mesh, Material mat, List<Transform3D> transforms, List<Color> colours, Vector3 offset)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = colours != null,
            Mesh = mesh,
        };
        mm.InstanceCount = transforms.Count;
        for (int i = 0; i < transforms.Count; i++)
        {
            // The offset is applied in each instance's own (scaled) space.
            var t = transforms[i];
            mm.SetInstanceTransform(i, new Transform3D(t.Basis, t.Origin + t.Basis * offset));
            if (colours != null) mm.SetInstanceColor(i, colours[i]);
        }
        AddChild(new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat });
        return mm;
    }

    // ---------------------------------------------------------------- ground scrub

    /// <summary>
    /// Clumps of dry grass and low scrub scattered over open ground, so the fields read as
    /// real terrain from the RTS camera instead of a flat painted surface. Purely visual.
    /// </summary>
    private void BuildScrub()
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(_map.Seed * 13 + 5) };
        var look = Look;
        var transforms = new List<Transform3D>();
        var colours = new List<Color>();
        for (int y = 0; y < _terrain.Height; y++)
        for (int x = 0; x < _terrain.Width; x++)
        {
            if (_terrain.TypeAt(x, y) != CellType.Grass) continue;
            float density = Rts.Sim.Noise.Value(x * 0.15f, y * 0.15f, 41);
            int count = density < 0.35f ? 0 : density < 0.6f ? 1 : 3;
            for (int i = 0; i < count; i++)
            {
                float px = x + rng.Randf(), pz = y + rng.Randf();
                float h = _terrain.GroundHeight(px, pz);
                if (h < Terrain.WaterLevel + 0.1f) continue;
                float sc = rng.RandfRange(0.18f, 0.42f);
                var basis = Basis.FromEuler(new Vector3(0, rng.RandfRange(0, Mathf.Tau), 0)).Scaled(new Vector3(sc, sc * rng.RandfRange(0.7f, 1.3f), sc));
                transforms.Add(new Transform3D(basis, new Vector3(px, h, pz)));
                float g = rng.Randf();
                if (rng.Randf() > look.ScrubKeep) { transforms.RemoveAt(transforms.Count - 1); continue; } // buried in snow
                colours.Add(look.ScrubLow.Lerp(look.ScrubHigh, g));
            }
        }
        if (transforms.Count == 0) return;
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 1f,
        };
        AddMulti("Scrub", ScrubMesh(), mat, transforms, colours, Vector3.Zero);
    }

    /// <summary>A tuft of six thin blades fanned around the centre (two crossed quads each).</summary>
    private static Mesh ScrubMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Pi / 3f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var side = new Vector3(-dir.Z, 0f, dir.X) * 0.12f;
            var tip = dir * 0.45f + Vector3.Up * 1f;
            var b0 = -side; var b1 = side;
            st.SetColor(new Color(0.55f, 0.55f, 0.55f)); st.AddVertex(b0);
            st.SetColor(new Color(0.55f, 0.55f, 0.55f)); st.AddVertex(b1);
            st.SetColor(Colors.White); st.AddVertex(tip);
        }
        st.GenerateNormals();
        return st.Commit();
    }

    // ---------------------------------------------------------------- rocks

    private void BuildRocks()
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(_map.Seed * 13 + 5) };
        var list = new List<Transform3D>();
        for (int y = 0; y < _terrain.Height; y++)
        for (int x = 0; x < _terrain.Width; x++)
        {
            var ct = _terrain.TypeAt(x, y);
            if (ct == CellType.Mountain && rng.Randf() < 0.82f) continue; // scattered boulders on cliffs and peaks
            if (ct != CellType.Rock && ct != CellType.Mountain) continue;
            bool border = x == 0 || y == 0 || x == _terrain.Width - 1;
            if (border && rng.Randf() < 0.7f) continue;
            if (rng.Randf() < 0.3f) continue; // gaps, so outcrops aren't solid walls
            float cx = x + 0.5f + rng.RandfRange(-0.4f, 0.4f), cz = y + 0.5f + rng.RandfRange(-0.4f, 0.4f);
            float s = (rng.Randf() < 0.2f ? rng.RandfRange(1.3f, 1.8f) : rng.RandfRange(0.45f, 1.1f)) * (border ? 0.7f : 1f);
            var basis = Basis.FromEuler(new Vector3(rng.RandfRange(-0.3f, 0.3f), rng.RandfRange(0, Mathf.Tau), rng.RandfRange(-0.3f, 0.3f)))
                .Scaled(new Vector3(s * rng.RandfRange(0.9f, 1.3f), s * rng.RandfRange(0.7f, 1.4f), s));
            list.Add(new Transform3D(basis, new Vector3(cx, _terrain.GroundHeight(cx, cz) + 0.2f, cz)));
        }
        // Three lumpy boulder shapes, textured with the rock photo when it's installed.
        var rockMat = RockMaterial(Look);
        var meshes = new[] { RockMesh(1), RockMesh(2), RockMesh(3) };
        for (int v = 0; v < meshes.Length; v++)
        {
            var mine = new List<int>();
            for (int i = v; i < list.Count; i += meshes.Length) mine.Add(i);
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = meshes[v],
                InstanceCount = mine.Count,
            };
            for (int k = 0; k < mine.Count; k++)
            {
                mm.SetInstanceTransform(k, list[mine[k]]);
                float g = rng.RandfRange(0.85f, 1.1f);
                mm.SetInstanceColor(k, new Color(g, g * 0.98f, g * 0.94f));
            }
            AddChild(new MultiMeshInstance3D { Name = $"Rocks{v}", Multimesh = mm, MaterialOverride = rockMat });
        }
    }

    private static Material RockMaterial(ThemeLook look)
    {
        var rc = look.Rock * 1.3f;
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Roughness = 0.92f,
            AlbedoColor = new Color(rc.X, rc.Y, rc.Z).LinearToSrgb(),
        };
        if (TerrainTextures.Loaded.TryGetValue("rock", out var t) || TerrainTextures.Loaded.TryGetValue("pavement", out t))
        {
            mat.AlbedoColor = new Color(look.RockTint.X, look.RockTint.Y, look.RockTint.Z);
            mat.AlbedoTexture = t.albedo;
            mat.Uv1Triplanar = true;
            mat.Uv1WorldTriplanar = true;
            mat.Uv1Scale = Vector3.One * 0.45f;
            mat.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
            if (t.normal != null)
            {
                mat.NormalEnabled = true;
                mat.NormalTexture = t.normal;
                mat.NormalScale = 1.2f;
            }
        }
        return mat;
    }

    /// <summary>A boulder: a sphere pushed in and out by noise, flattened underneath.</summary>
    private static Mesh RockMesh(int seed)
    {
        var sphere = new SphereMesh { Radius = 0.8f, Height = 1.2f, RadialSegments = 12, Rings = 7 };
        var noise = new FastNoiseLite { Seed = seed * 31, Frequency = 1.3f, FractalOctaves = 3 };
        var arrays = sphere.GetMeshArrays();
        var verts = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
        float stretch = 1f + seed * 0.12f;
        for (int i = 0; i < verts.Length; i++)
        {
            var v = verts[i];
            var n = v.Normalized();
            float d = 1f + 0.32f * noise.GetNoise3D(n.X * 2f, n.Y * 2f, n.Z * 2f);
            v = n * v.Length() * d;
            v.X *= stretch;
            if (v.Y < -0.15f) v.Y = -0.15f + (v.Y + 0.15f) * 0.25f; // flat base sits in the ground
            verts[i] = v;
        }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var indices = (int[])arrays[(int)Mesh.ArrayType.Index];
        foreach (var v in verts) st.AddVertex(v);
        foreach (int idx in indices) st.AddIndex(idx);
        st.GenerateNormals();
        return st.Commit();
    }

    // ---------------------------------------------------------------- town

    private static readonly Color[] WallColours =
    {
        new(0.82f, 0.78f, 0.68f), new(0.72f, 0.70f, 0.66f), new(0.78f, 0.62f, 0.48f), new(0.66f, 0.68f, 0.70f), new(0.85f, 0.82f, 0.75f),
    };

    private static readonly Color[] RoofColours =
    {
        new(0.55f, 0.27f, 0.20f), new(0.32f, 0.32f, 0.34f), new(0.45f, 0.40f, 0.36f),
    };

    // Wall/roof photo materials from the Quaternius Downtown City pack, if it's installed.
    private const string TownTextures = "res://assets/models/town/textures/";
    private static readonly string[] WallSets = { "T_RedBrick", "T_Concrete", "T_MetalConcrete", "T_RedBrick", "T_Trim" };

    private static (Texture2D albedo, Texture2D normal, Texture2D orm)? TownSet(string name)
    {
        string a = TownTextures + name + "_BaseColor.png";
        if (!ResourceLoader.Exists(a)) return null;
        string n = TownTextures + name + "_Normal.png", o = TownTextures + name + "_ORM.png";
        return (TerrainTextures.LoadWithMips(a),
            ResourceLoader.Exists(n) ? TerrainTextures.LoadWithMips(n) : null,
            ResourceLoader.Exists(o) ? TerrainTextures.LoadWithMips(o) : null);
    }

    private void BuildTown()
    {
        var shader = GD.Load<Shader>("res://assets/shaders/building.gdshader");
        var sets = new Dictionary<string, (Texture2D albedo, Texture2D normal, Texture2D orm)?>();
        foreach (var w in WallSets) sets[w] = TownSet(w);
        var slate = TownSet("T_RoofSlate");
        var concrete = TownSet("T_Concrete");
        int textured = 0;

        var pitchedRoof = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.25f, 0.2f), Roughness = 0.85f };
        if (slate is { } sl)
        {
            pitchedRoof.AlbedoColor = new Color(0.75f, 0.72f, 0.72f);
            pitchedRoof.AlbedoTexture = sl.albedo;
            pitchedRoof.Uv1Triplanar = true;
            pitchedRoof.Uv1WorldTriplanar = true;
            pitchedRoof.Uv1Scale = Vector3.One * 0.9f;
            if (sl.normal != null) { pitchedRoof.NormalEnabled = true; pitchedRoof.NormalTexture = sl.normal; }
        }
        var flatRoof = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.36f, 0.35f), Roughness = 0.95f };
        if (concrete is { } cc)
        {
            flatRoof.AlbedoColor = new Color(0.62f, 0.61f, 0.6f);
            flatRoof.AlbedoTexture = cc.albedo;
            flatRoof.Uv1Triplanar = true;
            flatRoof.Uv1WorldTriplanar = true;
            flatRoof.Uv1Scale = Vector3.One * 0.6f;
        }
        var trim = Materials.Lit(new Color(0.72f, 0.7f, 0.66f), 0.8f);
        var plant = Materials.Lit(new Color(0.48f, 0.49f, 0.5f), 0.5f, 0.6f);

        foreach (var b in _terrain.TownBuildings)
        {
            float cx = b.X + b.W / 2f, cz = b.Y + b.H / 2f;
            float gy = _terrain.GroundHeight(cx, cz);
            int v = Math.Abs(b.Variant);
            string setName = WallSets[v % WallSets.Length];
            var set = sets[setName];
            var wall = new ShaderMaterial { Shader = shader };
            wall.SetShaderParameter("base_y", gy);
            wall.SetShaderParameter("lit_seed", (float)(v * 7 % 13));
            var tint = WallColours[v % WallColours.Length];
            if (set is { } st)
            {
                wall.SetShaderParameter("has_tex", true);
                wall.SetShaderParameter("wall_albedo", st.albedo);
                if (st.normal != null) wall.SetShaderParameter("wall_normal", st.normal);
                if (st.orm != null) wall.SetShaderParameter("wall_orm", st.orm);
                // Brick keeps its own colour; concrete gets a light paint tint.
                tint = setName == "T_RedBrick" ? new Color(1f, 0.97f, 0.95f) : tint.Lightened(0.15f);
                wall.SetShaderParameter("tex_scale", setName == "T_RedBrick" ? 0.9f : 0.5f);
                textured++;
            }
            wall.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));

            float bw = b.W - 0.25f, bd = b.H - 0.25f;
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(bw, b.Height + 0.6f, bd) }, MaterialOverride = wall, Position = new Vector3(cx, gy + b.Height / 2f - 0.3f, cz) });
            if (v % 3 == 0)
            {
                // Pitched slate roof
                AddChild(new MeshInstance3D
                {
                    Mesh = new PrismMesh { Size = new Vector3(bw + 0.2f, 0.9f, bd + 0.2f) },
                    MaterialOverride = pitchedRoof,
                    Position = new Vector3(cx, gy + b.Height + 0.15f, cz),
                });
            }
            else
            {
                // Flat roof with a parapet and some rooftop plant
                float top = gy + b.Height - 0.3f;
                AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(bw - 0.1f, 0.05f, bd - 0.1f) }, MaterialOverride = flatRoof, Position = new Vector3(cx, top + 0.33f, cz) });
                foreach (var (size, off) in new[]
                {
                    (new Vector3(bw + 0.08f, 0.22f, 0.12f), new Vector3(0, 0, bd / 2f)),
                    (new Vector3(bw + 0.08f, 0.22f, 0.12f), new Vector3(0, 0, -bd / 2f)),
                    (new Vector3(0.12f, 0.22f, bd + 0.08f), new Vector3(bw / 2f, 0, 0)),
                    (new Vector3(0.12f, 0.22f, bd + 0.08f), new Vector3(-bw / 2f, 0, 0)),
                })
                    AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = trim, Position = new Vector3(cx, top + 0.4f, cz) + off });
                if (v % 2 == 0)
                {
                    AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.8f, 0.45f, 0.6f) }, MaterialOverride = plant, Position = new Vector3(cx + bw * 0.2f, top + 0.55f, cz - bd * 0.2f) });
                    AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.22f, Height = 0.3f }, MaterialOverride = plant, Position = new Vector3(cx - bw * 0.25f, top + 0.5f, cz + bd * 0.15f) });
                }
            }
        }
        GD.Print(textured > 0 ? $"town: {textured} buildings with photo walls" : "town: Quaternius textures not found, plain walls");
    }


    // ---------------------------------------------------------------- oil

    private void BuildOil()
    {
        // Glossy crude puddles projected onto the ground as decals, so they follow its shape.
        var puddles = new[] { PuddleTextures(1), PuddleTextures(2), PuddleTextures(3) };
        var rng = new RandomNumberGenerator { Seed = 77 };
        foreach (var f in _terrain.Fields)
        {
            var pools = new List<Node3D>();
            int n = (int)(f.Radius * 3);
            for (int i = 0; i < n; i++)
            {
                float a = rng.RandfRange(0, Mathf.Tau), r = rng.RandfRange(0, f.Radius * 0.85f);
                float x = f.Centre.X + Mathf.Cos(a) * r, z = f.Centre.Y + Mathf.Sin(a) * r;
                float sx = rng.RandfRange(1.2f, 2.6f), sz = sx * rng.RandfRange(0.6f, 1f);
                var (alb, orm) = puddles[i % puddles.Length];
                var pool = new Decal
                {
                    TextureAlbedo = alb,
                    TextureOrm = orm,
                    Size = new Vector3(sx, 2f, sz),
                    Position = new Vector3(x, _terrain.GroundHeight(x, z), z),
                    RotationDegrees = new Vector3(0, rng.RandfRange(0, 360), 0),
                    UpperFade = 0.2f,
                    LowerFade = 0.2f,
                };
                AddChild(pool);
                pools.Add(pool);
            }
            _pools.Add((f, pools));
        }

        // Unclaimed wells: a concrete pad with a wellhead valve stack.
        var concrete = Materials.Lit(new Color(0.55f, 0.54f, 0.51f), 0.95f);
        var pipe = Materials.Lit(new Color(0.45f, 0.13f, 0.08f), 0.55f, 0.45f);
        var steel = Materials.Lit(new Color(0.42f, 0.43f, 0.44f), 0.4f, 0.8f);
        var wheel = Materials.Lit(new Color(0.12f, 0.30f, 0.16f), 0.6f, 0.3f);
        var (stainAlb, stainOrm) = puddles[0];
        foreach (var w in _terrain.Wells)
        {
            var head = new Node3D { Position = new Vector3(w.X + 0.5f, _terrain.GroundHeight(w.X + 0.5f, w.Y + 0.5f), w.Y + 0.5f) };
            head.AddChild(new Decal { TextureAlbedo = stainAlb, TextureOrm = stainOrm, Size = new Vector3(3f, 2f, 2.6f), UpperFade = 0.2f, LowerFade = 0.2f, Modulate = new Color(1, 1, 1, 0.8f) });
            head.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.6f, 0.14f, 1.6f) }, MaterialOverride = concrete, Position = new Vector3(0, 0.05f, 0) });
            head.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 1.0f, RadialSegments = 12 }, MaterialOverride = pipe, Position = new Vector3(0, 0.6f, 0) });
            foreach (float fy in new[] { 0.3f, 0.62f, 0.95f })
                head.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.2f, BottomRadius = 0.2f, Height = 0.06f, RadialSegments = 12 }, MaterialOverride = steel, Position = new Vector3(0, fy, 0) });
            // Side outlet with a valve wheel.
            head.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.07f, Height = 0.6f, RadialSegments = 10 }, MaterialOverride = pipe, Position = new Vector3(0.3f, 0.62f, 0), RotationDegrees = new Vector3(0, 0, 90) });
            head.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.12f, OuterRadius = 0.16f, Rings = 16, RingSegments = 6 }, MaterialOverride = wheel, Position = new Vector3(0.45f, 0.82f, 0) });
            head.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.13f, OuterRadius = 0.17f, Rings = 16, RingSegments = 6 }, MaterialOverride = wheel, Position = new Vector3(0, 1.12f, 0) });
            AddChild(head);
            _wellHeads[w.Index] = head;
        }
    }

    /// <summary>Puddle shape (albedo with alpha) and a glossy ORM map for a crude-oil decal.</summary>
    private static (Texture2D albedo, Texture2D orm) PuddleTextures(int seed)
    {
        const int size = 128;
        var noise = new FastNoiseLite { Seed = seed * 17, Frequency = 0.035f, FractalOctaves = 4 };
        var alb = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var orm = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - size / 2f) / (size / 2f), dy = (y - size / 2f) / (size / 2f);
            float d = Mathf.Sqrt(dx * dx + dy * dy) + noise.GetNoise2D(x, y) * 0.45f;
            float wet = Mathf.Clamp((0.62f - d) / 0.08f, 0f, 1f);       // the puddle itself
            float stain = Mathf.Clamp((0.95f - d) / 0.35f, 0f, 1f) * 0.55f; // darker soaked ground around it
            float a = Mathf.Max(wet, stain);
            alb.SetPixel(x, y, new Color(0.035f, 0.028f, 0.02f, a));
            float rough = Mathf.Lerp(0.85f, 0.04f, wet);
            orm.SetPixel(x, y, new Color(1f, rough, Mathf.Lerp(0f, 0.25f, wet)));
        }
        alb.GenerateMipmaps();
        orm.GenerateMipmaps();
        return (ImageTexture.CreateFromImage(alb), ImageTexture.CreateFromImage(orm));
    }

    /// <summary>Shrinks oil pools as fields are drained; hides well heads under derricks.</summary>
    public void UpdateResources()
    {
        foreach (var (f, pools) in _pools)
        {
            int visible = (int)Mathf.Ceil(pools.Count * Mathf.Clamp(f.Amount / f.Initial, 0f, 1f));
            for (int i = 0; i < pools.Count; i++) pools[i].Visible = i < visible;
        }
        foreach (var w in _terrain.Wells)
            if (_wellHeads.TryGetValue(w.Index, out var head)) head.Visible = w.DerrickId == 0;
    }
}
