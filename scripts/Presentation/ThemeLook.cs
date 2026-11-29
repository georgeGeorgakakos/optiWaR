using System.Collections.Generic;
using Godot;

namespace Rts.Presentation;

/// <summary>
/// Everything that makes one terrain theme look like a real place: ground colours, snow line,
/// dry or wet patches, trees, grass, water, haze, colour grading and map colours. Each map
/// names its theme in its JSON file ("theme": "jungle"); unknown names fall back to temperate.
/// The photo textures for each theme are listed separately in data/terrain_textures.json.
/// </summary>
public sealed class ThemeLook
{
    public string Key = "temperate";
    /// <summary>Older code paths: 0 temperate, 1 snow, 2 dry/desert.</summary>
    public int Family;

    // ---- ground: procedural colours in linear space (the shader's units, so darker than sRGB picks)
    public Vector3 GrassLow = new(0.17f, 0.27f, 0.09f), GrassHigh = new(0.33f, 0.39f, 0.14f);
    public Vector3 Dirt = new(0.11f, 0.17f, 0.07f);
    public Vector3 Sand = new(0.72f, 0.64f, 0.45f);
    public Vector3 Rock = new(0.47f, 0.45f, 0.41f);
    /// <summary>Multiplier on the rock photo (red sandstone, black basalt, ...).</summary>
    public Vector3 RockTint = Vector3.One;
    /// <summary>World height where snow starts on flat ground (0 = everywhere, 99 = never).</summary>
    public float SnowLine = 6f;
    /// <summary>0..1: patches of parched straw-coloured ground through the grass.</summary>
    public float Dryness;
    /// <summary>0..1: dark, glossy wet patches and puddles (marsh, rainforest).</summary>
    public float Wetness;
    public Vector3 DryColour = new(0.62f, 0.53f, 0.32f);
    /// <summary>Glowing cracks in rock (volcanic).</summary>
    public float Lava;

    // ---- trees
    /// <summary>Share of broadleaf trees (the rest are conifers).</summary>
    public float BroadShare = 0.38f;
    public Color[] BroadColours = { new(0.2f, 0.36f, 0.13f), new(0.27f, 0.44f, 0.17f) };
    public Color[] ConiferColours = { new(0.13f, 0.3f, 0.14f), new(0.2f, 0.37f, 0.18f) };
    /// <summary>Shape stretch for broadleaf (x = width, y = height) and conifers.</summary>
    public Vector2 BroadShape = Vector2.One, ConiferShape = Vector2.One;
    public float TreeScale = 1f;
    /// <summary>0..1 snow on the branches.</summary>
    public float TreeSnow;
    public Color Bark = new(0.24f, 0.18f, 0.13f);

    // ---- grass tufts and scrub
    public float GrassDensity = 1f;
    public float GrassHeight = 1f;
    public Vector3 BladeBase = new(0.10f, 0.17f, 0.04f), BladeTip = new(0.40f, 0.52f, 0.16f);
    public float Flowers = 0.05f;
    public Color Flower = new(0.95f, 0.85f, 0.3f);
    public Color ScrubLow = new(0.42f, 0.43f, 0.22f), ScrubHigh = new(0.6f, 0.55f, 0.27f);
    /// <summary>Share of scrub clumps kept (snow buries most).</summary>
    public float ScrubKeep = 1f;

    // ---- water
    public Vector3 WaterShallow = new(0.11f, 0.30f, 0.28f), WaterDeep = new(0.015f, 0.075f, 0.12f);
    /// <summary>Lake water is molten rock (volcanic crater).</summary>
    public bool LavaLakes;
    public bool Ice;

    // ---- atmosphere
    public Color Dust = new(0.6f, 0.53f, 0.42f);
    public Color Deck = new(0.56f, 0.55f, 0.52f);
    /// <summary>Light haze over the battlefield on clear days (humidity, heat, ash).</summary>
    public float Haze;
    public Color HazeColour = new(0.75f, 0.8f, 0.85f);
    /// <summary>Colour grade: shadow tint, highlight tint, contrast, saturation, warmth, lift.</summary>
    public Vector3 GradeShadows = new(-0.015f, 0.01f, 0.02f), GradeHighlights = new(0.03f, 0.015f, -0.02f);
    public float Contrast = 1.07f, Saturation = 1.06f, Warmth = 0.02f, Lift;

    // ---- minimap / menu preview
    public Color MapGrass = new(0.3f, 0.4f, 0.18f), MapForest = new(0.13f, 0.24f, 0.11f);
    public Color MapBeach = new(0.72f, 0.65f, 0.47f), MapMountain = new(0.36f, 0.33f, 0.31f);
    public Color MapTown = new(0.55f, 0.47f, 0.42f);

    private static readonly Dictionary<string, ThemeLook> All = Build();

    public static ThemeLook For(string theme) =>
        theme != null && All.TryGetValue(theme, out var l) ? l : All["temperate"];

    public static IEnumerable<string> Names => All.Keys;

    private static Dictionary<string, ThemeLook> Build()
    {
        var d = new Dictionary<string, ThemeLook>();
        void Add(ThemeLook l) => d[l.Key] = l;

        Add(new ThemeLook());

        Add(new ThemeLook
        {
            Key = "snow", Family = 1, SnowLine = 0f,
            BroadShare = 0f, TreeSnow = 0.5f, ScrubKeep = 0.25f, GrassDensity = 0f,
            ScrubLow = new(0.5f, 0.45f, 0.32f), ScrubHigh = new(0.6f, 0.53f, 0.36f),
            WaterShallow = new(0.10f, 0.24f, 0.27f), WaterDeep = new(0.015f, 0.06f, 0.10f), Ice = true,
            Dust = new(0.92f, 0.94f, 0.97f), Deck = new(0.36f, 0.27f, 0.19f),
            GradeShadows = new(-0.02f, 0f, 0.04f), GradeHighlights = new(-0.01f, 0.01f, 0.03f), Contrast = 1.06f, Saturation = 0.9f, Warmth = -0.05f, Lift = 0.02f,
            MapGrass = new(0.86f, 0.89f, 0.93f), MapBeach = new(0.78f, 0.78f, 0.76f),
        });

        Add(new ThemeLook
        {
            Key = "desert", Family = 2, SnowLine = 99f,
            GrassLow = new(0.68f, 0.56f, 0.38f), GrassHigh = new(0.8f, 0.68f, 0.48f), Dirt = new(0.56f, 0.44f, 0.3f),
            RockTint = new(1.15f, 0.84f, 0.64f), Rock = new(0.6f, 0.42f, 0.3f),
            BroadShare = 1f, BroadShape = new(1.3f, 0.7f), BroadColours = new[] { new Color(0.36f, 0.36f, 0.16f), new Color(0.48f, 0.44f, 0.18f) },
            GrassDensity = 0.35f, BladeBase = new(0.36f, 0.30f, 0.14f), BladeTip = new(0.74f, 0.64f, 0.36f), Flowers = 0f,
            ScrubLow = new(0.62f, 0.52f, 0.3f), ScrubHigh = new(0.77f, 0.62f, 0.36f),
            WaterShallow = new(0.16f, 0.42f, 0.40f), WaterDeep = new(0.02f, 0.12f, 0.17f),
            Dust = new(0.78f, 0.64f, 0.44f), Deck = new(0.74f, 0.6f, 0.44f), Haze = 0.0025f, HazeColour = new(0.86f, 0.74f, 0.58f),
            GradeShadows = new(0.02f, 0f, -0.03f), GradeHighlights = new(0.05f, 0.02f, -0.04f), Contrast = 1.08f, Saturation = 1.05f, Warmth = 0.06f, Lift = 0.015f,
            MapGrass = new(0.74f, 0.6f, 0.4f), MapForest = new(0.36f, 0.36f, 0.16f), MapMountain = new(0.5f, 0.33f, 0.22f),
        });

        // Greek islands: sun-baked ochre ground, olive groves and cypresses, turquoise sea.
        Add(new ThemeLook
        {
            Key = "mediterranean", Family = 2, SnowLine = 99f,
            GrassLow = new(0.28f, 0.25f, 0.12f), GrassHigh = new(0.42f, 0.36f, 0.19f), Dirt = new(0.22f, 0.15f, 0.08f),
            Sand = new(0.64f, 0.57f, 0.42f), Rock = new(0.52f, 0.49f, 0.42f), RockTint = new(1.12f, 1.06f, 0.96f),
            Dryness = 0.7f, DryColour = new(0.5f, 0.41f, 0.23f),
            BroadShare = 0.72f, BroadShape = new(1.15f, 0.8f), ConiferShape = new(0.42f, 1.45f), TreeScale = 0.9f,
            BroadColours = new[] { new Color(0.38f, 0.42f, 0.3f), new Color(0.46f, 0.5f, 0.36f), new Color(0.3f, 0.36f, 0.22f) },
            ConiferColours = new[] { new Color(0.12f, 0.22f, 0.12f), new Color(0.16f, 0.26f, 0.14f) },
            GrassDensity = 0.55f, BladeBase = new(0.3f, 0.28f, 0.13f), BladeTip = new(0.68f, 0.6f, 0.34f), Flowers = 0.04f, Flower = new(0.75f, 0.45f, 0.75f),
            ScrubLow = new(0.32f, 0.36f, 0.2f), ScrubHigh = new(0.48f, 0.48f, 0.28f),
            WaterShallow = new(0.1f, 0.5f, 0.55f), WaterDeep = new(0.01f, 0.13f, 0.26f),
            Dust = new(0.76f, 0.66f, 0.5f), Deck = new(0.8f, 0.76f, 0.68f), Haze = 0.0015f, HazeColour = new(0.85f, 0.88f, 0.92f),
            GradeShadows = new(-0.01f, 0f, 0.03f), GradeHighlights = new(0.04f, 0.025f, -0.02f), Contrast = 1.08f, Saturation = 1.1f, Warmth = 0.04f,
            MapGrass = new(0.62f, 0.56f, 0.38f), MapForest = new(0.36f, 0.4f, 0.26f), MapBeach = new(0.86f, 0.8f, 0.64f),
            MapMountain = new(0.64f, 0.6f, 0.52f), MapTown = new(0.9f, 0.88f, 0.84f),
        });

        // Central European autumn: russet beech woods, fallen leaves, grey river.
        Add(new ThemeLook
        {
            Key = "autumn", SnowLine = 99f,
            GrassLow = new(0.18f, 0.21f, 0.07f), GrassHigh = new(0.32f, 0.3f, 0.11f), Dirt = new(0.24f, 0.12f, 0.04f),
            Dryness = 0.3f, DryColour = new(0.42f, 0.27f, 0.08f),
            BroadShare = 0.8f, TreeScale = 1.05f,
            BroadColours = new[] { new Color(0.62f, 0.26f, 0.06f), new Color(0.74f, 0.46f, 0.08f), new Color(0.5f, 0.16f, 0.06f), new Color(0.66f, 0.58f, 0.14f), new Color(0.32f, 0.36f, 0.12f) },
            ConiferColours = new[] { new Color(0.1f, 0.22f, 0.12f), new Color(0.14f, 0.26f, 0.14f) },
            GrassDensity = 0.9f, BladeBase = new(0.16f, 0.17f, 0.05f), BladeTip = new(0.54f, 0.48f, 0.2f), Flowers = 0.01f,
            ScrubLow = new(0.48f, 0.3f, 0.12f), ScrubHigh = new(0.62f, 0.46f, 0.18f),
            WaterShallow = new(0.12f, 0.24f, 0.22f), WaterDeep = new(0.02f, 0.07f, 0.09f),
            Dust = new(0.52f, 0.42f, 0.3f), Deck = new(0.5f, 0.47f, 0.43f), Haze = 0.0025f, HazeColour = new(0.78f, 0.74f, 0.68f),
            GradeShadows = new(-0.01f, 0f, 0.02f), GradeHighlights = new(0.06f, 0.03f, -0.03f), Contrast = 1.06f, Saturation = 1.08f, Warmth = 0.06f,
            MapGrass = new(0.42f, 0.38f, 0.18f), MapForest = new(0.55f, 0.26f, 0.08f),
        });

        // Tropical rainforest delta: deep greens, red mud banks, brown water, humid haze.
        Add(new ThemeLook
        {
            Key = "jungle", SnowLine = 99f,
            GrassLow = new(0.08f, 0.22f, 0.05f), GrassHigh = new(0.2f, 0.36f, 0.08f), Dirt = new(0.14f, 0.1f, 0.05f),
            Sand = new(0.17f, 0.085f, 0.04f), Wetness = 0.45f,
            BroadShare = 0.95f, BroadShape = new(1.2f, 1.25f), TreeScale = 1.35f,
            BroadColours = new[] { new Color(0.04f, 0.15f, 0.04f), new Color(0.06f, 0.21f, 0.05f), new Color(0.1f, 0.26f, 0.06f) },
            ConiferColours = new[] { new Color(0.08f, 0.26f, 0.08f) },
            GrassDensity = 1.35f, GrassHeight = 1.4f, BladeBase = new(0.04f, 0.14f, 0.02f), BladeTip = new(0.22f, 0.5f, 0.1f), Flowers = 0.02f, Flower = new(0.9f, 0.3f, 0.3f),
            ScrubLow = new(0.12f, 0.3f, 0.08f), ScrubHigh = new(0.22f, 0.42f, 0.12f),
            WaterShallow = new(0.16f, 0.14f, 0.07f), WaterDeep = new(0.05f, 0.05f, 0.025f),
            Dust = new(0.4f, 0.3f, 0.2f), Deck = new(0.42f, 0.32f, 0.22f), Haze = 0.006f, HazeColour = new(0.7f, 0.78f, 0.72f),
            GradeShadows = new(-0.02f, 0.02f, 0.0f), GradeHighlights = new(0.02f, 0.03f, -0.02f), Contrast = 1.05f, Saturation = 1.12f, Warmth = 0.02f, Lift = 0.01f,
            MapGrass = new(0.16f, 0.34f, 0.1f), MapForest = new(0.05f, 0.18f, 0.05f), MapBeach = new(0.5f, 0.36f, 0.24f),
        });

        // Siberian tundra: wind-blown snow, lichen and bare rock showing through, frozen lakes.
        Add(new ThemeLook
        {
            Key = "tundra", Family = 1, SnowLine = 0f,
            GrassLow = new(0.24f, 0.22f, 0.16f), GrassHigh = new(0.34f, 0.31f, 0.22f), Rock = new(0.36f, 0.36f, 0.37f),
            BroadShare = 0.08f, TreeSnow = 0.55f, TreeScale = 0.85f, ConiferShape = new(0.8f, 1.1f),
            ConiferColours = new[] { new Color(0.1f, 0.2f, 0.14f), new Color(0.14f, 0.24f, 0.17f) },
            BroadColours = new[] { new Color(0.4f, 0.36f, 0.3f) },
            GrassDensity = 0f, ScrubKeep = 0.35f, ScrubLow = new(0.46f, 0.4f, 0.3f), ScrubHigh = new(0.58f, 0.5f, 0.36f),
            WaterShallow = new(0.12f, 0.22f, 0.26f), WaterDeep = new(0.01f, 0.05f, 0.09f), Ice = true,
            Dust = new(0.9f, 0.92f, 0.96f), Deck = new(0.33f, 0.25f, 0.18f), Haze = 0.003f, HazeColour = new(0.84f, 0.88f, 0.94f),
            GradeShadows = new(-0.03f, 0f, 0.05f), GradeHighlights = new(-0.01f, 0.01f, 0.04f), Contrast = 1.05f, Saturation = 0.82f, Warmth = -0.07f, Lift = 0.025f,
            MapGrass = new(0.82f, 0.84f, 0.86f), MapForest = new(0.18f, 0.26f, 0.2f), MapBeach = new(0.72f, 0.72f, 0.7f),
        });

        // Volcanic highlands: black basalt and ash, burnt stumps, glowing crater lake.
        Add(new ThemeLook
        {
            Key = "volcanic", Family = 2, SnowLine = 99f,
            GrassLow = new(0.028f, 0.026f, 0.024f), GrassHigh = new(0.06f, 0.055f, 0.05f), Dirt = new(0.02f, 0.018f, 0.016f),
            Sand = new(0.045f, 0.042f, 0.04f), Rock = new(0.04f, 0.037f, 0.035f), RockTint = new(0.48f, 0.46f, 0.46f), Lava = 1f,
            Dryness = 0.25f, DryColour = new(0.1f, 0.088f, 0.065f),
            BroadShare = 0.35f, TreeScale = 0.8f,
            BroadColours = new[] { new Color(0.22f, 0.2f, 0.16f), new Color(0.3f, 0.3f, 0.18f) },
            ConiferColours = new[] { new Color(0.16f, 0.18f, 0.12f), new Color(0.2f, 0.22f, 0.14f) },
            Bark = new(0.1f, 0.09f, 0.08f),
            GrassDensity = 0.2f, BladeBase = new(0.12f, 0.12f, 0.07f), BladeTip = new(0.3f, 0.29f, 0.17f), Flowers = 0f,
            ScrubLow = new(0.26f, 0.26f, 0.16f), ScrubHigh = new(0.36f, 0.34f, 0.2f), ScrubKeep = 0.5f,
            LavaLakes = true,
            Dust = new(0.3f, 0.29f, 0.28f), Deck = new(0.3f, 0.29f, 0.28f), Haze = 0.005f, HazeColour = new(0.55f, 0.5f, 0.48f),
            GradeShadows = new(0.0f, -0.01f, 0.01f), GradeHighlights = new(0.06f, 0.02f, -0.03f), Contrast = 1.1f, Saturation = 0.85f, Warmth = 0.04f,
            MapGrass = new(0.3f, 0.29f, 0.28f), MapForest = new(0.22f, 0.22f, 0.16f), MapBeach = new(0.25f, 0.24f, 0.23f),
            MapMountain = new(0.18f, 0.17f, 0.17f),
        });

        // African savanna: tall golden grass, red earth, flat-topped acacias.
        Add(new ThemeLook
        {
            Key = "savanna", Family = 2, SnowLine = 99f,
            GrassLow = new(0.26f, 0.18f, 0.06f), GrassHigh = new(0.38f, 0.28f, 0.1f), Dirt = new(0.22f, 0.08f, 0.03f),
            Sand = new(0.3f, 0.15f, 0.07f), Rock = new(0.3f, 0.19f, 0.12f), RockTint = new(1.1f, 0.86f, 0.72f),
            Dryness = 0.5f, DryColour = new(0.3f, 0.14f, 0.05f),
            BroadShare = 1f, BroadShape = new(1.7f, 0.55f), TreeScale = 1.1f,
            BroadColours = new[] { new Color(0.18f, 0.22f, 0.08f), new Color(0.22f, 0.26f, 0.09f), new Color(0.15f, 0.19f, 0.07f) },
            GrassDensity = 1.4f, GrassHeight = 1.7f, BladeBase = new(0.4f, 0.32f, 0.14f), BladeTip = new(0.86f, 0.72f, 0.4f), Flowers = 0f,
            ScrubLow = new(0.56f, 0.46f, 0.24f), ScrubHigh = new(0.72f, 0.6f, 0.32f),
            WaterShallow = new(0.26f, 0.3f, 0.2f), WaterDeep = new(0.07f, 0.12f, 0.1f),
            Dust = new(0.7f, 0.46f, 0.3f), Deck = new(0.52f, 0.38f, 0.26f), Haze = 0.003f, HazeColour = new(0.88f, 0.8f, 0.66f),
            GradeShadows = new(0.02f, 0f, -0.02f), GradeHighlights = new(0.06f, 0.03f, -0.05f), Contrast = 1.08f, Saturation = 1.06f, Warmth = 0.08f, Lift = 0.01f,
            MapGrass = new(0.74f, 0.62f, 0.34f), MapForest = new(0.36f, 0.4f, 0.16f), MapBeach = new(0.6f, 0.42f, 0.28f),
            MapMountain = new(0.52f, 0.38f, 0.28f),
        });

        // Alps: lush meadows with flowers, spruce forests, grey limestone, snow-capped peaks.
        Add(new ThemeLook
        {
            Key = "alpine", SnowLine = 5f,
            GrassLow = new(0.13f, 0.27f, 0.06f), GrassHigh = new(0.27f, 0.39f, 0.11f), Rock = new(0.48f, 0.47f, 0.45f),
            BroadShare = 0.15f, TreeScale = 1.1f, ConiferShape = new(0.85f, 1.2f),
            ConiferColours = new[] { new Color(0.08f, 0.22f, 0.1f), new Color(0.12f, 0.27f, 0.13f), new Color(0.1f, 0.24f, 0.14f) },
            GrassDensity = 1.1f, BladeBase = new(0.08f, 0.2f, 0.04f), BladeTip = new(0.36f, 0.6f, 0.16f), Flowers = 0.1f, Flower = new(0.9f, 0.8f, 0.95f),
            WaterShallow = new(0.1f, 0.38f, 0.42f), WaterDeep = new(0.01f, 0.1f, 0.18f),
            Deck = new(0.4f, 0.3f, 0.22f), Haze = 0.002f, HazeColour = new(0.78f, 0.84f, 0.92f),
            GradeShadows = new(-0.02f, 0.005f, 0.03f), GradeHighlights = new(0.02f, 0.02f, -0.01f), Contrast = 1.08f, Saturation = 1.1f,
            MapGrass = new(0.26f, 0.42f, 0.16f), MapForest = new(0.08f, 0.2f, 0.1f), MapMountain = new(0.58f, 0.57f, 0.55f),
        });

        // Eurasian steppe: endless dry feather grass, birch copses, gravel tracks.
        Add(new ThemeLook
        {
            Key = "steppe", SnowLine = 99f,
            GrassLow = new(0.19f, 0.19f, 0.08f), GrassHigh = new(0.3f, 0.28f, 0.12f), Dirt = new(0.15f, 0.11f, 0.06f),
            Dryness = 0.45f, DryColour = new(0.36f, 0.31f, 0.17f),
            BroadShare = 0.75f, BroadShape = new(0.8f, 1.15f), TreeScale = 0.85f,
            BroadColours = new[] { new Color(0.34f, 0.44f, 0.18f), new Color(0.42f, 0.5f, 0.22f) },
            ConiferColours = new[] { new Color(0.16f, 0.28f, 0.14f) }, Bark = new(0.72f, 0.7f, 0.66f),
            GrassDensity = 1.2f, GrassHeight = 1.25f, BladeBase = new(0.24f, 0.26f, 0.1f), BladeTip = new(0.78f, 0.74f, 0.5f), Flowers = 0.02f, Flower = new(0.7f, 0.55f, 0.85f),
            ScrubLow = new(0.48f, 0.46f, 0.26f), ScrubHigh = new(0.64f, 0.6f, 0.36f),
            WaterShallow = new(0.14f, 0.28f, 0.26f), WaterDeep = new(0.03f, 0.09f, 0.12f),
            Dust = new(0.64f, 0.58f, 0.44f), Haze = 0.002f, HazeColour = new(0.84f, 0.84f, 0.8f),
            GradeShadows = new(-0.01f, 0f, 0.02f), GradeHighlights = new(0.05f, 0.03f, -0.03f), Contrast = 1.06f, Saturation = 0.98f, Warmth = 0.05f,
            MapGrass = new(0.6f, 0.56f, 0.34f), MapForest = new(0.3f, 0.4f, 0.18f),
        });

        // Marshland: dark peat, reeds, willows, still brown pools and mist.
        Add(new ThemeLook
        {
            Key = "wetland", SnowLine = 99f,
            GrassLow = new(0.15f, 0.2f, 0.08f), GrassHigh = new(0.28f, 0.32f, 0.13f), Dirt = new(0.1f, 0.09f, 0.05f),
            Sand = new(0.2f, 0.16f, 0.1f), Wetness = 0.65f,
            BroadShare = 0.7f, BroadShape = new(1.25f, 0.9f),
            BroadColours = new[] { new Color(0.24f, 0.32f, 0.14f), new Color(0.3f, 0.36f, 0.18f) },
            ConiferColours = new[] { new Color(0.12f, 0.22f, 0.12f) },
            GrassDensity = 1.25f, GrassHeight = 1.5f, BladeBase = new(0.1f, 0.14f, 0.05f), BladeTip = new(0.46f, 0.48f, 0.24f), Flowers = 0.01f, Flower = new(0.92f, 0.9f, 0.8f),
            ScrubLow = new(0.26f, 0.3f, 0.12f), ScrubHigh = new(0.4f, 0.4f, 0.2f),
            WaterShallow = new(0.14f, 0.18f, 0.12f), WaterDeep = new(0.03f, 0.06f, 0.05f),
            Dust = new(0.3f, 0.26f, 0.2f), Deck = new(0.34f, 0.28f, 0.2f), Haze = 0.006f, HazeColour = new(0.72f, 0.76f, 0.74f),
            GradeShadows = new(-0.01f, 0.01f, 0.02f), GradeHighlights = new(0.0f, 0.02f, 0.0f), Contrast = 1.04f, Saturation = 0.9f, Warmth = -0.01f, Lift = 0.015f,
            MapGrass = new(0.26f, 0.32f, 0.16f), MapForest = new(0.18f, 0.26f, 0.12f), MapBeach = new(0.3f, 0.27f, 0.2f),
        });

        // Urban outskirts: cut parkland, plane trees, gravel and asphalt, river through the city.
        Add(new ThemeLook
        {
            Key = "urban", SnowLine = 99f,
            GrassLow = new(0.2f, 0.3f, 0.1f), GrassHigh = new(0.32f, 0.4f, 0.16f), Dirt = new(0.22f, 0.2f, 0.16f),
            Sand = new(0.4f, 0.38f, 0.35f),
            BroadShare = 0.9f, BroadShape = new(1.05f, 1.05f),
            BroadColours = new[] { new Color(0.22f, 0.36f, 0.14f), new Color(0.28f, 0.42f, 0.16f) },
            GrassDensity = 0.5f, GrassHeight = 0.8f, Flowers = 0.02f,
            WaterShallow = new(0.12f, 0.22f, 0.22f), WaterDeep = new(0.03f, 0.07f, 0.09f),
            Dust = new(0.55f, 0.52f, 0.48f), Deck = new(0.5f, 0.5f, 0.5f), Haze = 0.003f, HazeColour = new(0.74f, 0.74f, 0.76f),
            GradeShadows = new(-0.01f, 0f, 0.025f), GradeHighlights = new(0.02f, 0.015f, -0.01f), Contrast = 1.08f, Saturation = 0.94f,
            MapGrass = new(0.34f, 0.42f, 0.22f), MapForest = new(0.16f, 0.28f, 0.12f), MapBeach = new(0.5f, 0.48f, 0.44f),
            MapTown = new(0.5f, 0.5f, 0.52f),
        });
        return d;
    }
}
