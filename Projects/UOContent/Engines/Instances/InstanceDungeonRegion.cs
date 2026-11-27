using System;
using Server.Regions;
using Server.Spells;

namespace Server.Engines.Instances;

/// <summary>
/// Dungeon region registered over one of the 4 verified <see cref="Map.Malas"/> transient instance slots.
/// Hard-blocks housing placement and travel/marking magic (including Sacred Journey via Recall checks).
/// </summary>
public sealed class InstanceDungeonRegion : BaseRegion
{
    public const int RegionPriority = DefaultPriority + 50;

    public InstanceDungeonRegion(int slotIndex, Rectangle2D bounds, Map map)
        : base($"BritanniaInstanceSlot_{slotIndex}", map, RegionPriority, bounds)
    {
        SlotIndex = slotIndex;
        SlotBounds = bounds;
    }

    public int SlotIndex { get; }

    public Rectangle2D SlotBounds { get; }

    public override bool YoungProtected => false;

    public override bool AllowHousing(Mobile from, Point3D p) => false;

    public override bool CanUseStuckMenu(Mobile m) => false;

    public override void AlterLightLevel(Mobile m, ref int global, ref int personal)
    {
        global = LightCycle.DungeonLevel;
    }

    public override bool CheckTravel(Mobile m, Point3D newLocation, TravelCheckType travelType, out TextDefinition message)
    {
        if (m is { AccessLevel: > AccessLevel.Player })
        {
            message = null;
            return true;
        }

        // Sacred Journey delegates to TravelCheckType.RecallFrom / RecallTo in SpellHelper.
        switch (travelType)
        {
            case TravelCheckType.RecallFrom:
            case TravelCheckType.RecallTo:
            case TravelCheckType.GateFrom:
            case TravelCheckType.GateTo:
            case TravelCheckType.Mark:
            case TravelCheckType.TeleportTo:
                {
                    message = "You cannot use travel or marking magic inside an instanced dungeon.";
                    return false;
                }
            default:
                {
                    message = null;
                    return true;
                }
        }
    }
}
