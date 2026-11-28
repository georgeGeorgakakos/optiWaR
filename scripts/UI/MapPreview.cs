using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.UI;

/// <summary>Small top-down picture of a map (terrain colours, oil and bases), for menus and loading.</summary>
public static class MapPreview
{
    private static readonly Dictionary<string, ImageTexture> Cache = new();

    public static ImageTexture For(string mapFile, int scale = 3)
    {
        string key = $"{mapFile}:{scale}";
        if (Cache.TryGetValue(key, out var t)) return t;
        var map = MapDef.FromJson(FileAccess.GetFileAsString(mapFile));
        var terrain = new Terrain(map);
        var img = Image.CreateEmpty(map.Width * scale, map.Height * scale, false, Image.Format.Rgb8);
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
        {
            float h = terrain.GroundHeight(x + 0.5f, y + 0.5f);
            Color c = CellColour(terrain, x, y, h, 1f);
            for (int dy = 0; dy < scale; dy++)
            for (int dx = 0; dx < scale; dx++)
                img.SetPixel(x * scale + dx, y * scale + dy, c);
        }
        // Base markers: blue for you (team 1), red for the enemy.
        foreach (var b in map.Bases)
        {
            var col = b.Team == 1 ? new Color(0.3f, 0.6f, 1f) : new Color(1f, 0.3f, 0.25f);
            int r = 4 * scale;
            for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int px = (int)(b.X * scale) + dx, py = (int)(b.Y * scale) + dy;
                if (px < 0 || py < 0 || px >= img.GetWidth() || py >= img.GetHeight()) continue;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d <= r && d >= r - scale * 1.2f) img.SetPixel(px, py, col);
                else if (d < r * 0.35f) img.SetPixel(px, py, col);
            }
        }
        t = ImageTexture.CreateFromImage(img);
        Cache[key] = t;
        return t;
    }

    public static string NameOf(string mapFile) => MapDef.FromJson(FileAccess.GetFileAsString(mapFile)).Name;
    public static string WeatherOf(string mapFile) => MapDef.FromJson(FileAccess.GetFileAsString(mapFile)).Weather;
    public static string DescriptionOf(string mapFile) => MapDef.FromJson(FileAccess.GetFileAsString(mapFile)).Description;

    /// <summary>Map colours shared by the menu preview and the minimap, per terrain theme.</summary>
    public static Color CellColour(Terrain t, int x, int y, float h, float shade)
    {
        var grass = t.Theme switch
        {
            "snow" => new Color(0.86f, 0.89f, 0.93f),
            "desert" => new Color(0.74f, 0.6f, 0.4f),
            _ => new Color(0.3f, 0.4f, 0.18f),
        };
        return t.TypeAt(x, y) switch
        {
            CellType.Water => new Color(0.08f, 0.22f, 0.32f).Lerp(new Color(0.03f, 0.1f, 0.18f), Mathf.Clamp(-h / 4f, 0f, 1f)),
            CellType.Falls => new Color(0.75f, 0.86f, 0.92f),
            CellType.Bridge => new Color(0.55f, 0.42f, 0.3f),
            CellType.Ford => new Color(0.36f, 0.5f, 0.56f),
            CellType.Beach => t.Theme == "snow" ? new Color(0.78f, 0.78f, 0.76f) : new Color(0.72f, 0.65f, 0.47f),
            CellType.Forest => t.Theme == "desert" ? new Color(0.36f, 0.36f, 0.16f) : new Color(0.13f, 0.24f, 0.11f),
            CellType.Rock => new Color(0.45f, 0.44f, 0.41f),
            CellType.Mountain => (t.Theme == "desert" ? new Color(0.5f, 0.33f, 0.22f) : new Color(0.36f, 0.33f, 0.31f)).Lightened(Mathf.Clamp(h * 0.03f, 0f, 0.3f)),
            CellType.Town => new Color(0.55f, 0.47f, 0.42f),
            CellType.OilField => new Color(0.06f, 0.05f, 0.04f),
            CellType.OilWell => new Color(0.95f, 0.75f, 0.2f),
            _ => (grass * shade).Lightened(Mathf.Clamp(h * 0.04f, -0.2f, 0.25f)),
        };
    }
}
