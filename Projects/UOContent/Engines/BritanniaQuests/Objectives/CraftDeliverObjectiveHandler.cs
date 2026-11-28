using System;
using Server.Engines.Craft;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public sealed class CraftDeliverObjectiveProgress : QuestObjectiveProgress
{
    public CraftDeliverObjectiveProgress(string objectiveId) : base(objectiveId, ObjectiveKinds.CraftDeliver)
    {
    }

    public int CraftedWhileActiveCount { get; set; }

    public override void SerializeState(IGenericWriter writer)
    {
        writer.WriteEncodedInt(CraftedWhileActiveCount);
    }

    public override void DeserializeState(IGenericReader reader, int version)
    {
        CraftedWhileActiveCount = reader.ReadEncodedInt();
    }
}

public sealed class CraftDeliverObjectiveHandler : QuestObjectiveHandlerBase<CraftDeliverObjectiveDefinition, CraftDeliverObjectiveProgress>
{
    public override string KindKey => ObjectiveKinds.CraftDeliver;

    protected override CraftDeliverObjectiveProgress CreateTypedProgress(CraftDeliverObjectiveDefinition definition) =>
        new(definition.ObjectiveId);

    protected override CraftDeliverObjectiveProgress CreateEmptyProgress(string objectiveId) =>
        new(objectiveId);

    protected override void OnAccepted(
        PlayerMobile pm,
        QuestInstance instance,
        CraftDeliverObjectiveDefinition def,
        CraftDeliverObjectiveProgress progress
    )
    {
        if (!def.MustCraftWhileActive)
        {
            RecountBackpack(pm, instance, def, progress, notify: false);
        }
    }

    protected override bool OnCraftCompleted(
        PlayerMobile pm,
        Item crafted,
        CraftSystem system,
        int endQuality,
        CraftResource resource,
        QuestInstance instance,
        CraftDeliverObjectiveDefinition def,
        CraftDeliverObjectiveProgress progress
    )
    {
        if (progress.IsFailed || crafted == null || crafted.Deleted)
        {
            return false;
        }

        if (!MatchesCraftedItem(crafted, instance, def, endQuality, resource))
        {
            return false;
        }

        if (def.MustCraftWhileActive)
        {
            progress.CraftedWhileActiveCount += Math.Max(1, crafted.Amount);
        }

        return RecountBackpack(pm, instance, def, progress, notify: true);
    }

    protected override bool OnInventoryChanged(
        PlayerMobile pm,
        QuestInstance instance,
        CraftDeliverObjectiveDefinition def,
        CraftDeliverObjectiveProgress progress
    )
    {
        return RecountBackpack(pm, instance, def, progress, notify: false);
    }

    protected override bool CanComplete(
        PlayerMobile pm,
        QuestInstance instance,
        CraftDeliverObjectiveDefinition def,
        CraftDeliverObjectiveProgress progress,
        out string reason
    )
    {
        RecountBackpack(pm, instance, def, progress, notify: false);

        if (def.MustCraftWhileActive && progress.CraftedWhileActiveCount < def.TargetCount)
        {
            reason = $"You must craft {def.TargetCount}x {def.Description} while this contract is active ({progress.CraftedWhileActiveCount}/{def.TargetCount}).";
            return false;
        }

        var inPack = CountValidItemsInBackpack(pm, instance, def);
        if (inPack < def.TargetCount)
        {
            reason = $"You need {def.TargetCount}x matching crafted {def.Description} in your backpack ({inPack}/{def.TargetCount}).";
            return false;
        }

        return base.CanComplete(pm, instance, def, progress, out reason);
    }

    protected override void ConsumeOnTurnIn(
        PlayerMobile pm,
        QuestInstance instance,
        CraftDeliverObjectiveDefinition def,
        CraftDeliverObjectiveProgress progress
    )
    {
        if (!def.ConsumeOnTurnIn || pm?.Backpack == null)
        {
            return;
        }

        QuestObjectiveHelpers.TryConsumeMatchingItems(
            pm.Backpack,
            item => MatchesCraftedItem(item, instance, def, endQualityOverride: null, resourceOverride: null),
            def.TargetCount
        );
    }

    private static bool RecountBackpack(
        PlayerMobile pm,
        QuestInstance instance,
        CraftDeliverObjectiveDefinition def,
        CraftDeliverObjectiveProgress progress,
        bool notify
    )
    {
        if (pm?.Backpack == null || progress.IsFailed)
        {
            return false;
        }

        var inPack = CountValidItemsInBackpack(pm, instance, def);
        var effective = def.MustCraftWhileActive
            ? Math.Min(inPack, progress.CraftedWhileActiveCount)
            : inPack;

        var clamped = Math.Min(def.TargetCount, effective);
        var prevCount = progress.CurrentCount;
        var wasCompleted = progress.IsCompleted;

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
                pm.SendMessage(0x35, $"Crafting objective complete: {def.Description} ({progress.CurrentCount}/{def.TargetCount})");
            }
            else
            {
                pm.PlaySound(0x5B4);
                pm.SendMessage(0x59, $"Crafted for quest: {def.Description} ({progress.CurrentCount}/{def.TargetCount})");
            }
        }

        return true;
    }

    private static int CountValidItemsInBackpack(
        PlayerMobile pm,
        QuestInstance instance,
        CraftDeliverObjectiveDefinition def
    )
    {
        if (pm?.Backpack == null)
        {
            return 0;
        }

        return QuestObjectiveHelpers.CountMatchingItems(
            pm.Backpack,
            item => MatchesCraftedItem(item, instance, def, endQualityOverride: null, resourceOverride: null)
        );
    }

    private static bool MatchesCraftedItem(
        Item item,
        QuestInstance instance,
        CraftDeliverObjectiveDefinition def,
        int? endQualityOverride,
        CraftResource? resourceOverride
    )
    {
        if (item == null || item.Deleted || def.ItemType == null)
        {
            return false;
        }

        if (!def.ItemType.IsInstanceOfType(item))
        {
            return false;
        }

        if (def.RequirePlayerConstructed && !item.PlayerConstructed)
        {
            return false;
        }

        var requireExceptional = def.RequireExceptional || instance.HasModifier(QuestModifierFlags.IronmanCraft);
        if (requireExceptional)
        {
            var isExceptional = endQualityOverride.HasValue
                ? endQualityOverride.Value >= 2 || QuestObjectiveHelpers.IsExceptionalQuality(item)
                : QuestObjectiveHelpers.IsExceptionalQuality(item);

            if (!isExceptional)
            {
                return false;
            }
        }

        var actualResource = resourceOverride.HasValue && resourceOverride.Value != CraftResource.None
            ? resourceOverride.Value
            : QuestObjectiveHelpers.GetItemCraftResource(item);

        return QuestObjectiveHelpers.MatchesCraftResource(actualResource, def.RequiredResource, def.AllowedResources);
    }
}
