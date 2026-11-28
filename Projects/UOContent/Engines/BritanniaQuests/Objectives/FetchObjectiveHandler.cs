using System;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public sealed class FetchObjectiveProgress : QuestObjectiveProgress
{
    public FetchObjectiveProgress(string objectiveId) : base(objectiveId, ObjectiveKinds.Fetch)
    {
    }

    public override void SerializeState(IGenericWriter writer)
    {
    }

    public override void DeserializeState(IGenericReader reader, int version)
    {
    }
}

public sealed class FetchObjectiveHandler : QuestObjectiveHandlerBase<FetchObjectiveDefinition, FetchObjectiveProgress>
{
    public override string KindKey => ObjectiveKinds.Fetch;

    protected override FetchObjectiveProgress CreateTypedProgress(FetchObjectiveDefinition definition) =>
        new(definition.ObjectiveId);

    protected override FetchObjectiveProgress CreateEmptyProgress(string objectiveId) =>
        new(objectiveId);

    protected override void OnAccepted(
        PlayerMobile pm,
        QuestInstance instance,
        FetchObjectiveDefinition def,
        FetchObjectiveProgress progress
    )
    {
        RecountBackpack(pm, instance, def, progress, notify: false);
    }

    protected override bool OnMobKilled(
        PlayerMobile pm,
        BaseCreature victim,
        Container corpse,
        QuestInstance instance,
        FetchObjectiveDefinition def,
        FetchObjectiveProgress progress
    )
    {
        if (!def.IsMobQuestDrop || progress.IsCompleted || progress.IsFailed || victim == null)
        {
            return false;
        }

        if (victim.Controlled || victim.Summoned)
        {
            return false;
        }

        if (def.DropSourceMobTypes is { Length: > 0 } &&
            !QuestObjectiveHelpers.MatchesCreatureType(victim, def.DropSourceMobTypes, true, null))
        {
            return false;
        }

        if (!QuestObjectiveHelpers.MatchesRegion(victim, def.DropMap, def.DropRegion))
        {
            return false;
        }

        if (instance.HasModifier(QuestModifierFlags.Unassisted) &&
            QuestObjectiveHelpers.WasAssistedByControlledPet(pm, victim))
        {
            return false;
        }

        if (def.DropChance < 1.0 && Utility.RandomDouble() > def.DropChance)
        {
            return false;
        }

        var dropName = string.IsNullOrWhiteSpace(def.DropItemName) ? def.Description : def.DropItemName;
        var drop = new QuestDropItem(
            pm.Serial,
            instance.QuestId,
            def.ObjectiveId,
            dropName,
            def.DropItemId > 0 ? def.DropItemId : 0x0E76,
            def.DropHue
        );

        var placedInPack = false;
        if (def.DirectToBackpack && pm.Backpack != null && pm.PlaceInBackpack(drop))
        {
            placedInPack = true;
        }
        else if (corpse is { Deleted: false })
        {
            corpse.DropItem(drop);
        }
        else if (pm.Backpack != null)
        {
            pm.Backpack.DropItem(drop);
            placedInPack = true;
        }
        else
        {
            drop.MoveToWorld(victim.Location, victim.Map);
        }

        if (placedInPack)
        {
            pm.FixedParticles(0x376A, 9, 20, 5042, EffectLayer.Waist);
        }

        return RecountBackpack(pm, instance, def, progress, notify: true);
    }

    protected override bool OnInventoryChanged(
        PlayerMobile pm,
        QuestInstance instance,
        FetchObjectiveDefinition def,
        FetchObjectiveProgress progress
    )
    {
        return RecountBackpack(pm, instance, def, progress, notify: true);
    }

    protected override void OnAbandonedOrFailed(
        PlayerMobile pm,
        QuestInstance instance,
        FetchObjectiveDefinition def,
        FetchObjectiveProgress progress
    )
    {
        if (!def.IsMobQuestDrop || pm == null)
        {
            return;
        }

        Predicate<Item> match = item => IsMatchingQuestDrop(item, pm.Serial, instance.QuestId, def.ObjectiveId);
        QuestObjectiveHelpers.DeleteMatchingItems(pm.Backpack, match);
        QuestObjectiveHelpers.DeleteMatchingItems(pm.FindBankNoCreate(), match);
    }

    protected override bool CanComplete(
        PlayerMobile pm,
        QuestInstance instance,
        FetchObjectiveDefinition def,
        FetchObjectiveProgress progress,
        out string reason
    )
    {
        RecountBackpack(pm, instance, def, progress, notify: false);
        if (progress.CurrentCount < def.TargetCount)
        {
            reason = $"You need {def.TargetCount}x {def.Description} in your backpack ({progress.CurrentCount}/{def.TargetCount}).";
            return false;
        }

        return base.CanComplete(pm, instance, def, progress, out reason);
    }

    protected override void ConsumeOnTurnIn(
        PlayerMobile pm,
        QuestInstance instance,
        FetchObjectiveDefinition def,
        FetchObjectiveProgress progress
    )
    {
        if (!def.ConsumeOnTurnIn || pm?.Backpack == null)
        {
            return;
        }

        QuestObjectiveHelpers.TryConsumeMatchingItems(
            pm.Backpack,
            item => MatchesFetchItem(item, pm.Serial, instance.QuestId, def),
            def.TargetCount
        );
    }

    private static bool RecountBackpack(
        PlayerMobile pm,
        QuestInstance instance,
        FetchObjectiveDefinition def,
        FetchObjectiveProgress progress,
        bool notify
    )
    {
        if (pm?.Backpack == null || progress.IsFailed)
        {
            return false;
        }

        var count = QuestObjectiveHelpers.CountMatchingItems(
            pm.Backpack,
            item => MatchesFetchItem(item, pm.Serial, instance.QuestId, def)
        );

        var clamped = Math.Min(def.TargetCount, count);
        var wasCompleted = progress.IsCompleted;
        var prevCount = progress.CurrentCount;

        progress.CurrentCount = clamped;
        progress.IsCompleted = clamped >= def.TargetCount;

        if (clamped == prevCount && progress.IsCompleted == wasCompleted)
        {
            return false;
        }

        if (notify && clamped > prevCount)
        {
            if (progress.IsCompleted && !wasCompleted)
            {
                pm.PlaySound(0x5B5);
                pm.SendMessage(0x35, $"Objective complete: {def.Description} ({progress.CurrentCount}/{def.TargetCount})");
            }
            else
            {
                pm.PlaySound(0x5B4);
                pm.SendMessage(0x59, $"Quest item collected: {def.Description} ({progress.CurrentCount}/{def.TargetCount})");
            }
        }

        return true;
    }

    private static bool MatchesFetchItem(
        Item item,
        Serial ownerSerial,
        string questId,
        FetchObjectiveDefinition def
    )
    {
        if (def.IsMobQuestDrop)
        {
            return IsMatchingQuestDrop(item, ownerSerial, questId, def.ObjectiveId);
        }

        return def.ItemType != null && def.ItemType.IsInstanceOfType(item);
    }

    private static bool IsMatchingQuestDrop(Item item, Serial ownerSerial, string questId, string objectiveId) =>
        item is QuestDropItem drop &&
        drop.OwnerSerial == ownerSerial &&
        string.Equals(drop.QuestId, questId, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(drop.ObjectiveId, objectiveId, StringComparison.OrdinalIgnoreCase);
}
