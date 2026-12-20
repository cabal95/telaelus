using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Space;

/// <summary>
/// The ship's cargo hold (space.md, "The hold"): amounts in the order first loaded, up to
/// <see cref="Capacity"/> Cargo by hold weight (<see cref="ResourceDefs.HoldWeight(ResourceType)"/>).
/// It belongs to the ship and the session keeps it wherever the ship is. Water and Sand cannot go
/// aboard.
/// </summary>
public sealed class CargoHold
{
    private const float Tolerance = 1e-4f;

    private readonly List<ResourceAmount> _items = new();

    public CargoHold(float capacity)
    {
        Capacity = capacity;
    }

    /// <summary>What it carries, in Cargo; Cargo Racks raise it.</summary>
    public float Capacity { get; internal set; }

    /// <summary>What it holds, in the order first loaded.</summary>
    public IReadOnlyList<ResourceAmount> Items => _items;

    /// <summary>The Cargo it holds, by hold weight.</summary>
    public float Used => ResourceDefs.HoldWeight(_items);

    /// <summary>The Cargo free (never below 0).</summary>
    public float Free => MathF.Max(0f, Capacity - Used);

    /// <summary>How much of a resource it holds.</summary>
    public float Amount(ResourceType type) => _items.Where(a => a.Type == type).Sum(a => a.Amount);

    /// <summary>How many whole units of a resource fit (0 for what cannot be carried).</summary>
    public float RoomFor(ResourceType type) => WholeUnits(Free, type);

    /// <summary>The whole units of a resource that some Cargo has room for.</summary>
    public static float WholeUnits(float cargo, ResourceType type)
    {
        return ResourceDefs.Carriable(type) ? MathF.Floor(cargo / ResourceDefs.HoldWeight(type) + Tolerance) : 0f;
    }

    /// <summary>Adds an amount (the caller checked the room; a load adds what was saved).</summary>
    public void Add(ResourceType type, float amount)
    {
        if (amount <= 0f)
        {
            return;
        }
        int at = _items.FindIndex(a => a.Type == type);
        if (at >= 0)
        {
            _items[at] = _items[at] with { Amount = _items[at].Amount + amount };
        }
        else
        {
            _items.Add(new ResourceAmount(type, amount));
        }
    }

    /// <summary>Takes up to an amount of a resource; returns what was taken. A resource taken to nothing leaves the list.</summary>
    public float Take(ResourceType type, float amount)
    {
        int at = _items.FindIndex(a => a.Type == type);
        if (at < 0 || amount <= 0f)
        {
            return 0f;
        }
        float taken = MathF.Min(amount, _items[at].Amount);
        float left = _items[at].Amount - taken;
        if (left <= Tolerance)
        {
            _items.RemoveAt(at);
        }
        else
        {
            _items[at] = _items[at] with { Amount = left };
        }
        return taken;
    }
}
