using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Telaelus.Presentation;
using Telaelus.Presentation.Ui;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Sessions;
using Godot;

namespace Telaelus.Testing;

/// <summary>
/// Runs scenario commands against the live game. Most commands finish instantly
/// (in the current frame); <c>wait</c>, <c>step</c>, and <c>screenshot</c> make the
/// executor <see cref="Busy"/> until enough frames pass. The owning node (which runs
/// with ProcessMode.Always, after GameRoot in the tree) calls <see cref="BeginFrame"/>
/// once per frame before running more commands. Shared by the scenario runner and
/// the live control channel.
///
/// While the scene tree is paused, input is queued rather than injected, and the
/// next <c>step</c> unpauses, injects the queue, flushes it, and runs its frames.
/// Godot drops input that is flushed while the tree is paused, so queued input is
/// only ever delivered in a frame the game will process.
/// </summary>
public sealed class CommandExecutor
{
    private readonly AppRoot _app;

    // The game the commands act on: the one in play.
    private GameRoot _root => _app.Game ?? throw new System.InvalidOperationException("no game yet: start one with newGame");

    /// <summary>Where <c>clickUi</c> and its kin find controls: the game's dialogs, or on the main menu its own.</summary>
    private IUiControls Ui => _app.Game?.Dialogs ?? (IUiControls?)_app.Menu?.Controls
        ?? throw new System.InvalidOperationException("no UI yet: loading");
    private readonly string _outputDir;
    private readonly bool _screenshots;

    // Running: release halves of press/click, delivered at the start of the next frame.
    private readonly List<InputEvent> _pendingReleases = new();

    // Paused: input for the next step, and release halves for the step after it.
    private List<InputEvent> _queuedInput = new();
    private List<InputEvent> _deferredInput = new();

    // Keys this executor has pressed, for the snapshot's held-key list.
    private readonly HashSet<Key> _touchedKeys = new();
    private readonly List<InputEvent> _pendingUiReleases = new();
    // UI clicks and hovers waiting a frame for their control to scroll into view.
    private readonly List<(Control Control, bool Click)> _scrolledUi = new();
    private readonly Queue<List<InputEvent>> _dragFrames = new(); // a drag's events, one batch per frame

    private int _waitFrames;
    private int _stepFrames;
    private bool _awaitingScreenshot;
    private string? _screenshotPath;
    private int _screenshotCount;

    public CommandExecutor(AppRoot app, string outputDir, bool screenshots)
    {
        _app = app;
        _outputDir = outputDir;
        _screenshots = screenshots;
        // A run's saves live in its own folder, so a run never sees (or changes) the player's saves.
        SaveStore.Folder = System.IO.Path.Combine(outputDir, "saves");
    }

    /// <summary>
    /// Game frames processed since the executor started (frame 0 is the first). Frames
    /// spent paused do not count.
    /// </summary>
    public int Frame { get; private set; } = -1;

    /// <summary>The folder screenshots are written to.</summary>
    public string OutputDir => _outputDir;

    /// <summary>True while waiting for frames to pass, a step to finish, or a screenshot.</summary>
    // A landing's catch-up holds every command: the planet sim is stepping on another thread.
    public bool Busy => _waitFrames > 0 || _stepFrames > 0 || _awaitingScreenshot || _app.Game?.CatchingUp == true;

    public bool Paused => _app.GetTree().Paused;

    /// <summary>Keys the executor pressed that Godot currently reports as held.</summary>
    public IEnumerable<Key> HeldKeys
    {
        get
        {
            foreach (Key key in _touchedKeys)
            {
                if (Input.IsPhysicalKeyPressed(key))
                {
                    yield return key;
                }
            }
        }
    }

    /// <summary>
    /// Advances the frame: counts the frame if the game processed it, finishes a step
    /// (re-pausing), or delivers running-mode releases and counts down a wait.
    /// </summary>
    public void BeginFrame()
    {
        if (!Paused)
        {
            Frame++;
        }

        if (_stepFrames > 0)
        {
            _stepFrames--;
            if (_stepFrames == 0)
            {
                _app.GetTree().Paused = true;
            }
            return;
        }

        if (Paused)
        {
            return;
        }

        if (_scrolledUi.Count > 0)
        {
            foreach ((Control control, bool click) in _scrolledUi)
            {
                PointAt(control, click);
            }
            _scrolledUi.Clear();
        }
        if (_pendingUiReleases.Count > 0)
        {
            foreach (InputEvent release in _pendingUiReleases)
            {
                PushUi(release);
            }
            _pendingUiReleases.Clear();
        }
        if (_pendingReleases.Count > 0)
        {
            foreach (InputEvent release in _pendingReleases)
            {
                Input.ParseInputEvent(release);
            }
            Input.FlushBufferedEvents();
            DisposeAll(_pendingReleases);
            _pendingReleases.Clear();
        }
        if (_dragFrames.Count > 0)
        {
            foreach (InputEvent dragEvent in _dragFrames.Dequeue())
            {
                PushUi(dragEvent);
            }
        }
        if (_waitFrames > 0)
        {
            _waitFrames--;
        }
    }

    // ---- Pause and stepping ---------------------------------------------

    /// <summary>Pauses the game; pending releases wait for the next step.</summary>
    public StepOutcome Pause()
    {
        if (!Paused)
        {
            _app.GetTree().Paused = true;
            _queuedInput.AddRange(_pendingReleases);
            _pendingReleases.Clear();
        }
        return StepOutcome.Ok;
    }

    /// <summary>Resumes normal running, delivering queued input now and deferred releases next frame.</summary>
    public StepOutcome Resume()
    {
        if (Paused)
        {
            _app.GetTree().Paused = false;
            DeliverNow(_queuedInput);
            _pendingReleases.AddRange(_deferredInput);
            _queuedInput = new List<InputEvent>();
            _deferredInput = new List<InputEvent>();
        }
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Runs exactly <paramref name="frames"/> game frames, then stays paused. Pauses
    /// first if running. Queued input is delivered in the first stepped frame.
    /// </summary>
    public StepOutcome Step(int frames)
    {
        Pause();
        if (frames <= 0)
        {
            return StepOutcome.Ok;
        }

        // Unpause first: input flushed while paused is dropped.
        _app.GetTree().Paused = false;
        DeliverNow(_queuedInput);
        _queuedInput = _deferredInput;
        _deferredInput = new List<InputEvent>();
        _stepFrames = frames;
        return StepOutcome.Ok;
    }

    // ---- Map and other setup --------------------------------------------

    /// <summary>
    /// Resets to the bounded empty map (fully explored, or with fog only around the player), or
    /// to a generated world when a seed is given (always with fog).
    /// </summary>
    public StepOutcome InitMap(int? seed, bool fog)
    {
        if (seed is int s)
        {
            _root.Sim.Debug.ResetToGeneratedWorld(s);
        }
        else
        {
            _root.Sim.Debug.ResetToEmptyMap(fog);
        }
        _root.Builder.ResetBuildMode();
        _root.Camera.JumpTo(_root.Sim.Player.Position);
        // A fresh world starts with its own pins, as a new game does.
        _root.PinDiscovered(fresh: true);
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Sets the given layers of each map cell: biome, then terrain, then feature, so
    /// one step can paint a cell's ground and put a mountain or river on it.
    /// </summary>
    public StepOutcome ChangeTiles(IReadOnlyList<(int X, int Z)> cells, TerrainType? type, BiomeType? biome, MapFeature? feature, Facing? flow)
    {
        foreach ((int x, int z) in cells)
        {
            if (biome is BiomeType b)
            {
                _root.Sim.Debug.SetBiome(x, z, b);
            }
            if (type is TerrainType t)
            {
                _root.Sim.Debug.SetTerrain(x, z, t);
            }
            if (feature is MapFeature f)
            {
                _root.Sim.Debug.SetFeature(x, z, f, flow);
            }
        }
        return StepOutcome.Ok;
    }

    public StepOutcome PlaceResource(ResourceType type, int mapX, int mapZ, float? amount)
    {
        if (amount is float value)
        {
            _root.Sim.Debug.PlaceField(type, mapX, mapZ, value);
        }
        else
        {
            _root.Sim.Debug.PlaceField(type, mapX, mapZ);
        }
        return StepOutcome.Ok;
    }

    public StepOutcome SetResourceAmount(int mapX, int mapZ, float amount)
    {
        _root.Sim.Debug.SetFieldAmount(mapX, mapZ, amount);
        return StepOutcome.Ok;
    }

    public StepOutcome RemoveResource(int mapX, int mapZ)
    {
        _root.Sim.Debug.RemoveField(mapX, mapZ);
        return StepOutcome.Ok;
    }

    public StepOutcome PlaceBuilding(BuildingType type, int anchorX, int anchorZ, Facing facing, int level = 1, bool built = true)
    {
        _root.Sim.Debug.PlaceBuilding(type, anchorX, anchorZ, facing, level, built);
        return StepOutcome.Ok;
    }

    public StepOutcome RemoveBuilding(int anchorX, int anchorZ)
    {
        _root.Sim.Debug.RemoveBuilding(anchorX, anchorZ);
        return StepOutcome.Ok;
    }

    /// <summary>Launches the ship as the Shipyard's Launch ship button does; throws when it cannot launch.</summary>
    public StepOutcome Launch()
    {
        if (!_root.Session.TryLaunch())
        {
            throw new System.InvalidOperationException("cannot launch: the next launch's cost or an online Shipyard is missing");
        }
        return StepOutcome.Ok;
    }

    /// <summary>Lands the ship as L does; throws when it cannot land.</summary>
    /// <summary>Lands as L does; the next command waits for the planet's catch-up and the landing to finish.</summary>
    public StepOutcome Land()
    {
        if (!_root.Land())
        {
            throw new System.InvalidOperationException(_root.Session.CannotLand is string why
                ? $"cannot land: {why}"
                : $"cannot land: the ship is not in a landing zone (altitude {_root.Session.System.Altitude:F0} m)");
        }
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Debug: steps the session in space for a stretch of game time within one frame, flying as the
    /// ship is set (for a long trip in a scenario). Throws on the planet.
    /// </summary>
    public StepOutcome AdvanceSpaceTime(float seconds, bool clockOnly = false)
    {
        Telaelus.Sim.Sessions.Session session = _root.Session;
        if (session.Location != Telaelus.Sim.Sessions.Location.Space)
        {
            throw new System.InvalidOperationException("advanceSpaceTime needs the player in space");
        }
        if (clockOnly)
        {
            session.AdvanceClock(seconds);
            return StepOutcome.Ok;
        }
        int ticks = (int)System.Math.Round(seconds * Telaelus.Sim.Sessions.Session.TicksPerSecond);
        for (int i = 0; i < ticks; i++)
        {
            session.Step(Telaelus.Sim.Sessions.Session.TickSeconds);
        }
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Debug: puts the ship at an altitude straight above a planet's center (the start planet's, or the
    /// one named), level and at rest, keeping its throttle.
    /// </summary>
    public StepOutcome MoveShip(float altitude, string? over = null)
    {
        Telaelus.Sim.Space.StarSystem system = _root.Session.System;
        Telaelus.Sim.Space.PlanetBody planet = system.PlanetBodies[_root.Session.StartPlanet];
        if (over is not null)
        {
            planet = system.Point(over)?.Planet
                ?? throw new System.InvalidOperationException($"moveShip: no planet named \"{over}\" (there are {string.Join(", ", System.Linq.Enumerable.Select(system.PlanetBodies, p => p.Name))})");
        }
        system.MoveShip(planet.Center + new Vector3(0f, (float)planet.Radius + altitude, 0f), Quaternion.Identity, Vector3.Zero);
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Debug: puts the ship at an offset (m) from a point of interest's center by name ("I
    /// Station"), at rest with its nose toward the point, keeping its throttle.
    /// </summary>
    public StepOutcome MoveShipNear(string near, Vector3 offset)
    {
        Telaelus.Sim.Space.StarSystem system = _root.Session.System;
        Telaelus.Sim.Space.PointOfInterest point = system.Point(near)
            ?? throw new System.InvalidOperationException($"moveShip: no point of interest named \"{near}\" (there are {string.Join(", ", System.Linq.Enumerable.Select(system.Points, p => p.Name))})");
        system.MoveShipNear(point, offset);
        return StepOutcome.Ok;
    }

    /// <summary>Debug: turns the ship's nose to a point of interest by name ("II", "Field B", "Star"), at rest where it is, keeping its throttle.</summary>
    public StepOutcome AimShip(string at)
    {
        Telaelus.Sim.Space.StarSystem system = _root.Session.System;
        if (system.Ship is null)
        {
            throw new System.InvalidOperationException("aimShip needs the ship in space");
        }
        Telaelus.Sim.Space.PointOfInterest point = system.Point(at)
            ?? throw new System.InvalidOperationException($"aimShip: no point of interest named \"{at}\" (there are {string.Join(", ", System.Linq.Enumerable.Select(system.Points, p => p.Name))})");
        system.FaceShip(point);
        return StepOutcome.Ok;
    }

    public StepOutcome TeleportPlayer(float x, float z)
    {
        _root.Sim.Debug.TeleportPlayer(x, z);
        _root.Camera.JumpTo(_root.Sim.Player.Position);
        return StepOutcome.Ok;
    }

    public StepOutcome StartResearch(ResearchProject project)
    {
        if (!_root.Sim.StartResearch(project))
        {
            throw new System.InvalidOperationException($"cannot start {project}: it is {_root.Sim.StateOf(project)} or its fee is short");
        }
        return StepOutcome.Ok;
    }

    public StepOutcome PauseResearch()
    {
        _root.Sim.PauseResearch();
        return StepOutcome.Ok;
    }

    public StepOutcome SetResearchProgress(ResearchProject project, float seconds)
    {
        _root.Sim.Debug.SetResearchProgress(project, seconds);
        return StepOutcome.Ok;
    }

    /// <summary>placeRoad and placeBridge lay free (as placeBuilding does); removeRoad and removeBridge remove with the refund.</summary>
    public StepOutcome Line(string command, int fromX, int fromZ, int toX, int toZ)
    {
        Simulation sim = _root.Sim;
        switch (command)
        {
            case "placeRoad":
                sim.Debug.PlaceRoad(fromX, fromZ, toX, toZ);
                break;
            case "placeBridge":
                sim.Debug.PlaceBridge(fromX, fromZ, toX, toZ);
                break;
            case "removeRoad":
                sim.TryRemoveRoad(fromX, fromZ, toX, toZ);
                break;
            default:
                sim.TryRemoveBridge(fromX, fromZ, toX, toZ);
                break;
        }
        return StepOutcome.Ok;
    }

    /// <summary>
    /// A drag with the pointer over the ground: aims at <paramref name="from"/> and presses the button
    /// now, aims at <paramref name="to"/>, and releases at the start of the next frame (the line tool
    /// reads the pointer at the press and at the release).
    /// </summary>
    public StepOutcome AimDrag(Vector3 from, Vector3 to, MouseButton button, bool shift)
    {
        _root.Builder.PointerOverride = from;
        Vector2 start = _root.Camera.UnprojectPosition(from);
        Vector2 end = _root.Camera.UnprojectPosition(to);
        Rect2 window = _root.GetViewport().GetVisibleRect();
        if (!window.HasPoint(start) || !window.HasPoint(end))
        {
            return new StepOutcome(false, $"drag from ({start.X:0}, {start.Y:0}) to ({end.X:0}, {end.Y:0}) leaves the window");
        }
        Inject(new InputEventMouseButton
        {
            ButtonIndex = button,
            Pressed = true,
            ShiftPressed = shift,
            Position = start,
            GlobalPosition = start
        });
        _root.Builder.PointerOverride = to;
        Release(new InputEventMouseButton
        {
            ButtonIndex = button,
            Pressed = false,
            ShiftPressed = shift,
            Position = end,
            GlobalPosition = end
        });
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Goes into a new game whatever the current state (from the menu, or replacing the game in play),
    /// with the trainer running as the main menu's Learn to Play starts it when <paramref name="trainer"/>;
    /// the next command runs a frame later.
    /// </summary>
    public StepOutcome NewGame(int? seed, bool trainer = false, Telaelus.Sim.Sessions.GameStart? start = null)
    {
        ClearInput();
        _app.NewGame(seed ?? AppRoot.ScenarioSeed, trainer, start);
        _waitFrames = 1;
        return StepOutcome.Ok;
    }

    /// <summary>Saves the game in play under a name, as the Save Game dialog does (at another save version to plant an old save).</summary>
    public StepOutcome SaveGame(string name, int? version)
    {
        _app.SaveGame(name, version);
        return StepOutcome.Ok;
    }

    /// <summary>Loads a save whatever the current state; the next command runs once the loaded game is in play.</summary>
    public StepOutcome LoadGame(string name)
    {
        ClearInput();
        if (_app.LoadGame(name) is string problem)
        {
            return new StepOutcome(false, $"loadGame: {problem}");
        }
        _waitFrames = AppRoot.LoadFrames + 2;
        return StepOutcome.Ok;
    }

    /// <summary>Loads the demo save, as the main menu's Demo does; the next command runs once it is in play.</summary>
    public StepOutcome LoadDemo()
    {
        ClearInput();
        if (_app.LoadDemo() is string problem)
        {
            return new StepOutcome(false, $"loadDemo: {problem}");
        }
        _waitFrames = AppRoot.LoadFrames + 2;
        return StepOutcome.Ok;
    }

    private void ClearInput()
    {
        _pendingReleases.Clear();
        _queuedInput.Clear();
        _deferredInput.Clear();
        _pendingUiReleases.Clear();
        _scrolledUi.Clear();
        _dragFrames.Clear();
    }

    public StepOutcome SetTimeOfDay(float timeOfDay)
    {
        _root.Sim.Debug.SetTimeOfDay(timeOfDay);
        return StepOutcome.Ok;
    }

    public StepOutcome SetRecipe(int anchorX, int anchorZ, int index)
    {
        _root.Sim.Debug.SetRecipe(anchorX, anchorZ, index);
        return StepOutcome.Ok;
    }

    public StepOutcome QueueCraft(int anchorX, int anchorZ, int recipe, int count)
    {
        _root.Sim.Debug.QueueCraft(anchorX, anchorZ, recipe, count);
        return StepOutcome.Ok;
    }

    public StepOutcome PlaceMotherlode(MotherlodeType kind, int mapX, int mapZ)
    {
        _root.Sim.Debug.PlaceMotherlode(kind, mapX, mapZ);
        return StepOutcome.Ok;
    }

    public StepOutcome SetWorkedOut(int mapX, int mapZ, ResourceType deposit)
    {
        _root.Sim.Debug.SetWorkedOut(mapX, mapZ, deposit);
        return StepOutcome.Ok;
    }

    public StepOutcome FillBuffer(int anchorX, int anchorZ, ResourceType type, float amount)
    {
        _root.Sim.Debug.FillBuffer(anchorX, anchorZ, type, amount);
        return StepOutcome.Ok;
    }

    public StepOutcome SeedStockpile(ResourceType type, float amount)
    {
        _root.Sim.Debug.SeedStockpile(type, amount);
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Debug: sets the ship's fuel and hull, and with <paramref name="wreck"/> wrecks it in space at
    /// once (it is towed on the next step); throws for a wreck with the ship not in space.
    /// </summary>
    public StepOutcome SetShip(float? fuel, float? hull, bool wreck)
    {
        Telaelus.Sim.Space.StarSystem system = _root.Session.System;
        system.SetCondition(fuel, hull);
        if (wreck)
        {
            if (system.Ship is null)
            {
                throw new System.InvalidOperationException("setShip wreck needs the ship in space");
            }
            system.WreckNow();
        }
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Debug: wakes the patrol nearest the ship; with <paramref name="behind"/>, also puts the ship
    /// that far behind its leader (center to center) along the leader's path, nose along it, moving
    /// at the leader's velocity plus <paramref name="closing"/> m/s toward it (a ram when closing).
    /// </summary>
    /// <summary>Debug: a target practice Patrol ahead of the player's ship (<see cref="Telaelus.Sim.Space.TargetPractice"/>).</summary>
    public StepOutcome TargetPractice(float scale, float ahead, float speed)
    {
        Telaelus.Sim.Space.AiShip ai = _root.Session.System.SpawnPracticeTarget(scale, ahead, speed)
            ?? throw new System.InvalidOperationException("targetPractice needs the ship in space");
        _root.FlightHud.ShowMessage($"Target practice: a Patrol x{scale:0.##} at {speed:P0} speed (keys 1 to 0 set it)", 5.0);
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Debug: sets up the arena's fight (its teams, arena seed, and fight number) centered a
    /// distance ahead of the player's ship, which no team holds a grudge against.
    /// </summary>
    public StepOutcome SpawnFight(string teams, int seed, int fight, float ahead, bool ride)
    {
        Telaelus.Sim.Space.StarSystem system = _root.Session.System;
        if (system.Ship is not Telaelus.Sim.Space.Ship ship)
        {
            throw new System.InvalidOperationException("spawnFight needs the ship in space");
        }
        Telaelus.Sim.Space.ArenaTeams parsed = Telaelus.Sim.Space.ArenaTeams.Parse(teams);
        Telaelus.Sim.Space.ArenaFight placed = Telaelus.Sim.Space.Arena.Place(system, parsed, ship.Position + ship.Forward * ahead, Telaelus.Sim.Space.Arena.FightSeed(seed, fight));
        if (ride)
        {
            _root.RideWith(placed.Sides[0].Ships[0].TargetId);
        }
        return StepOutcome.Ok;
    }

    /// <summary>Rides along with the AI ship of that target id, the nearest in range with none, or the player's own ship with 0.</summary>
    public StepOutcome RideAlong(int? ship)
    {
        if (_root.Session.Location != Telaelus.Sim.Sessions.Location.Space)
        {
            throw new System.InvalidOperationException("rideAlong needs the ship in space");
        }
        _root.RideWith(ship);
        return StepOutcome.Ok;
    }

    public StepOutcome WakePatrol(float? behind, float closing)
    {
        Telaelus.Sim.Space.StarSystem system = _root.Session.System;
        Telaelus.Sim.Space.Patrol patrol = system.WakeNearestPatrol()
            ?? throw new System.InvalidOperationException("wakePatrol needs the ship in space");
        if (behind is float distance && patrol.Ships[0].Ship is Telaelus.Sim.Space.Ship leader)
        {
            Vector3 path = leader.Velocity.LengthSquared() > 1f ? leader.Velocity.Normalized() : leader.Forward;
            Vector3 velocity = leader.Velocity + path * closing;
            Vector3 up = Mathf.Abs(path.Dot(Vector3.Up)) > 0.99f ? Vector3.Back : Vector3.Up;
            system.MoveShip(leader.Position + (-path * distance), Basis.LookingAt(path, up).GetRotationQuaternion(), velocity, velocity.Length());
        }
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Sets how the mouse turns the ship and puts the stick at a point (or the center), as mouse motion
    /// would: injected motion is not used, since a windowed game reports the real cursor.
    /// </summary>
    /// <summary>Sets one setting as the Options screen would (options.md): a bool, a number, or a word.</summary>
    public StepOutcome Option(string section, string key, System.Text.Json.JsonElement value)
    {
        SettingKey setting = SettingKey.Find(section, key)!;
        Variant v = value.ValueKind switch
        {
            System.Text.Json.JsonValueKind.True => true,
            System.Text.Json.JsonValueKind.False => false,
            System.Text.Json.JsonValueKind.Number => value.GetDouble(),
            _ => value.GetString() ?? ""
        };
        try
        {
            UserSettings.Set(setting.Set(UserSettings.Current, v));
        }
        catch (System.FormatException e)
        {
            return new StepOutcome(false, $"option {section}.{key}: {e.Message}");
        }
        return StepOutcome.Ok;
    }

    public StepOutcome FlightStick(string? mode, float? x, float? y, bool center)
    {
        Telaelus.Presentation.Space.FlightStick stick = _root.Stick;
        if (mode is not null)
        {
            stick.Mode = mode == "direct" ? Telaelus.Presentation.Space.FlightMouse.Direct : Telaelus.Presentation.Space.FlightMouse.Stick;
        }
        if (center)
        {
            stick.Center();
        }
        if (x is float px && y is float py)
        {
            stick.Set(new Vector2(px, py));
        }
        return StepOutcome.Ok;
    }

    /// <summary>Sends a chat line as the player would (Enter on it), or with <paramref name="send"/> false types it into the open chat line without sending.</summary>
    public StepOutcome Chat(string text, bool send)
    {
        if (send)
        {
            _root.Chat.Submit(text);
        }
        else
        {
            _root.Chat.Type(text);
        }
        return StepOutcome.Ok;
    }

    /// <summary>Holds the ship's trigger for some seconds of sim time, as the left mouse button held would.</summary>
    public StepOutcome Fire(float seconds)
    {
        _root.FireTicks = (int)System.Math.Round(seconds * Telaelus.Sim.Sessions.Session.TicksPerSecond);
        return StepOutcome.Ok;
    }

    /// <summary>Debug: sets the hull of the awake AI ship nearest the player's ship; 0 destroys it, salvage and all.</summary>
    public StepOutcome SetPatrol(float hull)
    {
        Telaelus.Sim.Space.StarSystem system = _root.Session.System;
        if (system.Ship is null)
        {
            throw new System.InvalidOperationException("setPatrol needs the ship in space");
        }
        Telaelus.Sim.Space.AiShip? nearest = system.NearestAwakeAiShip();
        if (nearest is null)
        {
            throw new System.InvalidOperationException("setPatrol: no AI ship is awake");
        }
        system.SetAiHull(nearest, hull);
        return StepOutcome.Ok;
    }

    /// <summary>Debug: puts resources in the ship's hold, as far as it has room for whole units.</summary>
    public StepOutcome SeedHold(ResourceType type, float amount)
    {
        _root.Session.Hold.Add(type, System.MathF.Min(amount, _root.Session.Hold.RoomFor(type)));
        return StepOutcome.Ok;
    }

    /// <summary>
    /// While scouting, deploys an Outpost Kit from the hold with the HQ at the anchor, or at the
    /// nearest spot to the ship that takes it; with <paramref name="free"/>, founds the outpost as a
    /// kit would without taking one (debug). Throws when it cannot.
    /// </summary>
    public StepOutcome DeployKit((int X, int Z)? anchor, Facing facing, bool free = false)
    {
        Session session = _root.Session;
        (int X, int Z)? at = anchor ?? session.Planet.KitSpotNear(session.Planet.Player.Position, facing);
        bool deployed = at is (int x, int z)
            && (free ? session.Planet.DeployOutpostKit(x, z, facing) : session.DeployOutpostKit(x, z, facing)) is not null;
        if (!deployed)
        {
            throw new System.InvalidOperationException("cannot deploy an Outpost Kit: not scouting, no kit in the hold, or no room there");
        }
        return StepOutcome.Ok;
    }

    /// <summary>Starts the trainer at a step (0-based here; 1-based in the scenario).</summary>
    public StepOutcome StartTrainer(int step)
    {
        _root.Trainer.Start(step);
        return StepOutcome.Ok;
    }

    /// <summary>Opens the first New Game's "Learn to play?" question (test runs never ask on their own).</summary>
    public StepOutcome AskTrainer()
    {
        _root.AskStartTrainer();
        return StepOutcome.Ok;
    }

    public StepOutcome CameraZoom(float size)
    {
        _root.Camera.ZoomTo(size);
        return StepOutcome.Ok;
    }

    // ---- Input ----------------------------------------------------------

    /// <summary>
    /// Key down now and up at the start of the next frame (running), or down in the
    /// next step and up in the step after it (paused): held for exactly one frame.
    /// </summary>
    public StepOutcome Press(Key key)
    {
        _touchedKeys.Add(key);
        Inject(KeyEvent(key, true));
        Release(KeyEvent(key, false));
        return StepOutcome.Ok;
    }

    /// <summary>A controller button (or a trigger, pulled fully) down now and up a frame later, as <see cref="Press"/>.</summary>
    public StepOutcome Pad(string button)
    {
        if (PadEvent(button, true) is not InputEvent down)
        {
            return UnknownPad(button);
        }
        Inject(down);
        Release(PadEvent(button, false)!);
        return StepOutcome.Ok;
    }

    public StepOutcome PadDown(string button)
    {
        if (PadEvent(button, true) is not InputEvent down)
        {
            return UnknownPad(button);
        }
        Inject(down);
        return StepOutcome.Ok;
    }

    public StepOutcome PadUp(string button)
    {
        if (PadEvent(button, false) is not InputEvent up)
        {
            return UnknownPad(button);
        }
        Inject(up);
        return StepOutcome.Ok;
    }

    /// <summary>Holds a stick at (x, y), each -1 to 1 (y down is positive, as Godot reads a stick); (0, 0) lets it go.</summary>
    public StepOutcome PadStick(string stick, float x, float y)
    {
        bool left = stick == "left";
        Inject(new InputEventJoypadMotion
        {
            Axis = left ? JoyAxis.LeftX : JoyAxis.RightX,
            AxisValue = Mathf.Clamp(x, -1f, 1f)
        });
        Inject(new InputEventJoypadMotion
        {
            Axis = left ? JoyAxis.LeftY : JoyAxis.RightY,
            AxisValue = Mathf.Clamp(y, -1f, 1f)
        });
        return StepOutcome.Ok;
    }

    private static StepOutcome UnknownPad(string button) =>
        new(false, $"no controller button '{button}' (A, B, X, Y, LB, RB, LT, RT, Start, View, L3, R3, DpadUp, DpadDown, DpadLeft, DpadRight)");

    private static InputEvent? PadEvent(string button, bool pressed)
    {
        if (button is "LT" or "RT")
        {
            return new InputEventJoypadMotion
            {
                Axis = button == "LT" ? JoyAxis.TriggerLeft : JoyAxis.TriggerRight,
                AxisValue = pressed ? 1f : 0f
            };
        }
        JoyButton? index = button switch
        {
            "A" => JoyButton.A,
            "B" => JoyButton.B,
            "X" => JoyButton.X,
            "Y" => JoyButton.Y,
            "LB" => JoyButton.LeftShoulder,
            "RB" => JoyButton.RightShoulder,
            "Start" => JoyButton.Start,
            "View" => JoyButton.Back,
            "L3" => JoyButton.LeftStick,
            "R3" => JoyButton.RightStick,
            "DpadUp" => JoyButton.DpadUp,
            "DpadDown" => JoyButton.DpadDown,
            "DpadLeft" => JoyButton.DpadLeft,
            "DpadRight" => JoyButton.DpadRight,
            _ => null
        };
        return index is JoyButton b
            ? new InputEventJoypadButton
            {
                ButtonIndex = b,
                Pressed = pressed
            }
            : null;
    }

    public StepOutcome KeyDown(Key key)
    {
        _touchedKeys.Add(key);
        Inject(KeyEvent(key, true));
        return StepOutcome.Ok;
    }

    public StepOutcome KeyUp(Key key)
    {
        Inject(KeyEvent(key, false));
        return StepOutcome.Ok;
    }

    /// <summary>Points the build pointer at a world position on the ground.</summary>
    public StepOutcome AimAt(Vector3 world)
    {
        _root.Builder.PointerOverride = world;
        return StepOutcome.Ok;
    }

    /// <summary>Left button down now at the current aim; up at the start of the next frame.</summary>
    public StepOutcome Click(MouseButton button = MouseButton.Left, bool ctrl = false)
    {
        Vector2 screen = _root.Builder.PointerOverride is Vector3 world
            ? _root.Camera.UnprojectPosition(world)
            : _root.GetViewport().GetMousePosition();
        // A player cannot click outside the window; a scenario that does depends on luck.
        if (!_root.GetViewport().GetVisibleRect().HasPoint(screen))
        {
            return new StepOutcome(false, $"click at ({screen.X:0}, {screen.Y:0}) is outside the window");
        }
        Inject(MouseEvent(screen, true, button, ctrl));
        Release(MouseEvent(screen, false, button, ctrl));
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Drags with a mouse button (and Ctrl if asked) from one screen point to another: the
    /// pointer moves there and presses now, moves in even steps over the next frames, and
    /// releases on the frame after; the scenario waits until the release. Pushed through the
    /// viewport like real input, so the UI gets it first.
    /// </summary>
    public StepOutcome Drag(MouseButton button, bool ctrl, Vector2 from, Vector2 to, int frames)
    {
        if (Paused)
        {
            return new StepOutcome(false, "drag needs the game running");
        }
        frames = System.Math.Max(1, frames);
        MouseButtonMask mask = button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left;
        PushUi(DragMotion(from, from, 0, ctrl));
        PushUi(DragButton(button, true, from, ctrl));
        Vector2 last = from;
        for (int i = 1; i <= frames; i++)
        {
            Vector2 at = from.Lerp(to, i / (float)frames);
            _dragFrames.Enqueue(new List<InputEvent>
            {
                DragMotion(at, last, mask, ctrl)
            });
            last = at;
        }
        _dragFrames.Enqueue(new List<InputEvent>
        {
            DragButton(button, false, to, ctrl)
        });
        _waitFrames = frames + 1;
        return StepOutcome.Ok;
    }

    private static InputEventMouseMotion DragMotion(Vector2 at, Vector2 last, MouseButtonMask mask, bool ctrl)
    {
        return new InputEventMouseMotion
        {
            Position = at,
            GlobalPosition = at,
            Relative = at - last,
            ButtonMask = mask,
            CtrlPressed = ctrl
        };
    }

    private static InputEventMouseButton DragButton(MouseButton button, bool pressed, Vector2 at, bool ctrl)
    {
        return new InputEventMouseButton
        {
            ButtonIndex = button,
            Pressed = pressed,
            Position = at,
            GlobalPosition = at,
            CtrlPressed = ctrl
        };
    }

    /// <summary>
    /// Moves the pointer over a registered UI control and presses the left button there;
    /// released at the start of the next frame. Fails when the control is not on screen.
    /// </summary>
    public StepOutcome ClickUi(string id)
    {
        if (Ui.Find(id) is not Control control)
        {
            return new StepOutcome(false, $"no visible UI control '{id}'");
        }
        if (ScrollIntoView(control))
        {
            _scrolledUi.Add((control, true));
            return StepOutcome.Ok;
        }
        PointAt(control, click: true);
        return StepOutcome.Ok;
    }

    /// <summary>Moves the pointer over a control and, for a click, presses there (released next frame).</summary>
    private void PointAt(Control control, bool click)
    {
        Vector2 screen = Ui.ScreenCenter(control);
        PushUi(MotionEvent(screen));
        if (click)
        {
            PushUi(MouseEvent(screen, true));
            _pendingUiReleases.Add(MouseEvent(screen, false));
        }
    }

    /// <summary>
    /// Scrolls a control into view when a scroll container clips it (as a player scrolls to it).
    /// True when it scrolled: the layout settles by the next frame, when the click or hover lands.
    /// </summary>
    private static bool ScrollIntoView(Control control)
    {
        for (Node? node = control.GetParent(); node is not null; node = node.GetParent())
        {
            if (node is ScrollContainer scroll)
            {
                if (scroll.GetGlobalRect().Encloses(control.GetGlobalRect()))
                {
                    return false;
                }
                scroll.EnsureControlVisible(control);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Moves the pointer over a registered UI control and holds the left button down there for a
    /// number of frames, releasing on the last; the scenario waits until the release. Fails when
    /// the control is not on screen or a scroll container clips it (hover it first to scroll).
    /// </summary>
    public StepOutcome HoldUi(string id, int frames)
    {
        if (Ui.Find(id) is not Control control)
        {
            return new StepOutcome(false, $"no visible UI control '{id}'");
        }
        if (ScrollIntoView(control))
        {
            return new StepOutcome(false, $"'{id}' was scrolled out of view; hoverUi it first");
        }
        frames = System.Math.Max(1, frames);
        Vector2 screen = Ui.ScreenCenter(control);
        PushUi(MotionEvent(screen));
        PushUi(MouseEvent(screen, true));
        for (int i = 1; i < frames; i++)
        {
            _dragFrames.Enqueue(new List<InputEvent>());
        }
        _dragFrames.Enqueue(new List<InputEvent>
        {
            MouseEvent(screen, false)
        });
        _waitFrames = frames + 1;
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Picks an item of a registered picker (an OptionButton, or a segmented picker in either form) by
    /// its text, as choosing it from the picker's list or clicking its cell does. Fails when the
    /// control is not a visible picker or has no such item.
    /// </summary>
    public StepOutcome SelectUi(string id, string item)
    {
        if (Ui.Find(id) is SegmentedPicker segmented)
        {
            return segmented.Choose(item) ? StepOutcome.Ok : new StepOutcome(false, $"picker '{id}' has no item '{item}'");
        }
        if (Ui.Find(id) is not OptionButton picker)
        {
            return new StepOutcome(false, $"no visible picker '{id}'");
        }
        for (int i = 0; i < picker.ItemCount; i++)
        {
            if (picker.GetItemText(i) == item)
            {
                picker.Select(i);
                picker.EmitSignal(OptionButton.SignalName.ItemSelected, (long)i);
                return StepOutcome.Ok;
            }
        }
        return new StepOutcome(false, $"picker '{id}' has no item '{item}'");
    }

    /// <summary>Moves the pointer over a registered UI control (its hover state and tooltip follow).</summary>
    public StepOutcome HoverUi(string id)
    {
        if (Ui.Find(id) is not Control control)
        {
            return new StepOutcome(false, $"no visible UI control '{id}'");
        }
        if (ScrollIntoView(control))
        {
            _scrolledUi.Add((control, false));
            return StepOutcome.Ok;
        }
        PointAt(control, click: false);
        return StepOutcome.Ok;
    }

    /// <summary>
    /// Turns the mouse wheel over a registered UI control: positive ticks scroll down,
    /// negative up, one press and release each.
    /// </summary>
    public StepOutcome ScrollUi(string id, int ticks)
    {
        if (Ui.Find(id) is not Control control)
        {
            return new StepOutcome(false, $"no visible UI control '{id}'");
        }
        Vector2 screen = Ui.ScreenCenter(control);
        PushUi(MotionEvent(screen));
        MouseButton button = ticks >= 0 ? MouseButton.WheelDown : MouseButton.WheelUp;
        for (int i = 0; i < System.Math.Abs(ticks); i++)
        {
            foreach (bool pressed in new[] { true, false })
            {
                PushUi(new InputEventMouseButton
                {
                    ButtonIndex = button,
                    Pressed = pressed,
                    Factor = 1f,
                    Position = screen,
                    GlobalPosition = screen
                });
            }
        }
        return StepOutcome.Ok;
    }

    // ---- Time and capture ----------------------------------------------

    /// <summary>Lets frames pass; while paused, that means stepping them.</summary>
    public StepOutcome Wait(int frames)
    {
        if (Paused)
        {
            return Step(frames);
        }
        _waitFrames = frames;
        return StepOutcome.Ok;
    }

    public StepOutcome Snapshot(string label)
    {
        return new StepOutcome(true, null, new JsonObject
        {
            ["label"] = label,
            ["snapshot"] = StateSnapshot.Build(_app, this)
        });
    }

    /// <summary>
    /// Records a snapshot now and saves the viewport after this frame is drawn. With
    /// screenshots off (headless or --no-screenshots), it is a snapshot only.
    /// </summary>
    public StepOutcome Screenshot(string label)
    {
        if (!_screenshots)
        {
            var detail = Snapshot(label).Detail!.AsObject();
            detail["screenshot"] = "skipped";
            return new StepOutcome(true, null, detail);
        }

        Directory.CreateDirectory(_outputDir);
        string file = $"{++_screenshotCount:00}-{Sanitize(label)}.png";
        _screenshotPath = Path.Combine(_outputDir, file);
        _awaitingScreenshot = true;
        RenderingServer.FramePostDraw += CaptureScreenshot;
        return new StepOutcome(true, null, new JsonObject
        {
            ["label"] = label,
            ["file"] = file,
            ["snapshot"] = StateSnapshot.Build(_app, this)
        });
    }

    public StepOutcome Expect(string path, string op, JsonNode? expected, double tolerance)
    {
        JsonObject snapshot = StateSnapshot.Build(_app, this);
        bool exists = SnapshotPath.TryResolve(snapshot, path, out JsonNode? actual);
        bool passed = op switch
        {
            "exists" => exists == expected!.GetValue<bool>(),
            "equals" => exists && SnapshotPath.JsonEquals(actual, expected),
            "notEquals" => !exists || !SnapshotPath.JsonEquals(actual, expected),
            "gte" => Compare(actual, expected, (a, e) => a >= e),
            "lte" => Compare(actual, expected, (a, e) => a <= e),
            "approx" => Compare(actual, expected, (a, e) => System.Math.Abs(a - e) <= tolerance),
            "matches" => exists && actual is JsonValue value && value.TryGetValue(out string? text)
                && System.Text.RegularExpressions.Regex.IsMatch(text, expected!.GetValue<string>()),
            _ => false
        };

        string actualText = exists ? actual?.ToJsonString() ?? "null" : "(missing)";
        string expectedText = expected?.ToJsonString() ?? "null";
        var detail = new JsonObject
        {
            ["path"] = path,
            ["operator"] = op,
            ["expected"] = expected?.DeepClone(),
            ["actual"] = exists ? actual?.DeepClone() : "(missing)",
            ["passed"] = passed
        };
        string? message = passed ? null : $"expected {path} {op} {expectedText}, actual {actualText}";
        return new StepOutcome(passed, message, detail);
    }

    // ---- Helpers ---------------------------------------------------------

    private void CaptureScreenshot()
    {
        RenderingServer.FramePostDraw -= CaptureScreenshot;
        Image image = _app.GetViewport().GetTexture().GetImage();
        Error error = image.SavePng(_screenshotPath!);
        if (error != Error.Ok)
        {
            GD.PushError($"Screenshot save failed ({error}): {_screenshotPath}");
        }
        _awaitingScreenshot = false;
    }

    private static bool Compare(JsonNode? actual, JsonNode? expected, System.Func<double, double, bool> test)
    {
        return SnapshotPath.TryNumber(actual, out double a)
            && SnapshotPath.TryNumber(expected, out double e)
            && test(a, e);
    }

    // Running: deliver now. Paused: queue for the next step.
    private void Inject(InputEvent inputEvent)
    {
        if (Paused)
        {
            _queuedInput.Add(inputEvent);
            return;
        }
        DeliverNow(new List<InputEvent>
        {
            inputEvent
        });
    }

    // Running: release at the start of the next frame. Paused: release in the step after next.
    private void Release(InputEvent inputEvent)
    {
        if (Paused)
        {
            _deferredInput.Add(inputEvent);
        }
        else
        {
            _pendingReleases.Add(inputEvent);
        }
    }

    private static void DeliverNow(List<InputEvent> events)
    {
        if (events.Count == 0)
        {
            return;
        }

        // Godot buffers injected events until its next input flush; flushing now
        // delivers them in this frame.
        foreach (InputEvent inputEvent in events)
        {
            Input.ParseInputEvent(inputEvent);
        }
        Input.FlushBufferedEvents();
        DisposeAll(events);
    }

    /// <summary>
    /// Lets go of delivered events' C# wrappers at once. Godot holds its own reference while it still
    /// needs an event; a wrapper left for the garbage collector can instead be finalized while the
    /// engine shuts down, racing its own cleanup of the same object and crashing the process.
    /// </summary>
    private static void DisposeAll(List<InputEvent> events)
    {
        foreach (InputEvent inputEvent in events)
        {
            inputEvent.Dispose();
        }
    }

    private static InputEventKey KeyEvent(Key key, bool pressed)
    {
        return new InputEventKey
        {
            Keycode = key,
            PhysicalKeycode = key,
            Pressed = pressed
        };
    }

    /// <summary>
    /// Delivers a pointer event straight to the viewport, so the GUI picks and hovers by
    /// it in headless runs too (where events parsed through Input never reach the GUI).
    /// </summary>
    private void PushUi(InputEvent inputEvent)
    {
        _app.GetViewport().PushInput(inputEvent);
        // Delivered at once; see DisposeAll.
        inputEvent.Dispose();
    }

    private static InputEventMouseMotion MotionEvent(Vector2 screen)
    {
        return new InputEventMouseMotion
        {
            Position = screen,
            GlobalPosition = screen
        };
    }

    private static InputEventMouseButton MouseEvent(Vector2 screen, bool pressed, MouseButton button = MouseButton.Left, bool ctrl = false)
    {
        return new InputEventMouseButton
        {
            ButtonIndex = button,
            Pressed = pressed,
            CtrlPressed = ctrl,
            Position = screen,
            GlobalPosition = screen
        };
    }

    private static string Sanitize(string label)
    {
        var chars = label.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '-' && chars[i] != '_')
            {
                chars[i] = '-';
            }
        }
        return new string(chars);
    }
}
