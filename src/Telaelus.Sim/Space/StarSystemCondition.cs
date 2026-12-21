using System;
using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Space;

/// <summary>
/// The ship's fuel and hull (space.md, "Fuel", "Hull"). The system keeps them whether or not the
/// ship is in space, so they last through a landing: thrust and the cruise drive burn fuel, and
/// collisions cost hull. Refuelling and repairing are the session's (it knows where the ship stands).
/// </summary>
public sealed partial class StarSystem
{
    /// <summary>Hits closing slower than this cost no hull (m/s): bumps at docking speed are free.</summary>
    public const float HarmlessSpeed = 10f;

    /// <summary>Hull lost for each m/s a hit closes faster than <see cref="HarmlessSpeed"/>, against a static body.</summary>
    public const float DamagePerSpeed = 0.04f;

    private readonly HashSet<int> _planetBodies = new();
    private readonly Dictionary<int, Rock> _rocksByBody = new();

    /// <summary>Fuel in the tank, 0 up to the ship's <see cref="ShipDef.FuelCapacity"/>.</summary>
    public float Fuel { get; private set; } = ShipDef.Scout.FuelCapacity;

    /// <summary>The hull's points, 0 up to the ship's <see cref="ShipDef.Hull"/>.</summary>
    public float Hull { get; private set; } = ShipDef.Scout.Hull;

    /// <summary>Whether the tank is empty: the ship flies at <see cref="ShipDef.EmptyThrust"/> and cannot cruise.</summary>
    public bool TankEmpty => Fuel <= 0f;

    /// <summary>Set when a hit takes the hull to 0; the session tows the ship and clears it (<see cref="ClearWreck"/>).</summary>
    public bool Wrecked { get; private set; }

    /// <summary>The hull the last damaging hit cost, and the tick it came on (for the views' shake).</summary>
    public float LastDamage { get; private set; }

    /// <summary>The tick of the last hit that cost hull, or -1 before any.</summary>
    public long LastDamageTick { get; private set; } = -1;

    /// <summary>Adds fuel to the tank, up to its capacity; returns what went in.</summary>
    public float AddFuel(float amount)
    {
        float added = Math.Clamp(amount, 0f, MathF.Max(0f, ShipDef.Scout.FuelCapacity - Fuel));
        Fuel += added;
        return added;
    }

    /// <summary>Mends the hull by up to an amount, up to whole; returns the points mended.</summary>
    public float Mend(float amount)
    {
        float mended = Math.Clamp(amount, 0f, MathF.Max(0f, ShipDef.Scout.Hull - Hull));
        Hull += mended;
        return mended;
    }

    /// <summary>Sets the fuel and hull outright (a wreck's tow; debug and scenarios), within their limits.</summary>
    public void SetCondition(float? fuel = null, float? hull = null)
    {
        if (fuel is float f)
        {
            Fuel = Math.Clamp(f, 0f, ShipDef.Scout.FuelCapacity);
        }
        if (hull is float h)
        {
            Hull = Math.Clamp(h, 0f, ShipDef.Scout.Hull);
        }
    }

    /// <summary>Debug (scenarios): wrecks the ship in space at once, as a hit taking the hull to 0 would.</summary>
    public void WreckNow()
    {
        if (Ship is not null)
        {
            Hull = 0f;
            Wrecked = true;
        }
    }

    /// <summary>The session has towed the wrecked ship.</summary>
    public void ClearWreck()
    {
        Wrecked = false;
    }

    private void Burn(float amount)
    {
        Fuel = MathF.Max(0f, Fuel - amount);
    }

    /// <summary>
    /// The hull a hit costs: nothing under <see cref="HarmlessSpeed"/>, then
    /// <see cref="DamagePerSpeed"/> for each m/s over it, times the other body's share: 1 for a
    /// static body, a dynamic rock's mass over its and the ship's together.
    /// </summary>
    public static float Damage(float speed, float share)
    {
        return MathF.Max(0f, speed - HarmlessSpeed) * DamagePerSpeed * Math.Clamp(share, 0f, 1f);
    }

    /// <summary>The last step's hits on the ship cost hull; a hull at 0 is a wreck. Planets cost nothing (the surface is held off).</summary>
    private void ApplyHits(Ship ship)
    {
        float lost = 0f;
        float shipMass = _physics.GetMass(ship.Body);
        foreach ((int other, float speed) in _physics.HitsOn(ship.Body))
        {
            if (other < 0 || _planetBodies.Contains(other))
            {
                continue;
            }
            float share = 1f;
            if (_rocksByBody.TryGetValue(other, out Rock? rock) && rock.Dynamic || _aiByBody.ContainsKey(other))
            {
                float mass = _physics.GetMass(other);
                share = mass / (mass + shipMass);
            }
            lost += Damage(speed, share);
        }
        if (lost <= 0f)
        {
            return;
        }
        Hull = MathF.Max(0f, Hull - lost);
        LastDamage = lost;
        LastDamageTick = Ticks;
        if (Hull <= 0f)
        {
            Wrecked = true;
        }
    }

    /// <summary>
    /// The thrust one tick of flight assist asked for (m/s² on each local axis) burns
    /// <see cref="ShipDef.SpeedPerFuel"/>: the speed it adds or brakes, whatever the direction.
    /// </summary>
    private void BurnThrust(ShipDef def, Vector3 accel, float dt)
    {
        if (!TankEmpty)
        {
            Burn(accel.Length() * dt / def.SpeedPerFuel);
        }
    }
}
