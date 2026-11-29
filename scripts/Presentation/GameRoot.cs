using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.UI;

namespace Rts.Presentation;

/// <summary>
/// Owns the simulation, steps it at a fixed rate and keeps the visuals in sync
/// (interpolating between ticks so motion is smooth at any frame rate).
///
/// Modes:
///   Skirmish — you (team 1) against the computer (team 2)
///   Shell    — an endless computer-vs-computer battle behind the main menu
///   Replay   — a Skirmish whose player orders come from a recording (GameSession.Replay)
///
/// Dev command-line options for the battle scene (after "--"):
///   --autotest              both sides AI, one tick per frame, report and exit 0/1
///   --fast-forward=SECONDS  simulate this much game time before showing anything
///   --screenshot=PATH       save a screenshot (with --shot-frame=N, default 30) and quit
///   --pause                 open the pause menu before the screenshot
///   --select=KIND           select something before the screenshot: army | factory | hq
///   --tab=Structure|Infantry|Vehicle|Aircraft|Ship   open a command bar tab
///   --focus=X,Y             point the camera at a map position
///   --ghost=DEF_ID          show the placement preview for a building
/// </summary>
public partial class GameRoot : Node3D
{
    public const int PlayerTeam = 1;
    public const int EnemyTeam = 2;
    public const string RulesFile = "res://data/rules.json";

    public GameMode Mode { get; set; } = GameMode.Skirmish;
    public World World { get; private set; }
    public TerrainView Terrain { get; private set; }
    public RtsCamera CameraRig { get; private set; }
    public SelectionController Selection { get; private set; }
    public Hud Hud { get; private set; }
    public CommandBar Bar { get; private set; }
    public IReadOnlyDictionary<int, EntityView> Views => _views;
    /// <summary>Attacks, losses and promotions for the minimap and the Space key.</summary>
    public BattleAlerts Alerts { get; } = new();
    /// <summary>Watching a recorded battle: orders are disabled, the recording drives the player's side.</summary>
    public bool IsReplay => _replay != null;
    public SaveGame ReplayData => _replay;
    /// <summary>Replay playback speed (0 = paused).</summary>
    public float ReplaySpeed { get; set; } = 1f;
    public bool ReplayFinished { get; private set; }

    private readonly Dictionary<int, EntityView> _views = new();
    private readonly List<BaseAi> _ais = new();
    private GameData _data;
    private MapDef _map;
    private Node3D _entityLayer;
    private Node3D _effectLayer;
    private PauseMenu _pause;
    private EndScreen _end;
    private IconStudio _icons;
    private double _accumulator;
    private int _endTick = -1;
    private bool _fastForwarding;
    private SaveGame _replay;
    private Dictionary<int, List<Command>> _replayCommands;
    private ReplayBar _replayBar;
    private bool _wasLowPower;

    // Dev / scripted runs
    private bool _autotest;
    private string _screenshotPath;
    private int _shotFrame = 30;
    private int _frame;
    private float _fastForwardSeconds;
    private bool _pauseForShot;
    private string _selectForShot;
    private string _tabForShot;
    private Vector2? _focusForShot;
    /// <summary>Dev: camera distance, yaw (degrees) and pitch (degrees, -1 = default).</summary>
    private Vector3? _viewForShot;
    private string _ghostForShot;
    private string _saveSlotForShot;
    private string _recordReplayTo;
    private Vec2? _alertForShot;
    private float _damageForShot = -1f;
    private int _promoteForShot;
    private string _destroyForShot;
    private int _destroyLead = 12;
    private int _destroyAtFrame = -1, _destroyId;
    private string _exportIconsDir;
    private Director _director;
    private bool _cinematic;
    private Stage _stage;
    private bool _townFight;
    private IconStudio _enemyIcons;

    public override void _Ready()
    {
        Settings.EnsureLoaded();
        if (Mode == GameMode.Skirmish) ParseArgs();

        _data = GameData.FromJson(FileAccess.GetFileAsString(RulesFile));
        _map = MapDef.FromJson(FileAccess.GetFileAsString(GameSession.MapFile));
        Effects.SetWind(_map.Seed);

        var players = Mode == GameMode.Shell
            ? new[] { (1, "helios"), (2, "ferrum") }
            : new[] { (PlayerTeam, GameSession.PlayerFaction), (EnemyTeam, GameSession.EnemyFaction) };
        World = new World(_data, _map, players);
        World.SetupStart();
        if (Mode == GameMode.Skirmish)
        {
            World.SetStartingOil(GameSession.StartingOil);
            World.Player(EnemyTeam).IncomeMultiplier = BaseAi.IncomeFor(GameSession.Difficulty);
            World.RecordTeam = PlayerTeam;
            if (GameSession.Replay is { } rec && !_autotest)
            {
                _replay = rec;
                _replayCommands = rec.ByTick();
                World.RecordTeam = -1;
                World.LockedTeam = PlayerTeam;
                ReplaySpeed = GameSession.ReplaySpeed;
            }
        }
        Announcer.Reset();
        Sound.Ensure(this);
        Sound.WorldEnabled = Mode == GameMode.Skirmish;
        Sound.PlayMusic();

        BuildEnvironment();
        ApplyQuality();
        if (Mode == GameMode.Skirmish) Atmosphere.AddTownLights(this, World.Terrain);
        Settings.QualityChanged += ApplyQuality;
        Terrain = TerrainView.Create(World.Terrain, _map);
        AddChild(Terrain);
        AddChild(new BirdFlocks { Name = "Birds", MapWidth = _map.Width, MapHeight = _map.Height });
        AddChild(Wildlife.Create(Terrain, World.Terrain, _map.Seed));
        // Painted battle marks (tracks, scorch, flattened grass), grass fields and cloud shadows.
        var marks = GroundMarks.Create(World);
        AddChild(marks);
        Terrain.AddChild(GrassField.Build(World.Terrain, Terrain, marks.Texture));
        Terrain.SetGroundEffects(marks.Texture, CloudShadowStrength());
        AddChild(Battlefield.Create(Terrain));
        if (Mode == GameMode.Skirmish) MapDamage.Apply(World, Terrain, Battlefield.Instance);
        _entityLayer = new Node3D { Name = "Entities" };
        _effectLayer = new Node3D { Name = "Effects" };
        AddChild(_entityLayer);
        AddChild(_effectLayer);

        CameraRig = new RtsCamera { Name = "CameraRig" };
        AddChild(CameraRig);
        if (Mode == GameMode.Skirmish) Atmosphere.AttachWeather(CameraRig, _sun, this);

        if (Mode == GameMode.Shell || _autotest)
        {
            _ais.Add(new BaseAi(1));
            _ais.Add(new BaseAi(2));
        }
        else
        {
            _ais.Add(new BaseAi(EnemyTeam, GameSession.Enemy == EnemyBehaviour.Aggressive, GameSession.Difficulty));
        }
        if (Mode == GameMode.Skirmish && GameSession.Load is { } save && !IsReplay) Replay(save);
        if (IsReplay && GameSession.ReplayStartTick > 0) FastForward(GameSession.ReplayStartTick / (float)World.TicksPerSecond);

        if (Mode == GameMode.Shell) _fastForwardSeconds = 150f; // show a base already under construction
        if (_townFight) StageTownFight();
        if (_fastForwardSeconds > 0) FastForward(_fastForwardSeconds);
        if (_saveSlotForShot != null) SaveTo(_saveSlotForShot, $"Test save · {FormatTime(World.Tick)}");
        if (_recordReplayTo != null)
        {
            // Dev: keep what was just simulated as a replay file (used for README screenshots).
            var rec = GameSession.NewSave(_map.Name);
            rec.Record(World);
            rec.MapName = _map.Name;
            rec.Result = World.Winner == null ? "Victory" : World.Winner.Team == PlayerTeam ? "Victory" : "Defeat";
            using var rf = FileAccess.Open(_recordReplayTo, FileAccess.ModeFlags.Write);
            rf?.StoreString(rec.ToJson());
            GD.Print($"[GameRoot] Replay written to {_recordReplayTo}: {rec.Commands.Count} commands, {FormatTime(rec.Tick)}");
        }
        SyncViews(animate: false);

        if (Mode == GameMode.Shell)
        {
            CameraRig.StartOrbit(new Vector3(_map.Width * 0.5f, 0, _map.Height * 0.48f), 95f, 0.03f);
            return;
        }

        var b = _map.Bases.First(x => x.Team == PlayerTeam);
        CameraRig.Setup(Vector2.Zero, new Vector2(_map.Width, _map.Height), new Vector3(b.X + 8, 0, b.Y + 6));
        if (_focusForShot is { } f) CameraRig.Focus(new Vector3(f.X, 0, f.Y));
        if (_viewForShot is { } view)
        {
            if (view.Z > 0) CameraRig.PitchDegrees = view.Z;
            CameraRig.SetView(view.X, Mathf.DegToRad(view.Y));
        }

        Selection = new SelectionController { Name = "Selection" };
        Selection.Init(this);
        AddChild(Selection);

        var hudLayer = new CanvasLayer { Name = "HUD", Layer = 2 };
        AddChild(hudLayer);
        Hud = new Hud { Name = "Overlay" };
        Hud.Init(this);
        hudLayer.AddChild(Hud);

        _icons = new IconStudio { Name = "IconStudio" };
        AddChild(_icons);
        var me = World.Player(PlayerTeam);
        _icons.Init(_data, me.Faction.Id, me.Faction.Style, Materials.TeamColor(PlayerTeam));
        if (_exportIconsDir != null)
        {
            var foe = World.Player(EnemyTeam);
            _enemyIcons = new IconStudio { Name = "EnemyIconStudio" };
            AddChild(_enemyIcons);
            _enemyIcons.Init(_data, foe.Faction.Id, foe.Faction.Style, Materials.TeamColor(EnemyTeam));
        }
        Bar = new CommandBar { Name = "CommandBar" };
        hudLayer.AddChild(Bar);
        Bar.Init(this, _icons);

        if (IsReplay)
        {
            _replayBar = new ReplayBar { Name = "ReplayBar" };
            _replayBar.Init(this);
            hudLayer.AddChild(_replayBar);
        }

        _pause = new PauseMenu { Name = "PauseMenu" };
        _pause.Init(this);
        AddChild(_pause);
        _end = new EndScreen { Name = "EndScreen" };
        AddChild(_end);

        if (_cinematic) Bar.Visible = false; // dev: clean frames for trailers (health bars and chevrons stay)
        if (_screenshotPath != null) PrepareShot();
        else if (!_autotest) SceneFader.FadeIn(this);
        LoadingScreen.BattleReady();
        if (IsReplay)
        {
            Notify($"{Lang.T("REPLAY")}: {_replay.MapName ?? _map.Name} · {me.Faction.Name} vs {World.Player(EnemyTeam).Faction.Name}");
            if (GameSession.ReplayStartTick == 0) Announcer.Say("replay_started");
        }
        else
        {
            Notify($"{me.Faction.Name} reporting. Build your base, Commander.");
            if (!_autotest && _screenshotPath == null) Announcer.Say("battle_control_online");
        }
        GD.Print($"[GameRoot] {me.Faction.Name} vs {World.Player(EnemyTeam).Faction.Name} on '{_map.Name}', enemy {GameSession.Enemy}.");
    }

    public void Notify(string text, bool warning = false) => Hud?.Notify(text, warning);

    // ------------------------------------------------------------------ loop

    /// <summary>F11 or Alt+Enter toggles fullscreen anywhere: menus, battles and replays.</summary>
    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } key
            && (key.Keycode == Key.F11 || (key.Keycode is Key.Enter or Key.KpEnter && key.AltPressed)))
        {
            Settings.ToggleFullscreen();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        _frame++;
        if (Mode == GameMode.Skirmish && !IsReplay && _frame % 30 == 0) CheckAirRaid();
        if (_frame == _destroyAtFrame) World.DebugKill(_destroyId);
        if (_exportIconsDir != null && _frame == 12) ExportIcons();
        _director?.Update(this, (float)delta);
        _stage?.Update(this, (float)delta);
        if (_autotest)
        {
            for (int i = 0; i < 4; i++) StepSimulation(); // run fast: 4 ticks per frame
            _accumulator = 0;
            RunAutotest();
        }
        else
        {
            // Game speed only changes the battle pace in a player's skirmish, not the menu backdrop.
            double pace = IsReplay ? ReplaySpeed : Mode == GameMode.Skirmish ? Settings.GameSpeed : 1.0;
            if (IsReplay && ReplayFinished) pace = 0;
            _accumulator = Mathf.Min(_accumulator + delta * pace, 0.25 * Mathf.Max(pace, 1.0)); // avoid a spiral of death after a hitch
            while (_accumulator >= World.Dt)
            {
                StepSimulation();
                _accumulator -= World.Dt;
                if (IsReplay && ReplayFinished) { _accumulator = 0; break; }
            }
        }

        UpdateCampaignAndAutosave(delta);
        float alpha = (float)(_accumulator / World.Dt);
        foreach (var (id, view) in _views)
        {
            var e = World.Get(id);
            if (e != null) view.Sync(e, alpha, (float)delta);
        }
        Terrain.UpdateResources();
        CheckBattleEnd();
    }

    private void StepSimulation()
    {
        if (IsReplay && (World.Tick >= _replay.Tick || World.Winner != null))
        {
            ReplayFinished = true;
            return;
        }
        FeedReplay();
        foreach (var ai in _ais) ai.Update(World);
        World.Step();
        if (!_fastForwarding) HandleEvents();
        SyncViews(animate: !_fastForwarding);
    }

    /// <summary>Replays: the recorded player orders for this tick.</summary>
    private void FeedReplay()
    {
        if (_replayCommands != null && _replayCommands.TryGetValue(World.Tick, out var cmds))
            foreach (var c in cmds) World.IssueRecorded(c);
    }

    /// <summary>Replays: jump ahead (simulating quickly) or back (restarting the recording from the start).</summary>
    public void SeekReplay(int tick)
    {
        if (!IsReplay) return;
        tick = Mathf.Clamp(tick, 0, _replay.Tick);
        if (tick < World.Tick)
        {
            GameSession.StartReplay(_replay, tick);
            GameSession.ReplaySpeed = ReplaySpeed;
            LoadingScreen.Go(this, GameSession.BattleScene);
            return;
        }
        _fastForwarding = true;
        while (World.Tick < tick && World.Winner == null)
        {
            FeedReplay();
            foreach (var ai in _ais) ai.Update(World);
            World.Step();
        }
        _fastForwarding = false;
        SyncViews(animate: false);
        ReplayFinished = World.Tick >= _replay.Tick || World.Winner != null;
    }

    /// <summary>Rebuilds a saved battle by replaying the player's commands from the start.</summary>
    private void Replay(SaveGame save)
    {
        _fastForwarding = true;
        var byTick = save.ByTick();
        while (World.Tick < save.Tick && World.Winner == null)
        {
            if (byTick.TryGetValue(World.Tick, out var cmds)) foreach (var c in cmds) World.Issue(c);
            foreach (var ai in _ais) ai.Update(World);
            World.Step();
        }
        _fastForwarding = false;
        _lastAutosaveTick = World.Tick;
        GD.Print($"[GameRoot] Loaded '{save.Name}': {save.Commands.Count} commands, {save.Tick / World.TicksPerSecond / 60}m{save.Tick / World.TicksPerSecond % 60:00}s");
    }

    private int _lastAutosaveTick;
    private bool _missionWon;
    private double _playSeconds;

    /// <summary>Saves the current battle to a slot (the autosave runs every two minutes).</summary>
    public void SaveTo(string slot, string name)
    {
        if (Mode != GameMode.Skirmish || World.Winner != null) return;
        var save = GameSession.NewSave(name);
        save.Record(World);
        SaveStore.Write(slot, save);
    }

    private void UpdateCampaignAndAutosave(double delta)
    {
        if (Mode != GameMode.Skirmish || _autotest || World.Winner != null) return;
        var me = World.Player(PlayerTeam);
        if (me.LowPower && !_wasLowPower) Announcer.Say("low_power");
        _wasLowPower = me.LowPower;
        if (IsReplay)
        {
            if (GameSession.Mission is { } rm && !_missionWon && rm.IsComplete(World, PlayerTeam, EnemyTeam)) { _missionWon = true; _endTick = World.Tick; }
            return;
        }
        _playSeconds += delta;
        if (World.Tick - _lastAutosaveTick >= 120 * World.TicksPerSecond)
        {
            _lastAutosaveTick = World.Tick;
            string label = GameSession.Mission != null ? $"{Lang.T("MISSION")} {GameSession.Mission.Number}: {GameSession.Mission.LocalTitle}" : _map.Name;
            SaveTo(SaveStore.Autosave, label);
        }
        if (GameSession.Mission is { } m && !_missionWon && m.IsComplete(World, PlayerTeam, EnemyTeam))
        {
            _missionWon = true;
            _endTick = World.Tick;
            Notify($"{Lang.T("OBJECTIVE")}: {m.LocalObjective}  ✓");
        }
    }

    public string ObjectiveLine => GameSession.Mission?.Progress(World, PlayerTeam);

    private void FastForward(float seconds)
    {
        _fastForwarding = true;
        int ticks = (int)(seconds * World.TicksPerSecond);
        for (int i = 0; i < ticks && World.Winner == null; i++)
        {
            if (IsReplay && World.Tick >= _replay.Tick) break;
            FeedReplay();
            foreach (var ai in _ais) ai.Update(World);
            World.Step();
        }
        _fastForwarding = false;
    }

    /// <summary>Creates views for new entities and removes views of ones that are gone.</summary>
    private void SyncViews(bool animate)
    {
        foreach (var e in World.Entities)
        {
            if (!e.Alive || _views.ContainsKey(e.Id)) continue;
            if (e.IsBuilding && animate) Battlefield.Instance?.ClearRubble(e.CellX, e.CellY, e.Def.FootW, e.Def.FootH);
            var v = EntityView.Create(e, World, Terrain, animate);
            _views[e.Id] = v;
            _entityLayer.AddChild(v);
            if (_rollOuts.Remove(e.Id, out int factory) && _views.TryGetValue(factory, out var fv)) v.RollOutFrom(fv.Position);
        }
        if (_views.Count == World.Entities.Count) return;
        foreach (var id in _views.Keys.Where(id => World.Get(id) == null).ToList())
        {
            _views[id].QueueFree();
            _views.Remove(id);
        }
    }

    /// <summary>New units waiting for their view, and the factory they drive out of.</summary>
    private readonly System.Collections.Generic.Dictionary<int, int> _rollOuts = new();

    private void HandleEvents()
    {
        bool player = Mode == GameMode.Skirmish;
        foreach (var e in World.Events)
        {
            bool mine = e.Team == PlayerTeam;
            if (e.Type == SimEventType.UnitReady) _rollOuts[e.EntityId] = e.OtherId;
            switch (e.Type)
            {
                case SimEventType.Shot:
                    ShowShot(e);
                    _director?.Note(e.To, 1f);
                    break;
                case SimEventType.Death:
                    _director?.Note(e.From, 4f);
                    if (_views.TryGetValue(e.EntityId, out var dead))
                    {
                        ShowDeath(dead);
                        if (!player) break;
                        bool byMe = World.Get(e.OtherId)?.Team == PlayerTeam || (_views.TryGetValue(e.OtherId, out var killer) && killer.Team == PlayerTeam);
                        if (mine && dead.IsBuilding)
                        {
                            Notify($"{dead.Def.Name} destroyed!", warning: true);
                            Announcer.Say("structure_lost");
                            Alerts.Add(e.From, BattleAlerts.Danger);
                        }
                        else if (mine && dead.Def.WeaponDef != null && !IsOnScreen(e.From))
                        {
                            Announcer.Say("unit_lost");
                            Alerts.Add(e.From, BattleAlerts.Danger);
                        }
                        else if (!mine && dead.IsBuilding && byMe) Announcer.Say("enemy_structure_destroyed");
                    }
                    break;
                case SimEventType.Attacked when mine && player:
                {
                    var hit = World.Get(e.EntityId);
                    if (hit == null) break;
                    bool onScreen = IsOnScreen(e.From);
                    if (hit.IsBuilding)
                    {
                        Alerts.Add(e.From, BattleAlerts.Danger);
                        if (!onScreen) { Announcer.Say("base_under_attack"); Notify(Announcer.Text("base_under_attack") + "  [Space]", warning: true); }
                    }
                    else if (hit.Def.IsHarvester)
                    {
                        Alerts.Add(e.From, BattleAlerts.Danger);
                        if (!onScreen) Announcer.Say("harvester_under_attack");
                    }
                    else if (!onScreen)
                    {
                        Alerts.Add(e.From, BattleAlerts.Danger);
                        Announcer.Say("units_under_attack");
                    }
                    break;
                }
                case SimEventType.Promoted:
                    if (_views.TryGetValue(e.EntityId, out var vet))
                    {
                        AddEffect(RankBadge.PromotionEffect(vet.GlobalPosition + Vector3.Up * 0.1f, Mathf.Max(0.6f, vet.Def.Radius)));
                        if (mine && player)
                        {
                            int rank = e.Text.ToInt();
                            Sound.Ui2D("structure_ready", -10f);
                            Notify($"{vet.Def.Name}: {World.Data.Veterancy.Name(rank)}");
                            Announcer.Say(rank >= VeterancyDef.MaxRank ? "heroic_unit" : "unit_promoted");
                            Alerts.Add(e.From, BattleAlerts.Good);
                        }
                    }
                    break;
                case SimEventType.StructureReady when mine:
                    Sound.Ui2D("structure_ready", -4f);
                    Notify("Construction complete — place it from the Structures tab");
                    Announcer.Say("construction_complete");
                    break;
                case SimEventType.UnitReady when mine:
                    Sound.Ui2D("unit_ready", -8f);
                    Notify($"{World.Data.Entity(e.Text).Name} ready");
                    Announcer.Say("unit_ready");
                    break;
                case SimEventType.InsufficientFunds when mine:
                    Sound.Ui2D("alert", -6f);
                    Notify("Insufficient oil", warning: true);
                    Announcer.Say("insufficient_funds");
                    break;
            }
        }
    }

    /// <summary>Explosion, wreck or collapse, scorch mark and camera shake for something destroyed.</summary>
    private void ShowDeath(EntityView dead)
    {
        float size = dead.IsBuilding ? 2.2f : dead.Def.Category == "Infantry" ? 0.5f : dead.Def.DomainKind == Domain.Sea ? 1.6f : 1.1f;
        var style = World.Player(dead.Team).Faction.Style;
        if (dead.IsBuilding)
        {
            float footprint = Mathf.Max(dead.Def.FootW, dead.Def.FootH);
            AddEffect(Effects.BuildingExplosion(dead.CentrePosition + Vector3.Up * 0.5f, 1.2f + footprint * 0.22f));
            // The oil well under a destroyed derrick keeps burning for a while.
            if (dead.Def.Placement == "OilWell") AddEffect(Effects.OilFire(dead.Position, 50f));
            GroundMarks.Instance?.Scorch(dead.CentrePosition, 1.2f + footprint * 0.35f, 0.9f);
            TerrainView.Instance?.KnockTrees(dead.Position, footprint * 0.7f + 1.5f);
            Wildlife.Startle(dead.Position, 30f);
            Sound.At("bomb", dead.CentrePosition, 2f, 90);
            if (Battlefield.Instance is { } field) field.AddCollapse(dead, style, Materials.TeamColor(dead.Team), this);
            Shake(dead.Position, 0.5f + footprint * 0.04f);
            return;
        }
        AddEffect(Effects.Explosion(dead.CentrePosition, size));
        if (dead.Def.Category != "Infantry") TerrainView.Instance?.KnockTrees(dead.Position, 1.3f);
        if (dead.Def.DomainKind == Domain.Land && dead.Def.Category != "Infantry") GroundMarks.Instance?.Scorch(dead.Position, 1.3f, 0.8f);
        Sound.At(dead.Def.Category == "Infantry" ? "mg" : "explosion", dead.CentrePosition, 0f, 90);
        if (dead.Def.DomainKind == Domain.Land && dead.Def.Category != "Infantry" && Battlefield.Instance is { } f)
        {
            f.AddScorch(dead.Position, dead.Def.Radius * 2.2f);
            f.AddWreck(dead, style);
        }
        if (dead.Def.Category != "Infantry") Shake(dead.Position, dead.Def.DomainKind == Domain.Sea ? 0.3f : 0.18f);
    }

    /// <summary>Camera shake that fades with distance from where the camera is looking.</summary>
    public void Shake(Vector3 at, float strength)
    {
        if (CameraRig == null || Mode != GameMode.Skirmish) return;
        float reach = 25f + CameraRig.Distance * 0.6f;
        float d = new Vector2(at.X - CameraRig.FocusPoint.X, at.Z - CameraRig.FocusPoint.Z).Length();
        float k = Mathf.Clamp(1f - d / reach, 0f, 1f);
        if (k > 0f) CameraRig.AddShake(strength * k);
    }

    /// <summary>True when a map position is roughly in the part of the screen the player is looking at.</summary>
    public bool IsOnScreen(Vec2 p)
    {
        if (CameraRig?.Camera == null) return true;
        var world = SimConvert.ToWorld(p, Terrain.GroundAt(p));
        var cam = CameraRig.Camera;
        if (cam.IsPositionBehind(world)) return false;
        var sp = cam.UnprojectPosition(world);
        var size = GetViewport().GetVisibleRect().Size;
        return sp.X > 0 && sp.Y > 0 && sp.X < size.X && sp.Y < size.Y - CommandBar.BarHeight;
    }

    /// <summary>Space: jump to the latest alert (press again for older ones). Returns false if there is none.</summary>
    public bool JumpToAlert()
    {
        if (Alerts.Jump() is not { } p) return false;
        CameraRig.Focus(SimConvert.ToWorld(p));
        return true;
    }

    private void ShowShot(SimEvent e)
    {
        if (!_views.TryGetValue(e.EntityId, out var shooter)) return;
        shooter.OnFired(e.Text);
        // An enemy submarine gives itself away when it fires.
        if (shooter.Def.Submarine && shooter.Team != PlayerTeam && Mode == GameMode.Skirmish && !_fastForwarding)
        {
            Announcer.Say("submarine_detected");
            Alerts.Add(e.From, BattleAlerts.Danger);
        }
        Wildlife.Startle(shooter.Position, e.Text == "bullet" ? 9f : 16f);
        Vector3 from = shooter.MuzzlePosition;
        Vector3 to = _views.TryGetValue(e.OtherId, out var victim) ? victim.CentrePosition : SimConvert.ToWorld(e.To, 0.5f);
        // Shells and bullets glancing off the front of heavy armour.
        if (victim != null && e.Text is "shell" or "bullet" && victim.Def.Armor == "Heavy" && !victim.IsBuilding && Settings.Quality >= 1)
        {
            var toShooter = new Vector3(from.X - to.X, 0, from.Z - to.Z).Normalized();
            var facing = new Vector3(Mathf.Cos(victim.Rotation.Y), 0, -Mathf.Sin(victim.Rotation.Y));
            if (facing.Dot(toShooter) > 0.6f && GD.Randf() < (e.Text == "bullet" ? 0.5f : 0.3f))
            {
                AddEffect(Effects.Ricochet(to + toShooter * victim.Def.Radius * 0.8f, toShooter));
                Sound.At("ricochet", to, -6f, 90);
            }
        }
        AddEffect(FadingEffect.Burst(from, new Color(1f, 0.85f, 0.4f), 0.08f, 0.35f, 0.08f));
        if (Settings.Quality >= 1 && e.Text is "bullet" or "shell" or "flak")
            AddEffect(Effects.MuzzleFlash(from, (to - from).Normalized(), e.Text == "shell" ? 1.4f : 0.6f));
        if (e.Text == "shell" && Settings.Quality >= 2)
        {
            // Cannon muzzle flash: a moment of light plus a puff of smoke at the barrel.
            var flash = new SelfDestruct { Life = 1.2f, Position = from };
            flash.AddChild(Effects.Flash(new Color(1f, 0.75f, 0.4f), 3f, 4f, 0.12f));
            var puff = Effects.Smoke(0.5f, false);
            puff.OneShot = true;
            puff.Amount = 5;
            puff.Lifetime = 1.0f;
            puff.Explosiveness = 1f;
            flash.AddChild(puff);
            AddEffect(flash);
        }
        Sound.At(e.Text switch { "bullet" => "mg", "flak" => "flak", "shell" => "cannon", "bomb" => "rocket", _ => "rocket" }, from,
            e.Text == "shell" ? -2f : -6f, e.Text == "bullet" ? 120UL : 70UL);
        switch (e.Text)
        {
            case "bullet":
                AddEffect(Settings.Quality >= 1 ? new TracerBolt(from, to, new Color(1f, 0.85f, 0.45f), 0.035f, 70f)
                                                : FadingEffect.Tracer(from, to, new Color(1f, 0.95f, 0.6f), 0.04f, 0.07f));
                break;
            case "flak":
                AddEffect(FadingEffect.Tracer(from, to, new Color(1f, 0.8f, 0.4f), 0.05f, 0.08f));
                AddEffect(Effects.FlakBurst(to + new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, GD.Randf() - 0.5f)));
                break;
            case "bomb":
                AddEffect(Projectile.Create(this, "bomb", from, to));
                break;
            default:
                AddEffect(Projectile.Create(this, e.Text, from, to));
                break;
        }
    }

    public void AddEffect(Node3D fx) => _effectLayer.AddChild(fx);

    /// <summary>How dark the drifting cloud shadows are: clear days only, softer at dusk, none at night or overcast.</summary>
    private static float CloudShadowStrength()
    {
        if (Settings.Quality == 0 || Atmosphere.Time == TimeOfDay.Night) return 0f;
        float s = Atmosphere.Weather switch { Weather.Clear => 0.28f, Weather.Snow => 0.12f, Weather.Sandstorm => 0.08f, _ => 0f };
        return Atmosphere.Time == TimeOfDay.Dusk ? s * 0.6f : s;
    }

    private double _lastAirRaid = -1000;

    /// <summary>Early warning: enemy aircraft heading into the base set off the sirens.</summary>
    private void CheckAirRaid()
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (now - _lastAirRaid < 40) return;
        foreach (var a in World.Entities)
        {
            if (!a.Alive || a.Team == PlayerTeam || a.Domain != Domain.Air) continue;
            foreach (var b in World.OwnedBy(PlayerTeam))
            {
                if (!b.IsBuilding || Vec2.DistanceSq(a.Pos, b.Pos) > 26f * 26f) continue;
                _lastAirRaid = now;
                Sound.Ui2D("siren", -8f);
                Announcer.Say("air_raid");
                Alerts.Add(a.Pos, BattleAlerts.Danger);
                return;
            }
        }
    }

    // ------------------------------------------------------------------ end

    private void CheckBattleEnd()
    {
        var winner = World.Winner;
        if (winner != null && _endTick < 0) _endTick = World.Tick;

        if (Mode == GameMode.Shell)
        {
            if ((winner != null && World.Tick - _endTick > 5 * World.TicksPerSecond) || World.Tick > 12 * 60 * World.TicksPerSecond)
                GetTree().ReloadCurrentScene();
            return;
        }
        if ((winner == null && !_missionWon) || _end.Visible || _autotest) return;
        if (IsReplay) return; // the replay bar shows the end of a replay
        if (World.Tick - _endTick < (int)(2.5f * World.TicksPerSecond) && _screenshotPath == null) return;

        bool victory = _missionWon || winner.Team == PlayerTeam;
        Announcer.Say(victory ? "mission_accomplished" : "mission_failed");
        var recording = SaveRecording(victory);
        _pause.Close();
        Selection.EndPlacement();
        Bar.Visible = false;
        Profile.RecordBattle(victory, _playSeconds, GameSession.Mission);
        SaveStore.Delete(SaveStore.Autosave);
        Sound.Ui2D(victory ? "structure_ready" : "alert");
        Mission next = null;
        if (victory && GameSession.Mission is { } m) next = Campaign.Missions.Find(x => x.Number == m.Number + 1);
        _end.Present(victory, World.Player(PlayerTeam), World.Player(EnemyTeam), _endTick,
            onPlayAgain: () => { GameSession.Load = null; LoadingScreen.Go(this, GameSession.BattleScene); },
            onMainMenu: () => SceneFader.FadeTo(this, GameSession.MenuScene),
            onReplay: recording == null ? null : () => { GameSession.StartReplay(recording); LoadingScreen.Go(this, GameSession.BattleScene); },
            onNext: next == null ? null : () => { GameSession.StartMission(next); LoadingScreen.Go(this, GameSession.BattleScene); },
            nextLabel: next == null ? null : $"{Lang.T("MISSION")} {next.Number}: {next.LocalTitle}");
    }

    public bool EndScreenVisible => _end?.Visible ?? false;

    /// <summary>Keeps the finished battle as a replay (newest 25 are kept).</summary>
    private SaveGame SaveRecording(bool victory)
    {
        if (_screenshotPath != null) return null;
        string label = GameSession.Mission != null ? $"{Lang.T("MISSION")} {GameSession.Mission.Number}: {GameSession.Mission.LocalTitle}" : _map.Name;
        var rec = GameSession.NewSave(label);
        rec.Record(World);
        rec.Result = victory ? "Victory" : "Defeat";
        rec.MapName = _map.Name;
        try { ReplayStore.Write(rec); }
        catch (System.Exception ex) { GD.PushWarning($"Replay not saved: {ex.Message}"); }
        return rec;
    }

    public static string FormatTime(int ticks)
    {
        int s = ticks / World.TicksPerSecond;
        return $"{s / 60:00}:{s % 60:00}";
    }

    // ------------------------------------------------------------ environment

    private Godot.Environment _env;
    private DirectionalLight3D _sun;
    private Material _pendingSky;

    /// <summary>
    /// Graphics quality preset: trades effects and render resolution for speed.
    /// Low/Medium render the 3D scene at a lower resolution and upscale it with AMD FSR.
    /// </summary>
    private void ApplyQuality()
    {
        Settings.EnsureLoaded();
        int q = Settings.Quality;
        var vp = GetViewport();

        // Upscaling: Low/Medium render the 3D scene below native resolution and sharpen it.
        int up = Settings.Upscaler != 0 ? Settings.Upscaler : q switch { 0 => 2, 1 => 3, _ => 1 };
        float scale = Settings.RenderScale > 0f ? Settings.RenderScale : q switch { 0 => 0.6f, 1 => 0.77f, _ => 1f };
        vp.Scaling3DMode = up switch
        {
            2 => Viewport.Scaling3DModeEnum.Fsr,
            3 => Viewport.Scaling3DModeEnum.Fsr2,
            _ => Viewport.Scaling3DModeEnum.Bilinear,
        };
        vp.Scaling3DScale = up == 1 ? 1f : Mathf.Clamp(scale, 0.5f, 1f);
        vp.FsrSharpness = 0.3f;

        // Anti-aliasing. FSR 2 does its own temporal anti-aliasing, so it replaces TAA/MSAA.
        int aa = Settings.AntiAliasing != 0 ? Settings.AntiAliasing : q switch { 0 => 2, 1 => 3, 2 => 4, _ => 5 };
        vp.Msaa3D = aa switch { 4 => Viewport.Msaa.Msaa2X, 5 => Viewport.Msaa.Msaa4X, _ => Viewport.Msaa.Disabled };
        vp.ScreenSpaceAA = aa switch { 2 => Viewport.ScreenSpaceAAEnum.Fxaa, 3 => Viewport.ScreenSpaceAAEnum.Smaa, _ => Viewport.ScreenSpaceAAEnum.Disabled };
        vp.UseTaa = aa == 6 && up != 3;
        if (up == 3) vp.Msaa3D = Viewport.Msaa.Disabled;
        vp.UseDebanding = q >= 1;
        // Mesh LOD: models switch to simpler versions sooner on lower settings (they're imported with LODs).
        vp.MeshLodThreshold = q switch { 0 => 4f, 1 => 2f, 2 => 1f, _ => 0.75f };

        if (_env != null)
        {
            _env.SsaoEnabled = q >= 1;
            _env.SsilEnabled = q >= 3;
            _env.GlowEnabled = q >= 1;
            _env.FogEnabled = q >= 1 || Atmosphere.Weather is Weather.Fog or Weather.Sandstorm or Weather.Snow;
            // Reflections on lakes, rivers and rain-wet ground.
            bool ssr = Settings.Reflections == 1 || (Settings.Reflections == 0 && q >= 2);
            _env.SsrEnabled = ssr;
            _env.SsrMaxSteps = q >= 3 ? 64 : 40;
            _env.SsrFadeIn = 0.15f;
            _env.SsrFadeOut = 2f;
            _env.SsrDepthTolerance = 0.3f;
            // Global illumination: sunlight bouncing off sand, snow and walls. Opt-in only (it was
            // overexposing the scene on top of the sky light), and toned down to match the sky.
            bool gi = Settings.GlobalIllumination == 1 && q >= 2;
            _env.SdfgiEnabled = gi && Mode == GameMode.Skirmish;
            if (gi)
            {
                _env.SdfgiCascades = 4;
                _env.SdfgiMinCellSize = 0.4f;
                _env.SdfgiUseOcclusion = true;
                _env.SdfgiEnergy = 0.35f;
                _env.SdfgiBounceFeedback = 0.15f;
            }
            // GI replaces part of the sky's ambient light, so the two don't add up.
            _env.AmbientLightEnergy = _baseAmbient * (_env.SdfgiEnabled ? 0.55f : 1f);
            // Colour grading: a look per map theme, time of day and weather.
            if (Settings.ColourGrading && q >= 1)
            {
                _env.AdjustmentEnabled = true;
                _env.AdjustmentColorCorrection = ColourGrade.For(World?.Terrain.Theme ?? "temperate", Atmosphere.Time, Atmosphere.Weather);
            }
            else _env.AdjustmentColorCorrection = null;
        }
        if (_sun != null)
        {
            _sun.DirectionalShadowMode = q >= 2 ? DirectionalLight3D.ShadowMode.Parallel4Splits : DirectionalLight3D.ShadowMode.Parallel2Splits;
            _sun.DirectionalShadowMaxDistance = q switch { 0 => 90f, 1 => 130f, 2 => 170f, _ => 200f };
            _sun.ShadowBlur = q >= 2 ? 1.2f : 0.8f;
        }
        ApplyLookStyle();
        RenderingServer.DirectionalShadowAtlasSetSize(q switch { 0 => 2048, 3 => 8192, _ => 4096 }, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(q switch
        {
            0 => RenderingServer.ShadowQuality.Hard,
            1 => RenderingServer.ShadowQuality.SoftVeryLow,
            2 => RenderingServer.ShadowQuality.SoftLow,
            _ => RenderingServer.ShadowQuality.SoftMedium,
        });
        RenderingServer.EnvironmentSetSsaoQuality(q >= 3 ? RenderingServer.EnvironmentSsaoQuality.High : RenderingServer.EnvironmentSsaoQuality.Medium, true, 0.5f, 2, 50f, 300f);

        Terrain?.ApplyWaterQuality();
        // HDR output on HDR monitors (Windows, Forward+).
        if (Settings.HdrSupported && DisplayServer.WindowIsHdrOutputRequested() != Settings.Hdr)
            DisplayServer.WindowRequestHdrOutput(Settings.Hdr);
    }

    public override void _ExitTree()
    {
        Settings.QualityChanged -= ApplyQuality;
    }

    private void BuildEnvironment()
    {
        // A photo sky (HDRI) in assets/sky lights the scene and gives real reflections;
        // without one, a procedural sky is used.
        Material skyMat = null;
        string hdri = ImportedModel.Resolve("res://assets/sky/*", new[] { ".hdr", ".exr" });
        if (hdri != null && ResourceLoader.Load<Texture2D>(hdri) is { } pano)
        {
            skyMat = new PanoramaSkyMaterial { Panorama = pano, EnergyMultiplier = 1.0f };
            GD.Print($"sky: {hdri}");
        }
        skyMat ??= new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.30f, 0.46f, 0.68f),
            SkyHorizonColor = new Color(0.70f, 0.74f, 0.75f),
            GroundBottomColor = new Color(0.2f, 0.22f, 0.2f),
            GroundHorizonColor = new Color(0.62f, 0.64f, 0.6f),
            SunAngleMax = 30f,
        };
        bool photoSky = skyMat is PanoramaSkyMaterial;

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat, RadianceSize = Sky.RadianceSizeEnum.Size256 },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = photoSky ? 0.75f : 0.55f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            // AgX keeps bright sunlight and dark shadows natural instead of saturated "cartoon" colour.
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = photoSky ? 1.05f : 1.15f,
            SsaoEnabled = true,
            SsaoRadius = 1.4f,
            SsaoIntensity = 2.4f,
            SsaoPower = 1.6f,
            SsaoDetail = 0.6f,
            SsaoLightAffect = 0.15f,
            SsilEnabled = true,
            SsilRadius = 4f,
            SsilIntensity = 0.7f,
            GlowEnabled = true,
            GlowIntensity = 0.35f,
            GlowBloom = 0.02f,
            GlowHdrThreshold = 1.4f,
            // Haze: thin overall, thicker near the ground, tinted by the sky.
            FogEnabled = true,
            FogLightColor = new Color(0.70f, 0.75f, 0.80f),
            FogDensity = 0.0022f,
            FogAerialPerspective = 0.6f,
            FogSkyAffect = 0.4f,
            FogHeight = 3f,
            FogHeightDensity = 0.012f,
            AdjustmentEnabled = true,
            AdjustmentBrightness = 1.0f,
            AdjustmentSaturation = 1.05f,
            AdjustmentContrast = 1.06f,
        };
        _env = env;
        AddChild(new WorldEnvironment { Name = "Environment", Environment = env });
        _pendingSky = skyMat;
        AddChild(_sun = new DirectionalLight3D
        {
            Name = "Sun",
            // Lower afternoon sun: longer shadows show the shape of the ground and buildings.
            RotationDegrees = new Vector3(-38f, -42f, 0f),
            LightEnergy = photoSky ? 1.9f : 1.6f,
            LightColor = new Color(1f, 0.93f, 0.82f),
            LightAngularDistance = 0.6f,
            ShadowEnabled = true,
            ShadowBlur = 1.2f,
            DirectionalShadowMaxDistance = 170f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
        });
        // Time of day and weather (the menu backdrop is always a clear day).
        Atmosphere.Apply(env, _sun, _pendingSky,
            Mode == GameMode.Skirmish ? GameSession.TimeOfDay : TimeOfDay.Day,
            Mode == GameMode.Skirmish ? GameSession.Weather : Weather.Clear);
        _baseAmbient = env.AmbientLightEnergy;
        // Theme haze on clear days: rainforest humidity, savanna heat, volcanic ash.
        var themeLook = ThemeLook.For(World?.Terrain.Theme);
        if (Mode == GameMode.Skirmish && GameSession.Weather == Weather.Clear && themeLook.Haze > 0f)
        {
            env.FogDensity += themeLook.Haze * 0.5f;
            var night = GameSession.TimeOfDay == TimeOfDay.Night;
            env.FogLightColor = env.FogLightColor.Lerp(night ? themeLook.HazeColour * 0.18f : themeLook.HazeColour, 0.6f);
        }
        // Remember the natural look so the picture style can be switched during a battle.
        _look = new LookBase
        {
            Exposure = env.TonemapExposure, Saturation = env.AdjustmentSaturation, Contrast = env.AdjustmentContrast,
            Fog = env.FogDensity, SunEnergy = _sun.LightEnergy, SunColour = _sun.LightColor, Ready = true,
        };
        ApplyLookStyle();
    }

    /// <summary>Ambient light after time of day and weather, before global illumination is accounted for.</summary>
    private struct LookBase
    {
        public float Exposure, Saturation, Contrast, Fog, SunEnergy;
        public Color SunColour;
        public bool Ready;
    }
    private LookBase _look;

    /// <summary>
    /// Picture style on top of the time of day, weather and theme. Classic: Filmic tone mapping
    /// (keeps colours rich where AgX bleaches bright ground), a touch less exposure, warmer sun,
    /// blue-tinted shadows, crisper shadow edges, half the haze and a steeper camera.
    /// </summary>
    private void ApplyLookStyle()
    {
        if (_env == null || _sun == null || !_look.Ready) return;
        bool classic = Settings.VisualStyle == 0;
        bool day = Atmosphere.Time == TimeOfDay.Day;
        _env.TonemapMode = classic ? Godot.Environment.ToneMapper.Filmic : Godot.Environment.ToneMapper.Agx;
        _env.TonemapExposure = _look.Exposure * (classic ? 0.74f : 1f);
        _env.AdjustmentSaturation = _look.Saturation * (classic ? 1.12f : 1f);
        _env.AdjustmentContrast = _look.Contrast * (classic ? 1.07f : 1f);
        _env.FogDensity = _look.Fog * (classic ? 0.5f : 1f);
        _env.FogAerialPerspective = classic ? 0.3f : 0.6f;
        // Shadows pick up the blue of the sky instead of plain grey.
        _env.AmbientLightSkyContribution = classic ? 0.6f : 1f;
        _env.AmbientLightColor = Atmosphere.IsNight ? new Color(0.25f, 0.3f, 0.45f) : new Color(0.48f, 0.58f, 0.82f);
        _env.SsaoIntensity = classic ? 3f : 2.4f;
        _sun.LightColor = classic && day ? _look.SunColour.Lerp(new Color(1f, 0.87f, 0.68f), 0.5f) : _look.SunColour;
        _sun.LightEnergy = _look.SunEnergy;
        if (classic) _sun.ShadowBlur *= 0.6f;
        CameraRig?.ApplyStyle(classic);
    }

    private float _baseAmbient = 0.75f;

    // ------------------------------------------------------------ dev options

    private void ParseArgs()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--autotest") _autotest = true;
            else if (arg.StartsWith("--save-slot=")) _saveSlotForShot = arg["--save-slot=".Length..];
            else if (arg.StartsWith("--load=")) GameSession.StartSave(SaveStore.Read(arg["--load=".Length..]));
            else if (arg.StartsWith("--replay="))
            {
                // A replay file (absolute path or user://), optionally starting at --replay-at=SECONDS.
                GameSession.StartReplay(SaveGame.FromJson(FileAccess.GetFileAsString(arg["--replay=".Length..])));
            }
            else if (arg.StartsWith("--replay-at=")) GameSession.ReplayStartTick = (int)(arg["--replay-at=".Length..].ToFloat() * World.TicksPerSecond);
            else if (arg.StartsWith("--record-replay=")) _recordReplayTo = arg["--record-replay=".Length..];
            else if (arg.StartsWith("--alert-at=")) { var a = arg["--alert-at=".Length..].Split(','); _alertForShot = new Vec2(a[0].ToFloat(), a[1].ToFloat()); }
            else if (arg.StartsWith("--damage=")) _damageForShot = arg["--damage=".Length..].ToFloat();
            else if (arg.StartsWith("--promote=")) _promoteForShot = arg["--promote=".Length..].ToInt();
            else if (arg.StartsWith("--destroy=")) _destroyForShot = arg["--destroy=".Length..];
            else if (arg.StartsWith("--destroy-lead=")) _destroyLead = arg["--destroy-lead=".Length..].ToInt();
            else if (arg.StartsWith("--export-icons=")) _exportIconsDir = arg["--export-icons=".Length..];
            else if (arg == "--director") _director = new Director();
            else if (arg.StartsWith("--stage=")) _stage = new Stage(arg["--stage=".Length..]);
            else if (arg == "--cinematic") _cinematic = true;
            else if (arg == "--town-fight") _townFight = true;
            else if (arg.StartsWith("--time=")) GameSession.TimeOfDay = Atmosphere.ParseTime(arg["--time=".Length..]);
            else if (arg.StartsWith("--weather=")) GameSession.Weather = Atmosphere.ParseWeather(arg["--weather=".Length..]);
            else if (arg.StartsWith("--mission=")) GameSession.StartMission(Campaign.Find(arg["--mission=".Length..]));
            else if (arg.StartsWith("--quality=")) { Settings.EnsureLoaded(); Settings.Quality = arg["--quality=".Length..].ToInt(); }
            else if (arg == "--pause") _pauseForShot = true;
            else if (arg.StartsWith("--screenshot=")) _screenshotPath = arg["--screenshot=".Length..];
            else if (arg.StartsWith("--shot-frame=")) _shotFrame = arg["--shot-frame=".Length..].ToInt();
            else if (arg.StartsWith("--fast-forward=")) _fastForwardSeconds = arg["--fast-forward=".Length..].ToFloat();
            else if (arg.StartsWith("--select=")) _selectForShot = arg["--select=".Length..];
            else if (arg.StartsWith("--tab=")) _tabForShot = arg["--tab=".Length..];
            else if (arg.StartsWith("--ghost=")) _ghostForShot = arg["--ghost=".Length..];
            else if (arg.StartsWith("--map=")) GameSession.MapFile = $"res://data/maps/{arg["--map=".Length..]}.json";
            else if (arg.StartsWith("--faction=")) GameSession.PlayerFaction = arg["--faction=".Length..];
            else if (arg.StartsWith("--enemy-faction=")) GameSession.EnemyFaction = arg["--enemy-faction=".Length..];
            else if (arg.StartsWith("--view="))
            {
                var v = arg["--view=".Length..].Split(',');
                _viewForShot = new Vector3(v[0].ToFloat(), v.Length > 1 ? v[1].ToFloat() : 0f, v.Length > 2 ? v[2].ToFloat() : -1f);
            }
            else if (arg.StartsWith("--focus="))
            {
                var parts = arg["--focus=".Length..].Split(',');
                _focusForShot = new Vector2(parts[0].ToFloat(), parts[1].ToFloat());
            }
        }
        // Dev runs: let the AI play the human side too so there's a real base on screen.
        if ((_screenshotPath != null || _director != null) && _fastForwardSeconds > 0 && GameSession.Replay == null) _ais.Add(new BaseAi(PlayerTeam));
    }

    private void PrepareShot()
    {
        if (_alertForShot is { } alert) { Alerts.Add(alert, BattleAlerts.Danger); Alerts.Add(alert + new Vec2(-30, 12), BattleAlerts.Good); }
        if (_damageForShot >= 0f)
            foreach (var b in World.OwnedBy(PlayerTeam).Where(e => e.IsBuilding).ToList())
                World.DebugSetHealth(b.Id, b.Def.Produces.Contains("Structure") ? 0.6f : _damageForShot);
        if (_promoteForShot > 0)
        {
            int i = 0;
            foreach (var u in World.OwnedBy(PlayerTeam).Where(e => !e.IsBuilding && e.Def.WeaponDef != null).ToList())
                World.Promote(u, 1 + (i++ % _promoteForShot));
        }
        if (_destroyForShot != null)
        {
            var victim = World.OwnedBy(PlayerTeam).Where(e => e.IsBuilding && e.Def.Id.Contains(_destroyForShot)).OrderBy(e => e.Id).FirstOrDefault();
            if (victim != null)
            {
                CameraRig.Focus(SimConvert.ToWorld(victim.Pos));
                _destroyAtFrame = System.Math.Max(2, _shotFrame - _destroyLead);
                _destroyId = victim.Id;
            }
        }
        switch (_selectForShot)
        {
            case "army":
                Selection.SetSelection(World.OwnedBy(PlayerTeam).Where(e => !e.IsBuilding && e.Def.WeaponDef != null).Select(e => e.Id), false);
                break;
            case "veteran":
            {
                // The highest-ranked land unit, close up, with its rank in the info panel.
                var vet = World.OwnedBy(PlayerTeam).Where(e => !e.IsBuilding && e.Def.WeaponDef != null && e.Domain == Domain.Land && e.Def.Category == "Vehicle")
                    .OrderByDescending(e => e.Rank).ThenBy(e => e.Id).FirstOrDefault();
                if (vet != null)
                {
                    Selection.SetSelection(new[] { vet.Id }, false);
                    CameraRig.Focus(SimConvert.ToWorld(vet.Pos));
                    CameraRig.SetView(24f, 0.5f);
                }
                break;
            }
            case "factory":
            case "hq":
                var b = World.OwnedBy(PlayerTeam).FirstOrDefault(e => e.IsBuilding && (_selectForShot == "hq"
                    ? e.Def.Produces.Contains("Structure")
                    : e.Def.Produces.Contains("Vehicle")));
                if (b != null) Selection.SetSelection(new[] { b.Id }, false);
                break;
        }
        if (_tabForShot != null) Bar.ShowTabFor(new EntityDef { Produces = new List<string> { _tabForShot } });
        if (_ghostForShot != null)
        {
            Selection.BeginPlacement(_ghostForShot);
            Input.WarpMouse(GetViewport().GetVisibleRect().Size * new Vector2(0.42f, 0.4f));
        }
        if (_pauseForShot) _pause.Open();
        ScreenshotTaker.Schedule(this, _screenshotPath, _shotFrame);
    }

    /// <summary>Dev (--town-fight): riflemen garrison town buildings and an enemy column attacks them.</summary>
    private void StageTownFight()
    {
        var t = World.Terrain;
        var centre = new Vec2(_map.Width / 2f, _map.Height / 2f);
        var order = Enumerable.Range(0, t.TownBuildings.Count)
            .OrderBy(i => Vec2.Distance(new Vec2(t.TownBuildings[i].X, t.TownBuildings[i].Y), new Vec2(_map.AllTowns.First().X + 4, _map.AllTowns.First().Y + _map.AllTowns.First().H - 4))).ToList();
        var rifle = World.Player(PlayerTeam).Faction.Role("rifle");
        var foeRifle = World.Player(EnemyTeam).Faction.Role("rifle");
        foreach (var (bi, team, def) in new[] { (order[0], PlayerTeam, rifle), (order[1], PlayerTeam, rifle), (order[5], EnemyTeam, foeRifle) })
        {
            var b = t.TownBuildings[bi];
            var door = World.LandGrid.NearestFreePoint(new Vec2(b.X + b.W / 2f, b.Y + b.H + 1f));
            var ids = Enumerable.Range(0, World.Garrisons[bi].Capacity).Select(k => World.SpawnUnit(World.Data.Entity(def), team, door + new Vec2(k * 0.8f - 2f, 0.6f)).Id).ToArray();
            World.IssueRecorded(new GarrisonCommand(team, ids, bi));
        }
        var target = t.TownBuildings[order[0]];
        var muster = World.LandGrid.NearestFreePoint(new Vec2(target.X - 9f, target.Y + target.H + 6f));
        var tanks = new List<int>();
        foreach (var role in new[] { "heavy_tank", "heavy_tank", "light_tank", "rifle", "rifle", "rifle" })
            tanks.Add(World.SpawnUnit(World.Data.Entity(World.Player(EnemyTeam).Faction.Role(role)), EnemyTeam, muster + new Vec2(tanks.Count % 3 * 2.2f, tanks.Count / 3 * 2.2f)).Id);
        World.IssueRecorded(new MoveCommand(EnemyTeam, tanks.ToArray(), new Vec2(target.X + target.W / 2f, target.Y + target.H + 1.5f), AttackMove: true));
        _focusForShot = new Vector2(target.X + target.W / 2f, target.Y + target.H / 2f + 3f);
    }

    /// <summary>Dev: save every unit and building portrait as a PNG (for the website), then quit.</summary>
    private void ExportIcons()
    {
        DirAccess.MakeDirRecursiveAbsolute(_exportIconsDir);
        int n = 0;
        foreach (var studio in new[] { _icons, _enemyIcons })
        foreach (var def in _data.Entities)
            if (studio.Get(def.Id) is { } tex && tex.GetImage() is { } img)
            {
                img.SavePng($"{_exportIconsDir}/{def.Id}.png");
                n++;
            }
        GD.Print($"[GameRoot] Exported {n} portraits to {_exportIconsDir}");
        GetTree().Quit();
    }

    private void RunAutotest()
    {
        var winner = World.Winner;
        bool timeout = World.Tick >= 30 * 60 * World.TicksPerSecond;
        if (winner == null && !timeout) return;
        bool viewsInSync = _views.Count == World.Entities.Count && World.Entities.All(e => _views.ContainsKey(e.Id));
        foreach (var p in World.Players)
            GD.Print($"[Autotest] {p.Faction.Name}: built {p.BuildingsBuilt} buildings / {p.UnitsBuilt} units, earned {p.OilEarned:0} oil{(p.Defeated ? ", DEFEATED" : "")}");
        GD.Print($"[Autotest] {FormatTime(World.Tick)} game time, {_frame} frames, views={_views.Count} inSync={viewsInSync} hash={World.StateHash():X16}");
        bool ok = viewsInSync && winner != null;
        GD.Print(ok ? "[Autotest] PASS" : "[Autotest] FAIL");
        GetTree().Quit(ok ? 0 : 1);
    }
}

/// <summary>
/// Dev tool for trailers and README clips (--director, best with Godot's --write-movie):
/// the camera drifts to wherever the fighting is hottest, circling slowly; a few seconds in it
/// picks a building near the action, blows it up and holds on the collapse; ranks are handed out
/// so chevrons show. Purely presentation; the battle itself is the normal AI war.
/// </summary>
public sealed class Director
{
    private readonly List<(Vec2 pos, float t, float w)> _heat = new();
    private float _time, _yaw = 0.6f, _dist = 40f;
    private Vector3 _focus;
    private bool _started, _destroyed;
    private float _holdUntil;
    private Vector3 _holdAt;

    public void Note(Vec2 p, float weight) => _heat.Add((p, _time, weight));

    /// <summary>Two armies meet in the open between the bases, a few of them veterans.</summary>
    private void StageBattle(GameRoot root)
    {
        var w = root.World;
        var map = w.Map;
        // Open ground between the bases, north of the coast.
        var arena = new Vec2(map.Width * 0.27f, map.Height * 0.28f);
        arena = w.LandGrid.NearestFreePoint(arena);
        _focus = new Vector3(arena.X, 0, arena.Y);
        var mine = new List<int>();
        var theirs = new List<int>();
        void Army(int team, string[] ids, float side, List<int> into)
        {
            int k = 0;
            foreach (var id in ids)
            {
                if (!w.Data.TryEntity(id, out var def)) continue;
                var pos = arena + new Vec2(side * (11f + (k / 4) * 2.6f), ((k % 4) - 1.5f) * 2.8f);
                var u = w.SpawnUnit(def, team, pos, side > 0 ? SimMath.Pi : 0f);
                into.Add(u.Id);
                if (k % 3 == 1) w.Promote(u, 1 + k % 3);
                k++;
            }
        }
        Army(GameRoot.PlayerTeam, new[] { "helios_paladin", "helios_paladin", "helios_paladin", "helios_paladin", "helios_swift", "helios_swift",
            "helios_skyguard", "helios_lancer", "helios_lancer", "helios_lancer", "helios_ranger", "helios_ranger", "helios_vuh90", "helios_falcon" }, -1f, mine);
        Army(GameRoot.EnemyTeam, new[] { "ferrum_mammoth", "ferrum_mammoth", "ferrum_mammoth", "ferrum_raam", "ferrum_raam", "ferrum_boar",
            "ferrum_flaktrack", "ferrum_grenadier", "ferrum_grenadier", "ferrum_conscript", "ferrum_conscript", "ferrum_conscript", "ferrum_vulture" }, +1f, theirs);
        w.IssueRecorded(new MoveCommand(GameRoot.PlayerTeam, mine.ToArray(), arena + new Vec2(6, 0), AttackMove: true));
        w.IssueRecorded(new MoveCommand(GameRoot.EnemyTeam, theirs.ToArray(), arena - new Vec2(6, 0), AttackMove: true));
        GD.Print($"[Director] staged battle at {arena}: {mine.Count} vs {theirs.Count}");
    }

    public void Update(GameRoot root, float dt)
    {
        _time += dt;
        _heat.RemoveAll(h => _time - h.t > 5f);
        var cam = root.CameraRig;
        if (cam == null) return;
        if (!_started)
        {
            _started = true;
            StageBattle(root);
        }

        Vector3 want = _focus;
        if (_time < _holdUntil) want = _holdAt;
        else if (_heat.Count > 0)
        {
            // Densest cluster of recent shots and deaths.
            (Vec2 pos, float score) best = (_heat[0].pos, -1f);
            foreach (var h in _heat)
            {
                float score = 0f;
                foreach (var o in _heat) if (Vec2.Distance(h.pos, o.pos) < 10f) score += o.w;
                // Prefer staying near the current shot to avoid jumping around.
                score -= new Vector2(h.pos.X - _focus.X, h.pos.Y - _focus.Z).Length() * 0.05f;
                if (score > best.score) best = (h.pos, score);
            }
            want = new Vector3(best.pos.X, 0, best.pos.Y);
        }
        _focus = _focus.Lerp(want, Mathf.Min(1f, dt * (_time < _holdUntil ? 3f : 0.7f)));
        _yaw += dt * 0.05f;
        _dist = Mathf.Lerp(_dist, _time < _holdUntil ? 30f : 38f, Mathf.Min(1f, dt * 0.8f));
        cam.Focus(_focus);
        cam.SetView(_dist, _yaw);

        if (!_destroyed && _time > 6.5f)
        {
            var b = root.World.Entities.Where(e => e.Alive && e.IsBuilding && e.Def.Cost > 0)
                .OrderBy(e => new Vector2(e.Pos.X - _focus.X, e.Pos.Y - _focus.Z).Length()).FirstOrDefault();
            if (b != null && new Vector2(b.Pos.X - _focus.X, b.Pos.Y - _focus.Z).Length() < 45f)
            {
                _destroyed = true;
                _holdAt = new Vector3(b.Pos.X, 0, b.Pos.Y);
                _holdUntil = _time + 7f;
                // Light it up first so the fire stages show, then bring it down.
                root.World.DebugSetHealth(b.Id, 0.2f);
                root.GetTree().CreateTimer(1.6).Timeout += () => root.World.DebugKill(b.Id);
                GD.Print($"[Director] destroying {b.Def.Name} at {b.Pos} (t={_time:0.0}s)");
            }
        }
    }
}
