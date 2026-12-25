using System;
using System.Linq;
using System.Text.Json.Nodes;
using Telaelus.Presentation;
using Telaelus.Presentation.Ui;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Godot;

namespace Telaelus.Testing;

/// <summary>
/// Builds the JSON state snapshot: the single contract for scenario expectations,
/// run reports, and the live channel. New checks are added as new fields here.
/// </summary>
public static class StateSnapshot
{
    /// <summary>
    /// The app's state: on the loading screen its progress, on the menu its buttons, in a game every
    /// game field; `app` says which (`loading`, `menu`, or `game`).
    /// </summary>
    public static JsonObject Build(AppRoot app, CommandExecutor executor)
    {
        if (app.Game is not GameRoot game)
        {
            return new JsonObject
            {
                ["app"] = Camel(app.Current.ToString()),
                ["loading"] = Round(app.LoadingProgress),
                ["options"] = Options(),
                ["actions"] = InputMap(),
                ["device"] = Device(),
                ["pointer"] = Pointer(app),
                ["ui"] = new JsonObject
                {
                    ["open"] = app.Current == AppRoot.Stage.Menu ? "mainMenu" : null,
                    ["menu"] = app.Menu is MainMenu menu
                        ? new JsonObject
                        {
                            ["title"] = MainMenu.Title,
                            ["version"] = menu.VersionText,
                            ["buttons"] = new JsonArray(menu.ButtonTexts.Select(t => (JsonNode)t).ToArray()),
                            ["saves"] = Saves(menu.SaveRows),
                            ["savesPrompt"] = menu.SavesPrompt,
                            ["showing"] = menu.Showing,
                            ["options"] = OptionsScreen(menu.Options),
                            ["fits"] = Fits(menu)
                        }
                        : null
                }
            };
        }
        JsonObject snapshot = BuildGame(game, executor);
        snapshot["app"] = "game";
        snapshot["options"] = Options();
        snapshot["actions"] = InputMap();
        snapshot["device"] = Device();
        snapshot["rumble"] = new JsonObject
        {
            ["count"] = Rumble.Count,
            ["last"] = Rumble.Last is (float weak, float strong, float seconds)
                ? new JsonArray(Math.Round(weak, 2), Math.Round(strong, 2), Math.Round(seconds, 2))
                : null
        };
        snapshot["pointer"] = Pointer(app);
        snapshot["chat"] = Chat(game);
        return snapshot;
    }

    /// <summary>Every input action by id: its context and the labels of its bindings now (input.md).</summary>
    public static JsonObject InputMap()
    {
        var input = new JsonObject();
        foreach (InputAction action in InputActions.All)
        {
            input[action.Id] = new JsonObject
            {
                ["context"] = action.Context.ToString().ToLowerInvariant(),
                ["labels"] = new JsonArray(InputActions.Labels(action.Id).Select(l => (JsonNode)l).ToArray())
            };
        }
        return input;
    }

    /// <summary>The device in use: "keyboardMouse" or "gamepad" (input.md).</summary>
    public static string Device() => InputDevice.Current == InputDevice.Kind.Gamepad ? "gamepad" : "keyboardMouse";

    /// <summary>The controller's pointer: whether it is the player's now, and where it is.</summary>
    public static JsonObject Pointer(AppRoot app)
    {
        Vector2 at = app.Pointer.Position;
        return new JsonObject
        {
            ["shown"] = app.Pointer.Shown,
            ["position"] = new JsonArray(Mathf.Round(at.X), Mathf.Round(at.Y))
        };
    }

    /// <summary>Every setting by section and key, as saved (options.md).</summary>
    public static JsonObject Options()
    {
        var options = new JsonObject();
        foreach (SettingKey key in SettingKey.All)
        {
            if (options[key.Section] is not JsonObject section)
            {
                section = new JsonObject();
                options[key.Section] = section;
            }
            Variant value = key.Get(UserSettings.Current);
            section[key.Key] = value.VariantType switch
            {
                Variant.Type.Bool => value.AsBool(),
                Variant.Type.Int => value.AsInt64(),
                Variant.Type.Float => Math.Round(value.AsDouble(), 3),
                _ => value.AsString()
            };
        }
        return options;
    }

    /// <summary>The Options screen while it shows (its section and the settings whose rows show), else null.</summary>
    private static JsonObject? OptionsScreen(Telaelus.Presentation.Ui.OptionsScreen? screen)
    {
        return screen is null ? null : new JsonObject
        {
            ["section"] = screen.Section,
            ["scrolled"] = screen.Scrolled,
            ["rows"] = new JsonArray(screen.ShownKeys.Select(k => (JsonNode)k).ToArray())
        };
    }

    /// <summary>Whether the main menu's block (title and buttons) is inside the window and above the version line.</summary>
    private static bool? Fits(MainMenu menu)
    {
        (Rect2 block, Rect2 version) = menu.Layout;
        return block.Size == Vector2.Zero ? null : block.Position.Y >= 0f && block.End.Y <= version.Position.Y;
    }

    /// <summary>
    /// The chat (chat.md): whether its line is open, what is typed there and the completion list, how
    /// many log lines show, the log's latest 12 lines (kind and text), and the admin commands run.
    /// </summary>
    private static JsonObject Chat(GameRoot root)
    {
        Telaelus.Sim.Sessions.Chat.ChatCommands chat = root.Session.Chat;
        return new JsonObject
        {
            ["open"] = root.Chat.IsOpen,
            ["text"] = root.Chat.Text,
            ["choices"] = new JsonArray(root.Chat.Choices.Select(c => (JsonNode)c).ToArray()),
            ["shown"] = root.Chat.LinesShown,
            ["lines"] = new JsonArray(chat.Log.Lines.TakeLast(12).Select(l => (JsonNode)new JsonObject
            {
                ["kind"] = Camel(l.Kind.ToString()),
                ["text"] = l.Text
            }).ToArray()),
            ["adminCommands"] = root.Session.AdminCommandsUsed
        };
    }

    private static JsonObject BuildGame(GameRoot root, CommandExecutor executor)
    {
        Simulation sim = root.Sim;
        var heldKeys = new JsonArray();
        foreach (Key key in executor.HeldKeys)
        {
            heldKeys.Add(key.ToString());
        }

        return new JsonObject
        {
            ["frame"] = executor.Frame,
            ["paused"] = executor.Paused,
            ["input"] = new JsonObject
            {
                ["heldKeys"] = heldKeys
            },
            ["world"] = World(sim, root.Terrain, root.FieldViews),
            ["perf"] = Perf(root.Perf),
            ["player"] = Player(sim),
            ["build"] = Build(root.Builder, root.Dialogs),
            ["hoveredBuilding"] = root.Builder.Hovered?.Id,
            ["focusedBuilding"] = root.Builder.Focused?.Id,
            ["hoveredField"] = root.Builder.HoveredField?.Id,
            ["focusedField"] = root.Builder.FocusedField?.Id,
            ["camera"] = new JsonObject
            {
                ["zoom"] = Math.Round(root.Camera.ZoomLevel, 2),
                ["target"] = Pair(root.Camera.GroundCenter.X, root.Camera.GroundCenter.Z),
                ["detached"] = root.Camera.Detached
            },
            ["minimap"] = new JsonObject
            {
                ["shown"] = root.Minimap.Visible,
                ["scale"] = root.Minimap.MapScale,
                ["center"] = Pair(root.Minimap.Center.X * Simulation.FineCellsPerMapCell, root.Minimap.Center.Y * Simulation.FineCellsPerMapCell),
                ["colorsComplete"] = MinimapColors.Complete()
            },
            ["ui"] = Ui(root),
            ["buildings"] = Buildings(sim),
            ["trucks"] = Trucks(sim),
            ["workedOut"] = WorkedOut(sim),
            ["fields"] = Fields(sim, root.FieldViews),
            ["stockpile"] = Stockpile(sim),
            ["capacity"] = Capacity(sim),
            ["discovered"] = Discovered(sim),
            ["unlockedTier"] = sim.UnlockedTier,
            ["unlockedBuildings"] = Unlocked(sim),
            ["shipsLaunched"] = sim.ShipsLaunched,
            ["shipsLanded"] = sim.ShipsLanded,
            ["space"] = Space(root),
            ["timeOfDay"] = Round(sim.TimeOfDay),
            ["daylight"] = Round(sim.Daylight),
            ["research"] = Research(sim),
            ["roads"] = new JsonArray(sim.RoadCells.OrderBy(c => c.Z).ThenBy(c => c.X).Select(c => (JsonNode)Pair(c.X, c.Z)).ToArray()),
            ["bridges"] = new JsonArray(sim.Bridges.Select(b => (JsonNode)new JsonObject
            {
                ["tiles"] = new JsonArray(b.Tiles.Select(t => (JsonNode)Pair(t.X, t.Z)).ToArray()),
                ["alongX"] = b.AlongX
            }).ToArray())
        };
    }

    /// <summary>
    /// Where the player is and, in space, the ship: altitude above the planet's surface (m), speed and
    /// throttle (m/s), whether it can land, and the view.
    /// </summary>
    private static JsonObject Space(GameRoot root)
    {
        Telaelus.Sim.Sessions.Session session = root.Session;
        var space = new JsonObject
        {
            ["location"] = session.Location.ToString(),
            // Game seconds since the player left the planet (0 on it).
            ["away"] = Math.Round(session.AwayTicks / (double)Telaelus.Sim.Sessions.Session.TicksPerSecond, 1),
            // The planet the player is on (or last was), and every planet landed on so far (the start planet counts), in orbit order.
            ["planet"] = session.System.PlanetBodies[session.Current].Name,
            ["planets"] = new JsonArray(session.Planets.Keys.Select(i => (JsonNode)session.System.PlanetBodies[i].Name).ToArray()),
            ["outpost"] = session.Planet.IsOutpost,
            // Scouting a planet with no base: the HUD's title and deploy key, and the ghost when B was pressed.
            ["scouting"] = session.Scouting ? new JsonObject
            {
                ["title"] = root.ScoutingHud.Title,
                ["deploy"] = root.ScoutingHud.DeployText,
                ["kitGhost"] = root.Builder.Kit && root.Builder.CurrentGhost() is var ghost && ghost is not null
                    ? new JsonObject
                    {
                        ["anchor"] = new JsonArray(ghost.Value.AnchorX, ghost.Value.AnchorZ),
                        ["placeable"] = ghost.Value.Placeable
                    }
                    : null
            } : null,
            ["shipOnPad"] = session.Planet.ShipPad is not null,
            ["landText"] = root.FlightHud.LandText,
            // The ship's hold (its contents and fill, kept wherever the ship is), its upgrades, and
            // the numbers they give.
            ["hold"] = new JsonObject
            {
                ["used"] = Round(session.Hold.Used),
                ["capacity"] = Round(session.Hold.Capacity),
                ["contents"] = new JsonArray(session.Hold.Items.Select(a => (JsonNode)$"{ResourceDefs.For(a.Type).Name} {Math.Round(a.Amount, 1)}").ToArray()),
                ["hud"] = session.Location == Telaelus.Sim.Sessions.Location.Space ? root.FlightHud.HoldText : null
            },
            ["upgrades"] = new JsonObject
            {
                ["cargoRacks"] = session.Upgrades.Level(Telaelus.Sim.Space.ShipUpgrade.CargoRacks),
                ["thrusters"] = session.Upgrades.Level(Telaelus.Sim.Space.ShipUpgrade.Thrusters)
            },
            ["topSpeed"] = Round(session.ShipDef.TopSpeed),
            // The tank and hull (kept wherever the ship is), what refuelling and a repair would do here, and the HUD's gauges.
            ["fuel"] = Round(session.System.Fuel),
            ["hull"] = Round(session.System.Hull),
            ["gauges"] = session.Location == Telaelus.Sim.Sessions.Location.Space
                ? new JsonObject
                {
                    // Where the gauges show: on the cockpit's screens, or the HUD's in the outside view.
                    ["shown"] = root.SpaceView.Outside ? "hud" : "cockpit",
                    ["cockpit"] = new JsonArray(root.SpaceView.CockpitGaugeText.Fuel, root.SpaceView.CockpitGaugeText.Hull),
                    ["fuel"] = root.FlightHud.FuelText,
                    ["hull"] = root.FlightHud.HullText,
                    ["noFuel"] = root.FlightHud.NoFuelText,
                    ["message"] = root.FlightHud.MessageText,
                    ["controlsLine"] = root.FlightHud.ControlsShown
                }
                : null,
            // Each cargo pod: its name and contents.
            ["pods"] = new JsonArray(session.System.Pods.Select(p => (JsonNode)new JsonObject
            {
                ["name"] = p.Name,
                ["contents"] = new JsonArray(p.Items.Select(a => (JsonNode)$"{ResourceDefs.For(a.Type).Name} {Math.Round(a.Amount, 1)}").ToArray()),
                ["fuel"] = Math.Round(p.Fuel, 1),
                ["timeLeft"] = p.ExpiresAt is double gone ? Math.Round(Math.Max(0, gone - session.System.Time), 1) : null
            }).ToArray()),
            ["recoverable"] = session.System.RecoverablePod?.Name,
            // Each patrol: on rails or awake, and each ship's fight state (awake ships only).
            ["patrols"] = new JsonArray(session.System.Patrols.Select(p => (JsonNode)new JsonObject
            {
                ["index"] = p.Index,
                ["field"] = p.Field,
                ["team"] = p.Team.ToString(),
                ["awake"] = p.Awake,
                ["ships"] = new JsonArray(p.Ships.Select(ai => (JsonNode)new JsonObject
                {
                    ["id"] = ai.Id,
                    ["awake"] = ai.Awake,
                    ["position"] = ai.Ship is Telaelus.Sim.Space.Ship s
                        ? new JsonArray(Math.Round(s.Position.X, 1), Math.Round(s.Position.Y, 1), Math.Round(s.Position.Z, 1))
                        : null,
                    ["situation"] = Camel(ai.Board.Situation.ToString()),
                    ["branch"] = ai.Awake ? ai.Board.Branch : null,
                    ["grudge"] = ai.Board.HasGrudge(session.System.Time),
                    ["fromStation"] = ai.Awake ? Math.Round(Telaelus.Sim.Space.Ai.AiPilot.DistanceFromStation(ai)) : null,
                    ["hull"] = Math.Round(ai.Hull, 1),
                    ["destroyed"] = ai.Destroyed
                }).ToArray())
            }).ToArray()),
            // The AI ships drawn, their HUD markers (within sensor range), and the overlay's AI line (F3).
            ["aiShipsShown"] = root.SpaceView.AiShipsShown,
            ["patrolMarkers"] = new JsonArray(root.FlightHud.ShipMarkers.OrderBy(m => m.Id).Select(m => (JsonNode)new JsonObject
            {
                ["id"] = m.Id,
                ["grudge"] = m.Grudge,
                ["team"] = m.Team,
                ["text"] = m.Text
            }).ToArray()),
            ["aiLine"] = root.Debug.AiText,
            // The AI ship the camera rides along with, and the ride panel; null on the player's own ship.
            ["ride"] = root.SpaceView.Ridden is Telaelus.Sim.Space.AiShip ridden && ridden.Ship is not null
                ? new JsonObject
                {
                    ["id"] = ridden.Id,
                    ["targetId"] = ridden.TargetId,
                    ["team"] = ridden.Team.ToString(),
                    ["situation"] = Camel(ridden.Board.Situation.ToString()),
                    ["branch"] = ridden.Board.Branch,
                    ["panel"] = root.FlightHud.RideText
                }
                : null,
            // The AI ship F matches the speed of (its speed, and the player's throttle less it), and
            // the match line; null and null when neither.
            // Target practice ships (debug): their size, speed share, speed, and leg heading.
            ["practice"] = new JsonArray(session.System.AiShips.Where(ai => ai.Practice is not null && ai.Ship is not null).Select(ai => (JsonNode)new JsonObject
            {
                ["id"] = ai.Id,
                ["scale"] = Math.Round(ai.Def.ModelScale, 2),
                ["speedShare"] = Math.Round(ai.Practice!.SpeedShare, 2),
                ["speed"] = Math.Round(ai.Ship!.Velocity.Length(), 1),
                ["leg"] = ai.Practice.Leg,
                ["heading"] = new JsonArray(Math.Round(ai.Practice.Heading.X, 2), Math.Round(ai.Practice.Heading.Y, 2), Math.Round(ai.Practice.Heading.Z, 2)),
                ["hull"] = Math.Round(ai.Hull, 1)
            }).ToArray()),
            ["match"] = root.Matching is Telaelus.Sim.Space.AiShip matched && matched.Ship is Telaelus.Sim.Space.Ship m && session.System.Ship is Telaelus.Sim.Space.Ship own
                ? new JsonObject
                {
                    ["id"] = matched.Id,
                    ["speed"] = Math.Round(m.Velocity.Length(), 1),
                    ["gap"] = Math.Round(own.Throttle - m.Velocity.Length(), 1)
                }
                : null,
            ["matchLine"] = root.FlightHud.MatchText,
            // Bolts in flight and drawn, and whether the reticle's hit marker shows.
            ["bolts"] = session.System.Bolts.Count,
            // The player's bolts in flight by the gun that fired them (-1 left, 1 right).
            // The reticle's line of sight the guns aim down, in the ship's frame (m and a unit vector); null with none.
            ["aimLine"] = session.System.Intent.AimFrom is Vector3 aimFrom && session.System.Intent.AimAlong is Vector3 aimAlong
                ? new JsonObject
                {
                    ["from"] = new JsonArray(Math.Round(aimFrom.X, 2), Math.Round(aimFrom.Y, 2), Math.Round(aimFrom.Z, 2)),
                    ["along"] = new JsonArray(Math.Round(aimAlong.X, 3), Math.Round(aimAlong.Y, 3), Math.Round(aimAlong.Z, 3))
                }
                : null,
            ["boltSides"] = new JsonArray(session.System.Bolts.Where(b => b.Owner == Telaelus.Sim.Space.Ai.Blackboard.PlayerTarget).Select(b => (JsonNode)b.Side).ToArray()),
            // The HUD's target (the lead marker's, where the guns converge): its id, its marks'
            // center and size, and the lead marker's place on screen (UI units); null with none.
            ["target"] = root.FlightHud.Target is Telaelus.Sim.Space.AiShip aimed
                ? new JsonObject
                {
                    ["id"] = aimed.Id,
                    ["lead"] = root.FlightHud.LeadAt is Vector2 lead ? new JsonArray(Math.Round(lead.X, 1), Math.Round(lead.Y, 1)) : null,
                    ["marks"] = root.FlightHud.ShipMarks.Where(m => m.Id == aimed.Id).Select(m => (JsonNode)new JsonObject
                    {
                        ["center"] = new JsonArray(Math.Round(m.Center.X, 1), Math.Round(m.Center.Y, 1)),
                        ["size"] = new JsonArray(Math.Round(m.Size.X, 1), Math.Round(m.Size.Y, 1))
                    }).FirstOrDefault()
                }
                : null,
            // Points' markers faded near the reticle in a fight, by label.
            ["faded"] = new JsonArray(root.FlightHud.FadedMarkers.Select(l => (JsonNode)l).ToArray()),
            ["matchAt"] = root.FlightHud.MatchAt is Vector2 matchAt ? Math.Round(matchAt.Y, 1) : null,
            ["boltsShown"] = root.SpaceView.BoltsShown,
            ["hitMarker"] = root.FlightHud.HitMarkerShown,
            // How the mouse turns the ship: the mode, the stick's point, its shaped turn's length, and
            // whether the HUD draws its rings and pointer.
            ["stick"] = new JsonObject
            {
                ["mode"] = Camel(root.Stick.Mode.ToString()),
                ["x"] = Math.Round(root.Stick.Point.X, 3),
                ["y"] = Math.Round(root.Stick.Point.Y, 3),
                ["turn"] = Math.Round(root.Stick.StickTurn.Length(), 3),
                ["cue"] = root.FlightHud.StickCueShown
            }
        };
        if (session.System.Ship is Telaelus.Sim.Space.Ship ship)
        {
            space["altitude"] = Math.Round(session.System.Altitude, 1);
            space["speed"] = Math.Round(ship.Velocity.Length(), 1);
            space["throttle"] = Math.Round(ship.Throttle, 1);
            // The ship's spin in its own frame (rad/s): pitch, yaw, and roll.
            Vector3 spin = ship.Rotation.Inverse() * ship.Spin;
            space["spin"] = new JsonObject
            {
                ["pitch"] = Math.Round(spin.X, 3),
                ["yaw"] = Math.Round(spin.Y, 3),
                ["roll"] = Math.Round(spin.Z, 3)
            };
            space["canLand"] = session.CanLand;
            space["view"] = root.SpaceView.Outside ? "outside" : "cockpit";
            space["nearest"] = session.System.NearestPlanet.Name;
            Telaelus.Sim.Space.CruiseDrive cruise = session.System.Cruise;
            space["cruise"] = new JsonObject
            {
                ["state"] = Camel(cruise.State.ToString()),
                ["chargeLeft"] = Math.Round(cruise.ChargeLeft, 2),
                ["speed"] = Math.Round(cruise.Speed),
                ["locked"] = cruise.Locked?.Name,
                ["blockedBy"] = session.System.CruiseBlocker?.Name,
                // What the HUD shows as the lock the charge would take, and how stretched the dust is (0 to 1).
                ["aimed"] = root.FlightHud.Aimed?.Name,
                ["streak"] = Math.Round(root.SpaceView.Streak, 2)
            };
        }
        var points = new JsonArray();
        foreach (Telaelus.Sim.Space.PointOfInterest point in session.System.Points)
        {
            points.Add(point.Label);
        }
        space["points"] = points;
        // Each station (its storage's fill and contents), whether the ship is docked or easing, and
        // the station's panel while it shows.
        space["stations"] = new JsonArray(session.System.Stations.Select(s => (JsonNode)new JsonObject
        {
            ["name"] = s.Name,
            ["used"] = Round(s.Used),
            ["free"] = Round(s.Free),
            ["contents"] = new JsonArray(s.Storage.Select(a => (JsonNode)$"{ResourceDefs.For(a.Type).Name} {Math.Round(a.Amount, 1)}").ToArray())
        }).ToArray());
        space["dock"] = Camel(session.System.Dock.ToString());
        space["dockedAt"] = session.System.DockedAt?.Name;
        if (root.StationPanel.Station is not null)
        {
            (string storage, string power, System.Collections.Generic.IReadOnlyList<string> contents) = root.StationPanel.Shown;
            space["stationPanel"] = new JsonObject
            {
                ["title"] = root.StationPanel.Station.Name,
                ["storage"] = storage,
                ["power"] = power,
                ["contents"] = new JsonArray(contents.Select(c => (JsonNode)c).ToArray()),
                ["hold"] = HoldJson(root.StationPanel.HoldShown),
                ["service"] = ServiceJson(root.StationPanel.ServiceShown),
                ["upgrades"] = new JsonArray(root.StationPanel.UpgradesShown.Select(u => (JsonNode)new JsonObject
                {
                    ["upgrade"] = Camel(u.Upgrade),
                    ["level"] = u.Level,
                    ["next"] = u.Next,
                    ["bill"] = new JsonArray(u.Bill.Select(b => (JsonNode)b).ToArray()),
                    ["fit"] = u.Fit
                }).ToArray())
            };
        }
        return space;
    }

    /// <summary>The ship's Fuel and Hull rows as shown: each line, its note, and whether its button is on.</summary>
    private static JsonObject ServiceJson((string Fuel, string RefuelNote, bool Refuel, string Hull, string RepairNote, bool Repair) shown)
    {
        return new JsonObject
        {
            ["fuel"] = shown.Fuel,
            ["refuelNote"] = shown.RefuelNote,
            ["refuel"] = shown.Refuel,
            ["hull"] = shown.Hull,
            ["repairNote"] = shown.RepairNote,
            ["repair"] = shown.Repair
        };
    }

    /// <summary>A Hold section as shown: its fill line and a row per resource.</summary>
    private static JsonObject HoldJson((string Fill, System.Collections.Generic.IReadOnlyList<(string Resource, int There, int Aboard, int Quantity, bool Load, bool Unload)> Rows) shown)
    {
        return new JsonObject
        {
            ["fill"] = shown.Fill,
            ["rows"] = new JsonArray(shown.Rows.Select(r => (JsonNode)new JsonObject
            {
                ["resource"] = r.Resource,
                ["there"] = r.There,
                ["aboard"] = r.Aboard,
                ["quantity"] = r.Quantity,
                ["load"] = r.Load,
                ["unload"] = r.Unload
            }).ToArray())
        };
    }

    /// <summary>The running project and each project's state, progress (game seconds), and whether its fee is paid.</summary>
    private static JsonObject Research(Simulation sim)
    {
        var projects = new JsonObject();
        foreach (ResearchProject project in ResearchDefs.All)
        {
            projects[Camel(project.ToString())] = new JsonObject
            {
                ["state"] = Camel(sim.StateOf(project).ToString()),
                ["progress"] = Round(sim.ResearchProgress(project)),
                ["paid"] = sim.ResearchFeePaid(project)
            };
        }
        return new JsonObject
        {
            ["active"] = sim.ActiveResearch?.ToString(),
            ["speed"] = Round(sim.ResearchSpeed),
            ["projects"] = projects
        };
    }

    private static JsonObject Player(Simulation sim)
    {
        (int x, int z) = Simulation.CellAt(sim.Player.Position.X, sim.Player.Position.Z);
        return new JsonObject
        {
            ["position"] = Pair(sim.Player.Position.X, sim.Player.Position.Z),
            ["walking"] = sim.Player.Walking,
            ["destination"] = sim.Player.Destination is Vector3 destination ? Pair(destination.X, destination.Z) : null,
            ["harvestTarget"] = sim.HarvestTarget?.Id,
            ["harvestProgress"] = Math.Round(sim.HarvestProgress, 3),
            ["interactTarget"] = sim.InteractTarget?.Id,
            ["interactProgress"] = Math.Round(sim.InteractProgress, 3),
            ["terrain"] = sim.TerrainAt(x, z).ToString(),
            ["biome"] = sim.BiomeAt(x, z).ToString(),
            ["feature"] = sim.FeatureAt(x, z).ToString(),
            ["chunk"] = Pair(Simulation.ChunkAt(sim.Player.Position).ChunkX, Simulation.ChunkAt(sim.Player.Position).ChunkZ)
        };
    }

    private static JsonObject Perf(PerfMonitor perf)
    {
        PerfMonitor.Sample s = perf.Latest;
        return new JsonObject
        {
            ["headlineMs"] = Math.Round(s.HeadlineMs, 2),
            ["workMs"] = Math.Round(s.WorkMs, 2),
            ["scriptMs"] = Math.Round(s.ScriptMs, 2),
            ["renderCpuMs"] = Math.Round(s.RenderCpuMs, 2),
            ["gpuMs"] = s.GpuMs is double g ? Math.Round(g, 2) : null,
            ["simMs"] = Math.Round(s.SimMs, 2),
            ["frameMs"] = Math.Round(s.FrameMs, 2),
            ["worstMs"] = Math.Round(perf.WorstMs, 2),
            ["fps"] = Math.Round(s.Fps, 1),
            ["draws"] = s.Draws,
            ["objects"] = s.Objects
        };
    }

    private static JsonObject World(Simulation sim, TerrainView terrain, ResourceFieldViews fieldViews)
    {
        return new JsonObject
        {
            ["kind"] = sim.World.Kind.ToString(),
            ["seed"] = sim.World.Kind == WorldKind.Generated ? sim.World.Seed : null,
            ["chunks"] = sim.ChunkCount,
            ["tiles"] = terrain.TileCount,
            ["fieldBatches"] = fieldViews.BatchCount,
            ["fog"] = sim.World.Fog,
            ["explored"] = sim.World.Fog ? sim.ExploredCount : null
        };
    }

    private static JsonArray? Saves(System.Collections.Generic.IReadOnlyList<(string Name, bool Loadable, bool Outdated)>? rows)
    {
        return rows is null
            ? null
            : new JsonArray(rows.Select(r => (JsonNode)new JsonObject
            {
                ["name"] = r.Name,
                ["loadable"] = r.Loadable,
                ["outdated"] = r.Outdated
            }).ToArray());
    }

    private static JsonObject Ui(GameRoot root)
    {
        var ui = new JsonObject
        {
            ["open"] = root.Dialogs.Current?.Id,
            ["options"] = OptionsScreen(root.Dialogs.Current == root.OptionsDialog ? root.OptionsDialog.Screen : null),
            ["scale"] = Math.Round(root.Dialogs.UiScale, 2),
            ["renderer"] = root.Perf.Renderer,
            ["width"] = root.Dialogs.Current is Dialog open ? Math.Round(open.Size.X, 1) : null,
            ["tooltip"] = Lines(root.Dialogs.HoverTip),
            ["worldTip"] = !root.Builder.InBuildMode ? Lines(root.Dialogs.PlacementTip) : null,
            ["debug"] = root.Debug.Shown,
            ["network"] = new JsonObject
            {
                ["overlay"] = root.Network.OverlayShown,
                ["shownHubs"] = new JsonArray(root.Network.ShownHubs.Select(id => (JsonNode?)id).ToArray()),
                ["offlineMarkers"] = root.Network.OfflineMarkers
            },
            ["topBar"] = TopBar(root.TopBar),
            ["hint"] = root.Hint.Text is string hint
                ? new JsonObject
                {
                    ["text"] = hint,
                    ["progress"] = Math.Round(root.Hint.Progress, 3),
                    ["storageFull"] = root.Hint.StorageFull
                }
                : null
        };
        var toasts = new JsonArray();
        foreach (ToastInfo toast in root.Notifications.Shown)
        {
            toasts.Add(new JsonObject
            {
                ["style"] = toast.Style == ToastStyle.Lasting ? "lasting" : "brief",
                ["title"] = toast.Title,
                ["detail"] = toast.Detail,
                ["remaining"] = Math.Round(toast.Remaining, 1),
                ["shown"] = root.Notifications.StackShown
            });
        }
        ui["toasts"] = toasts;
        ui["toastsTop"] = root.Notifications.Top;
        ui["trainer"] = root.Trainer.Step is int step && root.Notifications.Step is StepCardInfo card
            ? new JsonObject
            {
                ["step"] = step + 1,
                ["total"] = root.Trainer.Total,
                ["header"] = card.Header,
                ["text"] = card.Text,
                ["hint"] = card.Hint,
                ["done"] = root.Trainer.ShowingDone,
                ["pointer"] = root.Pointer.Target is Vector3 at ? new JsonArray(Math.Round(at.X, 1), Math.Round(at.Z, 1)) : null
            }
            : null;
        ui["choice"] = root.Dialogs.Current == root.Choice ? root.Choice.Text : null;
        ui["awaySummary"] = root.Dialogs.Current == root.AwaySummary
            ? new JsonArray(root.AwaySummary.Lines.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray())
            : null;
        ui["playTime"] = Math.Round(root.PlayTime, 1);
        ui["unsaved"] = root.HasUnsavedProgress;
        if (root.Dialogs.Current == root.GameMenu)
        {
            ui["buttons"] = new JsonArray(root.GameMenu.ButtonTexts.Select(t => (JsonNode)t).ToArray());
            ui["confirm"] = root.GameMenu.ConfirmText;
            ui["status"] = root.GameMenu.StatusText;
        }
        if (root.Dialogs.Current == root.SaveDialog)
        {
            ui["name"] = root.SaveDialog.NameText;
            ui["confirm"] = root.SaveDialog.ConfirmText;
        }
        if (root.Dialogs.Current == root.LoadDialog)
        {
            ui["saves"] = Saves(root.LoadDialog.List.Rows);
            ui["savesPrompt"] = root.LoadDialog.List.Prompt;
            ui["confirm"] = root.LoadDialog.Confirming ? "Unsaved progress will be lost." : null;
        }
        if (root.Dialogs.Current == root.FieldDetail && root.FieldDetail.Field is ResourceField field)
        {
            var fieldRows = new JsonObject();
            foreach ((string name, string value) in root.FieldDetail.Rows)
            {
                fieldRows[RowKey(name)] = value;
            }
            ui["field"] = field.Id;
            ui["title"] = ResourceDefs.For(field.Type).Name;
            ui["rows"] = fieldRows;
        }
        if (root.Dialogs.Current == root.Inventory)
        {
            var rows = new JsonArray();
            foreach ((ResourceType type, string name, int amount, string section, bool discovered, int? limit, bool pinned, string? pinTip) in root.Inventory.Rows)
            {
                rows.Add(new JsonObject
                {
                    ["type"] = type.ToString(),
                    ["name"] = name,
                    ["amount"] = amount,
                    ["limit"] = limit,
                    ["section"] = section,
                    ["discovered"] = discovered,
                    ["pinned"] = pinned,
                    ["pinTip"] = pinTip
                });
            }
            ui["inventory"] = rows;
            ui["inventoryChoice"] = root.Inventory.Choice;
            (bool prev, bool next) = root.Inventory.CanStep;
            ui["inventoryArrows"] = new JsonObject
            {
                ["prev"] = prev,
                ["next"] = next
            };
            (float currentWidth, float nextX) = root.Inventory.PickerLayout;
            ui["inventoryPicker"] = new JsonObject
            {
                ["currentWidth"] = Round(currentWidth),
                ["nextX"] = Round(nextX)
            };
            ui["cargo"] = root.Inventory.CargoText;
        }
        if (root.Dialogs.Current == root.ResearchTree)
        {
            var cards = new JsonArray();
            foreach ((ResearchProject project, bool running, float progress, bool selected, bool locked, string outline) in root.ResearchTree.Cards)
            {
                cards.Add(new JsonObject
                {
                    ["project"] = project.ToString(),
                    ["running"] = running,
                    ["progress"] = Round(progress),
                    ["selected"] = selected,
                    ["locked"] = locked,
                    ["outline"] = outline
                });
            }
            var sections = new JsonArray();
            foreach ((int tier, string heading, bool locked, bool isChecked) in root.ResearchTree.Sections)
            {
                sections.Add(new JsonObject
                {
                    ["tier"] = tier,
                    ["heading"] = heading,
                    ["locked"] = locked,
                    ["checked"] = isChecked
                });
            }
            ui["sections"] = sections;
            (ResearchProject shown, string state, string button, bool enabled, string fee, string time, float done) = root.ResearchTree.DrawerShown;
            ui["header"] = root.ResearchTree.HeaderText;
            ui["cards"] = cards;
            ui["drawer"] = new JsonObject
            {
                ["project"] = shown.ToString(),
                ["state"] = state,
                ["button"] = button,
                ["enabled"] = enabled,
                ["fee"] = fee,
                ["time"] = time,
                ["progress"] = Round(done)
            };
        }
        if (root.Dialogs.Current == root.BuildMenu)
        {
            var cells = new JsonArray();
            foreach ((string type, int level, BuildCellState state, string label) in root.BuildMenu.Cells)
            {
                cells.Add(new JsonObject
                {
                    ["type"] = type,
                    ["level"] = level,
                    ["state"] = Camel(state.ToString()),
                    ["label"] = label
                });
            }
            ui["cells"] = cells;
            ui["tier"] = root.BuildMenu.Tier;
            ui["tiers"] = Tiers(root.BuildMenu.TierCells);
            ui["lockedNote"] = root.BuildMenu.LockedNote;
        }
        if (root.Dialogs.Current == root.BuildingDetail && root.BuildingDetail.Building is Building building)
        {
            var rows = new JsonObject();
            foreach ((string name, string value) in root.BuildingDetail.Rows)
            {
                rows[RowKey(name)] = value;
            }
            ui["building"] = building.Id;
            ui["strip"] = new JsonArray(root.BuildingDetail.Strip.Select(entry => (JsonNode)new JsonObject
            {
                ["id"] = entry.Id,
                ["value"] = entry.Value,
                ["tone"] = Camel(entry.Tone.ToString()),
                ["tip"] = entry.Tip
            }).ToArray());
            ui["title"] = root.BuildingDetail.Title;
            ui["state"] = root.BuildingDetail.State?.Text;
            ui["stateTone"] = root.BuildingDetail.State is (_, Tone stateTone) ? Camel(stateTone.ToString()) : null;
            ui["rows"] = rows;
            ui["upgrade"] = root.BuildingDetail.UpgradeShown is (string upgradeText, bool upgradeEnabled, System.Collections.Generic.IReadOnlyList<string> upgradeTip)
                ? new JsonObject
                {
                    ["text"] = upgradeText,
                    ["enabled"] = upgradeEnabled,
                    ["tip"] = new JsonArray(upgradeTip.Select(line => (JsonNode)line).ToArray())
                }
                : null;
            ui["parts"] = new JsonArray(root.BuildingDetail.ShownParts.Select(part => (JsonNode)part).ToArray());
            ui["progress"] = root.BuildingDetail.ProgressShown is float shownProgress ? Round(shownProgress) : null;
            ui["destroy"] = root.BuildingDetail.DestroyText;
            ui["destroyTip"] = root.BuildingDetail.DestroyText is null ? null : root.BuildingDetail.DestroyTip;
            ui["fuel"] = root.BuildingDetail.FuelText;
            ui["output"] = root.BuildingDetail.OutputText;
            ui["recipe"] = root.BuildingDetail.RecipeChoiceText;
            ui["recipeNeeds"] = root.BuildingDetail.RecipeNeeds is (string needs, var shortOf)
                ? new JsonObject
                {
                    ["text"] = needs,
                    ["short"] = new JsonArray(shortOf.Select(s => (JsonNode?)s).ToArray())
                }
                : null;
            ui["order"] = root.BuildingDetail.Order is (string quantity, bool canCraft)
                ? new JsonObject
                {
                    ["quantity"] = quantity,
                    ["canCraft"] = canCraft
                }
                : null;
            ui["mode"] = root.BuildingDetail.ModeText;
            ui["hold"] = root.BuildingDetail.HoldShown is (string holdTarget, string holdLine)
                ? new JsonObject
                {
                    ["target"] = holdTarget,
                    ["line"] = holdLine
                }
                : null;
            ui["queue"] = root.BuildingDetail.QueueRows is System.Collections.Generic.IReadOnlyList<string> queueRows
                ? new JsonArray(queueRows.Select(r => (JsonNode?)r).ToArray())
                : null;
            ui["input"] = root.BuildingDetail.InputChoiceText is (string choice, string note)
                ? new JsonObject
                {
                    ["choice"] = choice,
                    ["note"] = note
                }
                : null;
            ui["trucks"] = root.BuildingDetail.Bays is { } bays
                ? new JsonArray(bays.Select(bay => (JsonNode)new JsonObject
                {
                    ["state"] = bay.State,
                    ["tip"] = bay.Tip
                }).ToArray())
                : null;
            ui["buyTruck"] = root.BuildingDetail.BuyTruck is (string text, bool enabled, string buyTip)
                ? new JsonObject
                {
                    ["text"] = text,
                    ["enabled"] = enabled,
                    ["tip"] = buyTip
                }
                : null;
            ui["sellTruck"] = root.BuildingDetail.SellTruck is (string sellText, bool sellEnabled, string sellTip)
                ? new JsonObject
                {
                    ["text"] = sellText,
                    ["enabled"] = sellEnabled,
                    ["tip"] = sellTip
                }
                : null;
            ui["launch"] = root.BuildingDetail.Launch is var (bill, button, launchEnabled, launchNote, ships)
                ? new JsonObject
                {
                    ["bill"] = new JsonArray(bill.Select(b => (JsonNode)b).ToArray()),
                    ["button"] = button,
                    ["enabled"] = launchEnabled,
                    ["note"] = launchNote,
                    ["ships"] = ships
                }
                : null;
            ui["cargo"] = root.BuildingDetail.CargoShown is var (mode, cargoButton, cargoEnabled, cargoNote, cargoNeeds, manifest, payload, room, repeat)
                ? new JsonObject
                {
                    ["mode"] = mode,
                    ["button"] = cargoButton,
                    ["enabled"] = cargoEnabled,
                    ["note"] = cargoNote,
                    ["needs"] = new JsonArray(cargoNeeds.Select(n => (JsonNode)n).ToArray()),
                    ["manifest"] = new JsonArray(manifest.Select(m => (JsonNode)m).ToArray()),
                    ["payload"] = payload,
                    ["room"] = room,
                    ["repeat"] = repeat
                }
                : null;
            ui["shipHold"] = root.BuildingDetail.ShipHoldShown is { } shipHold ? HoldJson(shipHold) : null;
            ui["shipService"] = root.BuildingDetail.ShipServiceShown is { } service ? ServiceJson(service) : null;
            var adds = new JsonObject();
            foreach ((string resource, string amount) in root.BuildingDetail.Adds)
            {
                adds[resource] = amount;
            }
            ui["adds"] = adds;
            ui["turnDegrees"] = Math.Round(root.BuildingDetail.TurnDegrees, 1);
        }
        return ui;
    }

    /// <summary>Each capacity type's supply, demand, speed, and state, keyed by camel-cased type.</summary>
    private static JsonObject Capacity(Simulation sim)
    {
        var capacity = new JsonObject();
        foreach (CapacityType type in Simulation.CapacityTypes)
        {
            CapacityReading reading = sim.Capacity(type);
            var entry = new JsonObject
            {
                ["supply"] = Round(reading.Supply),
                ["demand"] = Round(reading.Demand),
                ["speed"] = Round(reading.Speed),
                ["state"] = Camel(reading.State.ToString())
            };
            // What Battery Banks hold, only once there is one, so readings without stay as they were.
            if (reading.StoreCapacity > 0f)
            {
                entry["stored"] = Round(reading.Stored);
                entry["storeCapacity"] = Round(reading.StoreCapacity);
                entry["storeFlow"] = Round(reading.StoreFlow);
            }
            capacity[Camel(type.ToString())] = entry;
        }
        return capacity;
    }

    private static JsonObject TopBar(TopBar bar)
    {
        var items = new JsonArray();
        foreach ((ResourceType type, int amount, int? limit, bool full, string text, string tone) in bar.Entries)
        {
            items.Add(new JsonObject
            {
                ["type"] = type.ToString(),
                ["amount"] = amount,
                ["limit"] = limit,
                ["full"] = full,
                ["text"] = text,
                ["tone"] = tone
            });
        }
        return new JsonObject
        {
            ["items"] = items,
            ["power"] = bar.CapacityText(CapacityType.Power),
            ["powerTone"] = bar.CapacityTone(CapacityType.Power),
            ["water"] = bar.CapacityText(CapacityType.Water),
            ["waterTone"] = bar.CapacityTone(CapacityType.Water),
            ["clock"] = bar.ClockText,
            ["store"] = bar.StoreText
        };
    }

    /// <summary>A tooltip's lines while it shows, else null.</summary>
    private static JsonArray? Lines(Tooltip tip)
    {
        if (!tip.Visible)
        {
            return null;
        }
        var lines = new JsonArray();
        foreach (string line in tip.Lines)
        {
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>A status row's label as a snapshot key: "In range" becomes "inRange".</summary>
    private static string RowKey(string label)
    {
        string[] words = label.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var key = new System.Text.StringBuilder(words[0].ToLowerInvariant());
        foreach (string word in words[1..])
        {
            key.Append(char.ToUpperInvariant(word[0])).Append(word[1..]);
        }
        return key.ToString();
    }

    private static string Camel(string name)
    {
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static JsonNode? Build(BuildController builder, DialogHost dialogs)
    {
        if (builder.Line is LineTool tool)
        {
            return new JsonObject
            {
                ["line"] = tool.ToString(),
                ["drag"] = builder.LineDrag is (int fx, int fz, int tx, int tz, bool removes)
                    ? new JsonObject
                    {
                        ["from"] = Pair(fx, fz),
                        ["to"] = Pair(tx, tz),
                        ["removes"] = removes
                    }
                    : null,
                ["tooltip"] = Lines(dialogs.PlacementTip)
            };
        }
        if (builder.Selected is not BuildingType selected)
        {
            return null;
        }

        BuildController.GhostInfo? ghost = builder.CurrentGhost();
        return new JsonObject
        {
            ["selected"] = selected.ToString(),
            ["level"] = builder.SelectedLevel,
            ["facing"] = builder.Facing.ToString(),
            ["fieldsInRange"] = ghost?.FieldsInRange ?? 0,
            ["tooltip"] = Lines(dialogs.PlacementTip),
            ["ghost"] = ghost is BuildController.GhostInfo g
                ? new JsonObject
                {
                    ["anchor"] = Pair(g.AnchorX, g.AnchorZ),
                    ["facing"] = g.Facing.ToString(),
                    ["width"] = g.Width,
                    ["depth"] = g.Depth,
                    ["placeable"] = g.Placeable,
                    ["affordable"] = g.Affordable
                }
                : null
        };
    }

    // A tier picker's cells: label, whether it can be chosen, and whether it is checked (never, today).
    private static JsonArray Tiers(System.Collections.Generic.IReadOnlyList<(string Label, bool Locked, bool Checked)> cells)
    {
        var list = new JsonArray();
        foreach ((string label, bool locked, bool isChecked) in cells)
        {
            list.Add(new JsonObject
            {
                ["label"] = label,
                ["locked"] = locked,
                ["checked"] = isChecked
            });
        }
        return list;
    }

    private static JsonArray Unlocked(Simulation sim)
    {
        var list = new JsonArray();
        foreach (BuildingType type in Enum.GetValues<BuildingType>())
        {
            if (sim.IsUnlocked(type))
            {
                list.Add(type.ToString());
            }
        }
        return list;
    }

    /// <summary>The worked-out map cells in cell order, each with its deposit.</summary>
    private static JsonArray WorkedOut(Simulation sim)
    {
        var list = new JsonArray();
        foreach (((int x, int z), ResourceType deposit) in sim.WorkedOut.OrderBy(e => e.Key.MapX).ThenBy(e => e.Key.MapZ))
        {
            list.Add(new JsonObject
            {
                ["mapCell"] = Pair(x, z),
                ["deposit"] = deposit.ToString()
            });
        }
        return list;
    }

    private static JsonArray Trucks(Simulation sim)
    {
        var list = new JsonArray();
        foreach (Truck t in sim.Trucks)
        {
            list.Add(new JsonObject
            {
                ["id"] = t.Id,
                ["depot"] = t.Depot.Id,
                ["bay"] = t.Bay,
                ["state"] = Camel(t.State.ToString()),
                ["position"] = Pair(t.Position.X, t.Position.Z),
                ["cargo"] = t.Cargo?.ToString(),
                ["amount"] = Round(t.Amount),
                ["target"] = t.Target?.Id
            });
        }
        return list;
    }

    private static JsonArray Buildings(Simulation sim)
    {
        var list = new JsonArray();
        foreach (Building b in sim.Buildings)
        {
            list.Add(new JsonObject
            {
                ["id"] = b.Id,
                ["type"] = b.Type.ToString(),
                ["level"] = b.Level,
                ["anchor"] = Pair(b.AnchorX, b.AnchorZ),
                ["facing"] = b.Facing.ToString(),
                ["width"] = b.Width,
                ["depth"] = b.Depth,
                ["workedFields"] = new JsonArray(b.WorkedFields.Values.Select(field => (JsonNode)field.Id).ToArray()),
                ["enabled"] = b.Enabled,
                ["built"] = b.Built,
                ["buildLeft"] = Round(b.BuildLeft),
                ["online"] = b.Online,
                ["output"] = Amounts(b.Output),
                ["burning"] = b.BurnLeft > 0f ? b.Burning?.ToString() : null,
                ["producing"] = b.Def.ProduceSeconds > 0f ? sim.OutputOf(b)?.ToString() : null,
                ["recipe"] = b.Recipe?.Name,
                ["queue"] = b.Queues
                    ? new JsonArray(b.Queue.Select(o => (JsonNode?)new JsonObject
                    {
                        ["recipe"] = b.Recipes[o.RecipeIndex].Name,
                        ["remaining"] = o.Remaining
                    }).ToArray())
                    : null,
                ["hold"] = b.Hold is HoldOrder hold
                    ? new JsonObject
                    {
                        ["recipe"] = b.Recipes[hold.RecipeIndex].Name,
                        ["target"] = hold.Target
                    }
                    : null,
                ["display"] = DisplayStandViews.DisplayedOutput(sim, b)?.ToString(),
                ["charge"] = b.Def.StoreCapacity > 0f ? Round(b.Charge) : null,
                ["status"] = Camel(sim.BuildingStatusOf(b).State.ToString()),
                ["idleReason"] = sim.BuildingStatusOf(b).IdleReason
            });
        }
        return list;
    }

    private static JsonArray Fields(Simulation sim, ResourceFieldViews views)
    {
        var list = new JsonArray();
        foreach (ResourceField f in sim.Fields)
        {
            list.Add(new JsonObject
            {
                ["id"] = f.Id,
                ["type"] = f.Type.ToString(),
                ["mapCell"] = Pair(f.MapX, f.MapZ),
                ["amount"] = Round(f.Amount),
                ["stage"] = f.Stage,
                ["visibleModels"] = views.VisibleModels(f.Id),
                ["explored"] = sim.IsExplored(f.MapX, f.MapZ),
                ["growing"] = f.Growing,
                ["motherlode"] = f.Motherlode?.ToString()
            });
        }
        return list;
    }

    private static JsonObject Stockpile(Simulation sim)
    {
        var stock = new JsonObject();
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            sim.Stockpile.TryGetValue(type, out float amount);
            stock[type.ToString()] = Round(amount);
        }
        return stock;
    }

    private static JsonObject Amounts(System.Collections.Generic.Dictionary<ResourceType, float> buffer)
    {
        var amounts = new JsonObject();
        foreach ((ResourceType type, float amount) in buffer.OrderBy(entry => entry.Key))
        {
            amounts[type.ToString()] = Round(amount);
        }
        return amounts;
    }

    private static JsonArray Discovered(Simulation sim)
    {
        var list = new JsonArray();
        foreach (ResourceType type in Enum.GetValues<ResourceType>().Where(sim.IsDiscovered))
        {
            list.Add(type.ToString());
        }
        return list;
    }

    private static JsonArray Pair(float x, float z)
    {
        return new JsonArray(Round(x), Round(z));
    }

    private static JsonArray Pair(int x, int z)
    {
        return new JsonArray(x, z);
    }

    private static double Round(float value)
    {
        return Math.Round(value, 3);
    }
}
