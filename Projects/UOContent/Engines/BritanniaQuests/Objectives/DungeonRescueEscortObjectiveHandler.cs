using System;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public sealed class DungeonRescueEscortObjectiveProgress : QuestObjectiveProgress
{
    public DungeonRescueEscortObjectiveProgress(string objectiveId) : base(objectiveId, ObjectiveKinds.DungeonRescueEscort)
    {
    }

    public Serial CaptiveSerial { get; set; }
    public bool CaptiveSpawned { get; set; }
    public bool RescueInitiated { get; set; }
    public DateTime? OutOfRangeSinceUtc { get; set; }

    public override void SerializeState(IGenericWriter writer)
    {
        writer.Write(CaptiveSerial);
        writer.Write(CaptiveSpawned);
        writer.Write(RescueInitiated);
        writer.Write(OutOfRangeSinceUtc.HasValue);
        if (OutOfRangeSinceUtc.HasValue)
        {
            writer.Write(OutOfRangeSinceUtc.Value);
        }
    }

    public override void DeserializeState(IGenericReader reader, int version)
    {
        CaptiveSerial = reader.ReadSerial();
        CaptiveSpawned = reader.ReadBool();
        RescueInitiated = reader.ReadBool();
        var hasOutOfRange = reader.ReadBool();
        OutOfRangeSinceUtc = hasOutOfRange ? reader.ReadDateTime() : null;
    }

    public override string FormatHudSummary(QuestObjectiveDefinition def)
    {
        if (def is not DungeonRescueEscortObjectiveDefinition escortDef)
        {
            return base.FormatHudSummary(def);
        }

        if (IsFailed)
        {
            return $"Escort {escortDef.CaptiveName} [FAILED]";
        }

        if (IsCompleted)
        {
            return $"{escortDef.CaptiveName} Rescued [Done]";
        }

        if (RescueInitiated)
        {
            return $"Escort {escortDef.CaptiveName} -> Exit [No Portals]";
        }

        return $"Find {escortDef.CaptiveName} in {escortDef.DungeonRegion}";
    }
}

public sealed class DungeonRescueEscortObjectiveHandler
    : QuestObjectiveHandlerBase<DungeonRescueEscortObjectiveDefinition, DungeonRescueEscortObjectiveProgress>
{
    public override string KindKey => ObjectiveKinds.DungeonRescueEscort;

    protected override DungeonRescueEscortObjectiveProgress CreateTypedProgress(DungeonRescueEscortObjectiveDefinition definition) =>
        new(definition.ObjectiveId);

    protected override DungeonRescueEscortObjectiveProgress CreateEmptyProgress(string objectiveId) =>
        new(objectiveId);

    protected override void OnAccepted(
        PlayerMobile pm,
        QuestInstance instance,
        DungeonRescueEscortObjectiveDefinition def,
        DungeonRescueEscortObjectiveProgress progress
    )
    {
        BritanniaQuestEscortService.TrySpawnCaptiveIfNearby(pm, instance, def, progress);
    }

    protected override bool OnPlayerMoved(
        PlayerMobile pm,
        Point3D oldLoc,
        Map oldMap,
        QuestInstance instance,
        DungeonRescueEscortObjectiveDefinition def,
        DungeonRescueEscortObjectiveProgress progress
    )
    {
        if (progress.IsCompleted || progress.IsFailed)
        {
            return false;
        }

        if (!progress.RescueInitiated)
        {
            BritanniaQuestEscortService.TrySpawnCaptiveIfNearby(pm, instance, def, progress);
            return false;
        }

        return BritanniaQuestEscortService.CheckExitArrival(pm, instance, def, progress);
    }

    protected override bool OnNpcInteraction(
        PlayerMobile pm,
        Mobile npc,
        bool isVendorSell,
        Item soldItem,
        QuestInstance instance,
        DungeonRescueEscortObjectiveDefinition def,
        DungeonRescueEscortObjectiveProgress progress
    )
    {
        if (isVendorSell || progress.IsCompleted || progress.IsFailed)
        {
            return false;
        }

        if (npc is QuestCaptiveMobile captive &&
            captive.Serial == progress.CaptiveSerial &&
            !progress.RescueInitiated)
        {
            return BritanniaQuestEscortService.TryInitiateRescue(pm, captive);
        }

        return false;
    }

    protected override void OnAbandonedOrFailed(
        PlayerMobile pm,
        QuestInstance instance,
        DungeonRescueEscortObjectiveDefinition def,
        DungeonRescueEscortObjectiveProgress progress
    )
    {
        BritanniaQuestEscortService.CleanupEscort(pm, progress, deleteCaptive: true);
    }
}
