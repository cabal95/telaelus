using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Space;

/// <summary>
/// Patrols: one per field from the seed, riding their loops as a formula of time until the player
/// comes near, then flying by the player's flight model with a brain and a pilot. See "AI ships" in
/// docs/blueprints/space.md.
/// </summary>
public sealed partial class StarSystem
{
    /// <summary>A patrol on rails wakes when the player's ship comes this near its leader's place (m).</summary>
    public const float WakeRange = 20_000f;

    /// <summary>An awake patrol with no grudge sleeps when every ship is this far from the player's (m).</summary>
    public const float SleepRange = 30_000f;

    /// <summary>A spawned patrol's loop: a circle of this radius through the spawn point (m).</summary>
    public const float SpawnedLoopRadius = 1_500f;

    private readonly List<Patrol> _patrols = new();
    private readonly List<AiShip> _aiShips = new();
    private readonly Dictionary<int, AiShip> _aiByBody = new();
    private readonly List<(Team A, Team B)> _hostile = new();
    private long _aiTick;

    /// <summary>Every patrol: the generated ones by field, then any spawned.</summary>
    public IReadOnlyList<Patrol> Patrols => _patrols;

    /// <summary>Every AI ship, by id.</summary>
    public IReadOnlyList<AiShip> AiShips => _aiShips;

    /// <summary>
    /// The system clock (s). The session sets it from its own ticks before each step, so it is the
    /// game's time and runs on while the player is on a planet; a system on its own counts it up.
    /// Rails, grudges, and fights read it.
    /// </summary>
    public double Time { get; set; }

    /// <summary>What the AI costs (<see cref="Ai.AiStats"/>).</summary>
    public AiStats AiStats { get; } = new();

    private void AddPatrols()
    {
        foreach (AsteroidField field in Layout.Fields)
        {
            PatrolSpec spec = SystemGenerator.Patrol(Seed, field);
            var route = new PatrolRoute(spec.Waypoints, spec.Up, SystemGenerator.PatrolSpeed, spec.Phase);
            AddPatrol(field.Index, route, ShipDef.Patrol, spec.Ships);
        }
    }

    private Patrol AddPatrol(int field, PatrolRoute route, ShipDef def, int count)
    {
        var patrol = new Patrol(_patrols.Count, field, route, def, count, _aiShips.Count, this);
        _patrols.Add(patrol);
        _aiShips.AddRange(patrol.Ships);
        return patrol;
    }

    /// <summary>
    /// Setup the normal game never performs (tests, the bench, scenarios): a patrol of a ship type,
    /// awake at once, its leader at a pose and velocity and its wingmates at their places off it.
    /// Its loop is a circle through the spawn point, heading along the leader's nose, flown at
    /// <paramref name="routeSpeed"/> (0 keeps its place at the spawn point). It is not saved.
    /// </summary>
    public Patrol SpawnPatrol(ShipDef def, int count, SpacePos at, Quaternion rotation, Vector3 velocity, float routeSpeed = SystemGenerator.PatrolSpeed)
    {
        Vector3 forward = rotation * Vector3.Forward;
        Vector3 up = rotation * Vector3.Up;
        Vector3 right = forward.Cross(up).Normalized();
        SpacePos center = at + right * SpawnedLoopRadius;
        var waypoints = new List<SpacePos>(SystemGenerator.PatrolWaypoints);
        for (int k = 0; k < SystemGenerator.PatrolWaypoints; k++)
        {
            float angle = k * Mathf.Tau / SystemGenerator.PatrolWaypoints;
            waypoints.Add(center + (-right * Mathf.Cos(angle) + forward * Mathf.Sin(angle)) * SpawnedLoopRadius);
        }
        // The formula starts at the spawn point now, so the patrol's place is where it was put.
        double length = new PatrolRoute(waypoints, up, routeSpeed, 0.0).Length;
        var route = new PatrolRoute(waypoints, up, routeSpeed, -Time * routeSpeed / length);
        Patrol patrol = AddPatrol(-1, route, def, count);
        foreach (AiShip ai in patrol.Ships)
        {
            Vector3 offset = ai.Slot switch
            {
                1 => -right * 80f - forward * 100f,
                2 => right * 80f - forward * 100f,
                _ => Vector3.Zero
            };
            AddAiBody(ai, at + offset, rotation, velocity, velocity.Length());
        }
        patrol.Awake = true;
        return patrol;
    }

    /// <summary>
    /// Target practice (debug): a Patrol of <paramref name="scale"/> times the size, <paramref
    /// name="distance"/> ahead of the player's ship on its heading, flying a box at <paramref
    /// name="speedShare"/> of its top speed. Null when the player is not in space.
    /// </summary>
    public AiShip? SpawnPracticeTarget(float scale, float distance, float speedShare)
    {
        if (Ship is not Ship own)
        {
            return null;
        }
        Vector3 heading = own.Forward;
        Vector3 up = own.Rotation * Vector3.Up;
        ShipDef def = TargetPractice.Def(scale);
        float speed = def.TopSpeed * speedShare;
        Patrol patrol = SpawnPatrol(def, 1, own.Position + heading * distance, own.Rotation, heading * speed, routeSpeed: 0f);
        AiShip ai = patrol.Ships[0];
        ai.Practice = new TargetPractice(heading, up, speedShare, Time);
        return ai;
    }

    /// <summary>Sets every practice ship's speed share (debug).</summary>
    public int SetPracticeSpeed(float speedShare)
    {
        int count = 0;
        foreach (AiShip ai in AiShips)
        {
            if (ai.Practice is TargetPractice practice)
            {
                practice.SpeedShare = speedShare;
                count++;
            }
        }
        return count;
    }

    /// <summary>Setup the normal game never performs (tests, the arena): puts an awake AI ship at a pose and velocity, its throttle at that speed.</summary>
    public void MoveAiShip(AiShip ai, SpacePos position, Quaternion rotation, Vector3 velocity)
    {
        if (ai.Ship is not Ship ship)
        {
            throw new InvalidOperationException("That AI ship is asleep.");
        }
        _physics.SetPose(ship.Body, position, rotation);
        _physics.SetVelocity(ship.Body, velocity);
        _physics.SetSpin(ship.Body, Vector3.Zero);
        ship.Position = ship.PreviousPosition = position;
        ship.Rotation = ship.PreviousRotation = rotation;
        ship.Velocity = velocity;
        ship.Spin = Vector3.Zero;
        ship.Throttle = Mathf.Clamp(velocity.Length(), 0f, ship.Def.TopSpeed);
    }

    /// <summary>The ship a target id names (<see cref="Blackboard.PlayerTarget"/> or an AI ship's id plus one), when it is flying free; null otherwise.</summary>
    internal Ship? TargetShip(int target)
    {
        if (target == Blackboard.PlayerTarget)
        {
            return Ship is Ship ship && Cruise.State != CruiseState.Cruising && Dock == DockState.None ? ship : null;
        }
        int id = target - 1;
        return id >= 0 && id < _aiShips.Count ? _aiShips[id].Ship : null;
    }

    /// <summary>The team of the ship a target id names: the player's, or an AI ship's; null for none.</summary>
    public Team? TeamOf(int target)
    {
        if (target == Blackboard.PlayerTarget)
        {
            return Team.Player;
        }
        int id = target - 1;
        return id >= 0 && id < _aiShips.Count ? _aiShips[id].Team : null;
    }

    /// <summary>
    /// Makes two teams enemies (the arena): from now on each of their ships keeps a grudge against
    /// the nearest living ship of the other (<see cref="KeepHostile"/>). Not saved.
    /// </summary>
    public void SetHostile(Team a, Team b)
    {
        if (a != b && !Hostile(a, b))
        {
            _hostile.Add((a, b));
        }
    }

    /// <summary>Whether two teams are enemies.</summary>
    public bool Hostile(Team a, Team b)
    {
        foreach ((Team x, Team y) in _hostile)
        {
            if (x == a && y == b || x == b && y == a)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// An AI ship whose team has enemies keeps its grudge on its target while that ship lives,
    /// else turns it on the nearest living enemy ship (a new fight, so its first look is free); the
    /// grudge is renewed each time, so it lasts while there is an enemy. Teams with no enemies are
    /// left alone, so patrols in play are unchanged.
    /// </summary>
    internal void KeepHostile(AiShip ai)
    {
        if (_hostile.Count == 0 || ai.Ship is not Ship self)
        {
            return;
        }
        Blackboard board = ai.Board;
        int id = board.Target - 1;
        AiShip? enemy = id >= 0 && id < _aiShips.Count && _aiShips[id].Ship is not null && Hostile(ai.Team, _aiShips[id].Team)
            ? _aiShips[id]
            : null;
        if (enemy is null)
        {
            double best = double.MaxValue;
            foreach (AiShip other in _aiShips)
            {
                if (other.Ship is Ship ship && Hostile(ai.Team, other.Team))
                {
                    double distance = SpacePos.Distance(ship.Position, self.Position);
                    if (distance < best)
                    {
                        best = distance;
                        enemy = other;
                    }
                }
            }
        }
        if (enemy is null)
        {
            return;
        }
        if (board.Target != enemy.TargetId || !board.HasGrudge(Time))
        {
            board.Situation = Situation.Neutral;
            board.SituationSince = Time - ai.Settings.CommitSeconds;
        }
        board.Target = enemy.TargetId;
        board.GrudgeUntil = Time + AiSenses.GrudgeSeconds;
    }

    /// <summary>The rock or planet a ray from a point along an offset hits first (ships are looked through), with where and the obstacle's center.</summary>
    internal bool ObstacleAhead(SpacePos from, Vector3 translation, out SpacePos hit, out SpacePos center)
    {
        hit = default;
        center = default;
        if (_physics.CastRay(from, translation) is not (int body, SpacePos point))
        {
            return false;
        }
        if (_rocksByBody.TryGetValue(body, out Rock? rock))
        {
            hit = point;
            center = rock.Position;
            return true;
        }
        if (_planetBodies.Contains(body))
        {
            hit = point;
            center = NearestPlanetTo(point).Center;
            return true;
        }
        return false;
    }

    /// <summary>
    /// An attack on an AI ship: it holds a grudge against the attacker for
    /// <see cref="AiSenses.GrudgeSeconds"/> from now, and so do its wingmates within sensor range of
    /// it. A ram above the harmless speed is one; the bench and tests call it directly.
    /// </summary>
    public void Provoke(AiShip ai, int attacker)
    {
        double until = Time + AiSenses.GrudgeSeconds;
        foreach (AiShip mate in ai.Patrol.Ships)
        {
            bool near = mate == ai || mate.Ship is Ship m && ai.Ship is Ship s
                && SpacePos.Distance(m.Position, s.Position) < AiSenses.SensorRange;
            if (!near)
            {
                continue;
            }
            Blackboard board = mate.Board;
            if (!board.HasGrudge(Time) || board.Target != attacker)
            {
                // A new fight: the first look is free to pick the situation.
                board.Situation = Situation.Neutral;
                board.SituationSince = Time - mate.Settings.CommitSeconds;
            }
            board.Target = attacker;
            board.GrudgeUntil = until;
        }
    }

    /// <summary>Debug (scenarios): wakes the patrol whose leader's place is nearest the player's ship, wherever it is. Null without a ship.</summary>
    public Patrol? WakeNearestPatrol()
    {
        if (Ship is not Ship ship)
        {
            return null;
        }
        Patrol? nearest = null;
        double best = double.MaxValue;
        foreach (Patrol patrol in _patrols)
        {
            double distance = patrol.Awake && patrol.Ships[0].Ship is Ship leader
                ? SpacePos.Distance(leader.Position, ship.Position)
                : SpacePos.Distance(patrol.Route.Station(0, Time).Position, ship.Position);
            if (distance < best)
            {
                best = distance;
                nearest = patrol;
            }
        }
        if (nearest is not null && !nearest.Awake)
        {
            Wake(nearest);
        }
        return nearest;
    }

    /// <summary>Gives a patrol's ships bodies at their places on the loop, moving along it, their brains in FollowRoute.</summary>
    public void Wake(Patrol patrol)
    {
        if (patrol.Awake)
        {
            return;
        }
        foreach (AiShip ai in patrol.Ships)
        {
            if (ai.Destroyed)
            {
                continue;
            }
            (SpacePos at, Vector3 velocity, Quaternion rotation) = patrol.Route.Station(ai.Slot, Time);
            AddAiBody(ai, at, rotation, velocity, velocity.Length());
            ai.Board.Goal = GoalKind.Follow;
            ai.Board.Situation = Situation.Neutral;
        }
        patrol.Awake = true;
    }

    /// <summary>Puts a patrol back on rails: its ships lose their bodies and ride the formula again.</summary>
    public void Sleep(Patrol patrol)
    {
        if (!patrol.Awake)
        {
            return;
        }
        foreach (AiShip ai in patrol.Ships)
        {
            if (ai.Ship is Ship ship)
            {
                _aiByBody.Remove(ship.Body);
                _physics.Remove(ship.Body);
                ai.Ship = null;
            }
            ai.Intent = default;
            ai.Board.Situation = Situation.Neutral;
            ai.Board.Goal = GoalKind.Follow;
        }
        patrol.Awake = false;
    }

    /// <summary>Every patrol back on rails (the player landed or is docking).</summary>
    private void SleepAll()
    {
        foreach (Patrol patrol in _patrols)
        {
            Sleep(patrol);
        }
    }

    private void AddAiBody(AiShip ai, SpacePos at, Quaternion rotation, Vector3 velocity, float throttle)
    {
        ShipDef def = ai.Def;
        int body = _physics.AddDynamicBox(at, rotation, def.HalfExtents, def.Density, bullet: true, hitEvents: true);
        _physics.SetVelocity(body, velocity);
        ai.Ship = new Ship
        {
            Body = body,
            Def = def,
            Position = at,
            Rotation = rotation,
            PreviousPosition = at,
            PreviousRotation = rotation,
            Velocity = velocity,
            Throttle = Mathf.Clamp(throttle, 0f, def.TopSpeed)
        };
        _aiByBody[body] = ai;
    }

    /// <summary>
    /// Before the physics step: wakes and sleeps patrols by the player's distance, then for each
    /// awake ship looks and ticks its tree (every <see cref="PatrolTree.TickTicks"/> ticks, spread by
    /// id) and sets its pilot's and gunner's intent; then, once every ship has decided, fires and
    /// flies each. Deciding first and moving after keeps the ships' order out of the fight: no ship
    /// sees another already moved this tick.
    /// </summary>
    private void StepPatrols(float dt)
    {
        Respawn();
        WakeAndSleep();
        long tick = (long)Math.Round(Time / dt);
        _aiTick = tick;
        foreach (Patrol patrol in _patrols)
        {
            if (!patrol.Awake)
            {
                continue;
            }
            foreach (AiShip ai in patrol.Ships)
            {
                if (ai.Ship is not Ship ship)
                {
                    continue;
                }
                if (ai.Practice is TargetPractice practice)
                {
                    ai.Intent = practice.Fly(ai, ship, Time, dt);
                    continue;
                }
                if ((tick + ai.Id) % PatrolTree.TickTicks == 0)
                {
                    long started = AiStats.Start();
                    KeepHostile(ai);
                    AiSenses.Look(ai, Time);
                    AiStats.Stop(AiLayer.Senses, started);
                    started = AiStats.Start();
                    TreeTick<AiShip> run = PatrolTree.Tree.Tick(ai);
                    AiStats.Stop(AiLayer.Tree, started);
                    AiStats.TreeTicked(PatrolTree.Tree.Name, run.Visits);
                    ai.Board.Branch = run.Branch;
                }
                long piloting = AiStats.Start();
                AiGunner.Track(ai, dt);
                ai.Intent = AiPilot.Fly(ai, dt);
                AiStats.Stop(AiLayer.Pilot, piloting);
                if (AiSenses.Target(ai) is Ship target)
                {
                    long aiming = AiStats.Start();
                    ai.Intent.Fire = AiGunner.Trigger(ai, ship, target, Time);
                    AiStats.Stop(AiLayer.Gunner, aiming);
                }
            }
        }
        foreach (Patrol patrol in _patrols)
        {
            if (!patrol.Awake)
            {
                continue;
            }
            foreach (AiShip ai in patrol.Ships)
            {
                if (ai.Ship is not Ship ship)
                {
                    continue;
                }
                if (ai.Intent.Fire)
                {
                    Fire(ship, ai.TargetId, ref ai.NextShot, Convergence(ship, AiSenses.Target(ai)));
                }
                Fly(ship, ai.Intent, dt);
            }
        }
    }

    private void WakeAndSleep()
    {
        Ship? player = Ship is Ship s && Cruise.State != CruiseState.Cruising && Dock == DockState.None ? s : null;
        foreach (Patrol patrol in _patrols)
        {
            if (!patrol.Awake)
            {
                if (player is not null && SpacePos.Distance(patrol.Route.Station(0, Time).Position, player.Position) < WakeRange)
                {
                    Wake(patrol);
                }
                continue;
            }
            if (Ship is null)
            {
                Sleep(patrol);
                continue;
            }
            if (patrol.HasGrudge(Time))
            {
                continue;
            }
            bool far = true;
            foreach (AiShip ai in patrol.Ships)
            {
                if (ai.Ship is Ship ship && SpacePos.Distance(ship.Position, Ship.Position) <= SleepRange)
                {
                    far = false;
                    break;
                }
            }
            if (far)
            {
                Sleep(patrol);
            }
        }
    }

    /// <summary>
    /// After the physics step: reads back every awake ship; its hits cost it hull as the player's
    /// cost the player's (the other body's mass share; planets nothing), and a ram by the player
    /// above the harmless speed provokes the ship rammed.
    /// </summary>
    private void AfterPatrols()
    {
        int awake = 0;
        foreach (Patrol patrol in _patrols)
        {
            if (!patrol.Awake)
            {
                continue;
            }
            foreach (AiShip ai in patrol.Ships)
            {
                if (ai.Ship is not Ship ship)
                {
                    continue;
                }
                awake++;
                ReadBack(ship);
                float lost = 0f;
                float mass = _physics.GetMass(ship.Body);
                int attacker = Blackboard.NoTarget;
                foreach ((int other, float speed) in _physics.HitsOn(ship.Body))
                {
                    ai.Collisions++;
                    if (other < 0 || _planetBodies.Contains(other))
                    {
                        continue;
                    }
                    bool player = Ship is Ship p && other == p.Body;
                    if (player || _aiByBody.ContainsKey(other))
                    {
                        ai.ShipCollisions++;
                    }
                    else if (_rocksByBody.ContainsKey(other))
                    {
                        ai.RockCollisions++;
                    }
                    if (player && speed > HarmlessSpeed)
                    {
                        Provoke(ai, Blackboard.PlayerTarget);
                        attacker = Blackboard.PlayerTarget;
                    }
                    float share = 1f;
                    if (player || _aiByBody.ContainsKey(other) || _rocksByBody.TryGetValue(other, out Rock? rock) && rock.Dynamic)
                    {
                        float theirs = _physics.GetMass(other);
                        share = theirs / (theirs + mass);
                    }
                    lost += Damage(speed, share);
                }
                DamageAi(ai, lost, attacker);
            }
        }
        AiStats.EndTick(_aiTick, awake, _aiShips.Count);
    }

    // ---- Saving ------------------------------------------------------------

    private List<PatrolSaveData> SavePatrols()
    {
        var list = new List<PatrolSaveData>();
        foreach (Patrol patrol in _patrols)
        {
            if (patrol.Spawned)
            {
                continue;
            }
            var data = new PatrolSaveData
            {
                Index = patrol.Index,
                Awake = patrol.Awake
            };
            foreach (AiShip ai in patrol.Ships)
            {
                var ship = new AiShipSaveData();
                if (ai.Ship is Ship body)
                {
                    Fill(ship, ai.Slot, body.Position, body.Rotation, body.Velocity, body.Spin);
                    ship.Throttle = body.Throttle;
                    Quaternion before = body.PreviousRotation;
                    ship.PreviousRotation = new[] { before.X, before.Y, before.Z, before.W };
                }
                else
                {
                    ship.Index = ai.Slot;
                }
                ship.Hull = ai.Hull < ai.Def.Hull ? ai.Hull : null;
                ship.RespawnAt = ai.RespawnAt;
                Blackboard b = ai.Board;
                ship.Target = b.Target;
                ship.GrudgeUntil = b.GrudgeUntil;
                ship.Situation = b.Situation;
                ship.SituationSince = b.SituationSince;
                ship.Random = b.Random.State;
                ship.Goal = b.Goal;
                ship.Jink = new[] { b.Jink.X, b.Jink.Y };
                ship.JinkUntil = b.JinkUntil;
                ship.BreakDirection = new[] { b.BreakDirection.X, b.BreakDirection.Y, b.BreakDirection.Z };
                ship.Branch = b.Branch;
                ship.AimError = new[] { b.AimError.X, b.AimError.Y };
                ship.AimUntil = b.AimUntil;
                ship.NoseWindowStart = b.NoseWindowStart;
                ship.NoseLooks = b.NoseLooks;
                ship.NoseOn = b.NoseOn;
                ship.PullUntil = b.PullUntil;
                ship.Stuck = b.Stuck;
                ship.PullSign = b.PullSign;
                ship.BreakStarted = b.BreakStarted;
                ship.BreakTurn = b.BreakTurn;
                ship.BreakNose = b.BreakNose;
                ship.EvadeDirection = new[] { b.EvadeDirection.X, b.EvadeDirection.Y, b.EvadeDirection.Z };
                ship.HardBreakUntil = double.IsFinite(b.HardBreakUntil) ? b.HardBreakUntil : null;
                ship.HardBreakReady = b.HardBreakReady;
                ship.ExtendHeading = new[] { b.ExtendHeading.X, b.ExtendHeading.Y, b.ExtendHeading.Z };
                ship.TrackedTarget = b.TrackedTarget;
                ship.TargetVelocity = new[] { b.TargetVelocity.X, b.TargetVelocity.Y, b.TargetVelocity.Z };
                ship.TargetAccel = new[] { b.TargetAccel.X, b.TargetAccel.Y, b.TargetAccel.Z };
                ship.LastAim = new[] { b.LastAim.X, b.LastAim.Y, b.LastAim.Z };
                ship.LastGoal = b.LastGoal;
                ship.LastForward = new[] { b.LastForward.X, b.LastForward.Y, b.LastForward.Z };
                data.Ships.Add(ship);
            }
            list.Add(data);
        }
        return list;
    }

    private static Vector3 Vector3Of(float[]? values) =>
        values is { Length: 3 } ? new Vector3(values[0], values[1], values[2]) : Vector3.Zero;

    private void LoadPatrols(List<PatrolSaveData>? saved)
    {
        if (saved is null)
        {
            return;
        }
        foreach (PatrolSaveData data in saved)
        {
            if (data.Index < 0 || data.Index >= _patrols.Count || _patrols[data.Index].Spawned)
            {
                continue;
            }
            Patrol patrol = _patrols[data.Index];
            foreach (AiShipSaveData ship in data.Ships)
            {
                if (ship.Index < 0 || ship.Index >= patrol.Ships.Count)
                {
                    continue;
                }
                AiShip ai = patrol.Ships[ship.Index];
                Blackboard b = ai.Board;
                b.Target = ship.Target;
                b.GrudgeUntil = ship.GrudgeUntil;
                b.Situation = ship.Situation;
                b.SituationSince = ship.SituationSince;
                b.Random = new AiRandom(ship.Random);
                b.Goal = ship.Goal;
                b.Jink = ship.Jink.Length == 2 ? new Vector2(ship.Jink[0], ship.Jink[1]) : Vector2.Zero;
                b.JinkUntil = ship.JinkUntil;
                b.BreakDirection = ship.BreakDirection.Length == 3
                    ? new Vector3(ship.BreakDirection[0], ship.BreakDirection[1], ship.BreakDirection[2])
                    : Vector3.Zero;
                b.Branch = ship.Branch;
                b.AimError = ship.AimError.Length == 2 ? new Vector2(ship.AimError[0], ship.AimError[1]) : Vector2.Zero;
                b.AimUntil = ship.AimUntil;
                b.NoseWindowStart = ship.NoseWindowStart;
                b.NoseLooks = ship.NoseLooks;
                b.NoseOn = ship.NoseOn;
                b.PullUntil = ship.PullUntil;
                b.Stuck = ship.Stuck;
                b.PullSign = ship.PullSign < 0f ? -1f : 1f;
                b.BreakStarted = ship.BreakStarted;
                b.BreakTurn = ship.BreakTurn;
                b.BreakNose = ship.BreakNose;
                b.EvadeDirection = Vector3Of(ship.EvadeDirection);
                b.HardBreakUntil = ship.HardBreakUntil ?? double.NegativeInfinity;
                b.HardBreakReady = ship.HardBreakReady;
                b.ExtendHeading = Vector3Of(ship.ExtendHeading);
                b.TrackedTarget = ship.TrackedTarget;
                b.TargetVelocity = Vector3Of(ship.TargetVelocity);
                b.TargetAccel = Vector3Of(ship.TargetAccel);
                b.LastAim = Vector3Of(ship.LastAim);
                b.LaggedVelocity = b.TargetVelocity;
                b.LastGoal = ship.LastGoal;
                b.LastForward = Vector3Of(ship.LastForward);
                ai.RespawnAt = ship.RespawnAt;
                ai.Hull = ai.Destroyed ? 0f : Mathf.Clamp(ship.Hull ?? ai.Def.Hull, 0f, ai.Def.Hull);
                if (data.Awake && !ai.Destroyed)
                {
                    (SpacePos position, Quaternion rotation, Vector3 velocity, Vector3 spin) = Read(ship);
                    AddAiBody(ai, position, rotation, velocity, ship.Throttle);
                    _physics.SetSpin(ai.Ship!.Body, spin);
                    ai.Ship.Spin = spin;
                    if (ship.PreviousRotation is { Length: 4 } p)
                    {
                        ai.Ship.PreviousRotation = new Quaternion(p[0], p[1], p[2], p[3]).Normalized();
                    }
                }
            }
            patrol.Awake = data.Awake && patrol.Ships.Any(ai => ai.Awake);
        }
    }
}
