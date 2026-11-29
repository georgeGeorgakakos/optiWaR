namespace Rts.UI;

/// <summary>Game identity shown in menus and the About screen.</summary>
public static class GameInfo
{
    public const string Title = "optiWaR";
    public const string Subtitle = "REAL-TIME STRATEGY";
    public const string Version = "0.11.0";
    public const string Author = "George Georgakakos";
    public const string AuthorNative = "Γιώργος Γεωργακάκος";
    public const string Year = "2026";
}

public enum GameMode
{
    /// <summary>Live AI-vs-AI battle shown behind the main menu.</summary>
    Shell,
    /// <summary>Player vs computer.</summary>
    Skirmish,
}

public enum EnemyBehaviour
{
    Aggressive,
    Defensive,
}

/// <summary>Choices made in the skirmish setup screen, read by the battle scene.</summary>
public static class GameSession
{
    public const string MenuScene = "res://scenes/MainMenu.tscn";
    public const string BattleScene = "res://scenes/Main.tscn";

    public static string MapFile = "res://data/maps/coastal_front.json";
    public static string PlayerFaction = "helios";
    public static string EnemyFaction = "ferrum";
    public static EnemyBehaviour Enemy = EnemyBehaviour.Aggressive;
    /// <summary>0 Easy, 1 Normal, 2 Hard, 3 Brutal.</summary>
    public static int Difficulty = 1;
    public static float StartingOil = 5000;
    /// <summary>Battle conditions (visual only).</summary>
    public static Rts.Presentation.TimeOfDay TimeOfDay = Rts.Presentation.TimeOfDay.Day;
    public static Rts.Presentation.Weather Weather = Rts.Presentation.Weather.Clear;
    /// <summary>Campaign mission being played, or null for a skirmish.</summary>
    public static Mission Mission;
    /// <summary>Saved game to rebuild when the battle scene opens, or null.</summary>
    public static Rts.Sim.SaveGame Load;
    /// <summary>Replay to watch when the battle scene opens, or null.</summary>
    public static Rts.Sim.SaveGame Replay;
    /// <summary>Replays: start watching from this tick (used to jump back).</summary>
    public static int ReplayStartTick;
    /// <summary>Replays: playback speed carried over a jump back.</summary>
    public static float ReplaySpeed = 1f;

    public static readonly string[] DifficultyNames = { "Easy", "Normal", "Hard", "Brutal" };

    public static void StartMission(Mission m)
    {
        Mission = m;
        Load = null;
        Replay = null;
        MapFile = m.Map;
        PlayerFaction = m.Player;
        EnemyFaction = m.Enemy;
        Enemy = m.Aggressive ? EnemyBehaviour.Aggressive : EnemyBehaviour.Defensive;
        Difficulty = m.Difficulty;
        StartingOil = m.StartingOil;
        TimeOfDay = Rts.Presentation.Atmosphere.ParseTime(m.Time);
        Weather = Rts.Presentation.Atmosphere.ParseWeather(m.Weather);
    }

    public static void StartSave(Rts.Sim.SaveGame save)
    {
        Load = save;
        Replay = null;
        Mission = save.Mission != null ? Campaign.Find(save.Mission) : null;
        MapFile = save.Map;
        PlayerFaction = save.PlayerFaction;
        EnemyFaction = save.EnemyFaction;
        Enemy = save.Aggressive ? EnemyBehaviour.Aggressive : EnemyBehaviour.Defensive;
        Difficulty = save.Difficulty;
        StartingOil = save.StartingOil;
        TimeOfDay = Rts.Presentation.Atmosphere.ParseTime(save.TimeOfDay);
        Weather = Rts.Presentation.Atmosphere.ParseWeather(save.Weather);
    }

    /// <summary>Watch a recorded battle: same settings as when it was played, player orders from the recording.</summary>
    public static void StartReplay(Rts.Sim.SaveGame replay, int fromTick = 0)
    {
        StartSave(replay);
        Load = null;
        Replay = replay;
        ReplayStartTick = fromTick;
        if (fromTick == 0) ReplaySpeed = 1f;
    }

    public static Rts.Sim.SaveGame NewSave(string name)
    {
        return new Rts.Sim.SaveGame
        {
            Name = name,
            SavedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            Map = MapFile,
            PlayerFaction = PlayerFaction,
            EnemyFaction = EnemyFaction,
            Aggressive = Enemy == EnemyBehaviour.Aggressive,
            Difficulty = Difficulty,
            StartingOil = StartingOil,
            Mission = Mission?.Id,
            TimeOfDay = TimeOfDay.ToString(),
            Weather = Weather.ToString(),
        };
    }
}
