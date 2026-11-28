using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public sealed class KillObjectiveProgress : QuestObjectiveProgress
{
    public KillObjectiveProgress(string objectiveId) : base(objectiveId, ObjectiveKinds.Kill)
    {
    }

    public override void SerializeState(IGenericWriter writer)
    {
        // All state is stored in base CurrentCount/IsCompleted/IsFailed.
    }

    public override void DeserializeState(IGenericReader reader, int version)
    {
    }
}

public sealed class KillObjectiveHandler : QuestObjectiveHandlerBase<KillObjectiveDefinition, KillObjectiveProgress>
{
    public override string KindKey => ObjectiveKinds.Kill;

    protected override KillObjectiveProgress CreateTypedProgress(KillObjectiveDefinition definition) =>
        new(definition.ObjectiveId);

    protected override KillObjectiveProgress CreateEmptyProgress(string objectiveId) =>
        new(objectiveId);

    protected override bool OnMobKilled(
        PlayerMobile pm,
        BaseCreature victim,
        Container corpse,
        QuestInstance instance,
        KillObjectiveDefinition def,
        KillObjectiveProgress progress
    )
    {
        if (progress.IsCompleted || progress.IsFailed || victim == null)
        {
            return false;
        }

        if (victim.Controlled || victim.Summoned)
        {
            return false;
        }

        if (!QuestObjectiveHelpers.MatchesCreatureType(victim, def.TargetTypes, def.IncludeSubclasses, def.DataDrivenIds))
        {
            return false;
        }

        if (def.MinFame > 0 && victim.Fame < def.MinFame)
        {
            return false;
        }

        var requireParagon = def.RequireParagon || instance.HasModifier(QuestModifierFlags.ParagonSurge);
        if (requireParagon && !victim.IsParagon)
        {
            return false;
        }

        if (!QuestObjectiveHelpers.MatchesRegion(victim, def.RequiredMap, def.RequiredRegion))
        {
            return false;
        }

        if (instance.HasModifier(QuestModifierFlags.Unassisted) &&
            QuestObjectiveHelpers.WasAssistedByControlledPet(pm, victim))
        {
            pm.SendMessage(0x22, "Unassisted trial: kills assisted by pets or summons do not count.");
            return false;
        }

        progress.CurrentCount++;
        if (progress.CurrentCount >= def.TargetCount)
        {
            progress.CurrentCount = def.TargetCount;
            progress.IsCompleted = true;
            pm.PlaySound(0x5B5);
            pm.SendMessage(0x35, $"Objective complete: {def.Description} ({progress.CurrentCount}/{def.TargetCount})");
        }
        else
        {
            pm.PlaySound(0x5B4);
            pm.SendMessage(0x59, $"Quest progress: {def.Description} ({progress.CurrentCount}/{def.TargetCount})");
        }

        return true;
    }
}
