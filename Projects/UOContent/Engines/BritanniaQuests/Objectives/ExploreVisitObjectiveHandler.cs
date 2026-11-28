using System;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public sealed class ExploreVisitObjectiveProgress : QuestObjectiveProgress
{
    public ExploreVisitObjectiveProgress(string objectiveId) : base(objectiveId, ObjectiveKinds.Explore)
    {
    }

    public override void SerializeState(IGenericWriter writer)
    {
    }

    public override void DeserializeState(IGenericReader reader, int version)
    {
    }
}

public sealed class ExploreVisitObjectiveHandler : QuestObjectiveHandlerBase<ExploreVisitObjectiveDefinition, ExploreVisitObjectiveProgress>
{
    public override string KindKey => ObjectiveKinds.Explore;

    protected override ExploreVisitObjectiveProgress CreateTypedProgress(ExploreVisitObjectiveDefinition definition) =>
        new(definition.ObjectiveId);

    protected override ExploreVisitObjectiveProgress CreateEmptyProgress(string objectiveId) =>
        new(objectiveId);

    protected override void OnAccepted(
        PlayerMobile pm,
        QuestInstance instance,
        ExploreVisitObjectiveDefinition def,
        ExploreVisitObjectiveProgress progress
    )
    {
        if (!def.RequireInteractObject)
        {
            TryCompleteLocationVisit(pm, def, progress);
        }
    }

    protected override bool OnPlayerMoved(
        PlayerMobile pm,
        Point3D oldLoc,
        Map oldMap,
        QuestInstance instance,
        ExploreVisitObjectiveDefinition def,
        ExploreVisitObjectiveProgress progress
    )
    {
        if (progress.IsCompleted || progress.IsFailed || def.RequireInteractObject)
        {
            return false;
        }

        return TryCompleteLocationVisit(pm, def, progress);
    }

    protected override bool OnItemUsedOrInspected(
        PlayerMobile pm,
        Item item,
        QuestInstance instance,
        ExploreVisitObjectiveDefinition def,
        ExploreVisitObjectiveProgress progress
    )
    {
        if (progress.IsCompleted || progress.IsFailed || !def.RequireInteractObject)
        {
            return false;
        }

        if (item is not QuestInspectableObject inspectable)
        {
            return false;
        }

        if (!string.Equals(inspectable.InteractObjectKey, def.InteractObjectKey, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (pm.Map != inspectable.Map || !pm.InRange(inspectable.GetWorldLocation(), 3))
        {
            return false;
        }

        Complete(pm, def, progress);
        return true;
    }

    private static bool TryCompleteLocationVisit(
        PlayerMobile pm,
        ExploreVisitObjectiveDefinition def,
        ExploreVisitObjectiveProgress progress
    )
    {
        if (pm == null || progress.IsCompleted || progress.IsFailed)
        {
            return false;
        }

        if (def.TargetMap != null && pm.Map != def.TargetMap)
        {
            return false;
        }

        if (def.TargetLocation != Point3D.Zero)
        {
            var dx = Math.Abs(pm.X - def.TargetLocation.X);
            var dy = Math.Abs(pm.Y - def.TargetLocation.Y);
            var dz = Math.Abs(pm.Z - def.TargetLocation.Z);

            var radius = Math.Max(1, def.Radius);
            var zTol = Math.Max(5, def.ZTolerance);

            if (dx > radius || dy > radius || dz > zTol)
            {
                return false;
            }
        }
        else if (!string.IsNullOrWhiteSpace(def.TargetRegion) &&
                 !QuestObjectiveHelpers.MatchesRegionName(pm.Region, def.TargetRegion))
        {
            return false;
        }

        Complete(pm, def, progress);
        return true;
    }

    private static void Complete(
        PlayerMobile pm,
        ExploreVisitObjectiveDefinition def,
        ExploreVisitObjectiveProgress progress
    )
    {
        progress.CurrentCount = 1;
        progress.IsCompleted = true;

        pm.FixedParticles(0x373A, 10, 15, 5018, EffectLayer.Waist);
        pm.PlaySound(0x5B5);
        pm.SendMessage(0x35, $"Landmark discovered: {def.Description}!");
    }
}
