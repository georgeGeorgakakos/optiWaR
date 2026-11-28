using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;

namespace Rts.UI;

/// <summary>Player profile: name, battle record and campaign progress (user://profile.cfg).</summary>
public static class Profile
{
    private const string Path = "user://profile.cfg";
    private static bool _loaded;

    public static string Name = GameInfo.Author;
    public static int Games, Wins, Losses;
    public static double SecondsPlayed;
    /// <summary>Highest campaign mission unlocked (1-based).</summary>
    public static int CampaignUnlocked = 1;
    public static HashSet<string> MissionsDone = new();

    private static readonly (int wins, string en, string el)[] Ranks =
    {
        (0, "Recruit", "Νεοσύλλεκτος"), (1, "Lieutenant", "Υπολοχαγός"), (3, "Captain", "Λοχαγός"),
        (6, "Major", "Ταγματάρχης"), (10, "Colonel", "Συνταγματάρχης"), (16, "General", "Στρατηγός"),
    };

    public static string Rank
    {
        get
        {
            Load();
            var r = Ranks.Last(x => Wins >= x.wins);
            return Settings.Language == "el" ? r.el : r.en;
        }
    }

    public static string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));

    public static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var cfg = new ConfigFile();
        if (cfg.Load(Path) != Error.Ok) return;
        Name = (string)cfg.GetValue("profile", "name", Name);
        Games = (int)cfg.GetValue("record", "games", 0);
        Wins = (int)cfg.GetValue("record", "wins", 0);
        Losses = (int)cfg.GetValue("record", "losses", 0);
        SecondsPlayed = (double)cfg.GetValue("record", "seconds", 0.0);
        CampaignUnlocked = (int)cfg.GetValue("campaign", "unlocked", 1);
        var done = (string)cfg.GetValue("campaign", "done", "");
        MissionsDone = new HashSet<string>(done.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    public static void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("profile", "name", Name);
        cfg.SetValue("record", "games", Games);
        cfg.SetValue("record", "wins", Wins);
        cfg.SetValue("record", "losses", Losses);
        cfg.SetValue("record", "seconds", SecondsPlayed);
        cfg.SetValue("campaign", "unlocked", CampaignUnlocked);
        cfg.SetValue("campaign", "done", string.Join(",", MissionsDone));
        cfg.Save(Path);
    }

    public static void RecordBattle(bool victory, double seconds, Mission mission)
    {
        Load();
        Games++;
        if (victory) Wins++; else Losses++;
        SecondsPlayed += seconds;
        if (victory && mission != null)
        {
            MissionsDone.Add(mission.Id);
            CampaignUnlocked = Math.Max(CampaignUnlocked, mission.Number + 1);
        }
        Save();
    }
}

/// <summary>Save slots in user://saves: three manual slots plus an autosave.</summary>
public static class SaveStore
{
    private const string Folder = "user://saves";
    public const string Autosave = "autosave";
    public static readonly string[] Slots = { Autosave, "slot1", "slot2", "slot3" };

    private static string PathOf(string slot) => $"{Folder}/{slot}.json";

    public static void Write(string slot, SaveGame save)
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        using var f = FileAccess.Open(PathOf(slot), FileAccess.ModeFlags.Write);
        f?.StoreString(save.ToJson());
    }

    public static SaveGame Read(string slot)
    {
        if (!FileAccess.FileExists(PathOf(slot))) return null;
        try { return SaveGame.FromJson(FileAccess.GetFileAsString(PathOf(slot))); }
        catch (Exception e) { GD.PushWarning($"Save '{slot}' can't be read: {e.Message}"); return null; }
    }

    public static void Delete(string slot) => DirAccess.RemoveAbsolute(PathOf(slot));

    /// <summary>Most recently saved game, for the Continue button.</summary>
    public static (string slot, SaveGame save)? Latest()
    {
        (string, SaveGame)? best = null;
        foreach (var s in Slots)
            if (Read(s) is { } g && (best == null || string.CompareOrdinal(g.SavedAt, best.Value.Item2.SavedAt) > 0))
                best = (s, g);
        return best;
    }
}

/// <summary>
/// Recorded battles in user://replays. Every finished skirmish or mission is kept automatically
/// (the newest 25). A replay is a save game that runs to the end of the battle.
/// </summary>
public static class ReplayStore
{
    private const string Folder = "user://replays";
    public const int Keep = 25;

    public static string Write(SaveGame replay)
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        string file = $"{Folder}/{System.DateTime.Now:yyyyMMdd-HHmmss}.json";
        using (var f = FileAccess.Open(file, FileAccess.ModeFlags.Write)) f?.StoreString(replay.ToJson());
        var all = List();
        for (int i = Keep; i < all.Count; i++) DirAccess.RemoveAbsolute(all[i].file);
        return file;
    }

    /// <summary>All replays, newest first.</summary>
    public static System.Collections.Generic.List<(string file, SaveGame replay)> List()
    {
        var list = new System.Collections.Generic.List<(string, SaveGame)>();
        if (!DirAccess.DirExistsAbsolute(Folder)) return list;
        foreach (var name in DirAccess.GetFilesAt(Folder))
        {
            if (!name.EndsWith(".json")) continue;
            string path = $"{Folder}/{name}";
            try { list.Add((path, SaveGame.FromJson(FileAccess.GetFileAsString(path)))); }
            catch (Exception e) { GD.PushWarning($"Replay '{name}' can't be read: {e.Message}"); }
        }
        list.Sort((a, b) => string.CompareOrdinal(b.Item1, a.Item1));
        return list;
    }

    public static void Delete(string file) => DirAccess.RemoveAbsolute(file);
}
