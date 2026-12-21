using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Godot;

namespace Telaelus.Testing;

/// <summary>The result of running one command: pass or fail, and detail for the report.</summary>
public sealed record StepOutcome(bool Passed, string? Message = null, JsonNode? Detail = null)
{
    public static readonly StepOutcome Ok = new(true);
}

/// <summary>
/// One parsed scenario step. Parsing validates the whole command up front (so an
/// invalid scenario fails before anything runs) and captures typed arguments in
/// <see cref="Run"/>. Commands are shared by scenarios and the live channel.
/// </summary>
public sealed class ScenarioCommand
{
    public string Name { get; }
    public JsonNode Raw { get; }
    public Func<CommandExecutor, StepOutcome> Run { get; }

    private ScenarioCommand(string name, JsonNode raw, Func<CommandExecutor, StepOutcome> run)
    {
        Name = name;
        Raw = raw;
        Run = run;
    }

    private static readonly string[] ExpectOperators =
    {
        "equals",
        "notEquals",
        "gte",
        "lte",
        "approx",
        "exists",
        "matches"
    };

    /// <summary>Parses a step object. Throws <see cref="FormatException"/> when invalid.</summary>
    public static IEnumerable<ScenarioCommand> Parse(JsonElement step)
    {
        if (step.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("a step must be a JSON object");
        }

        var keys = step.EnumerateObject().Select(p => p.Name).Where(k => k != "comment").ToList();
        JsonNode raw = JsonNode.Parse(step.GetRawText())!;
        if (keys.Contains("expect"))
        {
            return new[]
            {
                ParseExpect(step, keys, raw)
            };
        }
        if (keys.Count != 1)
        {
            throw new FormatException($"a step must have exactly one command, found: {string.Join(", ", keys)}");
        }

        string name = keys[0];
        JsonElement arg = step.GetProperty(name);
        if (name == "pad" && arg.ValueKind == System.Text.Json.JsonValueKind.Object && arg.TryGetProperty("frames", out JsonElement padFrames))
        {
            // pad with frames holds the button: down, wait, up.
            string button = Label(Required(arg, "button"), "button");
            int frames = Int(padFrames, "frames");
            return new[]
            {
                new ScenarioCommand(name, raw, e => e.PadDown(button)),
                new ScenarioCommand(name, raw, e => e.Wait(frames)),
                new ScenarioCommand(name, raw, e => e.PadUp(button))
            };
        }
        if (name == "padStick")
        {
            // padStick expands to the stick pushed, wait, the stick let go.
            string stick = Label(Required(arg, "stick"), "stick");
            if (stick is not ("left" or "right"))
            {
                throw new FormatException("'stick' must be \"left\" or \"right\"");
            }
            float x = (float)Number(Required(arg, "x"), "x");
            float y = (float)Number(Required(arg, "y"), "y");
            int frames = Int(Required(arg, "frames"), "frames");
            return new[]
            {
                new ScenarioCommand(name, raw, e => e.PadStick(stick, x, y)),
                new ScenarioCommand(name, raw, e => e.Wait(frames)),
                new ScenarioCommand(name, raw, e => e.PadStick(stick, 0f, 0f))
            };
        }
        if (name == "hold")
        {
            // hold expands to keyDown, wait, keyUp.
            Key key = ParseKey(Required(arg, "key"));
            int frames = Int(Required(arg, "frames"), "frames");
            return new[]
            {
                new ScenarioCommand(name, raw, e => e.KeyDown(key)),
                new ScenarioCommand(name, raw, e => e.Wait(frames)),
                new ScenarioCommand(name, raw, e => e.KeyUp(key))
            };
        }
        return new[]
        {
            new ScenarioCommand(name, raw, ParseSingle(name, arg))
        };
    }

    private static Func<CommandExecutor, StepOutcome> ParseSingle(string name, JsonElement arg)
    {
        switch (name)
        {
            case "initMap":
                {
                    RequireObject(arg, name);
                    int? seed = arg.TryGetProperty("generate", out JsonElement g) ? Int(g, "generate") : null;
                    bool fog = arg.TryGetProperty("fog", out JsonElement f) && f.GetBoolean();
                    return e => e.InitMap(seed, fog);
                }
            case "changeTiles":
                {
                    TerrainType? type = arg.TryGetProperty("type", out JsonElement t) ? ParseEnum<TerrainType>(t) : null;
                    BiomeType? biome = arg.TryGetProperty("biome", out JsonElement b) ? ParseEnum<BiomeType>(b) : null;
                    MapFeature? feature = arg.TryGetProperty("feature", out JsonElement f) ? ParseEnum<MapFeature>(f) : null;
                    Facing? flow = arg.TryGetProperty("flow", out JsonElement fl) ? ParseEnum<Facing>(fl) : null;
                    if (type is null && biome is null && feature is null)
                    {
                        throw new FormatException("changeTiles needs at least one of type, biome, or feature");
                    }
                    if (flow is not null && feature is null)
                    {
                        throw new FormatException("changeTiles takes a flow only with a feature");
                    }
                    List<(int X, int Z)> cells = arg.TryGetProperty("cells", out JsonElement list)
                        ? list.EnumerateArray().Select(c => Pair(c, "cells")).ToList()
                        : Rectangle(Pair(Required(arg, "from"), "from"), Pair(Required(arg, "to"), "to"));
                    return e => e.ChangeTiles(cells, type, biome, feature, flow);
                }
            case "placeResource":
                {
                    ResourceType type = ParseEnum<ResourceType>(Required(arg, "type"));
                    (int x, int z) = Pair(Required(arg, "mapCell"), "mapCell");
                    float? amount = arg.TryGetProperty("amount", out JsonElement a) ? Number(a, "amount") : null;
                    return e => e.PlaceResource(type, x, z, amount);
                }
            case "setResourceAmount":
                {
                    (int x, int z) = Pair(Required(arg, "mapCell"), "mapCell");
                    float amount = Number(Required(arg, "amount"), "amount");
                    return e => e.SetResourceAmount(x, z, amount);
                }
            case "removeResource":
                {
                    (int x, int z) = Pair(Required(arg, "mapCell"), "mapCell");
                    return e => e.RemoveResource(x, z);
                }
            case "removeBuilding":
                {
                    (int x, int z) = Pair(Required(arg, "anchor"), "anchor");
                    return e => e.RemoveBuilding(x, z);
                }
            case "placeBuilding":
                {
                    BuildingType type = ParseEnum<BuildingType>(Required(arg, "type"));
                    (int x, int z) = Pair(Required(arg, "anchor"), "anchor");
                    Facing facing = arg.TryGetProperty("facing", out JsonElement f) ? ParseEnum<Facing>(f) : Facing.North;
                    int level = arg.TryGetProperty("level", out JsonElement l) ? Int(l, "level") : 1;
                    bool built = !arg.TryGetProperty("built", out JsonElement b) || b.GetBoolean();
                    return e => e.PlaceBuilding(type, x, z, facing, level, built);
                }
            case "teleportPlayer":
                {
                    float x = Number(Required(arg, "x"), "x");
                    float z = Number(Required(arg, "z"), "z");
                    return e => e.TeleportPlayer(x, z);
                }
            case "startResearch":
                {
                    ResearchProject project = ParseEnum<ResearchProject>(arg);
                    return e => e.StartResearch(project);
                }
            case "pauseResearch":
                {
                    return e => e.PauseResearch();
                }
            case "setResearchProgress":
                {
                    ResearchProject project = ParseEnum<ResearchProject>(Required(arg, "project"));
                    float seconds = (float)Number(Required(arg, "seconds"), "seconds");
                    return e => e.SetResearchProgress(project, seconds);
                }
            case "newGame":
                {
                    int? seed = arg.ValueKind == System.Text.Json.JsonValueKind.Object && arg.TryGetProperty("seed", out JsonElement sd)
                        ? (int)Number(sd, "seed")
                        : null;
                    bool trainer = arg.ValueKind == System.Text.Json.JsonValueKind.Object && arg.TryGetProperty("trainer", out JsonElement tr) && tr.GetBoolean();
                    Telaelus.Presentation.GameStart? start = arg.ValueKind == System.Text.Json.JsonValueKind.Object && arg.TryGetProperty("start", out JsonElement st)
                        ? ParseEnum<Telaelus.Presentation.GameStart>(st)
                        : null;
                    return e => e.NewGame(seed, trainer, start);
                }
            case "launch":
                return e => e.Launch();
            case "land":
                return e => e.Land();
            case "advanceSpaceTime":
                {
                    float seconds = (float)Number(Required(arg, "seconds"), "seconds");
                    bool clockOnly = arg.TryGetProperty("clockOnly", out JsonElement only) && only.GetBoolean();
                    return e => e.AdvanceSpaceTime(seconds, clockOnly);
                }
            case "aimShip":
                {
                    string at = Label(Required(arg, "at"), "aimShip");
                    return e => e.AimShip(at);
                }
            case "moveShip" when arg.TryGetProperty("near", out JsonElement near):
                {
                    string point = Label(near, "moveShip");
                    List<float>? offset = arg.TryGetProperty("offset", out JsonElement o)
                        ? o.EnumerateArray().Select(v => Number(v, "offset")).ToList()
                        : null;
                    if (offset is not null && offset.Count != 3)
                    {
                        throw new FormatException("moveShip's offset must be [x, y, z]");
                    }
                    var by = offset is null ? Vector3.Zero : new Vector3(offset[0], offset[1], offset[2]);
                    return e => e.MoveShipNear(point, by);
                }
            case "moveShip":
                {
                    float altitude = (float)Number(Required(arg, "altitude"), "altitude");
                    string? over = arg.TryGetProperty("over", out JsonElement named) ? Label(named, "moveShip") : null;
                    return e => e.MoveShip(altitude, over);
                }
            case "saveGame":
                {
                    string save = Label(Required(arg, "name"), "saveGame");
                    int? version = arg.TryGetProperty("version", out JsonElement v) ? Int(v, "version") : null;
                    return e => e.SaveGame(save, version);
                }
            case "loadGame":
                {
                    string load = Label(Required(arg, "name"), "loadGame");
                    return e => e.LoadGame(load);
                }
            case "loadDemo":
                return e => e.LoadDemo();
            case "placeRoad":
            case "removeRoad":
            case "placeBridge":
            case "removeBridge":
                {
                    (int fx, int fz) = Pair(Required(arg, "from"), "from");
                    (int tx, int tz) = Pair(Required(arg, "to"), "to");
                    string which = name;
                    return e => e.Line(which, fx, fz, tx, tz);
                }
            case "aimDrag":
                {
                    float[] from = Floats(Required(arg, "from"), "from");
                    float[] to = Floats(Required(arg, "to"), "to");
                    string button = arg.TryGetProperty("button", out JsonElement b) ? Label(b, "button") : "left";
                    MouseButton mouse = button switch
                    {
                        "right" => MouseButton.Right,
                        "left" => MouseButton.Left,
                        _ => throw new FormatException("'button' must be \"right\" or \"left\"")
                    };
                    bool shift = arg.TryGetProperty("shift", out JsonElement sh) && sh.GetBoolean();
                    return e => e.AimDrag(new Vector3(from[0], 0f, from[1]), new Vector3(to[0], 0f, to[1]), mouse, shift);
                }
            case "setTimeOfDay":
                {
                    float time = (float)Number(arg, "setTimeOfDay");
                    return e => e.SetTimeOfDay(time);
                }
            case "setRecipe":
                {
                    (int x, int z) = Pair(Required(arg, "anchor"), "anchor");
                    int index = (int)Number(Required(arg, "index"), "index");
                    return e => e.SetRecipe(x, z, index);
                }
            case "queueCraft":
                {
                    (int x, int z) = Pair(Required(arg, "anchor"), "anchor");
                    int recipe = (int)Number(Required(arg, "recipe"), "recipe");
                    int count = (int)Number(Required(arg, "count"), "count");
                    return e => e.QueueCraft(x, z, recipe, count);
                }
            case "placeMotherlode":
                {
                    MotherlodeType kind = ParseEnum<MotherlodeType>(Required(arg, "kind"));
                    (int x, int z) = Pair(Required(arg, "mapCell"), "mapCell");
                    return e => e.PlaceMotherlode(kind, x, z);
                }
            case "setWorkedOut":
                {
                    (int x, int z) = Pair(Required(arg, "mapCell"), "mapCell");
                    ResourceType deposit = ParseEnum<ResourceType>(Required(arg, "deposit"));
                    return e => e.SetWorkedOut(x, z, deposit);
                }
            case "fillBuffer":
                {
                    (int x, int z) = Pair(Required(arg, "anchor"), "anchor");
                    ResourceType type = ParseEnum<ResourceType>(Required(arg, "type"));
                    float amount = Number(Required(arg, "amount"), "amount");
                    return e => e.FillBuffer(x, z, type, amount);
                }
            case "seedStockpile":
                {
                    ResourceType type = ParseEnum<ResourceType>(Required(arg, "type"));
                    float amount = Number(Required(arg, "amount"), "amount");
                    return e => e.SeedStockpile(type, amount);
                }
            case "chat":
                {
                    if (arg.ValueKind == JsonValueKind.String)
                    {
                        string line = arg.GetString()!;
                        return e => e.Chat(line, send: true);
                    }
                    string typed = Required(arg, "type").GetString() ?? "";
                    return e => e.Chat(typed, send: false);
                }
            case "fire":
                {
                    float seconds = (float)Number(Required(arg, "seconds"), "seconds");
                    return e => e.Fire(seconds);
                }
            case "setPatrol":
                {
                    float hull = (float)Number(Required(arg, "hull"), "hull");
                    return e => e.SetPatrol(hull);
                }
            case "targetPractice":
                {
                    float scale = arg.TryGetProperty("scale", out JsonElement sc) ? Number(sc, "scale") : 1f;
                    float ahead = arg.TryGetProperty("ahead", out JsonElement ah) ? Number(ah, "ahead") : 1_000f;
                    float speed = arg.TryGetProperty("speed", out JsonElement sp) ? Number(sp, "speed") : 0.5f;
                    return e => e.TargetPractice(scale, ahead, speed);
                }
            case "spawnFight":
                {
                    string teams = arg.TryGetProperty("teams", out JsonElement t) ? t.GetString() ?? "1v1" : "1v1";
                    int seed = arg.TryGetProperty("seed", out JsonElement s) ? Int(s, "seed") : 1;
                    int fight = arg.TryGetProperty("fight", out JsonElement n) ? Int(n, "fight") : 1;
                    float ahead = arg.TryGetProperty("ahead", out JsonElement a) ? Number(a, "ahead") : 2_000f;
                    bool ride = arg.TryGetProperty("ride", out JsonElement r) && r.GetBoolean();
                    return e => e.SpawnFight(teams, seed, fight, ahead, ride);
                }
            case "option":
                {
                    string section = Required(arg, "section").GetString() ?? "";
                    string key = Required(arg, "key").GetString() ?? "";
                    JsonElement value = Required(arg, "value").Clone();
                    if (Telaelus.Presentation.SettingKey.Find(section, key) is null)
                    {
                        throw new FormatException($"option: no setting {section}.{key}");
                    }
                    return e => e.Option(section, key, value);
                }
            case "flightStick":
                {
                    string? mode = arg.TryGetProperty("mode", out JsonElement m) ? m.GetString() : null;
                    float? x = arg.TryGetProperty("x", out JsonElement px) ? Number(px, "x") : null;
                    float? y = arg.TryGetProperty("y", out JsonElement py) ? Number(py, "y") : null;
                    bool center = arg.TryGetProperty("center", out JsonElement c) && c.GetBoolean();
                    if (mode is not (null or "stick" or "direct"))
                    {
                        throw new FormatException($"flightStick mode must be stick or direct, not {mode}");
                    }
                    if ((x is null) != (y is null))
                    {
                        throw new FormatException("flightStick needs both x and y, or neither");
                    }
                    return e => e.FlightStick(mode, x, y, center);
                }
            case "rideAlong":
                {
                    int? ship = arg.ValueKind == System.Text.Json.JsonValueKind.Object && arg.TryGetProperty("ship", out JsonElement s) ? Int(s, "ship") : null;
                    return e => e.RideAlong(ship);
                }
            case "wakePatrol":
                {
                    float? behind = arg.TryGetProperty("behind", out JsonElement b) ? Number(b, "behind") : null;
                    float closing = arg.TryGetProperty("closing", out JsonElement c) ? Number(c, "closing") : 0f;
                    return e => e.WakePatrol(behind, closing);
                }
            case "setShip":
                {
                    float? fuel = arg.TryGetProperty("fuel", out JsonElement f) ? Number(f, "fuel") : null;
                    float? hull = arg.TryGetProperty("hull", out JsonElement h) ? Number(h, "hull") : null;
                    bool wreck = arg.TryGetProperty("wreck", out JsonElement w) && w.GetBoolean();
                    return e => e.SetShip(fuel, hull, wreck);
                }
            case "seedHold":
                {
                    ResourceType type = ParseEnum<ResourceType>(Required(arg, "type"));
                    float amount = Number(Required(arg, "amount"), "amount");
                    return e => e.SeedHold(type, amount);
                }
            case "deployKit":
                {
                    (int X, int Z)? anchor = arg.TryGetProperty("anchor", out JsonElement an) ? Pair(an, "anchor") : null;
                    Facing facing = arg.TryGetProperty("facing", out JsonElement f) ? ParseEnum<Facing>(f) : Facing.South;
                    bool free = arg.TryGetProperty("free", out JsonElement fr) && fr.GetBoolean();
                    return e => e.DeployKit(anchor, facing, free);
                }
            case "startTrainer":
                {
                    int step = arg.ValueKind == System.Text.Json.JsonValueKind.Object && arg.TryGetProperty("step", out var at)
                        ? (int)Number(at, "step") - 1
                        : 0;
                    return e => e.StartTrainer(step);
                }
            case "askTrainer":
                {
                    return e => e.AskTrainer();
                }
            case "cameraZoom":
                {
                    float size = Number(Required(arg, "size"), "size");
                    return e => e.CameraZoom(size);
                }
            case "press":
                {
                    Key key = ParseKey(arg);
                    return e => e.Press(key);
                }
            case "pad":
                {
                    string button = Label(arg.ValueKind == System.Text.Json.JsonValueKind.Object ? Required(arg, "button") : arg, "button");
                    return e => e.Pad(button);
                }
            case "padDown":
                {
                    string button = Label(arg, name);
                    return e => e.PadDown(button);
                }
            case "padUp":
                {
                    string button = Label(arg, name);
                    return e => e.PadUp(button);
                }
            case "keyDown":
                {
                    Key key = ParseKey(arg);
                    return e => e.KeyDown(key);
                }
            case "keyUp":
                {
                    Key key = ParseKey(arg);
                    return e => e.KeyUp(key);
                }
            case "aimAt":
                {
                    Vector3 world;
                    if (arg.TryGetProperty("cell", out JsonElement cell))
                    {
                        (int x, int z) = Pair(cell, "cell");
                        world = Simulation.CellCenter(x, z);
                    }
                    else
                    {
                        JsonElement point = Required(arg, "world");
                        float[] xz = Floats(point, "world");
                        world = new Vector3(xz[0], 0f, xz[1]);
                    }
                    return e => e.AimAt(world);
                }
            case "click":
                {
                    RequireObject(arg, name);
                    string clickButton = arg.TryGetProperty("button", out JsonElement cb) ? Label(cb, "button") : "left";
                    MouseButton clickMouse = clickButton switch
                    {
                        "right" => MouseButton.Right,
                        "left" => MouseButton.Left,
                        _ => throw new FormatException("'button' must be \"right\" or \"left\"")
                    };
                    bool clickCtrl = arg.TryGetProperty("ctrl", out JsonElement cc) && cc.GetBoolean();
                    return e => e.Click(clickMouse, clickCtrl);
                }
            case "drag":
                {
                    string button = Label(Required(arg, "button"), "button");
                    MouseButton mouse = button switch
                    {
                        "right" => MouseButton.Right,
                        "left" => MouseButton.Left,
                        _ => throw new FormatException("'button' must be \"right\" or \"left\"")
                    };
                    bool ctrl = arg.TryGetProperty("ctrl", out JsonElement c) && c.GetBoolean();
                    float[] from = Floats(Required(arg, "from"), "from");
                    float[] to = Floats(Required(arg, "to"), "to");
                    int frames = arg.TryGetProperty("frames", out JsonElement f) ? Int(f, "frames") : 5;
                    return e => e.Drag(mouse, ctrl, new Vector2(from[0], from[1]), new Vector2(to[0], to[1]), frames);
                }
            case "clickUi":
                {
                    string id = Label(Required(arg, "id"), "id");
                    return e => e.ClickUi(id);
                }
            case "selectUi":
                {
                    string id = Label(Required(arg, "id"), "id");
                    string item = Label(Required(arg, "item"), "item");
                    return e => e.SelectUi(id, item);
                }
            case "holdUi":
                {
                    string id = Label(Required(arg, "id"), "id");
                    int frames = Int(Required(arg, "frames"), "frames");
                    return e => e.HoldUi(id, frames);
                }
            case "hoverUi":
                {
                    string id = Label(Required(arg, "id"), "id");
                    return e => e.HoverUi(id);
                }
            case "scrollUi":
                {
                    string id = Label(Required(arg, "id"), "id");
                    int ticks = Int(Required(arg, "ticks"), "ticks");
                    return e => e.ScrollUi(id, ticks);
                }
            case "pause":
                {
                    RequireObject(arg, name);
                    return e => e.Pause();
                }
            case "resume":
                {
                    RequireObject(arg, name);
                    return e => e.Resume();
                }
            case "step":
                {
                    int frames = Int(Required(arg, "frames"), "frames");
                    if (frames < 1)
                    {
                        throw new FormatException("step needs at least one frame");
                    }
                    return e => e.Step(frames);
                }
            case "wait":
                {
                    int frames = Int(arg, "wait");
                    if (frames < 0)
                    {
                        throw new FormatException("wait must be zero or more frames");
                    }
                    return e => e.Wait(frames);
                }
            case "screenshot":
                {
                    string label = Label(arg, name);
                    return e => e.Screenshot(label);
                }
            case "snapshot":
                {
                    string label = Label(arg, name);
                    return e => e.Snapshot(label);
                }
            default:
                throw new FormatException($"unknown command '{name}'");
        }
    }

    private static ScenarioCommand ParseExpect(JsonElement step, List<string> keys, JsonNode raw)
    {
        string path = step.GetProperty("expect").ValueKind == JsonValueKind.String
            ? step.GetProperty("expect").GetString()!
            : throw new FormatException("expect must be a snapshot path string");
        SnapshotPath.Validate(path);

        var ops = keys.Where(k => k != "expect" && k != "tolerance").ToList();
        if (ops.Count != 1 || !ExpectOperators.Contains(ops[0]))
        {
            throw new FormatException($"expect needs exactly one of {string.Join(", ", ExpectOperators)}");
        }

        string op = ops[0];
        JsonElement expected = step.GetProperty(op);
        if (op is "gte" or "lte" or "approx")
        {
            Number(expected, op);
        }
        if (op == "exists" && expected.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new FormatException("exists takes true or false");
        }
        double tolerance = step.TryGetProperty("tolerance", out JsonElement t) ? Number(t, "tolerance") : 0.001;
        JsonNode? expectedNode = JsonNode.Parse(expected.GetRawText());
        return new ScenarioCommand("expect", raw, e => e.Expect(path, op, expectedNode, tolerance));
    }

    private static JsonElement Required(JsonElement obj, string property)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(property, out JsonElement value))
        {
            throw new FormatException($"missing '{property}'");
        }
        return value;
    }

    private static void RequireObject(JsonElement arg, string name)
    {
        if (arg.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"{name} takes an object, e.g. {{}}");
        }
    }

    private static Key ParseKey(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String || !Enum.TryParse(value.GetString(), false, out Key key))
        {
            throw new FormatException($"unknown key {value.GetRawText()} (use Godot Key names such as R, Key4, Escape)");
        }
        return key;
    }

    private static T ParseEnum<T>(JsonElement value)
        where T : struct, Enum
    {
        if (value.ValueKind != JsonValueKind.String || !Enum.TryParse(value.GetString(), false, out T result))
        {
            throw new FormatException($"unknown {typeof(T).Name} {value.GetRawText()} (one of {string.Join(", ", Enum.GetNames<T>())})");
        }
        return result;
    }

    private static string Label(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new FormatException($"{name} takes a label string");
        }
        return value.GetString()!;
    }

    private static float Number(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Number)
        {
            throw new FormatException($"'{name}' must be a number");
        }
        return (float)value.GetDouble();
    }

    private static int Int(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int result))
        {
            throw new FormatException($"'{name}' must be a whole number");
        }
        return result;
    }

    private static (int X, int Z) Pair(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 2)
        {
            throw new FormatException($"'{name}' must be [x, z]");
        }
        return (Int(value[0], name), Int(value[1], name));
    }

    private static float[] Floats(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 2)
        {
            throw new FormatException($"'{name}' must be [x, z]");
        }
        return new[]
        {
            Number(value[0], name),
            Number(value[1], name)
        };
    }

    private static List<(int X, int Z)> Rectangle((int X, int Z) from, (int X, int Z) to)
    {
        var cells = new List<(int X, int Z)>();
        for (int x = Math.Min(from.X, to.X); x <= Math.Max(from.X, to.X); x++)
        {
            for (int z = Math.Min(from.Z, to.Z); z <= Math.Max(from.Z, to.Z); z++)
            {
                cells.Add((x, z));
            }
        }
        return cells;
    }

    /// <summary>Formats a number for messages without trailing noise.</summary>
    public static string Format(double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
