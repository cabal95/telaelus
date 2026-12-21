using System.Linq;
using System.Collections.Generic;
using Telaelus.Presentation.Space;
using Telaelus.Presentation.Ui;
using Telaelus.Sim;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;
using Telaelus.Testing;
using System.Threading.Tasks;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// One game, created by <see cref="AppRoot"/> for New Game or a loaded save. It owns the session (the
/// home planet's sim and the home system's) and the presentation, reads input into per-tick intent,
/// steps the session on a fixed clock (standing still while the game menu or a save or load dialog
/// is open), mirrors the context the player is in onto visible nodes (the planet's views, or the
/// space view), and autosaves as often as the Autosave setting says (game minutes of play).
/// </summary>
public partial class GameRoot : Node3D
{
    private Session _session = null!;
    private Simulation _sim = null!;
    private SpaceView _spaceView = null!;
    private FlightHud _flightHud = null!;
    private ScreenFade _fade = null!;
    private WorldEnvironment _environment = null!;
    private Godot.Environment _planetEnvironment = null!;
    private readonly List<CanvasItem> _planetOverlays = new();
    private readonly List<Node3D> _planetNodes = new();
    private readonly Dictionary<GodotObject, bool> _shownBeforeSpace = new();
    private bool _throttleZero;

    /// <summary>How the mouse turns the ship: the stick, or Direct motion (space.md, "Controls").</summary>
    public FlightStick Stick { get; } = new(UserSettings.Current.Flight);

    /// <summary>Sim ticks the scenario's <c>fire</c> command still holds the trigger for.</summary>
    public int FireTicks { get; set; }
    private bool _cruisePress;

    /// <summary>The AI ship whose speed F holds the throttle at; null when not matching.</summary>
    public Telaelus.Sim.Space.AiShip? Matching { get; private set; }
    private Location? _shownLocation;
    private AwaySummary _awaySummary = null!;
    private StationPanel _stationPanel = null!;
    private DockState _shownDock;

    // A landing's catch-up (Session.CatchUp) running on a background task, and how it shows.
    private bool _catchingUp;
    private Task<AwayReport?>? _catchUp;
    private volatile float _catchUpProgress;
    private double _catchUpSeconds;
    private LoadingScreen? _landingScreen;
    private Texture2D? _lastSpaceFrame;
    private AwayReport? _summaryAfterFade;

    // A session handed over by the game before this one (a landing on another planet) and its
    // presentation; and, in the game handing it over, that it has (so it neither steps nor disposes it).
    private Session? _handed;
    private System.Text.Json.Nodes.JsonObject? _handedPresentation;
    private bool _handingOff;

    /// <summary>How long a catch-up runs in the dark before the "Landing" screen shows.</summary>
    private const double LandingScreenAfter = 0.2;

    /// <summary>The least catch-up (1 minute of game time) that shows the "While you were away" summary.</summary>
    public const int SummaryAfterTicks = 60 * Session.TicksPerSecond;
    private readonly SimClock _clock = new(30.0); // 30 Hz simulation tick

    private PlayerView _playerView = null!;
    private WalkMarker _walkMarker = null!;
    private PointerRing _pointer = null!;
    private ChoiceDialog _choice = null!;
    private Trainer _trainer = null!;
    private CameraRig _camera = null!;
    private ResourceFieldViews _fieldViews = null!;
    private BuildingViews _buildingViews = null!;
    private PodLiftoffs _podLiftoffs = null!;
    private TruckViews _truckViews = null!;
    private SiteViews _siteViews = null!;
    private RoadViews _roadViews = null!;
    private DisplayStandViews _standViews = null!;
    private BuildController _buildController = null!;
    private DebugOverlay _debug = null!;
    private TopBar _topBar = null!;
    private HintOverlay _hint = null!;
    private ScoutingHud _scoutingHud = null!;
    private Notifications _notifications = null!;
    private Minimap _minimap = null!;
    private readonly System.Collections.Generic.List<SimEvent> _happened = new();
    private InventoryPanel _inventory = null!;
    private ResearchTree _researchTree = null!;
    private FieldDetail _fieldDetail = null!;
    private FieldPictures _fieldPictures = null!;
    private BuildingPictures _buildingPictures = null!;
    private readonly ResourcePins _pins = new();
    private NetworkView _network = null!;
    private DialogHost _dialogs = null!;
    private BuildMenu _buildMenu = null!;
    private BuildingDetail _buildingDetail = null!;
    private ResourceIcons _icons = null!;
    private TerrainView _terrainView = null!;
    private PerfMonitor _perf = null!;
    private DirectionalLight3D _light = null!;
    private readonly System.Diagnostics.Stopwatch _simWatch = new();
    private MouseButton? _dragButton; // the button holding a camera drag, if any

    // Read-only access for the testing code (scenario runner and live channel).
    public Simulation Sim => _sim;
    public Session Session => _session;
    public AwaySummary AwaySummary => _awaySummary;

    /// <summary>Whether a landing's catch-up is running: the game takes no input and nothing steps.</summary>
    public bool CatchingUp => _catchingUp || _handingOff;
    public SpaceView SpaceView => _spaceView;
    public FlightHud FlightHud => _flightHud;
    public StationPanel StationPanel => _stationPanel;
    public CameraRig Camera => _camera;
    public BuildController Builder => _buildController;
    public ResourceFieldViews FieldViews => _fieldViews;
    public TerrainView Terrain => _terrainView;
    public PerfMonitor Perf => _perf;
    public DialogHost Dialogs => _dialogs;
    public BuildMenu BuildMenu => _buildMenu;
    public BuildingDetail BuildingDetail => _buildingDetail;
    public ResourceIcons Icons => _icons;
    public NetworkView Network => _network;

    /// <summary>Whether the startup pictures (resource icons, field and building pictures) are drawn.</summary>
    public bool PicturesReady => _icons.IsReady && _fieldPictures.IsReady && _buildingPictures.IsReady;
    public DebugOverlay Debug => _debug;
    public TopBar TopBar => _topBar;
    public HintOverlay Hint => _hint;
    public ScoutingHud ScoutingHud => _scoutingHud;
    public Notifications Notifications => _notifications;
    public Minimap Minimap => _minimap;
    public PointerRing Pointer => _pointer;
    public ChoiceDialog Choice => _choice;
    public Trainer Trainer => _trainer;

    /// <summary>Whether this new game asks "Learn to play?" once it opens (the first New Game on a machine).</summary>
    public bool AskTrainer { get; set; }

    /// <summary>Whether a new game starts the trainer at once, without asking (the main menu's Learn to Play).</summary>
    public bool StartTrainer { get; set; }

    /// <summary>Whether a new game starts in space, with the ship at the launch point (temporary, for testing the space work).</summary>
    public bool StartInSpace { get; set; }
    public InventoryPanel Inventory => _inventory;
    public ResearchTree ResearchTree => _researchTree;
    public FieldDetail FieldDetail => _fieldDetail;

    private int _seed;
    private SaveFile? _save;
    private GameMenu _gameMenu = null!;
    private SaveDialog _saveDialog = null!;
    private LoadDialog _loadDialog = null!;
    private OptionsDialog _optionsDialog = null!;
    private Image? _menuThumbnail;

    /// <summary>The app the game belongs to (saving, loading, and the way back to the menu).</summary>
    public AppRoot App { get; private set; } = null!;

    /// <summary>Game seconds played (sim time), carried through saves.</summary>
    public double PlayTime { get; private set; }

    /// <summary>The play time when last saved or loaded.</summary>
    public double SavedPlayTime { get; private set; }

    /// <summary>Whether there is play since the last save (or the start): leaving asks first.</summary>
    public bool HasUnsavedProgress => PlayTime - SavedPlayTime > 1.0;

    public GameMenu GameMenu => _gameMenu;
    public SaveDialog SaveDialog => _saveDialog;
    public LoadDialog LoadDialog => _loadDialog;

    public OptionsDialog OptionsDialog => _optionsDialog;

    /// <summary>Seconds of play between autosaves, from the setting; 0 for none.</summary>
    public static double AutosaveSeconds => UserSettings.Current.Gameplay.AutosaveMinutes * 60.0;

    /// <summary>Whether the window is in the background with Pause in the background on: the game stands still.</summary>
    public bool Backgrounded { get; set; }

    /// <summary>
    /// Sets up a game before it enters the tree: its world's seed (or the save it is loaded from), the
    /// app, and the pictures every game shares.
    /// </summary>
    public void Initialize(AppRoot app, int seed, SaveFile? save, ResourceIcons icons, BuildingPictures buildingPictures, FieldPictures fieldPictures)
    {
        App = app;
        _seed = seed;
        _save = save;
        _icons = icons;
        _buildingPictures = buildingPictures;
        _fieldPictures = fieldPictures;
    }

    /// <summary>
    /// Sets up a game that takes over a live session from the game before it, after a landing on
    /// another planet: every view is built for one planet's sim, so a new planet gets a new game.
    /// The pins, zoom, minimap, trainer step, and play time carry over, and the summary of the
    /// landing's catch-up, if any, opens once the planet fades in.
    /// </summary>
    public void Continue(AppRoot app, Session session, System.Text.Json.Nodes.JsonObject? presentation, double playTime, double savedPlayTime,
        AwayReport? summary, ResourceIcons icons, BuildingPictures buildingPictures, FieldPictures fieldPictures)
    {
        Initialize(app, session.Home.World.Seed, null, icons, buildingPictures, fieldPictures);
        _handed = session;
        _handedPresentation = presentation;
        PlayTime = playTime;
        SavedPlayTime = savedPlayTime;
        _summaryAfterFade = summary;
    }

    public override void _Ready()
    {
        _session = _handed is Session handed ? handed
            : _save is SaveFile save ? Session.FromSave(save.Sim, save.Session)
            : StartInSpace ? Session.NewInSpace(_seed)
            : Session.NewOnPlanet(_seed);
        _sim = _session.Planet;
        _session.Happened += OnSessionEvent;
        BuildWorld();
        BuildSpace();
        _trainer = new Trainer(this);
        _notifications.StepCloseRequested += AskStopTrainer;
        UserSettings.Changed += ApplySettings;
        ApplySettings(UserSettings.Current);
        if (_handed is not null)
        {
            ApplyPresentation(_handedPresentation);
            _handedPresentation = null;
            // What this planet holds (an outpost kit's Iron) and has discovered pins itself, while there is room.
            foreach ((ResourceType type, float amount) in _sim.Stockpile)
            {
                if (amount > 0f)
                {
                    _pins.AutoPin(type);
                }
            }
            PinDiscovered(fresh: false);
            _fade.FadeFromBlack();
        }
        else if (_save is SaveFile loaded)
        {
            ApplyPresentation(loaded.Presentation);
            PlayTime = loaded.Header.PlayTimeSeconds;
            SavedPlayTime = PlayTime;
        }
        else
        {
            PinDiscovered(fresh: false);
        }
        if (_handed is not null)
        {
            // A landing elsewhere: no new game questions.
        }
        else if (_save is null && StartTrainer)
        {
            // Learn to Play answers the first New Game's question too.
            AskedTrainer();
            _trainer.Start();
        }
        else if (_save is null && AskTrainer)
        {
            AskedTrainer();
            AskStartTrainer();
        }
        _save = null;
        ShowLocation();
    }

    /// <summary>
    /// The game as a save: its header (the seed is Home's; ships launched and buildings count every
    /// planet), Home's state and the session's (every other planet's), and the pins and zoom.
    /// </summary>
    public SaveFile MakeSave()
    {
        return new SaveFile
        {
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version,
                GameVersion = AppRoot.GameVersion,
                SavedAt = System.DateTime.Now.ToString("s", System.Globalization.CultureInfo.InvariantCulture),
                PlayTimeSeconds = PlayTime,
                Seed = _session.Home.World.Seed,
                ShipsLaunched = _session.Planets.Values.Sum(p => p.ShipsLaunched),
                Buildings = _session.Planets.Values.Sum(p => p.Buildings.Count)
            },
            Sim = _session.Home.Save(),
            Session = _session.Save(),
            Presentation = MakePresentation()
        };
    }

    /// <summary>The presentation's part of a save: the pins, zoom, trainer step, and minimap.</summary>
    private System.Text.Json.Nodes.JsonObject MakePresentation()
    {
        return new System.Text.Json.Nodes.JsonObject
        {
            ["pins"] = new System.Text.Json.Nodes.JsonArray(_pins.Pinned.Select(t => (System.Text.Json.Nodes.JsonNode)t.ToString()).ToArray()),
            ["zoom"] = _camera.ZoomLevel,
            ["trainer"] = _trainer.Step,
            ["minimap"] = new System.Text.Json.Nodes.JsonObject
            {
                ["shown"] = _minimap.Shown,
                ["scale"] = _minimap.MapScale
            }
        };
    }

    private void ApplyPresentation(System.Text.Json.Nodes.JsonObject? presentation)
    {
        if (presentation is null)
        {
            return;
        }
        if (presentation["pins"] is System.Text.Json.Nodes.JsonArray pins)
        {
            var types = new List<ResourceType>();
            foreach (System.Text.Json.Nodes.JsonNode? pin in pins)
            {
                if (pin is not null && System.Enum.TryParse(pin.GetValue<string>(), out ResourceType type))
                {
                    types.Add(type);
                }
            }
            _pins.SetAll(types);
        }
        if (presentation["zoom"] is System.Text.Json.Nodes.JsonNode zoom)
        {
            _camera.ZoomTo(zoom.GetValue<float>());
        }
        if (presentation["minimap"] is System.Text.Json.Nodes.JsonObject minimap)
        {
            if (minimap["shown"] is System.Text.Json.Nodes.JsonNode shown)
            {
                _minimap.Shown = shown.GetValue<bool>();
            }
            if (minimap["scale"] is System.Text.Json.Nodes.JsonNode scale)
            {
                _minimap.SetScale(scale.GetValue<int>());
            }
        }
        if (presentation["trainer"] is System.Text.Json.Nodes.JsonNode step)
        {
            _trainer.Start(step.GetValue<int>());
        }
    }

    /// <summary>
    /// Pins what the world has discovered so far, in table order, while there is room: a new world
    /// discovers what lies around the HQ quietly, so those pin themselves first. Fresh clears the
    /// pins before (a test's new map).
    /// </summary>
    public void PinDiscovered(bool fresh)
    {
        if (fresh)
        {
            _pins.SetAll(System.Array.Empty<ResourceType>());
        }
        foreach (ResourceType type in System.Enum.GetValues<ResourceType>())
        {
            if (_sim.IsDiscovered(type))
            {
                _pins.AutoPin(type);
            }
        }
    }

    /// <summary>Asks "Learn to play?" (a new game's first time on this machine).</summary>
    public void AskStartTrainer()
    {
        _choice.Ask("Welcome", "Learn to play? The trainer shows you the controls, one step at a time.",
            "Start trainer", () => _trainer.Start(), "Skip", () => { });
    }

    private void AskStopTrainer()
    {
        _choice.Ask("Trainer", "Stop the trainer? Learn to Play on the main menu starts it again.",
            "Stop", _trainer.Stop, "Keep going", () => { });
    }

    /// <summary>Marks the game saved now (no unsaved progress).</summary>
    public void MarkSaved()
    {
        SavedPlayTime = PlayTime;
    }

    /// <summary>A 320 x 180 picture of the game as last drawn, for a save's thumbnail (null headless).</summary>
    public Image? CaptureThumbnail()
    {
        if (DisplayServer.GetName() == "headless")
        {
            return null;
        }
        Image image = GetViewport().GetTexture().GetImage();
        image.Resize(320, 180, Image.Interpolation.Bilinear);
        return image;
    }

    /// <summary>The thumbnail for a save from the game menu: the game as it was when the menu opened.</summary>
    public Image? SaveThumbnail => _menuThumbnail ?? CaptureThumbnail();

    /// <summary>Opens the game menu (Escape with nothing else open), keeping the frame behind it as the thumbnail.</summary>
    public void OpenGameMenu(string status = "")
    {
        if (_dialogs.Current is null)
        {
            _menuThumbnail = CaptureThumbnail();
        }
        _dialogs.Open(_gameMenu);
        _gameMenu.SetStatus(status);
    }

    /// <summary>
    /// On the way out, finishes .NET's pending finalizers while the engine is still whole: a C# wrapper
    /// finalized during Godot's own C# cleanup races it over the same object and crashes the process.
    /// Twice, for objects that the first round's finalizers let go.
    /// </summary>
    /// <summary>Puts the flight, camera, and gameplay settings into effect (at the start and on each change).</summary>
    private void ApplySettings(Settings before)
    {
        Settings now = UserSettings.Current;
        if (now.Flight != Stick.Settings)
        {
            Stick.Apply(now.Flight);
        }
        _flightHud.ControlsLine = now.Gameplay.ControlsLine;
    }

    /// <summary>One wheel step's zoom, by the Zoom speed and Invert zoom settings: positive zooms out.</summary>
    private static float ZoomStep()
    {
        CameraSettings camera = UserSettings.Current.Camera;
        return camera.ZoomSpeed * (camera.InvertZoom ? -1f : 1f);
    }

    /// <summary>A New Game has asked about the trainer (or Learn to Play answered it): it is not asked again.</summary>
    private static void AskedTrainer()
    {
        UserSettings.Update(s => s with
        {
            Gameplay = s.Gameplay with
            {
                AskTrainer = false
            }
        });
    }

    public override void _ExitTree()
    {
        UserSettings.Changed -= ApplySettings;
        Telaelus.Testing.ShutdownTrace.Mark("GameRoot: exit tree");
        for (int round = 0; round < 2; round++)
        {
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
        }
        Telaelus.Testing.ShutdownTrace.Mark("GameRoot: finalizers done");
        Input.MouseMode = Input.MouseModeEnum.Visible;
        // A catch-up still stepping the planet must finish before the session goes.
        _catchUp?.Wait();
        if (!_handingOff)
        {
            _session.Dispose();
        }
    }

    public override void _Process(double delta)
    {
        if (_handingOff)
        {
            return;
        }
        if (_catchingUp)
        {
            FollowCatchUp(delta);
            return;
        }
        if (_summaryAfterFade is AwayReport waiting && !_fade.Covering)
        {
            _summaryAfterFade = null;
            _awaySummary.Show(waiting, _sim, _icons, _buildingPictures);
        }
        // A modal takes all input, so the world reads none; so does the chat line while it is open.
        bool worldInput = !_dialogs.CapturesWorldInput && !_chat.IsOpen;
        bool inSpace = _session.Location == Location.Space;
        _chat.Place(inSpace);
        _sim.Intent = new PlayerIntent
        {
            Harvest = !inSpace && worldInput && Input.IsPhysicalKeyPressed(Key.E)
        };

        // The game menu and the save and load dialogs stand the game still.
        bool paused = _dialogs.Current?.PausesGame == true || Backgrounded;
        int steps = paused ? 0 : _clock.Advance(delta);
        if (inSpace && !FlyingFree(_session.System))
        {
            // A ride needs the player's ship flying free: not cruising, not docking; so does a match.
            _spaceView.Ride(null);
            Matching = null;
        }
        if (!inSpace)
        {
            Matching = null;
        }
        // The stick turns the ship only while flight input reaches it: no dialog, no ride, not
        // cruising, docking, or docked. Otherwise it waits at the center; inside the centering zone it
        // drifts home.
        if (inSpace && worldInput && _dialogs.Current is null && _spaceView.Ridden is null && Steerable(_session.System))
        {
            Stick.Drift((float)delta);
        }
        else
        {
            Stick.Center();
        }
        if (inSpace && steps > 0)
        {
            _session.System.Intent = ReadShipIntent(worldInput && _spaceView.Ridden is null);
        }
        // The overlay and --ai-timing time the space AI; nothing in the sim reads the times.
        bool aiTiming = inSpace && (_debug.Shown || AiTimingLog.Enabled);
        _session.System.AiStats.Timing = aiTiming;
        double aiMicros = 0;
        _simWatch.Restart();
        double before = PlayTime;
        for (int i = 0; i < steps; i++)
        {
            _session.Step(_clock.FixedDelta);
            PlayTime += _clock.FixedDelta;
            if (aiTiming)
            {
                foreach (double micros in _session.System.AiStats.LastTickMicros)
                {
                    aiMicros += micros;
                }
            }
        }
        _perf.AiMs = aiTiming ? aiMicros / 1000.0 : null;
        if (aiTiming)
        {
            AiTimingLog.Record(_session.System.AiStats.LastSecond);
        }
        if (steps > 0)
        {
            _throttleZero = false;
            _cruisePress = false;
            FireTicks = System.Math.Max(0, FireTicks - steps);
        }
        // A wreck towed to a planet owes its catch-up as a landing does.
        if (_session.CatchUpTicks > 0 && !_catchingUp && !_handingOff)
        {
            StartCatchUp();
        }
        double every = AutosaveSeconds;
        if (steps > 0 && every > 0 && System.Math.Floor(PlayTime / every) > System.Math.Floor(before / every))
        {
            App.Autosave();
        }
        _perf.SimMs = _simWatch.Elapsed.TotalMilliseconds;

        ShowLocation();
        ShowWreckNotice();
        if (_session.Location == Location.Space)
        {
            Input.MouseMode = _dialogs.Current is null && DisplayServer.GetName() != "headless"
                ? Input.MouseModeEnum.Captured
                : Input.MouseModeEnum.Visible;
            FollowDock();
            _spaceView.Sync(_clock.Alpha, (float)delta);
            _flightHud.Refresh(_session.System, _spaceView, _session.CannotLand, _session.Hold, Matching, Stick);
            // The planet's toasts (the launch's among them) wait, faded out, until the player is back on the planet.
            ShowHappened();
            _notifications.Paused = true;
            _notifications.Covered = true;
            _dialogs.PanelTop = TopBar.Height;
            _dialogs.PlacementTip.HideTip();
            _debug.Refresh(_sim, _perf, SpaceDebugLine(), AiDebugLine());
            return;
        }

        _playerView.UpdateFrom(_sim.Player.Position, _sim.Player.Heading, delta, _sim.Scouting);
        _walkMarker.Sync(_sim.Player, delta);
        _camera.SetTarget(_sim.Player.Position);
        DayLight.Apply(_light, _sim.TimeOfDay, _sim.Planet.Day);
        _fieldViews.Sync(_sim, _terrainView);
        _buildingViews.Sync(ExploredBuildings());
        _truckViews.Sync(_sim, delta);
        _siteViews.Sync(_sim);
        _roadViews.Sync(_sim);
        _standViews.Sync(_sim, delta);
        _topBar.Refresh(_sim, _dialogs.UiSize);
        _hint.Refresh(_sim, _dialogs.UiSize);
        _scoutingHud.Refresh(_sim, _dialogs.UiSize);
        _notifications.Paused = paused;
        _notifications.Covered = _dialogs.CapturesWorldInput;
        _minimap.Visible = _minimap.Shown && !_dialogs.CapturesWorldInput;
        _notifications.Top = _minimap.Visible ? Minimap.Bottom : TopBar.Height + UiTheme.Gap;
        _notifications.Refresh(_sim, _dialogs.UiSize);
        _minimap.Refresh(_sim, _dialogs.UiSize);
        ShowHappened();
        _trainer.Update(delta);
        _debug.Refresh(_sim, _perf);
        _dialogs.PanelTop = TopBar.Height;
        _buildController.Focused = _dialogs.Current == _buildingDetail ? _buildingDetail.Building : null;
        _buildController.FocusedField = _dialogs.Current == _fieldDetail ? _fieldDetail.Field : null;
        UpdatePlacementTip();
    }

    /// <summary>The placed buildings standing on explored cells (only debug placement can put one elsewhere).</summary>
    private List<Building> ExploredBuildings()
    {
        var shown = new List<Building>(_sim.Buildings.Count);
        foreach (Building building in _sim.Buildings)
        {
            (int x, int z) = (building.AnchorX, building.AnchorZ);
            if (_sim.IsExplored(Simulation.MapCellOf(x), Simulation.MapCellOf(z)))
            {
                shown.Add(building);
            }
        }
        return shown;
    }

    /// <summary>
    /// While a camera drag is held, its motion and release are followed from here, before the UI,
    /// so the drag keeps going when the pointer crosses a panel. A press that never moved past the
    /// drag threshold is a click: the player walks to the ground under the pointer.
    /// </summary>
    public override void _Input(InputEvent @event)
    {
        if (_dragButton is not MouseButton button)
        {
            return;
        }
        if (@event is InputEventMouseMotion motion)
        {
            _camera.DragTo(motion.Position);
        }
        else if (@event is InputEventMouseButton mb && !mb.Pressed && mb.ButtonIndex == button)
        {
            bool click = !_camera.Dragging;
            _camera.CancelDrag();
            _dragButton = null;
            if (click && !_dialogs.CapturesWorldInput && _buildController.PointerGround() is Vector3 ground)
            {
                _sim.WalkTo(ground.X, ground.Z);
            }
        }
    }

    /// <summary>Whether the player is inside the view and not under an open panel.</summary>
    private bool PlayerOnScreen()
    {
        Rect2 view = GetViewport().GetVisibleRect();
        Vector2 at = _camera.UnprojectPosition(_sim.Player.Position);
        return view.HasPoint(at) && !(_dialogs.PanelScreenRect() is Rect2 panel && panel.HasPoint(at));
    }

    /// <summary>The ground rectangle the detached camera's center stays in: the explored area's bounding box.</summary>
    private Rect2? CameraBounds()
    {
        if (_sim.ExploredBounds is not (int minX, int minZ, int maxX, int maxZ))
        {
            return null;
        }
        float cell = Simulation.FineCellsPerMapCell;
        return new Rect2(minX * cell, minZ * cell, (maxX - minX + 1) * cell, (maxZ - minZ + 1) * cell);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_catchingUp)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (OpenChat(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is InputEventKey { Pressed: true, Echo: false } escape && escape.PhysicalKeycode == Key.Escape
            && _dialogs.Current is null && !_buildController.InBuildMode)
        {
            OpenGameMenu();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_session.Location == Location.Space)
        {
            FlightInput(@event);
            return;
        }
        // A press over the world with the right button, or the left with Ctrl, drags the map, or
        // released where it was pressed, walks there (see _Input).
        if (@event is InputEventMouseButton press && press.Pressed && _dragButton is null
            && (press.ButtonIndex == MouseButton.Right || (press.ButtonIndex == MouseButton.Left && press.CtrlPressed)))
        {
            _dragButton = press.ButtonIndex;
            _camera.BeginDrag(press.Position);
            return;
        }
        if (@event is InputEventKey space && space.Pressed && !space.Echo && space.PhysicalKeycode == Key.Space)
        {
            _dragButton = null;
            _camera.ReturnToPlayer(PlayerOnScreen());
            return;
        }
        if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                _camera.Zoom(-ZoomStep()); // zoom in
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                _camera.Zoom(ZoomStep()); // zoom out
            }
        }
        else if (@event is InputEventKey f3 && f3.Pressed && !f3.Echo && f3.PhysicalKeycode == Key.F3)
        {
            _debug.Shown = !_debug.Shown;
        }
        else if (@event is InputEventKey b && b.Pressed && !b.Echo && b.PhysicalKeycode == Key.B)
        {
            OpenBuildMenu();
        }
        else if (@event is InputEventKey l && l.Pressed && !l.Echo && l.PhysicalKeycode == Key.L && _session.Scouting)
        {
            _session.TryLaunch();
        }
        else if (@event is InputEventKey i && i.Pressed && !i.Echo && i.PhysicalKeycode == Key.I)
        {
            ToggleInventory();
        }
        else if (@event is InputEventKey t && t.Pressed && !t.Echo && t.PhysicalKeycode == Key.T)
        {
            OpenResearchTree();
        }
        else if (@event is InputEventKey m && m.Pressed && !m.Echo && m.PhysicalKeycode == Key.M)
        {
            _minimap.Shown = !_minimap.Shown;
        }
        else if (@event is InputEventKey n && n.Pressed && !n.Echo && n.PhysicalKeycode == Key.N)
        {
            _network.OverlayShown = !_network.OverlayShown;
        }
    }

    /// <summary>
    /// Opens the build menu, leaving build mode. While scouting there is nothing to build: B
    /// deploys an Outpost Kit from the hold instead (nothing with none aboard).
    /// </summary>
    public void OpenBuildMenu()
    {
        _buildController.Cancel();
        if (_session.Scouting)
        {
            if (_session.HasOutpostKit)
            {
                _buildController.SelectKit();
            }
            return;
        }
        _dialogs.Open(_buildMenu);
    }

    /// <summary>Opens the research tree, leaving build mode (nothing while scouting: there is no base to research at).</summary>
    public void OpenResearchTree()
    {
        if (_session.Scouting)
        {
            return;
        }
        _buildController.Cancel();
        _dialogs.Open(_researchTree);
    }

    /// <summary>Opens the inventory panel, or closes it when it is open.</summary>
    public void ToggleInventory()
    {
        if (_dialogs.Current == _inventory)
        {
            _dialogs.Close(_inventory);
        }
        else
        {
            _dialogs.Open(_inventory);
        }
    }

    /// <summary>Shows the placement tooltip beside the pointer while a building is selected.</summary>
    /// <summary>The deposit of the worked-out cell under the pointer, when nothing stands or lies on it.</summary>
    private ResourceType? WorkedOutUnderPointer()
    {
        if (_buildController.PointedCell() is not (int x, int z) || _sim.FieldAt(x, z) is not null || _sim.BuildingAt(x, z) is not null)
        {
            return null;
        }
        return _sim.WorkedOut.TryGetValue((Simulation.MapCellOf(x), Simulation.MapCellOf(z)), out ResourceType deposit) ? deposit : null;
    }

    /// <summary>How near (in screen pixels) the pointer must be to a truck to hover it.</summary>
    private const float TruckHoverPixels = 28f;

    /// <summary>Shows what happened in the sim since the last frame as toasts, bursts merged.</summary>
    private void ShowHappened()
    {
        if (_happened.Count == 0)
        {
            return;
        }
        foreach (SimEvent e in _happened)
        {
            if (e.Kind == SimEventKind.Discovered)
            {
                _pins.AutoPin(e.Resource);
            }
            if (e.Kind is SimEventKind.CargoLaunched or SimEventKind.StationCoreLaunched
                && _sim.Buildings.FirstOrDefault(b => b.Id == e.BuildingId) is Building launcher)
            {
                _podLiftoffs.Launch(launcher);
            }
        }
        foreach (Toastable toast in NotificationText.For(_happened, _sim, _icons, _buildingPictures))
        {
            _notifications.Show(toast.Style, toast.Icon, toast.Title, toast.Detail);
        }
        _happened.Clear();
    }

    private void UpdatePlacementTip()
    {
        if (_dialogs.CapturesWorldInput)
        {
            _dialogs.PlacementTip.HideTip();
            return;
        }
        if (!_buildController.InBuildMode)
        {
            // Outside build mode the same tooltip names the truck under the pointer.
            Vector2 screen = _buildController.PointerScreen();
            if (_buildController.PointingAtWorld && _truckViews.TruckAt(_sim, _camera, screen, TruckHoverPixels) is Truck truck)
            {
                var lines = new List<TipLine>
                {
                    new("Truck", UiTheme.Accent),
                    new(TruckText.State(truck))
                };
                _dialogs.PlacementTip.ShowAt(_dialogs.ToUi(screen) + new Vector2(28f, 28f), lines, _dialogs.UiSize);
            }
            else if (WorkedOutUnderPointer() is ResourceType deposit)
            {
                var lines = new List<TipLine>
                {
                    new("Worked-out " + ResourceDefs.For(deposit).Name, UiTheme.Accent)
                };
                _dialogs.PlacementTip.ShowAt(_dialogs.ToUi(screen) + new Vector2(28f, 28f), lines, _dialogs.UiSize);
            }
            else
            {
                _dialogs.PlacementTip.HideTip();
            }
            return;
        }
        // Below and to the right of the pointer, clear of the ghost under it.
        Vector2 point = _dialogs.ToUi(_buildController.PointerScreen()) + new Vector2(28f, 28f);
        _dialogs.PlacementTip.ShowAt(point, _buildController.PlacementLines(), _dialogs.UiSize);
    }

    // ---- Space -----------------------------------------------------------------

    /// <summary>The space view, its HUD, and the fade between the planet and space; hidden while on the planet.</summary>
    private void BuildSpace()
    {
        _spaceView = new SpaceView
        {
            Name = "SpaceView",
            Visible = false
        };
        _spaceView.Initialize(_session.System);
        AddChild(_spaceView);
        _flightHud = new FlightHud
        {
            Name = "FlightHud",
            Visible = false
        };
        AddChild(_flightHud);
        BuildChat();
        _fade = new ScreenFade
        {
            Name = "ScreenFade"
        };
        AddChild(_fade);
        _buildingDetail.LaunchShip = _session.TryLaunch;
        _planetNodes.AddRange(new Node3D[]
        {
            _terrainView, _light, _fieldViews, _buildingViews, _podLiftoffs, _truckViews, _siteViews, _roadViews, _standViews,
            _playerView, _walkMarker, _pointer, _network, _buildController
        });
        // Notifications are covered in space instead (they show and hide themselves).
        _planetOverlays.AddRange(new CanvasItem[] { _topBar, _hint, _scoutingHud, _minimap });
    }

    /// <summary>
    /// A launch or a landing: the view changes behind a fade, with any panel closed. A landing on
    /// another planet than this game's hands the session to a new game for that planet.
    /// </summary>
    private void OnSessionEvent(SessionEvent e)
    {
        // A landing with a catch-up is raised on the catch-up's thread; FollowCatchUp finishes it here instead.
        if (_catchingUp || _handingOff)
        {
            return;
        }
        if (e == SessionEvent.Landed && _session.Planet != _sim)
        {
            HandOff(null);
            return;
        }
        if (_dialogs.Current is { Kind: DialogKind.Panel } panel)
        {
            _dialogs.Close(panel);
        }
        _buildController.Cancel();
        Stick.Center();
        ShowLocation();
        _fade.FadeFromBlack();
    }

    /// <summary>
    /// L in space: undocks when docked, docks when a station's berth is in reach (switching to the
    /// outside view to watch the ship ease in), else lands. Nothing while the ship eases in or out.
    /// </summary>
    public bool DockOrLand()
    {
        StarSystem system = _session.System;
        switch (system.Dock)
        {
            case DockState.Docked:
                return system.TryUndock();
            case DockState.Docking or DockState.Undocking:
                return false;
        }
        if (system.DockableStation is not null)
        {
            if (!system.TryDock())
            {
                return false;
            }
            _spaceView.Outside = true;
            return true;
        }
        if (system.RecoverablePod is not null)
        {
            return Recover();
        }
        return Land();
    }

    /// <summary>L beside a cargo pod: brings aboard what the hold and tank have room for, and says what came.</summary>
    private bool Recover()
    {
        PodRecovery recovered = _session.System.TryRecover(_session.Hold);
        var parts = recovered.Goods.Select(a => $"{ResourceDefs.For(a.Type).Name} {a.Amount:0}").ToList();
        if (recovered.Fuel > 0f)
        {
            parts.Add($"Fuel {recovered.Fuel:0}");
        }
        string text = parts.Count == 0
            ? "Hold full: nothing recovered"
            : "Recovered: " + string.Join(", ", parts);
        _flightHud.ShowMessage(text, 5.0);
        return recovered.Any;
    }

    /// <summary>
    /// A wreck's notice, once nothing is catching up or handing off: a line on the flight HUD when
    /// the tow left the ship in space (docked, or at Home's launch point), else a lasting toast on
    /// the planet it landed on.
    /// </summary>
    private void ShowWreckNotice()
    {
        if (_catchingUp || _handingOff || _session.WreckNotice is null)
        {
            return;
        }
        string notice = _session.TakeWreckNotice()!;
        if (_session.Location == Location.Space)
        {
            _flightHud.ShowMessage(notice, 10.0);
        }
        else
        {
            // The title says it was wrecked; the detail starts at the tow ("Towed to Home. ...").
            const string Prefix = "Scout wrecked: ";
            string detail = notice.StartsWith(Prefix, System.StringComparison.Ordinal)
                ? char.ToUpperInvariant(notice[Prefix.Length]) + notice[(Prefix.Length + 1)..]
                : notice;
            _notifications.Show(ToastStyle.Lasting, null, "Scout wrecked", detail);
        }
    }

    /// <summary>Opens the station's panel as the ship comes to rest docked (also on loading docked), and closes it as it undocks.</summary>
    private void FollowDock()
    {
        DockState dock = _session.System.Dock;
        if (dock == _shownDock)
        {
            return;
        }
        _shownDock = dock;
        if (dock == DockState.Docked && _session.System.DockedAt is Station station)
        {
            _stationPanel.ShowStation(station);
        }
        else if (_dialogs.Current == _stationPanel)
        {
            _dialogs.Close(_stationPanel);
        }
    }

    /// <summary>
    /// Lands as L does. When the planet owes a catch-up, it runs on a background task with the
    /// screen black (then the "Landing" screen), and the landing finishes when it is done.
    /// </summary>
    public bool Land()
    {
        if (!_session.TryLand())
        {
            return false;
        }
        if (_session.CatchUpTicks > 0)
        {
            StartCatchUp();
        }
        return true;
    }

    /// <summary>
    /// Hands the session to a new game for the planet the player landed on, with the screen held
    /// black until it fades in there. This game stops stepping and drawing at once and is freed.
    /// </summary>
    private void HandOff(AwayReport? summary)
    {
        _handingOff = true;
        _session.Happened -= OnSessionEvent;
        _fade.Hold();
        System.Text.Json.Nodes.JsonObject presentation = MakePresentation();
        Callable.From(() => App.ContinueSession(_session, presentation, PlayTime, SavedPlayTime, summary)).CallDeferred();
    }

    private void StartCatchUp()
    {
        _catchingUp = true;
        // The last frame drawn is still space: it is the "Landing" screen's picture.
        Image? frame = DisplayServer.GetName() == "headless" ? null : GetViewport().GetTexture().GetImage();
        _lastSpaceFrame = frame is null || frame.IsEmpty() ? null : ImageTexture.CreateFromImage(frame);
        _fade.Hold();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        // The catch-up's events go to the summary, not to toasts.
        _sim.Happened -= _happened.Add;
        _catchUpProgress = 0f;
        _catchUpSeconds = 0.0;
        _catchUp = Task.Run(() => _session.CatchUp(p => _catchUpProgress = p));
    }

    /// <summary>While a catch-up runs: the "Landing" screen once it takes a while, then the landing and the summary.</summary>
    private void FollowCatchUp(double delta)
    {
        _catchUpSeconds += delta;
        if (_catchUp is not { IsCompleted: true } done)
        {
            if (_landingScreen is null && _catchUpSeconds >= LandingScreenAfter)
            {
                _landingScreen = new LoadingScreen
                {
                    Name = "LandingScreen",
                    Title = "Landing",
                    Image = _lastSpaceFrame
                };
                AddChild(_landingScreen);
                _fade.Release();
            }
            _landingScreen?.SetProgress(_catchUpProgress);
            return;
        }
        AwayReport? report = done.Result;
        _catchUp = null;
        _catchingUp = false;
        _sim.Happened += _happened.Add;
        if (_landingScreen is not null)
        {
            RemoveChild(_landingScreen);
            _landingScreen.QueueFree();
            _landingScreen = null;
        }
        _lastSpaceFrame = null;
        // A planet being scouted has nothing that worked while the player was away: no summary.
        AwayReport? summary = report is not null && report.CaughtUpTicks >= SummaryAfterTicks && !_session.Planet.Scouting ? report : null;
        if (_session.Planet != _sim)
        {
            HandOff(summary);
            return;
        }
        OnSessionEvent(SessionEvent.Landed);
        if (summary is not null)
        {
            // Opened once the planet has faded in (_Process).
            _summaryAfterFade = report;
        }
    }

    /// <summary>Shows the planet's nodes and UI or the space view, when the player's location has changed since last shown.</summary>
    private void ShowLocation()
    {
        // A landing's catch-up still shows space (behind the black or the "Landing" screen).
        Location location = _catchingUp ? Location.Space : _session.Location;
        if (_shownLocation == location)
        {
            return;
        }
        _shownLocation = location;
        bool inSpace = location == Location.Space;
        // In space the planet's nodes neither show nor process: none reads the planet sim, which a
        // landing's catch-up steps on another thread.
        ProcessModeEnum process = inSpace ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        foreach (Node3D node in _planetNodes)
        {
            Remember(node, node.Visible, inSpace);
            node.Visible = !inSpace && _shownBeforeSpace.GetValueOrDefault(node, true);
            node.ProcessMode = process;
        }
        foreach (CanvasItem overlay in _planetOverlays)
        {
            Remember(overlay, overlay.Visible, inSpace);
            overlay.Visible = !inSpace && _shownBeforeSpace.GetValueOrDefault(overlay, true);
            overlay.ProcessMode = process;
        }
        _environment.Environment = inSpace ? _spaceView.Environment : _planetEnvironment;
        _spaceView.Visible = inSpace;
        _flightHud.Visible = inSpace;
        if (!inSpace)
        {
            _spaceView.Ride(null);
        }
        if (inSpace)
        {
            _spaceView.Activate();
        }
        else
        {
            _camera.MakeCurrent();
            _camera.SetTarget(_sim.Player.Position);
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    /// <summary>Keeps whether a planet node showed as the player left for space, to restore it on landing.</summary>
    private void Remember(GodotObject item, bool visible, bool leaving)
    {
        if (leaving)
        {
            _shownBeforeSpace[item] = visible;
        }
    }

    /// <summary>
    /// The debug overlay's world line in space: the seed (the system's is the world's), what the
    /// system holds, the nearest planet and the height over it, and the cruise drive.
    /// </summary>
    private string AiDebugLine()
    {
        StarSystem system = _session.System;
        int awake = 0;
        foreach (AiShip ai in system.AiShips)
        {
            awake += ai.Awake ? 1 : 0;
        }
        return DebugOverlay.AiLine(awake, system.AiShips.Count, system.AiStats.LastSecond);
    }

    private string SpaceDebugLine()
    {
        StarSystem system = _session.System;
        PlanetBody nearest = system.NearestPlanet;
        CruiseDrive cruise = system.Cruise;
        string drive = cruise.State switch
        {
            CruiseState.Cruising => $"cruising {FlightHud.SpeedText(cruise.Speed)}" + (cruise.Locked is PointOfInterest locked ? $" to {locked.Name}" : ""),
            CruiseState.Charging => $"charging {cruise.ChargeLeft:F1} s",
            _ => "cruise off"
        };
        return $"seed {system.Seed}   {system.Layout.PlanetBodies.Count} planets, {system.Layout.Fields.Count} fields   " +
            $"nearest {nearest.Name} ({PlanetKinds.Name(nearest.Kind)}) {FlightHud.DistanceText(system.Altitude)}   {drive}";
    }

    /// <summary>Whether the player's ship flies free (in space, not cruising or charging, not docking or docked): a ride needs it.</summary>
    private static bool FlyingFree(StarSystem system) =>
        system.Ship is not null && system.Cruise.State == CruiseState.Off && system.Dock == DockState.None;

    /// <summary>Whether the player's turns reach the ship: in space, not cruising, not docking or docked (a charge still aims).</summary>
    private static bool Steerable(StarSystem system) =>
        system.Ship is not null && system.Cruise.State != CruiseState.Cruising && system.Dock == DockState.None;

    /// <summary>Tab rides along with the next AI ship in range, then the player's own again (space.md, "Riding along").</summary>
    public void RideNext()
    {
        StarSystem system = _session.System;
        if (!FlyingFree(system))
        {
            return;
        }
        _spaceView.Ride(RideAlong.Step(system, _spaceView.Ridden));
    }

    /// <summary>Rides along with the AI ship of that target id, the nearest in range with none, or the player's own ship with 0 (or when none is found).</summary>
    public bool RideWith(int? targetId)
    {
        StarSystem system = _session.System;
        if (!FlyingFree(system) || targetId == Telaelus.Sim.Space.Ai.Blackboard.PlayerTarget)
        {
            _spaceView.Ride(null);
            return false;
        }
        AiShip? ai = targetId is int id
            ? system.AiShips.FirstOrDefault(s => s.TargetId == id && s.Ship is not null)
            : RideAlong.Choices(system).FirstOrDefault();
        _spaceView.Ride(ai);
        return ai is not null;
    }

    /// <summary>
    /// Flight input that arrives as events: the mouse moves the stick (or turns the ship directly), V switches the view, L lands,
    /// X stops, C works the cruise drive, Tab rides along, M switches the mouse mode, 1 to 0 set the
    /// practice targets' speed. Riding along, only Tab and F3 do anything.
    /// </summary>
    private void FlightInput(InputEvent @event)
    {
        bool riding = _spaceView.Ridden is not null;
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            if (!riding)
            {
                Stick.Move(motion.Relative);
            }
        }
        else if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (riding && key.PhysicalKeycode is not (Key.Tab or Key.F3))
            {
                return;
            }
            switch (key.PhysicalKeycode)
            {
                case Key.Tab:
                    RideNext();
                    break;
                case Key.V:
                    _spaceView.Outside = !_spaceView.Outside;
                    break;
                case Key.M:
                    // Switch the mouse between the virtual stick and turning directly, and keep the choice.
                    Stick.Mode = Stick.Mode == FlightMouse.Stick ? FlightMouse.Direct : FlightMouse.Stick;
                    UserSettings.Update(s => s with
                    {
                        Flight = s.Flight with
                        {
                            MouseMode = Stick.Mode
                        }
                    });
                    _flightHud.ShowMessage($"Mouse: {Stick.Mode}", 2.0);
                    break;
                case Key.L:
                    DockOrLand();
                    break;
                case Key.X:
                    _throttleZero = true;
                    break;
                case Key.C:
                    _cruisePress = true;
                    Matching = null;
                    break;
                case Key.F:
                    // Match the speed of the ship ahead, or let a match go.
                    Matching = Matching is null && FlyingFree(_session.System) ? SpeedMatch.Candidate(_session.System) : null;
                    break;
                case Key.F3:
                    _debug.Shown = !_debug.Shown;
                    break;
                case >= Key.Key0 and <= Key.Key9:
                    {
                        // Target practice (debug): 1 to 9 fly the practice ships at 10% to 90% of their top speed, 0 at 100%.
                        int digit = (int)(key.PhysicalKeycode - Key.Key0);
                        float share = digit == 0 ? 1f : digit / 10f;
                        if (_session.System.SetPracticeSpeed(share) > 0)
                        {
                            _flightHud.ShowMessage($"Target speed {share:P0} ({ShipDef.Patrol.TopSpeed * share:0} m/s)", 2.0);
                        }
                        break;
                    }
            }
        }
    }

    /// <summary>The ship's intent from the held keys and the stick (or the mouse motion since the last step).</summary>
    private ShipIntent ReadShipIntent(bool worldInput)
    {
        Vector2 look = Stick.TakeTurn();
        bool scripted = FireTicks > 0;
        if (!worldInput)
        {
            return new ShipIntent
            {
                ThrottleZero = _throttleZero,
                Cruise = _cruisePress,
                Fire = scripted
            };
        }
        static float Axis(Key negative, Key positive)
        {
            return (Input.IsPhysicalKeyPressed(positive) ? 1f : 0f) - (Input.IsPhysicalKeyPressed(negative) ? 1f : 0f);
        }
        float throttle = Axis(Key.S, Key.W);
        // A match holds until W, S, or X takes the throttle back, or its ship is gone or out of reach.
        float? match = Matching is null || throttle != 0f || _throttleZero ? null : SpeedMatch.Speed(_session.System, Matching);
        if (match is null)
        {
            Matching = null;
        }
        return new ShipIntent
        {
            ThrottleChange = throttle,
            ThrottleZero = _throttleZero,
            MatchSpeed = match,
            // The guns converge on the ship F matches, if any (else the sim's own pick, the HUD's target).
            Focus = Matching?.TargetId,
            // The guns aim down the reticle's line of sight (the cockpit eye's, or the chase camera's).
            AimFrom = _spaceView.AimLine?.From,
            AimAlong = _spaceView.AimLine?.Along,
            Strafe = new Vector2(Axis(Key.A, Key.D), Axis(Key.Ctrl, Key.Space)),
            Cruise = _cruisePress,
            // The left mouse button, held, fires (while the mouse is captured for flying).
            Fire = scripted || Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left),
            // The mouse (or the arrow keys) pitch and yaw, screen down pitching down; Q and E roll.
            Turn = new Vector3(
                Mathf.Clamp(-look.Y + Axis(Key.Down, Key.Up), -1f, 1f),
                Mathf.Clamp(-look.X + Axis(Key.Right, Key.Left), -1f, 1f),
                Axis(Key.E, Key.Q))
        };
    }

    private void BuildWorld()
    {
        _perf = new PerfMonitor
        {
            Name = "PerfMonitor",
            ProcessMode = ProcessModeEnum.Always
        };
        AddChild(_perf);
        AddChild(new PerfFrameStart
        {
            Name = "PerfFrameStart",
            ProcessMode = ProcessModeEnum.Always,
            Monitor = _perf
        });

        _terrainView = new TerrainView
        {
            Name = "Terrain",
            ProcessMode = ProcessModeEnum.Always
        };
        AddChild(_terrainView);
        _sim.MapChanged += _terrainView.MarkDirty;
        _sim.CellsRevealed += _terrainView.Reveal;
        _sim.Happened += _happened.Add;

        _light = new DirectionalLight3D
        {
            ShadowEnabled = true
        };
        // DayLight sets its angle, color, blur, and shadow splits every frame.
        AddChild(_light);
        // The look is one sun and no ambient light: a face turned from the sun reads near black
        // (art-style.md). Without an environment the Mobile renderer adds ambient fill, so the
        // world has one with ambient light off.
        _planetEnvironment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Linear
        };
        _environment = new WorldEnvironment
        {
            Name = "Environment",
            Environment = _planetEnvironment
        };
        AddChild(_environment);

        _fieldViews = new ResourceFieldViews
        {
            Name = "ResourceFields"
        };
        AddChild(_fieldViews);

        _buildingViews = new BuildingViews
        {
            Name = "Buildings"
        };
        AddChild(_buildingViews);

        _podLiftoffs = new PodLiftoffs
        {
            Name = "PodLiftoffs"
        };
        AddChild(_podLiftoffs);

        _truckViews = new TruckViews
        {
            Name = "Trucks"
        };
        AddChild(_truckViews);

        _siteViews = new SiteViews
        {
            Name = "Sites"
        };
        AddChild(_siteViews);

        _roadViews = new RoadViews
        {
            Name = "Roads"
        };
        AddChild(_roadViews);

        _standViews = new DisplayStandViews
        {
            Name = "DisplayStands"
        };
        AddChild(_standViews);

        _playerView = new PlayerView
        {
            Name = "Player"
        };
        AddChild(_playerView);

        _walkMarker = new WalkMarker
        {
            Name = "WalkMarker"
        };
        AddChild(_walkMarker);
        _pointer = new PointerRing
        {
            Name = "PointerRing"
        };
        AddChild(_pointer);

        _camera = new CameraRig
        {
            Bounds = CameraBounds
        };
        _camera.SetTarget(_sim.Player.Position);
        AddChild(_camera);
        _terrainView.Initialize(_sim, _camera);

        _buildController = new BuildController
        {
            Name = "BuildController"
        };
        _buildController.Initialize(_sim, _camera);
        _buildController.Session = _session;
        AddChild(_buildController);

        _debug = new DebugOverlay
        {
            Name = "DebugOverlay"
        };
        AddChild(_debug);

        _dialogs = new DialogHost
        {
            Name = "Dialogs"
        };
        AddChild(_dialogs);

        _topBar = new TopBar
        {
            Name = "TopBar"
        };
        _topBar.Initialize(_dialogs, _icons, _pins);
        _dialogs.AddOverlay(_topBar);
        _hint = new HintOverlay
        {
            Name = "HintOverlay"
        };
        _hint.Initialize(_icons);
        _dialogs.AddOverlay(_hint);
        _scoutingHud = new ScoutingHud
        {
            Name = "ScoutingHud"
        };
        _scoutingHud.Initialize(_session);
        _dialogs.AddOverlay(_scoutingHud);
        _notifications = new Notifications
        {
            Name = "Notifications"
        };
        _notifications.Initialize(_dialogs);
        _dialogs.AddOverlay(_notifications);
        _minimap = new Minimap
        {
            Name = "Minimap"
        };
        _minimap.Initialize(_sim, _camera);
        _dialogs.AddOverlay(_minimap);
        _dialogs.Register("minimap", _minimap);

        _buildMenu = new BuildMenu
        {
            Name = "BuildMenu"
        };
        _buildMenu.Initialize(_sim, _buildController, _buildingPictures, _icons);
        _dialogs.Add(_buildMenu, "Buildings");

        _buildingDetail = new BuildingDetail
        {
            Name = "BuildingDetail"
        };
        _buildingDetail.Initialize(_sim, _icons, _session);
        _dialogs.Add(_buildingDetail, "");
        _buildController.BuildingClicked += _buildingDetail.ShowBuilding;

        _network = new NetworkView
        {
            Name = "NetworkView"
        };
        _network.Initialize(_sim, _buildController, _buildingDetail);
        AddChild(_network);

        _inventory = new InventoryPanel
        {
            Name = "Inventory"
        };
        _inventory.Initialize(_sim, _icons, _pins);
        _dialogs.Add(_inventory, "Inventory");

        _researchTree = new ResearchTree
        {
            Name = "ResearchTree"
        };
        _researchTree.Initialize(_sim, _icons, _buildingPictures);
        _dialogs.Add(_researchTree, "Research");
        _buildingDetail.ResearchRequested += OpenResearchTree;

        _gameMenu = new GameMenu
        {
            Name = "GameMenu",
            HasUnsavedProgress = () => HasUnsavedProgress
        };
        _dialogs.Add(_gameMenu, "Paused");
        _choice = new ChoiceDialog
        {
            Name = "ChoiceDialog"
        };
        _dialogs.Add(_choice, "");
        _awaySummary = new AwaySummary
        {
            Name = "AwaySummary"
        };
        _dialogs.Add(_awaySummary, "While you were away");
        _stationPanel = new StationPanel
        {
            Name = "StationPanel",
            Undock = () => _session.System.TryUndock()
        };
        _stationPanel.Initialize(_icons, _session);
        _dialogs.Add(_stationPanel, "Station");
        _saveDialog = new SaveDialog
        {
            Name = "SaveDialog"
        };
        _dialogs.Add(_saveDialog, "Save Game");
        _loadDialog = new LoadDialog
        {
            Name = "LoadDialog",
            HasUnsavedProgress = () => HasUnsavedProgress
        };
        _dialogs.Add(_loadDialog, "Load Game");
        _gameMenu.SaveRequested += () => _dialogs.Open(_saveDialog);
        _gameMenu.LoadRequested += () => _dialogs.Open(_loadDialog);
        _optionsDialog = new OptionsDialog
        {
            Name = "OptionsDialog",
            Back = () => OpenGameMenu("")
        };
        _dialogs.Add(_optionsDialog, "Options");
        _gameMenu.OptionsRequested += () => _dialogs.Open(_optionsDialog);
        _gameMenu.MainMenuRequested += () => App.ReturnToMenu();
        _gameMenu.QuitRequested += () => GetTree().Quit();
        _saveDialog.SaveRequested += name =>
        {
            App.SaveGame(name);
            OpenGameMenu($"Saved as {name}");
        };
        _loadDialog.LoadRequested += name =>
        {
            if (App.LoadGame(name) is string problem)
            {
                OpenGameMenu(problem);
            }
        };

        _fieldDetail = new FieldDetail
        {
            Name = "FieldDetail"
        };
        _fieldDetail.Initialize(_sim, _fieldPictures);
        _dialogs.Add(_fieldDetail, "");
        _buildController.FieldClicked += _fieldDetail.ShowField;
        // A click on the world that selects nothing closes a panel.
        _buildController.EmptyClicked += () =>
        {
            if (_dialogs.Current is { Kind: DialogKind.Panel } panel)
            {
                _dialogs.Close(panel);
            }
        };
    }
}
