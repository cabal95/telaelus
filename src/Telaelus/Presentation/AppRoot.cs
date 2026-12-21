using System;
using System.Collections.Generic;
using Telaelus.Presentation.Ui;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Saves;
using Telaelus.Sim.Sessions;
using Telaelus.Testing;
using Godot;

namespace Telaelus.Presentation;

/// <summary>Where a new game starts: on the planet (the game as played), or in space (so work on the ship need not start from nothing).</summary>
public enum GameStart
{
    Planet,
    Space
}

/// <summary>
/// The main scene's root (scenes/App.tscn): the app's stages. It starts on the loading screen, which
/// runs the one-time startup work (every model loaded once, then the resource icons, building and
/// field pictures, and UI icons drawn on the picture stage, all shared by every game), then shows the
/// main menu; New Game frees the menu and creates a <see cref="GameRoot"/> with a new world. With
/// <c>--render-splash</c> it renders the town scene to the splash image instead and quits; with
/// <c>--write-demo-save</c> it builds the demo town (<see cref="DemoTown"/>) once loading is done,
/// writes it as the demo save, and quits.
/// </summary>
public partial class AppRoot : Node
{
    /// <summary>The seed a scenario's game starts from when it names none, so every run begins the same.</summary>
    public const int ScenarioSeed = 1;

    /// <summary>
    /// The game's version, from the latest <c>v*</c> git tag at build time (MinVer; builds.md):
    /// "0.2.0" on a tagged commit, "0.2.1-dev.5" five commits after it. Written into saves and shown
    /// on the main menu.
    /// </summary>
    public static string GameVersion => BuildVersion.Version;

    /// <summary>The short commit the game was built from ("3b42f27"), or empty when unknown.</summary>
    public static string GameCommit => BuildVersion.Commit;

    /// <summary>"v0.2.0" for a release, "v0.2.1-dev.5 (3b42f27)" for a development build.</summary>
    public static string VersionLabel => "v" + GameVersion
        + (GameVersion.Contains('-') && GameCommit.Length > 0 ? $" ({GameCommit})" : "");

    // The assembly's informational version ("0.2.1-dev.5+3b42f27..."), split once.
    private static readonly (string Version, string Commit) BuildVersion = ReadBuildVersion();

    private static (string Version, string Commit) ReadBuildVersion()
    {
        string informational = typeof(AppRoot).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            is [System.Reflection.AssemblyInformationalVersionAttribute attribute, ..]
            ? attribute.InformationalVersion
            : "0.0.0";
        int plus = informational.IndexOf('+');
        if (plus < 0)
        {
            return (informational, "");
        }
        string commit = informational[(plus + 1)..];
        return (informational[..plus], commit.Length > 7 ? commit[..7] : commit);
    }

    /// <summary>Frames the loading screen shows (over the save's thumbnail) before a loaded game is built.</summary>
    public const int LoadFrames = 2;

    /// <summary>The demo save and its thumbnail, shipped inside the game (the main menu's Demo).</summary>
    public const string DemoSavePath = "res://assets/saves/demo.save";
    public const string DemoThumbnailPath = "res://assets/saves/demo.png";

    /// <summary>
    /// The demo's picture, read as an image (it is not imported as a texture), or null when it is not
    /// there (an exported game leaves it out).
    /// </summary>
    public static Texture2D? DemoThumbnail()
    {
        if (!Godot.FileAccess.FileExists(DemoThumbnailPath))
        {
            return null;
        }
        Image image = Image.LoadFromFile(DemoThumbnailPath);
        return image is null || image.IsEmpty() ? null : ImageTexture.CreateFromImage(image);
    }

    // Set by --write-demo-save: once loading is done, the demo is written instead of the menu shown.
    private bool _writeDemo;

    // A load waiting for its loading screen to be drawn.
    private (SaveFile Save, int Frames)? _pendingLoad;

    public enum Stage
    {
        Loading,
        Menu,
        Game
    }

    // Models loaded per frame while loading, so the bar moves.
    private const int ModelsPerFrame = 24;

    private readonly List<string> _models = new();
    private int _modelsLoaded;
    private LoadingScreen? _loading;
    private MainMenu? _menu;

    public Stage Current { get; private set; } = Stage.Loading;

    public ResourceIcons Icons { get; private set; } = null!;
    public BuildingPictures BuildingPictures { get; private set; } = null!;
    public FieldPictures FieldPictures { get; private set; } = null!;

    /// <summary>The game in play, or null on the loading screen and the menu.</summary>
    public GameRoot? Game { get; private set; }

    /// <summary>The controller's pointer, and the tracker of the device in use.</summary>
    public GamepadPointer Pointer { get; private set; } = null!;

    /// <summary>The menu while it shows, else null.</summary>
    public MainMenu? Menu => _menu;

    /// <summary>The loading screen's progress, 0 to 1 (1 once loaded).</summary>
    public float LoadingProgress { get; private set; }

    /// <summary>Raised when a game starts (New Game, or a replaced game).</summary>
    public event Action<GameRoot>? GameStarted;

    public override void _Ready()
    {
        InputActions.Register();
        SettingsEffects.Start(GetTree().Root);
        // The root's last child sees every input event first, before anything can handle it.
        Pointer = new GamepadPointer(this);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, Pointer);
        UserSettings.Changed += _ => UpdateBackground();
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--render-planets") >= 0)
        {
            SetProcess(false);
            AddChild(new Space.PlanetSheet
            {
                Name = "PlanetSheet"
            });
            return;
        }
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--render-splash") >= 0)
        {
            SetProcess(false);
            AddChild(new SplashRenderer
            {
                Name = "SplashRenderer"
            });
            return;
        }

        BuildingPictures = new BuildingPictures
        {
            Name = "BuildingPictures"
        };
        AddChild(BuildingPictures);
        Icons = new ResourceIcons
        {
            Name = "ResourceIcons"
        };
        AddChild(Icons);
        FieldPictures = new FieldPictures
        {
            Name = "FieldPictures"
        };
        AddChild(FieldPictures);

        _writeDemo = Array.IndexOf(OS.GetCmdlineUserArgs(), "--write-demo-save") >= 0;
        CollectModels(ModelLibrary.Root.TrimEnd('/'));
        _loading = new LoadingScreen
        {
            Name = "LoadingScreen"
        };
        AddChild(_loading);

        ScenarioRunner.AttachIfRequested(this);
        ControlChannel.AttachIfRequested(this);
    }

    /// <summary>
    /// The window going to the background stands the game still while Pause in the background is on
    /// (not in a test run: a windowed scenario's window loses focus as soon as it opens); quitting
    /// keeps the window's size and place.
    /// </summary>
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationApplicationFocusIn)
        {
            _inBackground = what == NotificationApplicationFocusOut;
            UpdateBackground();
        }
        else if (what == NotificationWMCloseRequest || what == NotificationExitTree)
        {
            SettingsEffects.RememberWindow();
        }
    }

    private bool _inBackground;

    private void UpdateBackground()
    {
        if (Game is GameRoot game)
        {
            game.Backgrounded = _inBackground && !UserSettings.TestRun && UserSettings.Current.Gameplay.PauseInBackground;
        }
    }

    public override void _Process(double delta)
    {
        if (Current != Stage.Loading)
        {
            return;
        }
        if (_pendingLoad is (SaveFile save, int frames))
        {
            if (frames > 0)
            {
                _pendingLoad = (save, frames - 1);
                return;
            }
            _pendingLoad = null;
            StartGame(null, save);
            return;
        }
        int end = Math.Min(_models.Count, _modelsLoaded + ModelsPerFrame);
        for (; _modelsLoaded < end; _modelsLoaded++)
        {
            ModelLibrary.Preload(_models[_modelsLoaded]);
        }
        // Headless runs draw no pictures.
        bool headless = DisplayServer.GetName() == "headless";
        int pictures = headless ? 3 : (Icons.IsReady ? 1 : 0) + (BuildingPictures.IsReady ? 1 : 0) + (FieldPictures.IsReady ? 1 : 0);
        float models = _models.Count == 0 ? 1f : (float)_modelsLoaded / _models.Count;
        LoadingProgress = 0.5f * models + 0.5f * pictures / 3f;
        _loading?.SetProgress(LoadingProgress);
        if (_modelsLoaded >= _models.Count && pictures == 3)
        {
            LoadingProgress = 1f;
            if (_writeDemo)
            {
                _writeDemo = false;
                AddChild(new DemoSaveWriter
                {
                    Name = "DemoSaveWriter",
                    Game = StartGame(null, DemoSaveWriter.DemoStart())
                });
                return;
            }
            ShowMenu();
        }
    }

    private void ShowMenu()
    {
        if (_loading is not null)
        {
            RemoveChild(_loading);
            _loading.QueueFree();
            _loading = null;
        }
        _menu = new MainMenu
        {
            Name = "MainMenu"
        };
        _menu.NewGameRequested += start => NewGame(null, start: start);
        _menu.LearnToPlayRequested += () => NewGame(null, trainer: true);
        _menu.LoadRequested += name =>
        {
            if (LoadGame(name) is string problem)
            {
                _menu?.ShowProblem(problem);
            }
        };
        _menu.DemoRequested += () =>
        {
            if (LoadDemo() is string problem)
            {
                _menu?.ShowProblem(problem);
            }
        };
        _menu.QuitRequested += () => GetTree().Quit();
        AddChild(_menu);
        Current = Stage.Menu;
    }

    /// <summary>
    /// Goes into a new game, from the menu or replacing the game in play: a new world from the seed (or
    /// <see cref="ReadSeed"/>), with the trainer running from its first step when <paramref name="trainer"/>,
    /// starting where <paramref name="start"/> says (else <see cref="ReadStart"/>).
    /// </summary>
    public GameRoot NewGame(int? seed, bool trainer = false, GameStart? start = null)
    {
        return StartGame(seed ?? ReadSeed(), null, trainer, start ?? ReadStart());
    }

    private GameRoot StartGame(int? seed, SaveFile? save, bool trainer = false, GameStart start = GameStart.Planet)
    {
        ClearStage();
        var game = new GameRoot
        {
            Name = "GameRoot"
        };
        game.Initialize(this, seed ?? 0, save, Icons, BuildingPictures, FieldPictures);
        game.AskTrainer = save is null && !UserSettings.TestRun && UserSettings.Current.Gameplay.AskTrainer;
        game.StartTrainer = save is null && trainer;
        game.StartInSpace = save is null && start == GameStart.Space;
        AddChild(game);
        Game = game;
        Current = Stage.Game;
        GameStarted?.Invoke(game);
        return game;
    }

    /// <summary>
    /// Replaces the game with one for the planet the player just landed on, taking over the live
    /// session (see <see cref="GameRoot.Continue"/>).
    /// </summary>
    public GameRoot ContinueSession(Session session, System.Text.Json.Nodes.JsonObject? presentation, double playTime, double savedPlayTime, AwayReport? summary)
    {
        ClearStage();
        var game = new GameRoot
        {
            Name = "GameRoot"
        };
        game.Continue(this, session, presentation, playTime, savedPlayTime, summary, Icons, BuildingPictures, FieldPictures);
        AddChild(game);
        Game = game;
        Current = Stage.Game;
        GameStarted?.Invoke(game);
        return game;
    }

    /// <summary>Frees whatever is showing: the menu, the game, or a loading screen.</summary>
    private void ClearStage()
    {
        if (_menu is not null)
        {
            RemoveChild(_menu);
            _menu.QueueFree();
            _menu = null;
        }
        if (_loading is not null)
        {
            RemoveChild(_loading);
            _loading.QueueFree();
            _loading = null;
        }
        if (Game is not null)
        {
            RemoveChild(Game);
            Game.QueueFree();
            Game = null;
        }
    }

    /// <summary>
    /// Loads a save: the loading screen over its thumbnail for a few frames, then a game built from it.
    /// Returns why it cannot be loaded, or null when the load has begun.
    /// </summary>
    public string? LoadGame(string name)
    {
        SaveFile save;
        try
        {
            save = SaveStore.Read(name);
        }
        catch (SaveFormatException ex)
        {
            return ex.Message;
        }
        BeginLoad(save, SaveStore.Thumbnail(name));
        return null;
    }

    /// <summary>
    /// Loads the demo save shipped inside the game, as <see cref="LoadGame"/> loads a save. Saving it
    /// later makes a new save; the demo itself never changes.
    /// </summary>
    public string? LoadDemo()
    {
        if (!Godot.FileAccess.FileExists(DemoSavePath))
        {
            return "No demo save";
        }
        SaveFile save;
        try
        {
            save = SaveFormat.Read(Godot.FileAccess.GetFileAsBytes(DemoSavePath));
        }
        catch (SaveFormatException ex)
        {
            return ex.Message;
        }
        BeginLoad(save, DemoThumbnail());
        return null;
    }

    private void BeginLoad(SaveFile save, Texture2D? thumbnail)
    {
        ClearStage();
        _loading = new LoadingScreen
        {
            Name = "LoadingScreen",
            Image = thumbnail
        };
        AddChild(_loading);
        _loading.SetProgress(1f);
        Current = Stage.Loading;
        _pendingLoad = (save, LoadFrames);
    }

    /// <summary>
    /// Saves the game in play under a name (its thumbnail from when the game menu opened). A version
    /// other than the current one is only for tests, to stand in for an old save.
    /// </summary>
    public void SaveGame(string name, int? version = null)
    {
        if (Game is not GameRoot game)
        {
            throw new InvalidOperationException("no game to save");
        }
        SaveFile save = game.MakeSave();
        save.Header.SaveVersion = version ?? SaveFormat.Version;
        SaveStore.Write(name, save, game.SaveThumbnail);
        game.MarkSaved();
    }

    /// <summary>Saves the game in play into the older of the two autosaves.</summary>
    public void Autosave()
    {
        if (Game is not GameRoot game)
        {
            return;
        }
        SaveStore.Write(SaveStore.NextAutosave(), game.MakeSave(), game.CaptureThumbnail());
        game.MarkSaved();
    }

    /// <summary>Leaves the game for the main menu.</summary>
    public void ReturnToMenu()
    {
        ClearStage();
        ShowMenu();
    }

    /// <summary>
    /// The world seed from <c>--seed=&lt;n&gt;</c> after the <c>--</c> separator, else
    /// <see cref="ScenarioSeed"/> for a scenario run, else a random one.
    /// </summary>
    public static int ReadSeed()
    {
        bool scenario = false;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--seed=") && int.TryParse(arg["--seed=".Length..], out int seed))
            {
                return seed;
            }
            scenario |= arg.StartsWith("--scenario=");
        }
        return scenario ? ScenarioSeed : (int)(GD.Randi() & 0x7FFFFFFF);
    }

    /// <summary>Where a new game starts by default: in space with <c>--start=space</c> after the <c>--</c> separator, else on the planet.</summary>
    public static GameStart ReadStart()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--start=space")
            {
                return GameStart.Space;
            }
        }
        return GameStart.Planet;
    }

    /// <summary>Every model under a folder (recursively), as ModelLibrary paths ("buildings/hq").</summary>
    private void CollectModels(string folder)
    {
        using DirAccess? dir = DirAccess.Open(folder);
        if (dir is null)
        {
            return;
        }
        foreach (string sub in dir.GetDirectories())
        {
            CollectModels(folder + "/" + sub);
        }
        foreach (string file in dir.GetFiles())
        {
            if (file.EndsWith(".glb"))
            {
                string full = folder + "/" + file;
                _models.Add(full[ModelLibrary.Root.Length..^".glb".Length]);
            }
        }
    }
}
