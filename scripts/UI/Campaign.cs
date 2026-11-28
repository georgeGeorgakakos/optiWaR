using System.Collections.Generic;
using System.Text.Json;
using Godot;
using Rts.Sim;

namespace Rts.UI;

/// <summary>One campaign mission (data/campaign.json).</summary>
public sealed class Mission
{
    public string Id { get; set; } = "";
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string TitleEl { get; set; }
    public string Map { get; set; } = "";
    public string Player { get; set; } = "helios";
    public string Enemy { get; set; } = "ferrum";
    public int Difficulty { get; set; } = 1;
    public bool Aggressive { get; set; } = true;
    public float StartingOil { get; set; } = 5000;
    public string Objective { get; set; } = "destroy_all";
    /// <summary>Optional battle conditions: "Day", "Dusk", "Night" and "Clear", "Rain", "Fog", "Sandstorm".</summary>
    public string Time { get; set; }
    public string Weather { get; set; }
    public float Amount { get; set; }
    public float Minutes { get; set; }
    public string ObjectiveText { get; set; } = "";
    public string ObjectiveTextEl { get; set; }
    public string Briefing { get; set; } = "";
    public string BriefingEl { get; set; }

    public string LocalTitle => Settings.Language == "el" && TitleEl != null ? TitleEl : Title;
    public string LocalObjective => Settings.Language == "el" && ObjectiveTextEl != null ? ObjectiveTextEl : ObjectiveText;
    public string LocalBriefing => Settings.Language == "el" && BriefingEl != null ? BriefingEl : Briefing;

    /// <summary>Has the player met the objective? (destroy_all is the normal victory.)</summary>
    public bool IsComplete(World w, int me, int enemy)
    {
        switch (Objective)
        {
            case "earn":
                return w.Player(me)?.OilEarned >= Amount;
            case "survive":
                return w.Tick >= Minutes * 60 * World.TicksPerSecond;
            case "destroy_hq":
                foreach (var e in w.OwnedBy(enemy))
                    if (e.IsBuilding && e.Def.Produces.Contains("Structure")) return false;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Progress line for the HUD.</summary>
    public string Progress(World w, int me)
    {
        return Objective switch
        {
            "earn" => $"{LocalObjective}  {w.Player(me)?.OilEarned ?? 0:N0} / {Amount:N0}",
            "survive" => $"{LocalObjective}  {System.Math.Max(0, Minutes * 60 - w.Tick / (float)World.TicksPerSecond) / 60f:0}:{(int)System.Math.Max(0, Minutes * 60 - w.Tick / (float)World.TicksPerSecond) % 60:00}",
            _ => LocalObjective,
        };
    }
}

public static class Campaign
{
    private static List<Mission> _missions;

    public static List<Mission> Missions
    {
        get
        {
            if (_missions != null) return _missions;
            var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            var doc = JsonSerializer.Deserialize<CampaignFile>(FileAccess.GetFileAsString("res://data/campaign.json"), opts);
            _missions = doc?.Missions ?? new List<Mission>();
            return _missions;
        }
    }

    public static Mission Find(string id) => Missions.Find(m => m.Id == id);

    private sealed class CampaignFile
    {
        public List<Mission> Missions { get; set; } = new();
    }
}
