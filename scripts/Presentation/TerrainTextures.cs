using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using Rts.Sim;

namespace Rts.Presentation;

/// <summary>
/// Finds photo ground textures (Poly Haven, ambientCG, ...) under assets/textures/terrain/
/// and hands them to the terrain shader. Which file feeds which layer is configured in
/// data/terrain_textures.json; any layer without files keeps the procedural look.
/// </summary>
public static class TerrainTextures
{
    public const string ConfigFile = "res://data/terrain_textures.json";
    public const string Folder = "res://assets/textures/terrain";
    public static readonly string[] Layers = { "grass", "dirt", "sand", "rock", "pavement", "oil", "snow" };

    private static readonly string[] ColourKeys = { "_diff", "_albedo", "_basecolor", "_base_color", "_color", "_col_" };
    private static readonly string[] NormalGlKeys = { "_nor_gl", "_normalgl", "_normal_gl" };
    private static readonly string[] NormalDxKeys = { "_nor_dx", "_normaldx", "_normal_dx" };

    private class LayerConfig
    {
        public string Name { get; set; } = "";
        public float Scale { get; set; } = 6f;
        public float[] Tint { get; set; } = { 1f, 1f, 1f };
        public float Normal { get; set; } = 1f;
    }

    private class Config
    {
        public Dictionary<string, LayerConfig> Layers { get; set; } = new();
        /// <summary>Per-theme replacements for some layers (e.g. red laterite earth on savanna maps).</summary>
        public Dictionary<string, Dictionary<string, LayerConfig>> Themes { get; set; } = new();
    }

    /// <summary>Layers that received a colour texture (for logging / tests).</summary>
    public static List<string> Applied { get; } = new();

    /// <summary>Loaded textures per layer (albedo, normal), reused for rocks and props.</summary>
    public static Dictionary<string, (Texture2D albedo, Texture2D normal)> Loaded { get; } = new();

    public static void Apply(ShaderMaterial mat, string theme = "temperate")
    {
        Applied.Clear();
        Loaded.Clear();
        Config cfg;
        try
        {
            cfg = JsonSerializer.Deserialize<Config>(FileAccess.GetFileAsString(ConfigFile), GameData.JsonOptions) ?? new Config();
        }
        catch (Exception e)
        {
            GD.PushWarning($"terrain textures: cannot read {ConfigFile}: {e.Message}");
            return;
        }

        var files = new List<string>();
        if (DirAccess.DirExistsAbsolute(Folder)) Collect(Folder, files, 0);

        foreach (var layer in Layers)
        {
            mat.SetShaderParameter($"has_{layer}", false);
            // A theme's own texture wins; if it isn't installed the layer stays procedural (in the
            // theme's colours) rather than borrowing a photo from another climate.
            LayerConfig lc = null;
            if (theme != null && cfg.Themes.TryGetValue(theme, out var set) && set.TryGetValue(layer, out var themed)) lc = themed;
            else cfg.Layers.TryGetValue(layer, out lc);
            if (lc == null || string.IsNullOrWhiteSpace(lc.Name)) continue;

            string colour = Find(files, lc.Name, ColourKeys);
            if (colour == null) continue;
            string normal = Find(files, lc.Name, NormalGlKeys);
            bool flipGreen = false;
            if (normal == null)
            {
                normal = Find(files, lc.Name, NormalDxKeys);
                flipGreen = normal != null;
            }

            var albedoTex = LoadWithMips(colour);
            if (albedoTex == null) continue;
            mat.SetShaderParameter($"{layer}_albedo", albedoTex);
            var normalTex = normal != null ? LoadWithMips(normal) : null;
            if (normalTex != null) mat.SetShaderParameter($"{layer}_normal", normalTex);

            var t = lc.Tint is { Length: >= 3 } ? lc.Tint : new[] { 1f, 1f, 1f };
            mat.SetShaderParameter($"{layer}_tint", new Vector3(t[0], t[1], t[2]));
            mat.SetShaderParameter($"{layer}_params", new Vector3(
                1f / Mathf.Max(lc.Scale, 0.25f),
                normalTex != null ? lc.Normal : 0f,
                flipGreen ? -1f : 1f));
            mat.SetShaderParameter($"has_{layer}", true);
            Applied.Add(layer);
            Loaded[layer] = (albedoTex, normalTex);
        }
        GD.Print(Applied.Count == 0
            ? "terrain textures: none found, using procedural ground"
            : $"terrain textures ({theme}): {string.Join(", ", Applied)}");
    }

    private static void Collect(string dir, List<string> files, int depth)
    {
        if (depth > 6) return;
        foreach (var entry in ResourceLoader.ListDirectory(dir))
        {
            if (entry.EndsWith("/")) Collect($"{dir}/{entry.TrimEnd('/')}", files, depth + 1);
            else files.Add($"{dir}/{entry}");
        }
    }

    private static string Find(List<string> files, string name, string[] keys)
    {
        string best = null;
        int bestRank = int.MaxValue;
        string n = name.ToLowerInvariant();
        foreach (var f in files)
        {
            string file = f[(f.LastIndexOf('/') + 1)..].ToLowerInvariant();
            int at = file.IndexOf(n);
            if (at < 0) continue;
            // "rock_face" must not pick up "rock_face_03_diff": reject a longer name that only
            // starts the same (a letter, or a number like _03_, right after it; _2k_ is fine).
            string after = file[(at + n.Length)..];
            if (after.Length > 0 && char.IsLetterOrDigit(after[0])) continue;
            if (System.Text.RegularExpressions.Regex.IsMatch(after, @"^_\d+_") && !System.Text.RegularExpressions.Regex.IsMatch(after, @"^_\d+k_")) continue;
            if (!(file.EndsWith(".jpg") || file.EndsWith(".jpeg") || file.EndsWith(".png") || file.EndsWith(".webp"))) continue;
            foreach (var k in keys)
            {
                if (!file.Contains(k)) continue;
                // Prefer 2K, then 1K, then anything (4K+ costs a lot of memory).
                int rank = file.Contains("2k") ? 0 : file.Contains("1k") ? 1 : 2;
                if (rank < bestRank) { best = f; bestRank = rank; }
            }
        }
        return best;
    }

    /// <summary>
    /// Godot imports plain images without mipmaps by default, which makes ground textures
    /// shimmer. Generate them at load time if the import didn't.
    /// </summary>
    public static Texture2D LoadWithMips(string path)
    {
        var tex = ResourceLoader.Load<Texture2D>(path);
        if (tex == null) return null;
        var img = tex.GetImage();
        if (img == null || img.HasMipmaps()) return tex;
        if (img.IsCompressed()) img.Decompress();
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
