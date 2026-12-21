using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Space;

/// <summary>
/// Lasers and what they do (space.md, "The laser", "Combat"): bolts in flight, hits on ships, an AI
/// ship's hull, its destruction and salvage, and its respawn.
/// </summary>
public sealed partial class StarSystem
{
    /// <summary>A destroyed AI ship rejoins its patrol this long after (s of the system clock).</summary>
    public const double RespawnSeconds = 600;

    /// <summary>A salvage pod is gone this long after it was left (s of the system clock).</summary>
    public const double SalvageSeconds = 600;

    /// <summary>The name every salvage pod's starts with.</summary>
    public const string SalvageName = "Salvage";

    /// <summary>The most of each kind of salvage a destroyed ship can leave (whole units, from 0).</summary>
    public const int SalvageSteel = 4;

    public const int SalvageCircuit = 2;

    public const int SalvageFuel = 10;

    /// <summary>Effects kept for the views; older ones drop off.</summary>
    private const int EffectsKept = 256;

    private readonly List<Bolt> _bolts = new();
    private readonly List<SpaceEffect> _effects = new();
    private long _boltIds;
    private long _effectSeq;
    private double _playerNextShot;

    /// <summary>Every bolt in flight, oldest first.</summary>
    public IReadOnlyList<Bolt> Bolts => _bolts;

    /// <summary>The latest effects, oldest first, each with a rising <see cref="SpaceEffect.Seq"/>.</summary>
    public IReadOnlyList<SpaceEffect> Effects => _effects;

    private void AddEffect(SpaceEffectKind kind, SpacePos at, int owner, int struck, string shipName = "")
    {
        _effects.Add(new SpaceEffect(++_effectSeq, kind, at, owner, struck, shipName));
        if (_effects.Count > EffectsKept)
        {
            _effects.RemoveRange(0, _effects.Count - EffectsKept);
        }
    }

    /// <summary>
    /// Fires a bolt when a ship's laser is ready, from its wing guns in turn (<see
    /// cref="ShipDef.GunPoint"/>, <see cref="Ship.NextGun"/>): it leaves the muzzle at the ship's
    /// velocity plus <see cref="Laser.BoltSpeed"/>, aimed to cross the aim line (the player's
    /// reticle's line of sight, <paramref name="aimFrom"/> along <paramref name="aimAlong"/> in the
    /// ship's frame; else the line of the nose) where it is <paramref name="converge"/> m ahead, so
    /// either gun's bolt meets what the line is on at that distance. A gun swings at most <see
    /// cref="Laser.GunSwing"/> from the nose.
    /// </summary>
    private void Fire(Ship ship, int owner, ref double nextShot, float converge, Vector3? aimFrom = null, Vector3? aimAlong = null)
    {
        if (!ship.Def.Armed || Time < nextShot)
        {
            return;
        }
        nextShot = Time + Laser.ShotInterval;
        int side = ship.NextGun;
        ship.NextGun = -side;
        Vector3 gun = Muzzle(ship.Def, side);
        Vector3 aim = ship.Rotation * GunAim(gun, Mathf.Clamp(converge, Laser.NearestConvergence, Laser.Range), aimFrom, aimAlong);
        SpacePos muzzle = ship.Position + ship.Rotation * gun;
        _bolts.Add(new Bolt
        {
            Id = ++_boltIds,
            Owner = owner,
            Side = side,
            Position = muzzle,
            PreviousPosition = muzzle,
            Velocity = ship.Velocity + aim * Laser.BoltSpeed,
            ExpiresAt = Time + Laser.BoltSeconds
        });
        AddEffect(SpaceEffectKind.Shot, muzzle, owner, Blackboard.NoTarget);
    }

    /// <summary>
    /// A gun's aim in the ship's frame: toward the point on the aim line that is <paramref
    /// name="converge"/> m ahead of the ship (on the nose line with no aim line, or one not looking
    /// ahead), held within <see cref="Laser.GunSwing"/> of the nose.
    /// </summary>
    public static Vector3 GunAim(Vector3 gun, float converge, Vector3? aimFrom = null, Vector3? aimAlong = null)
    {
        Vector3 meet = new(0f, 0f, -converge);
        if (aimFrom is Vector3 from && aimAlong is Vector3 along && along.Z < -0.1f)
        {
            meet = from + along * ((-converge - from.Z) / along.Z);
        }
        Vector3 aim = (meet - gun).Normalized();
        float angle = Mathf.RadToDeg(aim.AngleTo(Vector3.Forward));
        return angle > Laser.GunSwing ? Vector3.Forward.Slerp(aim, Laser.GunSwing / angle).Normalized() : aim;
    }

    /// <summary>A gun's muzzle in the ship's frame: the right wing's for side 1, mirrored for -1.</summary>
    public static Vector3 Muzzle(ShipDef def, int side) => new(def.GunPoint.X * side, def.GunPoint.Y, def.GunPoint.Z);

    /// <summary>Where a ship's guns converge on its target (or the default with none), m ahead.</summary>
    private static float Convergence(Ship ship, Ship? target) =>
        target is null ? Laser.DefaultConvergence : (float)SpacePos.Distance(ship.Position, target.Position);

    /// <summary>
    /// The player's target: the AI ship the player's <paramref name="focus"/> names (the one F
    /// matches) while it is within laser range, else the awake AI ship nearest the nose within
    /// <see cref="Laser.TargetCone"/> of it and within range. The guns converge on it and the HUD
    /// draws its lead (space.md, "The laser"). Null with none, or with the ship not in space.
    /// </summary>
    public AiShip? GunTarget(int? focus = null)
    {
        if (Ship is not Ship own)
        {
            return null;
        }
        AiShip? best = null;
        float bestAngle = Laser.TargetCone;
        foreach (AiShip ai in AiShips)
        {
            if (ai.Ship is not Ship other || ai.Destroyed)
            {
                continue;
            }
            Vector3 offset = other.Position - own.Position;
            if (offset.Length() > Laser.Range)
            {
                continue;
            }
            if (focus == ai.TargetId)
            {
                return ai;
            }
            float angle = Mathf.RadToDeg(own.Forward.AngleTo(offset));
            if (angle <= bestAngle)
            {
                best = ai;
                bestAngle = angle;
            }
        }
        return best;
    }

    /// <summary>The player's trigger: fires while flying free (not cruising or docking) and armed, converging on its target.</summary>
    private void FirePlayer(Ship ship)
    {
        if (Intent.Fire && Cruise.State == CruiseState.Off && Dock == DockState.None)
        {
            Fire(ship, Blackboard.PlayerTarget, ref _playerNextShot, Convergence(ship, GunTarget(Intent.Focus)?.Ship), Intent.AimFrom, Intent.AimAlong);
        }
    }

    /// <summary>
    /// After the physics step: each bolt moves, and finds the first thing it passed through on the
    /// way. Ships are tested in their own moving frames (a ship crossing at 250 m/s moves farther in
    /// a tick than half its length), its own ship looked through; rocks and planets by a ray. A ship
    /// hit loses <see cref="Laser.Damage"/> hull; anything hit ends the bolt; a bolt past its time is gone.
    /// </summary>
    private void StepBolts(float dt)
    {
        for (int i = 0; i < _bolts.Count; i++)
        {
            Bolt bolt = _bolts[i];
            Vector3 step = bolt.Velocity * dt;
            bolt.PreviousPosition = bolt.Position;
            if (FirstStruck(bolt, step) is (int struck, SpacePos point))
            {
                Strike(bolt, struck, point);
                _bolts.RemoveAt(i);
                i--;
                continue;
            }
            bolt.Position += step;
            if (Time + dt >= bolt.ExpiresAt)
            {
                _bolts.RemoveAt(i);
                i--;
            }
        }
    }

    /// <summary>What a bolt struck in this step, as a target id (<see cref="Blackboard.NoTarget"/> for a rock or planet), and where; null for nothing.</summary>
    private (int Struck, SpacePos Point)? FirstStruck(Bolt bolt, Vector3 step)
    {
        float best = 1f;
        (int, SpacePos)? first = null;
        if (_physics.CastRay(bolt.Position, step) is (int body, SpacePos point)
            && (_rocksByBody.ContainsKey(body) || _planetBodies.Contains(body)))
        {
            best = (float)((point - bolt.Position).Length() / Mathf.Max(step.Length(), 1e-6f));
            first = (Blackboard.NoTarget, point);
        }
        if (Ship is Ship player && bolt.Owner != Blackboard.PlayerTarget && Swept(bolt, step, player, ref best) is SpacePos onPlayer)
        {
            first = (Blackboard.PlayerTarget, onPlayer);
        }
        foreach (AiShip ai in _aiShips)
        {
            if (ai.Ship is Ship ship && ai.TargetId != bolt.Owner && Swept(bolt, step, ship, ref best) is SpacePos onAi)
            {
                first = (ai.TargetId, onAi);
            }
        }
        return first;
    }

    /// <summary>
    /// Where a bolt's step meets a ship's hull box, tested in the ship's frame as it moved this tick
    /// (the bolt's step less the ship's own), when that is sooner than <paramref name="best"/> (a
    /// fraction of the step, lowered to it); null otherwise.
    /// </summary>
    private static SpacePos? Swept(Bolt bolt, Vector3 step, Ship ship, ref float best)
    {
        Quaternion inverse = ship.Rotation.Inverse();
        Vector3 moved = ship.Position - ship.PreviousPosition;
        Vector3 from = inverse * (bolt.Position + moved - ship.Position);
        Vector3 along = inverse * (step - moved);
        Vector3 half = ship.Def.HalfExtents;
        float enter = 0f;
        float leave = best;
        for (int axis = 0; axis < 3; axis++)
        {
            float start = from[axis];
            float delta = along[axis];
            if (Mathf.Abs(delta) < 1e-9f)
            {
                if (start < -half[axis] || start > half[axis])
                {
                    return null;
                }
                continue;
            }
            float t1 = (-half[axis] - start) / delta;
            float t2 = (half[axis] - start) / delta;
            enter = Mathf.Max(enter, Mathf.Min(t1, t2));
            leave = Mathf.Min(leave, Mathf.Max(t1, t2));
            if (enter > leave)
            {
                return null;
            }
        }
        best = enter;
        return ship.Position + ship.Rotation * (from + along * enter);
    }

    private void Strike(Bolt bolt, int struck, SpacePos point)
    {
        AddEffect(SpaceEffectKind.Hit, point, bolt.Owner, struck);
        if (struck == Blackboard.PlayerTarget)
        {
            DamagePlayer(Laser.Damage);
            return;
        }
        int id = struck - 1;
        if (id >= 0 && id < _aiShips.Count)
        {
            AiShip ai = _aiShips[id];
            Attacked(ai, bolt.Owner);
            DamageAi(ai, Laser.Damage, bolt.Owner);
        }
    }

    /// <summary>An attack on an AI ship by a ship of another team is a grudge (its own side's stray bolts are not).</summary>
    private void Attacked(AiShip ai, int attacker)
    {
        if (TeamOf(attacker) != ai.Team)
        {
            Provoke(ai, attacker);
        }
    }

    /// <summary>The player's ship loses hull (a bolt); at 0 it is a wreck.</summary>
    private void DamagePlayer(float lost)
    {
        Hull = MathF.Max(0f, Hull - lost);
        LastDamage = lost;
        LastDamageTick = Ticks;
        if (Hull <= 0f)
        {
            Wrecked = true;
        }
    }

    /// <summary>An AI ship loses hull; at 0 it is destroyed.</summary>
    private void DamageAi(AiShip ai, float lost, int attacker)
    {
        if (ai.Ship is null || lost <= 0f)
        {
            return;
        }
        ai.Hull = MathF.Max(0f, ai.Hull - lost);
        if (ai.Hull <= 0f)
        {
            Destroy(ai, attacker);
        }
    }

    /// <summary>
    /// An AI ship at 0 hull breaks apart: its body is gone, it rejoins its patrol
    /// <see cref="RespawnSeconds"/> later, and its own random rolls its salvage, a pod lasting
    /// <see cref="SalvageSeconds"/> unless every roll was 0.
    /// </summary>
    private void Destroy(AiShip ai, int attacker)
    {
        Ship ship = ai.Ship!;
        SpacePos at = ship.Position;
        _aiByBody.Remove(ship.Body);
        _physics.Remove(ship.Body);
        ai.Ship = null;
        ai.Hull = 0f;
        ai.Intent = default;
        ai.RespawnAt = Time + RespawnSeconds;
        ai.Board.Forgive();
        ai.Board.Goal = GoalKind.Follow;
        AddEffect(SpaceEffectKind.Destroyed, at, attacker, ai.TargetId, ai.Def.Name);
        AiRandom random = ai.Board.Random;
        int steel = random.NextInt(SalvageSteel + 1);
        int circuit = random.NextInt(SalvageCircuit + 1);
        int fuel = random.NextInt(SalvageFuel + 1);
        ai.Board.Random = random;
        AddPod(at, new[]
        {
            new ResourceAmount(ResourceType.Steel, steel),
            new ResourceAmount(ResourceType.Circuit, circuit)
        }, fuel, Time + SalvageSeconds, SalvageName);
    }

    /// <summary>
    /// Setup the normal game never performs (tests, scenarios): sets an awake AI ship's hull, within
    /// its type's; 0 destroys it as a last hit would, salvage and all.
    /// </summary>
    public void SetAiHull(AiShip ai, float hull)
    {
        if (ai.Ship is null)
        {
            return;
        }
        ai.Hull = Mathf.Clamp(hull, 0f, ai.Def.Hull);
        if (ai.Hull <= 0f)
        {
            Destroy(ai, Blackboard.NoTarget);
        }
    }

    /// <summary>Destroyed ships whose time is up rejoin their patrols: at their places on the loop when it is awake, else on rails.</summary>
    private void Respawn()
    {
        foreach (AiShip ai in _aiShips)
        {
            if (ai.RespawnAt is not double at || Time < at)
            {
                continue;
            }
            ai.RespawnAt = null;
            ai.Hull = ai.Def.Hull;
            ai.Board.Forgive();
            ai.Board.Goal = GoalKind.Follow;
            if (ai.Patrol.Awake)
            {
                (SpacePos position, Vector3 velocity, Quaternion rotation) = ai.Patrol.Route.Station(ai.Slot, Time);
                AddAiBody(ai, position, rotation, velocity, velocity.Length());
            }
        }
    }

    /// <summary>Salvage pods past their time are gone, with whatever is left in them.</summary>
    private void ExpirePods()
    {
        if (_pods.RemoveAll(p => p.ExpiresAt is double at && Time >= at) > 0)
        {
            RebuildPoints();
        }
    }
}
