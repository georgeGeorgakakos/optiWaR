using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.UI;

namespace Rts.Presentation;

/// <summary>
/// The battle announcer: short voice lines over a field radio ("Our base is under attack").
/// Lines are pre-recorded files in assets/audio/voice/en and assets/audio/voice/el (Greek), chosen by
/// the menu language. One line plays at a time; each has a priority and a cooldown so a long fight
/// doesn't turn into a stream of chatter. Missing files are skipped quietly.
/// </summary>
public static class Announcer
{
    private const string Folder = "res://assets/audio/voice";

    /// <summary>Every line: key (file name), English and Greek subtitle, priority (higher interrupts the queue), cooldown in seconds.</summary>
    public static readonly Dictionary<string, (string en, string el, int priority, float cooldown)> Lines = new()
    {
        ["battle_control_online"] = ("Battle control online.", "Έλεγχος μάχης σε λειτουργία.", 3, 0f),
        ["base_under_attack"] = ("Our base is under attack!", "Η βάση μας δέχεται επίθεση!", 5, 25f),
        ["units_under_attack"] = ("Our forces are under attack.", "Οι δυνάμεις μας δέχονται επίθεση.", 3, 30f),
        ["harvester_under_attack"] = ("Harvester under attack.", "Το βυτιοφόρο δέχεται επίθεση.", 4, 30f),
        ["construction_complete"] = ("Construction complete.", "Η κατασκευή ολοκληρώθηκε.", 2, 1.5f),
        ["unit_ready"] = ("Unit ready.", "Η μονάδα είναι έτοιμη.", 1, 4f),
        ["structure_lost"] = ("Structure lost.", "Χάσαμε ένα κτίριο.", 4, 6f),
        ["unit_lost"] = ("Unit lost.", "Χάσαμε μια μονάδα.", 1, 12f),
        ["enemy_structure_destroyed"] = ("Enemy structure destroyed.", "Εχθρικό κτίριο καταστράφηκε.", 2, 8f),
        ["unit_promoted"] = ("Unit promoted.", "Η μονάδα προήχθη.", 2, 6f),
        ["heroic_unit"] = ("A unit has achieved heroic status!", "Μια μονάδα έγινε ηρωική!", 3, 6f),
        ["low_power"] = ("Low power.", "Χαμηλή ενέργεια.", 3, 30f),
        ["insufficient_funds"] = ("Insufficient funds.", "Ανεπαρκή κεφάλαια.", 2, 6f),
        ["mission_accomplished"] = ("Mission accomplished.", "Η αποστολή ολοκληρώθηκε.", 9, 0f),
        ["mission_failed"] = ("Mission failed.", "Η αποστολή απέτυχε.", 9, 0f),
        ["replay_started"] = ("Replay started.", "Έναρξη επανάληψης.", 3, 0f),
        ["air_raid"] = ("Enemy aircraft approaching!", "Εχθρικά αεροσκάφη πλησιάζουν!", 5, 40f),
        ["submarine_detected"] = ("Enemy submarine detected.", "Εντοπίστηκε εχθρικό υποβρύχιο.", 4, 30f),
    };

    private static AudioStreamPlayer _player;
    private static readonly Dictionary<string, AudioStream> Cache = new();
    private static readonly Dictionary<string, double> LastSaid = new();
    private static readonly List<(string key, double at)> Queue = new();
    private static string _current;
    private static int _currentPriority;

    /// <summary>Subtitle of a line in the current language.</summary>
    public static string Text(string key) =>
        Lines.TryGetValue(key, out var l) ? (Settings.Language == "el" ? l.el : l.en) : key;

    /// <summary>Asks for a line; it plays now, after the current line, or not at all (cooldown, or too old by then).</summary>
    public static void Say(string key)
    {
        if (!Settings.Announcer || !Lines.TryGetValue(key, out var line)) return;
        double now = Time.GetTicksMsec() / 1000.0;
        if (LastSaid.TryGetValue(key, out var last) && now - last < line.cooldown) return;
        LastSaid[key] = now;
        EnsurePlayer();
        if (_player == null) return;
        if (_player.Playing && line.priority > _currentPriority + 2)
        {
            // Urgent news cuts in.
            _player.Stop();
        }
        if (_player.Playing)
        {
            Queue.RemoveAll(q => q.key == key);
            Queue.Add((key, now));
            Queue.Sort((a, b) => Lines[b.key].priority.CompareTo(Lines[a.key].priority));
            if (Queue.Count > 3) Queue.RemoveAt(Queue.Count - 1);
            return;
        }
        Play(key);
    }

    private static void EnsurePlayer()
    {
        if (_player != null && GodotObject.IsInstanceValid(_player) && _player.IsInsideTree()) return;
        var host = Sound.Host;
        if (host == null || !GodotObject.IsInstanceValid(host) || !host.IsInsideTree()) { _player = null; return; }
        _player = new AudioStreamPlayer { Name = "Announcer", Bus = "Voice" };
        _player.Finished += Next;
        host.AddChild(_player);
    }

    private static void Next()
    {
        double now = Time.GetTicksMsec() / 1000.0;
        while (Queue.Count > 0)
        {
            var (key, at) = Queue[0];
            Queue.RemoveAt(0);
            // News older than four seconds is no longer news.
            if (now - at > 4.0 && Lines[key].priority < 9) continue;
            Play(key);
            return;
        }
        _current = null;
    }

    private static void Play(string key)
    {
        var stream = Load(key);
        if (stream == null) { Next(); return; }
        _current = key;
        _currentPriority = Lines[key].priority;
        _player.Stream = stream;
        _player.Play();
    }

    private static AudioStream Load(string key)
    {
        string lang = Settings.Language == "el" ? "el" : "en";
        string id = lang + "/" + key;
        if (Cache.TryGetValue(id, out var s)) return s;
        foreach (var l in new[] { lang, "en" })
        foreach (var ext in new[] { ".ogg", ".wav", ".mp3" })
        {
            string path = $"{Folder}/{l}/{key}{ext}";
            if (!ResourceLoader.Exists(path)) continue;
            s = ResourceLoader.Load<AudioStream>(path);
            Cache[id] = s;
            return s;
        }
        Cache[id] = null;
        return null;
    }

    /// <summary>Silence (leaving a battle).</summary>
    public static void Reset()
    {
        Queue.Clear();
        LastSaid.Clear();
        if (_player != null && GodotObject.IsInstanceValid(_player)) _player.Stop();
        _current = null;
    }
}

/// <summary>
/// Recent "something happened here" spots for the player: attacks, losses, promotions.
/// The minimap shows them as expanding rings; Space jumps the camera to the latest one.
/// </summary>
public sealed class BattleAlerts
{
    public readonly List<(Vec2 pos, double time, Color colour)> Recent = new();
    private int _cycle;

    public void Add(Vec2 pos, Color colour)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        // Merge with a recent alert nearby instead of stacking rings.
        for (int i = 0; i < Recent.Count; i++)
            if (Vec2.Distance(Recent[i].pos, pos) < 6f && now - Recent[i].time < 6.0)
            {
                Recent[i] = (pos, now, colour);
                return;
            }
        Recent.Add((pos, now, colour));
        if (Recent.Count > 8) Recent.RemoveAt(0);
        _cycle = 0;
    }

    /// <summary>The latest alert within the last 15 seconds; pressing again cycles back through older ones.</summary>
    public Vec2? Jump()
    {
        double now = Time.GetTicksMsec() / 1000.0;
        Recent.RemoveAll(a => now - a.time > 15.0);
        if (Recent.Count == 0) return null;
        var a = Recent[Recent.Count - 1 - (_cycle % Recent.Count)];
        _cycle++;
        return a.pos;
    }

    public static readonly Color Danger = new(1f, 0.25f, 0.2f);
    public static readonly Color Good = new(1f, 0.82f, 0.32f);
}
