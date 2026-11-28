using System.Collections.Generic;
using Godot;

namespace Rts.Presentation;

/// <summary>Shared material cache so hundreds of units reuse a handful of materials.</summary>
public static class Materials
{
    private static readonly Dictionary<string, Material> Cache = new();

    public static readonly Color PlayerColor = new(0.18f, 0.45f, 0.95f);
    public static readonly Color EnemyColor = new(0.88f, 0.2f, 0.16f);

    public static Color TeamColor(int team) => team == GameRoot.PlayerTeam ? PlayerColor : EnemyColor;

    public static StandardMaterial3D Lit(Color c, float roughness = 0.75f, float metallic = 0.1f)
    {
        string key = $"lit:{c.ToHtml()}:{roughness}:{metallic}";
        if (Cache.TryGetValue(key, out var m)) return (StandardMaterial3D)m;
        var mat = new StandardMaterial3D { AlbedoColor = c, Roughness = roughness, Metallic = metallic };
        Cache[key] = mat;
        return mat;
    }

    public static StandardMaterial3D Emissive(Color c, float energy = 2.5f)
    {
        string key = $"em:{c.ToHtml()}:{energy}";
        if (Cache.TryGetValue(key, out var m)) return (StandardMaterial3D)m;
        var mat = new StandardMaterial3D
        {
            AlbedoColor = c,
            EmissionEnabled = true,
            Emission = c,
            EmissionEnergyMultiplier = energy,
            Roughness = 0.4f,
        };
        Cache[key] = mat;
        return mat;
    }

    public static StandardMaterial3D Glass(Color tint)
    {
        string key = $"glass:{tint.ToHtml()}";
        if (Cache.TryGetValue(key, out var m)) return (StandardMaterial3D)m;
        var mat = new StandardMaterial3D { AlbedoColor = tint, Roughness = 0.05f, Metallic = 0.6f, MetallicSpecular = 0.9f };
        Cache[key] = mat;
        return mat;
    }

    public static StandardMaterial3D Unshaded(Color c)
    {
        string key = $"unshaded:{c.ToHtml()}";
        if (Cache.TryGetValue(key, out var m)) return (StandardMaterial3D)m;
        var mat = new StandardMaterial3D
        {
            AlbedoColor = c,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = c.A < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        };
        Cache[key] = mat;
        return mat;
    }

    private static ImageTexture _grime;
    private static NoiseTexture2D _dents;

    /// <summary>
    /// Seamless weathering texture: rain streaks running down, blotches and fine speckle.
    /// Multiplies the base colour, so painted surfaces look used instead of plastic.
    /// </summary>
    public static ImageTexture Grime
    {
        get
        {
            if (_grime != null) return _grime;
            const int n = 256;
            var blotch = new FastNoiseLite { Seed = 4, Frequency = 0.02f, FractalOctaves = 4 }.GetSeamlessImage(n, n);
            var fine = new FastNoiseLite { Seed = 9, Frequency = 0.25f, FractalOctaves = 2 }.GetSeamlessImage(n, n);
            var streakSrc = new FastNoiseLite { Seed = 17, Frequency = 0.09f, FractalOctaves = 2 }.GetSeamlessImage(n, n);
            var img = Image.CreateEmpty(n, n, false, Image.Format.Rgb8);
            for (int x = 0; x < n; x++)
            for (int y = 0; y < n; y++)
            {
                // Average the noise down a vertical run (wrapping) to make streaks.
                float streak = 0f;
                for (int k = 0; k < 24; k++) streak += streakSrc.GetPixel(x, (y + k * 3) % n).R;
                streak /= 24f;
                float b = blotch.GetPixel(x, y).R, f = fine.GetPixel(x, y).R;
                float v = 1f - 0.28f * Mathf.SmoothStep(0.45f, 0.7f, streak) - 0.22f * Mathf.SmoothStep(0.5f, 0.8f, b) - 0.1f * (f - 0.5f);
                img.SetPixel(x, y, new Color(v, v * 0.985f, v * 0.96f));
            }
            img.GenerateMipmaps();
            return _grime = ImageTexture.CreateFromImage(img);
        }
    }

    private static NoiseTexture2D Dents => _dents ??= new NoiseTexture2D
    {
        Width = 256, Height = 256, Seamless = true, AsNormalMap = true, BumpStrength = 1.5f, GenerateMipmaps = true,
        Noise = new FastNoiseLite { Seed = 23, Frequency = 0.06f, FractalOctaves = 3 },
    };

    /// <summary>Painted, weathered surface for units and buildings (texture fixed to the model).</summary>
    public static StandardMaterial3D Weathered(Color c, float roughness = 0.75f, float metallic = 0.1f, float scale = 0.7f)
    {
        string key = $"wx:{c.ToHtml()}:{roughness}:{metallic}:{scale}";
        if (Cache.TryGetValue(key, out var m)) return (StandardMaterial3D)m;
        var mat = new StandardMaterial3D
        {
            AlbedoColor = c,
            AlbedoTexture = Grime,
            Roughness = roughness,
            Metallic = metallic,
            NormalEnabled = true,
            NormalTexture = Dents,
            NormalScale = 0.35f,
            Uv1Triplanar = true,
            Uv1Scale = Vector3.One * scale,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
        Cache[key] = mat;
        return mat;
    }

    /// <summary>Team colour toned down to military paint.</summary>
    public static Color Muted(Color team) => team.Lerp(new Color(0.42f, 0.42f, 0.4f), 0.3f) * new Color(0.85f, 0.85f, 0.85f, 1f);

    /// <summary>A fresh (not shared) glowing material, for effects that fade out individually.</summary>
    public static StandardMaterial3D Glow(Color c) => new()
    {
        AlbedoColor = c,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        EmissionEnabled = true,
        Emission = c,
        EmissionEnergyMultiplier = 2f,
    };
}
