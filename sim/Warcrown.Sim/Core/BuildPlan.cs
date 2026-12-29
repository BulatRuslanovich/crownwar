using System.Numerics;
using Warcrown.Sim.Buildings;
using Warcrown.Sim.World;

namespace Warcrown.Sim.Core;

/// <summary>
/// A prepaid order outside building range. Construction starts when a soldier arrives.
/// Cancelling the order before work begins refunds the full cost.
/// </summary>
public sealed class BuildPlan
{
    internal BuildPlan(int id, int factionId, BuildingType type, Cell anchor, int builderId, int paid, Vector2? goal)
    {
        Id = id;
        FactionId = factionId;
        Type = type;
        Anchor = anchor;
        BuilderId = builderId;
        Paid = paid;
        Goal = goal;
    }

    public int Id { get; }
    public int FactionId { get; }
    public BuildingType Type { get; }
    public Cell Anchor { get; }
    public int BuilderId { get; }
    public int Paid { get; }

    /// <summary>A new destination for the builder cancels the order.</summary>
    internal Vector2? Goal { get; }
}
