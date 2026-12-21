using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Presentation.Ui;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Presentation.Space;

/// <summary>
/// The flight overlay: a reticle at the center; a marker on every point of interest with its name
/// and distance (at the screen's edge when off screen); and along the bottom (over the cockpit's
/// console) the speed, the throttle as a bar with the target marked, the altitude above the nearest
/// planet, "L: Land" in the landing zone ("L: Dock at Home Station" at a station's berth), the
/// cruise drive's line, and the controls.
/// </summary>
public partial class FlightHud : UiLayer
{
    private const float BarWidth = 220f;
    private const float BarHeight = 10f;

    private Label _speed = null!;
    private Label _altitude = null!;
    private Label _hold = null!;
    private Label _land = null!;
    private Label _controls = null!;
    private Label _reticle = null!;
    private ColorRect _bar = null!;
    private ColorRect _fill = null!;
    private ColorRect _target = null!;
    private Label _cruise = null!;
    private ColorRect _charge = null!;
    private ColorRect _chargeFill = null!;
    private Label _fuel = null!;
    private Label _hull = null!;
    private Label _noFuel = null!;
    private Label _message = null!;
    private Label _ride = null!;
    private Label _match = null!;
    private StickCue _stickCue = null!;
    private ulong _messageUntil;

    /// <summary>Whether the stick's rings and pointer show (for the snapshot).</summary>
    public bool StickCueShown => _stickCue.Visible;

    private const string FlightControls =
        "W/S throttle   X stop   F match speed   A/D strafe   Space/Ctrl up and down   Mouse turn   M mouse mode   Click fire   Q/E roll   C cruise   V view   Tab ride along   Esc menu";
    private const string RideControls = "Tab next ship (then your own)   F3 debug   Esc menu";

    /// <summary>The ride panel's text while riding along (for the snapshot); null when not riding.</summary>
    public string? RideText => _ride.Visible ? _ride.Text : null;

    /// <summary>The match line ("F: match Patrol" or "Matching Patrol"; for the snapshot); null when hidden.</summary>
    public string? MatchText => _match.Visible ? _match.Text : null;
    private ColorRect _fuelBar = null!;
    private ColorRect _fuelFill = null!;
    private ColorRect _hullBar = null!;
    private ColorRect _hullFill = null!;

    /// <summary>The fuel and hull bars' width.</summary>
    private const float GaugeWidth = 160f;
    private readonly List<(PointOfInterest Point, Control Box, ColorRect Dot, Label Text)> _markers = new();
    private readonly Dictionary<AiShip, (Control Box, ReferenceRect Frame, Label Text)> _shipMarkers = new();

    /// <summary>A ship marker's frame: hollow, so the ship shows inside it.</summary>
    private const float ShipFrame = 18f;

    /// <summary>The AI ships' markers shown now: each ship's id, whether it holds a grudge against the player, its team, and its text.</summary>
    public IEnumerable<(int Id, bool Grudge, string Team, string Text)> ShipMarkers =>
        _shipMarkers.Select(m => (m.Key.Id, m.Value.Frame.BorderColor == UiTheme.Danger, m.Key.Team.ToString(), m.Value.Text.Text));

    /// <summary>An arena team's marker color, alternating blue and orange by team (patrols in play are dim or the danger color).</summary>
    public static Color TeamColor(Team team) => team.Id % 2 == 0 ? new Color(0.45f, 0.72f, 1f) : new Color(1f, 0.62f, 0.25f);

    private const float MarkerDot = 8f;
    private const float EdgeMargin = 28f;

    /// <summary>The band along the bottom kept clear of markers: the cruise and Land lines, the readouts, and the controls.</summary>
    private const float BottomBand = 215f;
    private const float ChargeWidth = 60f;

    /// <summary>The point of interest the drive would lock if the charge ended now, for the snapshot; null when none.</summary>
    public PointOfInterest? Aimed { get; private set; }

    /// <summary>How long the hit marker shows after the player's bolt lands (s).</summary>
    private const double HitMarkerSeconds = 0.25;

    private Label _hitMarker = null!;
    private long _seenEffect = -1;
    private ulong _hitMarkerUntil;

    /// <summary>Whether the hit marker shows (for the snapshot).</summary>
    public bool HitMarkerShown => _hitMarker.Visible;

    public override void _Ready()
    {
        base._Ready();
        Layer = 5;
        _reticle = UiTheme.MakeLabel("+", UiTheme.TitleSize, UiTheme.Text);
        _speed = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Text);
        _altitude = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Text);
        _hold = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.Text);
        _land = UiTheme.MakeLabel("L: Land", UiTheme.TitleSize, UiTheme.Accent);
        _controls = UiTheme.MakeLabel(FlightControls, UiTheme.SmallSize, UiTheme.TextDim);
        _ride = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Text);
        _ride.HorizontalAlignment = HorizontalAlignment.Center;
        _ride.Visible = false;
        _match = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Text);
        _match.Visible = false;
        _bar = new ColorRect
        {
            Color = UiTheme.Cell,
            Size = new Vector2(BarWidth, BarHeight)
        };
        _fill = new ColorRect
        {
            Color = UiTheme.Good,
            Size = new Vector2(0f, BarHeight)
        };
        _target = new ColorRect
        {
            Color = UiTheme.Accent,
            Size = new Vector2(3f, BarHeight + 8f)
        };
        _cruise = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Text);
        _charge = new ColorRect
        {
            Color = UiTheme.Cell,
            Size = new Vector2(ChargeWidth, 4f),
            Visible = false
        };
        _chargeFill = new ColorRect
        {
            Color = UiTheme.Accent,
            Size = new Vector2(0f, 4f)
        };
        _charge.AddChild(_chargeFill);
        _fuel = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.Text);
        _hull = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.Text);
        _noFuel = UiTheme.MakeLabel("No fuel: 10% thrust", UiTheme.BodySize, UiTheme.Short);
        _message = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Text);
        _message.Visible = false;
        _hitMarker = UiTheme.MakeLabel("\u00d7", UiTheme.TitleSize * 2, UiTheme.Accent);
        _hitMarker.Visible = false;
        _stickCue = new StickCue
        {
            Name = "StickCue",
            Visible = false
        };
        Root.AddChild(_stickCue);
        (_fuelBar, _fuelFill) = MakeGauge();
        (_hullBar, _hullFill) = MakeGauge();
        foreach (Control control in new Control[] { _reticle, _hitMarker, _speed, _altitude, _hold, _land, _cruise, _controls, _bar, _charge, _fuel, _hull, _noFuel, _message, _fuelBar, _hullBar, _ride, _match })
        {
            control.MouseFilter = Control.MouseFilterEnum.Ignore;
            if (control is Label label)
            {
                // The HUD sits over whatever is outside (the planet, the sun's disc), so its text
                // carries a dark outline, as the debug overlay's does.
                label.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.06f, 0.05f));
                label.AddThemeConstantOverride("outline_size", 5);
            }
            Root.AddChild(control);
        }
        _bar.AddChild(_fill);
        _bar.AddChild(_target);
    }

    /// <summary>Updates the readouts from the system's ship, and the markers from the view's camera.</summary>
    /// <summary>The land prompt as shown ("L: Land on III", or why not), or null when hidden.</summary>
    public string? LandText => _land.Visible ? _land.Text : null;

    /// <summary>The hold line as shown ("Hold 12 / 25"), or null when hidden.</summary>
    public string? HoldText => _hold.Visible ? _hold.Text : null;

    /// <summary>The fuel gauge's line as shown ("Fuel 300 / 300").</summary>
    public string FuelText => _fuel.Text;

    /// <summary>The hull gauge's line as shown ("Hull 100 / 100").</summary>
    public string HullText => _hull.Text;

    /// <summary>The message line as shown (a wreck's tow, recovered cargo), or null when none.</summary>
    public string? MessageText => _message.Visible ? _message.Text : null;

    /// <summary>
    /// Shows a line above the middle of the view for some seconds of real time: what space has to
    /// say while the planet's toasts wait (a wreck's tow, recovered cargo).
    /// </summary>
    public void ShowMessage(string text, double seconds)
    {
        _message.Text = text;
        _message.Visible = true;
        _messageUntil = Time.GetTicksMsec() + (ulong)(seconds * 1000.0);
    }

    /// <summary>The empty tank's warning as shown, or null when the tank has fuel.</summary>
    public string? NoFuelText => _noFuel.Visible ? _noFuel.Text : null;

    private static (ColorRect Bar, ColorRect Fill) MakeGauge()
    {
        var bar = new ColorRect
        {
            Color = UiTheme.Cell,
            Size = new Vector2(GaugeWidth, 8f)
        };
        var fill = new ColorRect
        {
            Color = UiTheme.Good,
            Size = new Vector2(GaugeWidth, 8f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        bar.AddChild(fill);
        return (bar, fill);
    }

    /// <summary>
    /// The Fuel and Hull gauges at the bottom left, each a bar under its line; a bar turns to the
    /// warning color under 20% (fuel) or 25% (hull). An empty tank shows "No fuel: 10% thrust".
    /// </summary>
    private void PlaceGauges(StarSystem system, ShipDef def, Vector2 size, float bottom, bool outside)
    {
        float left = 40f;
        float fuelShare = Mathf.Clamp(system.Fuel / def.FuelCapacity, 0f, 1f);
        float hullShare = Mathf.Clamp(system.Hull / def.Hull, 0f, 1f);
        _fuel.Text = $"Fuel {Mathf.FloorToInt(system.Fuel + 1e-4f)} / {def.FuelCapacity:0}";
        _hull.Text = $"Hull {Mathf.CeilToInt(system.Hull - 1e-4f)} / {def.Hull:0}";
        _fuel.Position = new Vector2(left, bottom - 96f);
        _fuelBar.Position = new Vector2(left, bottom - 76f);
        _hull.Position = new Vector2(left, bottom - 62f);
        _hullBar.Position = new Vector2(left, bottom - 42f);
        _fuel.Size = _hull.Size = Vector2.Zero;
        _fuelFill.Size = new Vector2(GaugeWidth * fuelShare, 8f);
        _hullFill.Size = new Vector2(GaugeWidth * hullShare, 8f);
        _fuelFill.Color = fuelShare < 0.2f ? UiTheme.Short : UiTheme.Good;
        _hullFill.Color = hullShare < 0.25f ? UiTheme.Short : UiTheme.Good;
        // In the cockpit the console's screens show both; the HUD's gauges are for the outside view.
        _fuel.Visible = _hull.Visible = _fuelBar.Visible = _hullBar.Visible = outside;
        _noFuel.Visible = system.TankEmpty;
        Place(_noFuel, size.X / 2f, size.Y / 2f + 60f);
        if (_message.Visible && Time.GetTicksMsec() > _messageUntil)
        {
            _message.Visible = false;
        }
        Place(_message, size.X / 2f, size.Y / 2f - 90f);
    }

    public void Refresh(StarSystem system, SpaceView view, string? cannotLand = null, CargoHold? hold = null, AiShip? matching = null, FlightStick? stick = null)
    {
        if (system.Ship is not Ship ship)
        {
            return;
        }
        CruiseDrive cruise = system.Cruise;
        Aimed = cruise.State == CruiseState.Cruising ? null : AimedAt(system, ship);
        PlaceMarkers(system, view);
        Vector2 size = UiSize;
        float bottom = size.Y - 24f;
        Place(_controls, size.X / 2f, bottom);
        Place(_land, size.X / 2f, bottom - 120f);
        // At a station's berth: "L: Dock at Home Station", the ease, or "L: Undock" while docked.
        // In a landing zone: "L: Land on III" (Home's reads "L: Land"), or why not.
        string? dock = DockText(system) ?? (system.RecoverablePod is not null ? "L: Recover cargo" : null);
        _land.Visible = dock is not null || system.LandingPlanet is not null;
        if (dock is not null)
        {
            _land.Text = dock;
            _land.AddThemeColorOverride("font_color", UiTheme.Accent);
        }
        else if (system.LandingPlanet is PlanetBody landing)
        {
            _land.Text = cannotLand ?? (landing.Home ? "L: Land" : $"L: Land on {landing.Name}");
            _land.AddThemeColorOverride("font_color", cannotLand is null ? UiTheme.Accent : UiTheme.Short);
        }

        double speed = cruise.State == CruiseState.Cruising ? cruise.Speed : ship.Velocity.Length();
        _speed.Text = "Speed " + SpeedText(speed);
        double altitude = system.Altitude;
        PlanetBody nearest = system.NearestPlanet;
        _altitude.Text = "Altitude " + DistanceText(altitude) + (nearest.Home ? "" : $" ({nearest.Name})");

        Place(_cruise, size.X / 2f, bottom - 150f);
        // Matching speed, under the reticle: "F: match Patrol" while a ship is ahead within reach,
        // "Matching Patrol" while F holds.
        AiShip? ahead = matching ?? (cruise.State == CruiseState.Off && system.Dock == DockState.None ? SpeedMatch.Candidate(system) : null);
        _match.Visible = ahead is not null;
        if (ahead is not null)
        {
            _match.Text = matching is not null ? $"Matching {ahead.Def.Name}" : $"F: match {ahead.Def.Name}";
            _match.AddThemeColorOverride("font_color", matching is not null ? UiTheme.Text : UiTheme.Accent);
            Place(_match, size.X / 2f, size.Y / 2f + 56f);
        }
        _cruise.Text = CruiseText(system, cruise);
        _cruise.AddThemeColorOverride("font_color", cruise.State == CruiseState.Off && (system.CruiseBlocker is not null || system.TankEmpty) ? UiTheme.TextDim : UiTheme.Text);
        _charge.Visible = cruise.State == CruiseState.Charging;
        _charge.Position = new Vector2(size.X / 2f - ChargeWidth / 2f, size.Y / 2f - 30f);
        _chargeFill.Size = new Vector2(ChargeWidth * (1f - cruise.ChargeLeft / CruiseDrive.ChargeSeconds), 4f);
        Place(_speed, size.X / 2f - BarWidth / 2f - 90f, bottom - 60f);
        Place(_altitude, size.X / 2f + BarWidth / 2f + 90f, bottom - 60f);
        // Beside the altitude, under it: the hold's fill.
        _hold.Visible = hold is not null;
        if (hold is not null)
        {
            _hold.Text = $"Hold {Mathf.CeilToInt(hold.Used)} / {(int)hold.Capacity}";
            Place(_hold, size.X / 2f + BarWidth / 2f + 90f, bottom - 38f);
        }
        _bar.Position = new Vector2(size.X / 2f - BarWidth / 2f, bottom - 64f);
        float top = ship.Def.TopSpeed;
        _fill.Size = new Vector2(BarWidth * Mathf.Clamp(Mathf.Max(ship.ForwardSpeed, 0f) / top, 0f, 1f), BarHeight);
        _target.Position = new Vector2(BarWidth * Mathf.Clamp(ship.Throttle / top, 0f, 1f) - 1.5f, -4f);
        Place(_reticle, size.X / 2f, size.Y / 2f + 10f);
        ShowHitMarker(system);
        Place(_hitMarker, size.X / 2f, size.Y / 2f + 10f);
        // In Stick mode, the stick's rings and pointer round the reticle (hidden riding along, below).
        _stickCue.Visible = false;
        if (stick is { Mode: FlightMouse.Stick })
        {
            _stickCue.ShowStick(stick, size / 2f, size.Y);
        }
        PlaceGauges(system, ship.Def, size, bottom, view.Outside);
        ShowRide(system, view, size);
    }

    /// <summary>
    /// Riding along: the ride panel at the top (the ridden ship's type, team, hull, situation,
    /// branch, target, and speed) and the player's own readouts hidden, since the view is not
    /// theirs. Otherwise the panel is hidden.
    /// </summary>
    private void ShowRide(StarSystem system, SpaceView view, Vector2 size)
    {
        AiShip? ai = view.Ridden;
        bool riding = ai?.Ship is not null;
        _ride.Visible = riding;
        _controls.Text = riding ? RideControls : FlightControls;
        _controls.Size = _controls.GetCombinedMinimumSize();
        if (!riding)
        {
            return;
        }
        foreach (Control own in new Control[] { _reticle, _hitMarker, _speed, _altitude, _hold, _land, _cruise, _charge, _bar, _fuel, _hull, _fuelBar, _hullBar, _noFuel, _match, _stickCue })
        {
            own.Visible = false;
        }
        _ride.Text = RidePanel(system, ai!);
        _ride.Size = _ride.GetCombinedMinimumSize();
        _ride.Position = new Vector2(size.X / 2f - _ride.Size.X / 2f, 24f);
    }

    /// <summary>The ride panel's lines for a ridden ship.</summary>
    public static string RidePanel(StarSystem system, AiShip ai)
    {
        Ship ship = ai.Ship!;
        string target = "no target";
        if (AiSenses.Target(ai) is Ship aimed)
        {
            string name = ai.Board.Target == Blackboard.PlayerTarget ? "your ship" : system.AiShips.FirstOrDefault(s => s.TargetId == ai.Board.Target) is AiShip other ? $"{other.Def.Name} ({other.Team})" : "a ship";
            target = $"target {name}, {DistanceText(SpacePos.Distance(ship.Position, aimed.Position))}";
        }
        return $"Riding along: {ai.Def.Name} ({ai.Team}), hull {Mathf.CeilToInt(ai.Hull - 1e-4f)} / {ai.Def.Hull:0}\n"
            + $"{ai.Board.Situation}: {ai.Board.Branch}\n"
            + $"{target}   speed {SpeedText(ship.Velocity.Length())}";
    }

    /// <summary>A bolt of the player's landing on another ship shows a cross on the reticle for a moment.</summary>
    private void ShowHitMarker(StarSystem system)
    {
        foreach (SpaceEffect effect in system.Effects)
        {
            if (effect.Seq <= _seenEffect)
            {
                continue;
            }
            bool landed = _seenEffect >= 0 && effect.Kind == SpaceEffectKind.Hit
                && effect.Owner == Blackboard.PlayerTarget && effect.Struck > Blackboard.PlayerTarget;
            if (landed)
            {
                _hitMarkerUntil = Time.GetTicksMsec() + (ulong)(HitMarkerSeconds * 1000);
            }
        }
        _seenEffect = system.Effects.Count > 0 ? system.Effects[^1].Seq : Math.Max(_seenEffect, 0);
        _hitMarker.Visible = Time.GetTicksMsec() < _hitMarkerUntil;
    }

    /// <summary>The docking line: what L does at a station's berth, the ease in or out, or null away from one.</summary>
    public static string? DockText(StarSystem system)
    {
        return system.Dock switch
        {
            DockState.Docked => "L: Undock",
            DockState.Docking => $"Docking at {system.DockedAt?.Name}",
            DockState.Undocking => "Undocking",
            _ => system.DockableStation is Station station ? $"L: Dock at {station.Name}" : null
        };
    }

    /// <summary>The cruise drive's line: how to engage it, what stops it, the charge, or the trip.</summary>
    private string CruiseText(StarSystem system, CruiseDrive cruise)
    {
        switch (cruise.State)
        {
            case CruiseState.Charging:
                return Aimed is PointOfInterest aimed ? $"Cruise: charging, to {aimed.Name}" : "Cruise: charging";
            case CruiseState.Cruising:
                string to = cruise.Locked is PointOfInterest locked ? $" to {locked.Name}" : "";
                return $"Cruise {SpeedText(cruise.Speed)}{to}   C: Drop out";
            default:
                if (system.CruiseBlocker is PointOfInterest blocker)
                {
                    return $"Too close to {blocker.Name} to cruise";
                }
                if (system.TankEmpty)
                {
                    return "No fuel to cruise";
                }
                return Aimed is PointOfInterest target ? $"C: Cruise to {target.Name}" : "C: Cruise";
        }
    }

    /// <summary>
    /// The point the drive would lock: the nearest the nose within the lock angle, of those the
    /// ship is outside (the sim's rule, shown before the charge ends).
    /// </summary>
    private static PointOfInterest? AimedAt(StarSystem system, Ship ship)
    {
        PointOfInterest? aimed = null;
        float best = CruiseDrive.LockAngle;
        foreach (PointOfInterest point in system.Points)
        {
            if (SpacePos.Distance(ship.Position, point.Center) < point.ArrivalRadius)
            {
                continue;
            }
            float angle = ship.Forward.AngleTo(CruiseDrive.Direction(ship.Position, point.Center));
            if (angle <= best)
            {
                best = angle;
                aimed = point;
            }
        }
        return aimed;
    }

    /// <summary>A marker on each point of interest: where it is on screen, or pinned to the edge toward it.</summary>
    private void PlaceMarkers(StarSystem system, SpaceView view)
    {
        // A marker per point: made again whenever the list changes (a station deployed, a pod left or recovered).
        if (_markers.Count != system.Points.Count || _markers.Where((m, i) => m.Point != system.Points[i]).Any())
        {
            foreach ((PointOfInterest _, Control old, ColorRect _, Label _) in _markers)
            {
                old.QueueFree();
            }
            _markers.Clear();
            foreach (PointOfInterest point in system.Points)
            {
                (Control box, ColorRect dot, Label text) = MakeMarker();
                _markers.Add((point, box, dot, text));
            }
        }
        Camera3D camera = view.Camera;
        SpacePos eye = view.Anchor + camera.Position;
        Vector2 size = UiSize;
        Vector2 middle = size / 2f;
        PointOfInterest? locked = system.Cruise.Locked;
        float bottomEdge = size.Y - BottomBand;
        var spots = new List<(Control Box, Label Text, Vector2 At)>();

        // Where a direction from the eye lands on screen, or pinned to the edge of the marker area
        // on the line from the middle toward it.
        (Vector2 At, bool OnScreen) Project(Vector3 direction)
        {
            Vector3 world = camera.GlobalPosition + direction * 1_000f;
            Vector3 local = camera.GlobalBasis.Inverse() * direction;
            Vector2 at;
            bool onScreen = false;
            if (!camera.IsPositionBehind(world))
            {
                at = ToUi(camera.UnprojectPosition(world));
                onScreen = at.X >= EdgeMargin && at.X <= size.X - EdgeMargin && at.Y >= EdgeMargin && at.Y <= bottomEdge;
            }
            else
            {
                at = middle + new Vector2(local.X, -local.Y).Normalized() * size.Length();
            }
            if (!onScreen)
            {
                Vector2 toward = at - middle;
                float room = toward.Y > 0f ? bottomEdge - middle.Y : middle.Y - EdgeMargin;
                float scale = Mathf.Min(
                    toward.X == 0f ? float.MaxValue : Mathf.Abs((middle.X - EdgeMargin) / toward.X),
                    toward.Y == 0f ? float.MaxValue : Mathf.Abs(room / toward.Y));
                at = middle + toward * Mathf.Min(scale, 1f);
            }
            return (at, onScreen);
        }

        foreach ((PointOfInterest point, Control box, ColorRect dot, Label text) in _markers)
        {
            (Vector2 at, bool onScreen) = Project(CruiseDrive.Direction(eye, point.Center));
            bool highlighted = point == locked || point == Aimed;
            Color color = highlighted ? UiTheme.Accent : onScreen ? UiTheme.Text : UiTheme.TextDim;
            dot.Color = color;
            double distance = point.Planet is PlanetBody planet
                ? StarSystem.AltitudeOver(planet, eye)
                : SpacePos.Distance(eye, point.Center);
            text.Text = $"{point.Label}\n{DistanceText(Math.Max(0, distance))}";
            // A salvage pod counts down its time left, in the warning color in its last minute.
            if (point.Kind == PointKind.Pod && system.Pods.FirstOrDefault(p => p.Name == point.Name)?.ExpiresAt is double gone)
            {
                double left = Math.Max(0, gone - system.Time);
                text.Text += $"  {(int)(left / 60)}:{(int)(left % 60):00}";
                if (left < 60)
                {
                    color = UiTheme.Warning;
                }
            }
            text.AddThemeColorOverride("font_color", color);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            Vector2 min = text.GetCombinedMinimumSize();
            text.Size = min;
            box.Position = at;
            spots.Add((box, text, at));
        }
        PlaceShipMarkers(system, eye, Project, spots, view.Ridden);
        // Each marker's text sits below its dot (above it at the bottom), kept on screen. Placed from the top down, a text
        // that would touch one above it (or a dot) moves down past it, so no two overlap.
        spots.Sort((a, b) => a.At.Y.CompareTo(b.At.Y));
        var placed = new List<Rect2>();
        foreach ((Control _, Label _, Vector2 at) in spots)
        {
            placed.Add(new Rect2(at - new Vector2(MarkerDot, MarkerDot) / 2f, new Vector2(MarkerDot, MarkerDot)));
        }
        foreach ((Control box, Label text, Vector2 at) in spots)
        {
            Vector2 min = text.Size;
            // Above the dot when below it would reach into the bottom band.
            float top = at.Y + 8f + min.Y > bottomEdge ? at.Y - 8f - min.Y : at.Y + 8f;
            var rect = new Rect2(new Vector2(Mathf.Clamp(at.X - min.X / 2f, 4f, size.X - min.X - 4f), top), min);
            for (int tries = 0; tries < 12; tries++)
            {
                int hit = placed.FindIndex(r => r.Intersects(rect));
                if (hit < 0)
                {
                    break;
                }
                rect.Position = new Vector2(rect.Position.X, placed[hit].End.Y + 2f);
            }
            placed.Add(rect);
            text.Position = rect.Position - at;
        }
    }

    private (Control Box, ColorRect Dot, Label Text) MakeMarker()
    {
        var box = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var dot = new ColorRect
        {
            Size = new Vector2(MarkerDot, MarkerDot),
            Position = new Vector2(-MarkerDot / 2f, -MarkerDot / 2f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        Label text = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.Text);
        text.MouseFilter = Control.MouseFilterEnum.Ignore;
        text.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.06f, 0.05f));
        text.AddThemeConstantOverride("outline_size", 4);
        box.AddChild(dot);
        box.AddChild(text);
        Root.AddChild(box);
        Root.MoveChild(box, 0);
        return (box, dot, text);
    }

    /// <summary>A ship's marker: a hollow frame around the ship (a dot would hide it) and its text.</summary>
    private (Control Box, ReferenceRect Frame, Label Text) MakeShipMarker()
    {
        (Control box, ColorRect dot, Label text) = MakeMarker();
        dot.QueueFree();
        var frame = new ReferenceRect
        {
            EditorOnly = false,
            BorderWidth = 2f,
            Size = new Vector2(ShipFrame, ShipFrame),
            Position = new Vector2(-ShipFrame / 2f, -ShipFrame / 2f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        box.AddChild(frame);
        return (box, frame, text);
    }

    /// <summary>
    /// A marker on each awake AI ship within sensor range of the player's ship: a hollow frame
    /// round it, grey with its name while neutral, in the danger color while it holds a grudge
    /// against the player, with its distance. Made when it comes into range and freed when it leaves.
    /// </summary>
    private void PlaceShipMarkers(StarSystem system, SpacePos eye, Func<Vector3, (Vector2 At, bool OnScreen)> project,
        List<(Control Box, Label Text, Vector2 At)> spots, AiShip? ridden)
    {
        foreach (AiShip ai in system.AiShips)
        {
            // Riding along, markers are taken round the ridden ship, which has none of its own.
            Ship? center = ridden?.Ship ?? system.Ship;
            bool inRange = ai != ridden && ai.Ship is Ship near && center is not null
                && SpacePos.Distance(near.Position, center.Position) < AiSenses.SensorRange;
            if (!inRange)
            {
                if (_shipMarkers.Remove(ai, out (Control Box, ReferenceRect Frame, Label Text) gone))
                {
                    gone.Box.QueueFree();
                }
                continue;
            }
            if (!_shipMarkers.TryGetValue(ai, out (Control Box, ReferenceRect Frame, Label Text) marker))
            {
                marker = MakeShipMarker();
                _shipMarkers[ai] = marker;
            }
            Ship ship = ai.Ship!;
            (Vector2 at, _) = project(CruiseDrive.Direction(eye, ship.Position));
            bool grudge = ai.Board.HasGrudge(system.Time) && ai.Board.Target == Blackboard.PlayerTarget;
            bool arena = ai.Team != Team.Patrols;
            Color color = grudge ? UiTheme.Danger : arena ? TeamColor(ai.Team) : UiTheme.TextDim;
            marker.Frame.BorderColor = color;
            marker.Text.Text = $"{ai.Def.Name}\n{DistanceText(SpacePos.Distance(eye, ship.Position))}";
            marker.Text.AddThemeColorOverride("font_color", color);
            marker.Text.HorizontalAlignment = HorizontalAlignment.Center;
            marker.Text.Size = marker.Text.GetCombinedMinimumSize();
            marker.Box.Position = at;
            spots.Add((marker.Box, marker.Text, at));
        }
    }

    /// <summary>A distance as the HUD reads it: meters below 10 km, km with separators below a million km, then "1.4M km".</summary>
    public static string DistanceText(double meters)
    {
        if (meters < 10_000)
        {
            return $"{meters:F0} m";
        }
        double km = meters / 1_000;
        return km < 1_000_000 ? $"{km:N0} km" : $"{km / 1_000_000:F1}M km";
    }

    /// <summary>A speed: m/s at flight speeds, then km/s, then "1.2M km/s".</summary>
    public static string SpeedText(double metersPerSecond)
    {
        if (metersPerSecond < 10_000)
        {
            return $"{metersPerSecond:F0} m/s";
        }
        double km = metersPerSecond / 1_000;
        return km < 1_000_000 ? $"{km:N0} km/s" : $"{km / 1_000_000:F1}M km/s";
    }

    /// <summary>Centers a label on a point (its baseline near y).</summary>
    private static void Place(Label label, float x, float y)
    {
        Vector2 min = label.GetCombinedMinimumSize();
        label.Position = new Vector2(x - min.X / 2f, y - min.Y);
    }
}
