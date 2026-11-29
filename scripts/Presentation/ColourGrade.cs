using System.Collections.Generic;
using Godot;

namespace Rts.Presentation;

/// <summary>
/// Colour grading with Godot's built-in 3D lookup table (Environment.AdjustmentColorCorrection).
/// Each map theme, time of day and weather gets its own look: warm golden desert, cold blue snow,
/// green temperate, moody night, flat grey rain. The tables are generated in code, so there are no
/// image files to manage, and grading costs one texture lookup per pixel.
/// </summary>
public static class ColourGrade
{
    private const int Size = 24;
    private static readonly Dictionary<string, ImageTexture3D> Cache = new();

    private readonly struct Look
    {
        public readonly Vector3 Shadows, Highlights;   // tint added to the darks and the lights
        public readonly float Contrast, Saturation, Warmth, Lift;

        public Look(Vector3 shadows, Vector3 highlights, float contrast, float saturation, float warmth, float lift)
        {
            Shadows = shadows; Highlights = highlights; Contrast = contrast; Saturation = saturation; Warmth = warmth; Lift = lift;
        }
    }

    public static ImageTexture3D For(string theme, TimeOfDay time, Weather weather)
    {
        string key = $"{theme}/{time}/{weather}";
        if (Cache.TryGetValue(key, out var lut)) return lut;
        var look = Pick(theme, time, weather);
        return Cache[key] = Build(look);
    }

    private static Look Pick(string theme, TimeOfDay time, Weather weather)
    {
        // Base look per terrain theme.
        var t = ThemeLook.For(theme);
        var look = new Look(t.GradeShadows, t.GradeHighlights, t.Contrast, t.Saturation, t.Warmth, t.Lift);
        // Time of day.
        if (time == TimeOfDay.Dusk)
            look = new Look(look.Shadows + new Vector3(0.0f, -0.01f, 0.03f), look.Highlights + new Vector3(0.06f, 0.02f, -0.04f), look.Contrast + 0.03f, look.Saturation, look.Warmth + 0.05f, look.Lift);
        else if (time == TimeOfDay.Night)
            look = new Look(new Vector3(-0.02f, 0.0f, 0.05f), new Vector3(0.02f, 0.01f, -0.01f), look.Contrast + 0.05f, look.Saturation * 0.8f, -0.04f, 0.01f);
        // Weather.
        if (weather is Weather.Rain or Weather.Fog)
            look = new Look(look.Shadows + new Vector3(-0.01f, 0.0f, 0.02f), look.Highlights * 0.4f, look.Contrast - 0.04f, look.Saturation * 0.82f, look.Warmth - 0.03f, look.Lift + 0.01f);
        else if (weather == Weather.Sandstorm)
            look = new Look(new Vector3(0.04f, 0.02f, -0.03f), new Vector3(0.06f, 0.03f, -0.05f), look.Contrast - 0.05f, look.Saturation * 0.85f, 0.08f, look.Lift + 0.02f);
        return look;
    }

    private static ImageTexture3D Build(Look look)
    {
        var slices = new Godot.Collections.Array<Image>();
        for (int b = 0; b < Size; b++)
        {
            var img = Image.CreateEmpty(Size, Size, false, Image.Format.Rgb8);
            for (int g = 0; g < Size; g++)
            for (int r = 0; r < Size; r++)
            {
                var c = new Vector3(r, g, b) / (Size - 1);
                img.SetPixel(r, g, Grade(c, look));
            }
            slices.Add(img);
        }
        var tex = new ImageTexture3D();
        tex.Create(Image.Format.Rgb8, Size, Size, Size, false, slices);
        return tex;
    }

    private static Color Grade(Vector3 c, Look k)
    {
        float luma = c.Dot(new Vector3(0.2126f, 0.7152f, 0.0722f));
        // Split toning: tint the shadows and the highlights separately.
        float shadowW = Mathf.Clamp(1f - luma * 2f, 0f, 1f);
        float highW = Mathf.Clamp(luma * 2f - 1f, 0f, 1f);
        c += k.Shadows * shadowW + k.Highlights * highW;
        // Warmth: push red up and blue down (or the other way).
        c += new Vector3(k.Warmth, k.Warmth * 0.3f, -k.Warmth) * 0.5f;
        // Saturation around the luma.
        c = new Vector3(luma, luma, luma).Lerp(c, k.Saturation);
        // Gentle S-curve contrast around mid grey, and a small lift of the blacks.
        c = new Vector3(Curve(c.X, k.Contrast), Curve(c.Y, k.Contrast), Curve(c.Z, k.Contrast));
        c = c * (1f - k.Lift) + Vector3.One * k.Lift;
        return new Color(Mathf.Clamp(c.X, 0f, 1f), Mathf.Clamp(c.Y, 0f, 1f), Mathf.Clamp(c.Z, 0f, 1f));
    }

    private static float Curve(float x, float contrast)
    {
        x = Mathf.Clamp(x, 0f, 1f);
        float s = x * x * (3f - 2f * x);          // smoothstep S-curve
        return Mathf.Lerp(x, s, Mathf.Clamp(contrast - 1f, 0f, 1f) * 2.5f);
    }
}
