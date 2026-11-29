using Godot;
using Rts.Sim;
using Rts.UI;

namespace Rts.Presentation;

public enum TimeOfDay { Day, Dusk, Night }
public enum Weather { Clear, Rain, Fog, Sandstorm, Snow }

/// <summary>
/// Time of day and weather for a battle. Purely visual (the simulation doesn't change), so
/// replays and saves of the same battle can be watched in any conditions.
///   Dusk  — low orange sun, long shadows, warm haze.
///   Night — moonlight, vehicle headlights, lamps on buildings and in town; muzzle flashes,
///           tracers and explosions light up the field.
///   Rain  — streaks of rain that follow the camera, darker sky, lightning now and then.
///   Fog   — thick ground fog (volumetric on High and Ultra).
///   Sandstorm — orange haze and dust blowing across the battlefield.
/// </summary>
public static class Atmosphere
{
    public static TimeOfDay Time { get; private set; } = TimeOfDay.Day;
    public static Weather Weather { get; private set; } = Weather.Clear;
    public static bool IsNight => Time == TimeOfDay.Night;

    public static readonly string[] TimeNames = { "Day", "Dusk", "Night" };
    public static readonly string[] WeatherNames = { "Clear", "Rain", "Fog", "Sandstorm", "Snow" };

    public static TimeOfDay ParseTime(string s) =>
        System.Enum.TryParse<TimeOfDay>(s ?? "", true, out var t) ? t : TimeOfDay.Day;
    public static Weather ParseWeather(string s) =>
        System.Enum.TryParse<Weather>(s ?? "", true, out var w) ? w : Weather.Clear;

    /// <summary>Sets up sky, sun, ambient light and haze for the chosen conditions.</summary>
    public static void Apply(Godot.Environment env, DirectionalLight3D sun, Material sky, TimeOfDay time, Weather weather)
    {
        Time = time;
        Weather = weather;
        var pano = sky as PanoramaSkyMaterial;
        void SkyEnergy(float k) { if (pano != null) pano.EnergyMultiplier = k; }

        switch (time)
        {
            case TimeOfDay.Dusk:
                sun.RotationDegrees = new Vector3(-13f, -62f, 0f);
                sun.LightColor = new Color(1f, 0.6f, 0.36f);
                sun.LightEnergy = 1.35f;
                env.AmbientLightEnergy *= 0.6f;
                SkyEnergy(0.55f);
                env.FogLightColor = new Color(0.9f, 0.62f, 0.45f);
                env.AdjustmentSaturation = 1.12f;
                env.TonemapExposure = 1.1f;
                break;
            case TimeOfDay.Night:
                // The "sun" becomes a cool moon; everything else is lit by lamps, headlights and the fighting.
                sun.RotationDegrees = new Vector3(-52f, 28f, 0f);
                sun.LightColor = new Color(0.55f, 0.66f, 1f);
                sun.LightEnergy = 0.32f;
                env.AmbientLightEnergy = 0.16f;
                SkyEnergy(0.07f);
                env.FogLightColor = new Color(0.12f, 0.15f, 0.22f);
                env.TonemapExposure = 1.35f;
                env.GlowIntensity = 0.8f;
                env.GlowHdrThreshold = 0.8f;
                env.GlowBloom = 0.08f;
                env.AdjustmentSaturation = 0.85f;
                break;
        }

        switch (weather)
        {
            case Weather.Rain:
                sun.LightEnergy *= 0.55f;
                SkyEnergy(pano != null ? pano.EnergyMultiplier * 0.6f : 0f);
                env.FogDensity = 0.007f;
                env.FogLightColor = time == TimeOfDay.Night ? new Color(0.1f, 0.12f, 0.16f) : new Color(0.55f, 0.58f, 0.62f);
                env.AdjustmentSaturation *= 0.82f;
                env.AdjustmentContrast = 1.1f;
                break;
            case Weather.Fog:
                sun.LightEnergy *= 0.7f;
                env.FogEnabled = true;
                env.FogDensity = 0.016f;
                env.FogHeight = 4f;
                env.FogHeightDensity = 0.09f;
                env.FogSkyAffect = 0.85f;
                env.FogLightColor = time == TimeOfDay.Night ? new Color(0.14f, 0.16f, 0.2f) : new Color(0.78f, 0.8f, 0.82f);
                if (Settings.Quality >= 2)
                {
                    env.VolumetricFogEnabled = true;
                    env.VolumetricFogDensity = 0.018f;
                    env.VolumetricFogAlbedo = new Color(0.85f, 0.87f, 0.9f);
                    env.VolumetricFogLength = 120f;
                }
                break;
            case Weather.Snow:
                sun.LightColor = sun.LightColor.Lerp(new Color(0.82f, 0.9f, 1f), 0.5f);
                sun.LightEnergy *= 0.75f;
                env.FogEnabled = true;
                env.FogDensity = 0.006f;
                env.FogLightColor = time == TimeOfDay.Night ? new Color(0.14f, 0.17f, 0.24f) : new Color(0.82f, 0.86f, 0.92f);
                env.FogSkyAffect = 0.8f;
                env.AdjustmentSaturation *= 0.85f;
                break;
            case Weather.Sandstorm:
                sun.LightColor = sun.LightColor.Lerp(new Color(1f, 0.7f, 0.42f), 0.6f);
                sun.LightEnergy *= 0.65f;
                env.FogEnabled = true;
                env.FogDensity = 0.012f;
                env.FogLightColor = new Color(0.78f, 0.58f, 0.36f);
                env.FogSkyAffect = 0.9f;
                env.AdjustmentSaturation *= 0.9f;
                break;
        }
    }

    /// <summary>Weather particles (and lightning) that travel with the camera.</summary>
    public static void AttachWeather(Node3D cameraRig, DirectionalLight3D sun, GameRoot root)
    {
        switch (Weather)
        {
            case Weather.Rain:
                cameraRig.AddChild(Rain());
                cameraRig.AddChild(new Lightning { Sun = sun, Root = root });
                break;
            case Weather.Sandstorm:
                cameraRig.AddChild(Dust());
                break;
            case Weather.Snow:
                cameraRig.AddChild(Snowfall());
                break;
        }
    }

    private static int Scaled(int amount) => Settings.Quality switch { 0 => amount / 4, 1 => amount / 2, _ => amount };

    private static GpuParticles3D Rain()
    {
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(45f, 1f, 45f),
            Direction = new Vector3(0.12f, -1f, 0.05f),
            Spread = 2f,
            InitialVelocityMin = 34f,
            InitialVelocityMax = 40f,
            Gravity = new Vector3(0, -6f, 0),
        };
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.75f, 0.8f, 0.9f, 0.2f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
        };
        return new GpuParticles3D
        {
            Name = "Rain",
            Amount = Scaled(5000),
            Lifetime = 1.1f,
            Preprocess = 1.1f,
            LocalCoords = false,
            Position = new Vector3(0, 32f, 0),
            ProcessMaterial = process,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.03f, 0.8f), Material = mat },
            VisibilityAabb = new Aabb(new Vector3(-60, -60, -60), new Vector3(120, 100, 120)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>Snow: soft flakes drifting down and sideways, swirling a little.</summary>
    private static GpuParticles3D Snowfall()
    {
        var soft = new GradientTexture2D
        {
            Gradient = new Gradient { Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) }, Offsets = new[] { 0.2f, 1f } },
            Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
        };
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(48f, 2f, 48f),
            Direction = new Vector3(0.35f, -1f, 0.15f),
            Spread = 18f,
            InitialVelocityMin = 2.2f,
            InitialVelocityMax = 3.4f,
            Gravity = Effects.Wind * 0.6f + new Vector3(0f, -0.6f, 0f),
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = 1.6f,
            TurbulenceNoiseScale = 6f,
            TurbulenceInfluenceMin = 0.05f,
            TurbulenceInfluenceMax = 0.15f,
            ScaleMin = 0.6f,
            ScaleMax = 1.4f,
        };
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.96f, 0.98f, 1f, 0.85f),
            AlbedoTexture = soft,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
        };
        return new GpuParticles3D
        {
            Name = "Snow",
            Amount = Scaled(4000),
            Lifetime = 9f,
            Preprocess = 9f,
            LocalCoords = false,
            Position = new Vector3(0, 26f, 0),
            ProcessMaterial = process,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.14f, 0.14f), Material = mat },
            VisibilityAabb = new Aabb(new Vector3(-60, -40, -60), new Vector3(120, 80, 120)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private static GpuParticles3D Dust()
    {
        var soft = new GradientTexture2D
        {
            Gradient = new Gradient { Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 1f } },
            Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
        };
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(50f, 6f, 50f),
            Direction = new Vector3(1f, 0.05f, 0.3f),
            Spread = 12f,
            InitialVelocityMin = 9f,
            InitialVelocityMax = 16f,
            Gravity = Vector3.Zero,
            ScaleMin = 0.6f,
            ScaleMax = 2.2f,
        };
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.8f, 0.62f, 0.4f, 0.16f),
            AlbedoTexture = soft,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            BillboardKeepScale = true,
        };
        return new GpuParticles3D
        {
            Name = "Sandstorm",
            Amount = Scaled(900),
            Lifetime = 5f,
            Preprocess = 5f,
            LocalCoords = false,
            Position = new Vector3(-30f, 6f, 0),
            ProcessMaterial = process,
            DrawPass1 = new QuadMesh { Size = new Vector2(3.5f, 3.5f), Material = mat },
            VisibilityAabb = new Aabb(new Vector3(-90, -20, -90), new Vector3(180, 50, 180)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>Night: headlights on vehicles, a lamp on each building (called by EntityView).</summary>
    public static void AddNightLights(EntityView view, EntityDef def)
    {
        if (!IsNight || Settings.Quality == 0) return;
        if (def.IsBuilding)
        {
            float h = Mathf.Max(1.5f, view.BarHeight - 0.2f);
            view.AddChild(new OmniLight3D
            {
                Name = "Lamp",
                LightColor = new Color(1f, 0.78f, 0.5f),
                LightEnergy = 1.6f,
                OmniRange = Mathf.Max(def.FootW, def.FootH) * def.BuildingVisualScale * 0.9f + 2.5f,
                OmniAttenuation = 1.4f,
                Position = new Vector3(0, h, 0),
                ShadowEnabled = false,
            });
            return;
        }
        if (def.DomainKind == Domain.Land && def.Category == "Vehicle" && Settings.Quality >= 1)
        {
            // Headlights point along the unit's +X (its forward in model space).
            view.AddChild(new SpotLight3D
            {
                Name = "Headlights",
                LightColor = new Color(1f, 0.95f, 0.82f),
                LightEnergy = 3.2f,
                SpotRange = 11f,
                SpotAngle = 30f,
                SpotAttenuation = 1.2f,
                Position = new Vector3(def.Radius * 0.9f, 0.6f, 0),
                RotationDegrees = new Vector3(-12f, -90f, 0),
                ShadowEnabled = false,
            });
        }
        else if (def.DomainKind == Domain.Sea || def.DomainKind == Domain.Air)
        {
            // Navigation lights.
            view.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.25f, 0.2f), LightEnergy = 1.2f, OmniRange = 2.5f, Position = new Vector3(0, 0.8f, -def.Radius * 0.6f), ShadowEnabled = false });
            view.AddChild(new OmniLight3D { LightColor = new Color(0.3f, 1f, 0.4f), LightEnergy = 1.2f, OmniRange = 2.5f, Position = new Vector3(0, 0.8f, def.Radius * 0.6f), ShadowEnabled = false });
        }
    }

    /// <summary>Night: warm lights scattered through the town.</summary>
    public static void AddTownLights(Node3D parent, Terrain terrain)
    {
        if (!IsNight || Settings.Quality == 0) return;
        int i = 0;
        foreach (var b in terrain.TownBuildings)
        {
            if (i++ % 3 != 0) continue;
            float cx = b.X + b.W / 2f, cz = b.Y + b.H / 2f;
            parent.AddChild(new OmniLight3D
            {
                LightColor = new Color(1f, 0.82f, 0.55f),
                LightEnergy = 1.1f,
                OmniRange = 5f,
                Position = new Vector3(cx + b.W * 0.5f + 0.6f, terrain.GroundHeight(cx, cz) + 2.2f, cz),
                ShadowEnabled = false,
            });
        }
    }
}

/// <summary>Rain: a flash of lightning every so often, then distant thunder.</summary>
public partial class Lightning : Node
{
    public DirectionalLight3D Sun;
    public GameRoot Root;
    private double _next = 6, _t, _flashUntil = -1;
    private float _baseEnergy = -1f;
    private readonly RandomNumberGenerator _rng = new();

    public override void _Process(double delta)
    {
        if (Sun == null) return;
        if (_baseEnergy < 0f) _baseEnergy = Sun.LightEnergy;
        _t += delta;
        if (_t >= _next)
        {
            _next = _t + _rng.RandfRange(9f, 22f);
            _flashUntil = _t + 0.22;
            var cam = Root?.CameraRig;
            if (cam != null) Sound.At("bomb", cam.FocusPoint + new Vector3(_rng.RandfRange(-60, 60), 20, _rng.RandfRange(-60, 60)), -10f, 500);
        }
        float flicker = _t < _flashUntil ? (Mathf.Sin((float)_t * 90f) > 0f ? 5f : 2.5f) : 0f;
        Sun.LightEnergy = _baseEnergy + flicker;
    }
}
