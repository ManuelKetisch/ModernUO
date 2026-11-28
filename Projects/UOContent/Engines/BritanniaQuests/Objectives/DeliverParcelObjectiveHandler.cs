using System;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public sealed class DeliverParcelObjectiveProgress : QuestObjectiveProgress
{
    public DeliverParcelObjectiveProgress(string objectiveId) : base(objectiveId, ObjectiveKinds.DeliverParcel)
    {
    }

    public Serial ParcelSerial { get; set; }
    public bool ParcelDelivered { get; set; }

    public override void SerializeState(IGenericWriter writer)
    {
        writer.Write(ParcelSerial);
        writer.Write(ParcelDelivered);
    }

    public override void DeserializeState(IGenericReader reader, int version)
    {
        ParcelSerial = reader.ReadSerial();
        ParcelDelivered = reader.ReadBool();
    }
}

public sealed class DeliverParcelObjectiveHandler
    : QuestObjectiveHandlerBase<DeliverParcelObjectiveDefinition, DeliverParcelObjectiveProgress>
{
    public override string KindKey => ObjectiveKinds.DeliverParcel;

    protected override DeliverParcelObjectiveProgress CreateTypedProgress(DeliverParcelObjectiveDefinition definition) =>
        new(definition.ObjectiveId);

    protected override DeliverParcelObjectiveProgress CreateEmptyProgress(string objectiveId) =>
        new(objectiveId);

    protected override void OnAccepted(
        PlayerMobile pm,
        QuestInstance instance,
        DeliverParcelObjectiveDefinition def,
        DeliverParcelObjectiveProgress progress
    )
    {
        var parcel = new QuestParcelItem(
            pm.Serial,
            instance.QuestId,
            def.ObjectiveId,
            def.ParcelName ?? def.Description,
            def.ParcelItemId > 0 ? def.ParcelItemId : 0x0E76,
            def.ParcelHue
        );

        progress.ParcelSerial = parcel.Serial;
        BritanniaQuestRewardService.DeliverItemSafely(pm, parcel, out var toBank);
        if (toBank)
        {
            pm.SendMessage(0x35, $"Your quest parcel ({parcel.ParcelName}) was placed in your bank box because your backpack is full.");
        }
    }

    protected override bool OnNpcInteraction(
        PlayerMobile pm,
        Mobile npc,
        bool isVendorSell,
        Item soldItem,
        QuestInstance instance,
        DeliverParcelObjectiveDefinition def,
        DeliverParcelObjectiveProgress progress
    )
    {
        if (progress.IsCompleted || progress.IsFailed || npc == null)
        {
            return false;
        }

        if (isVendorSell && !def.AllowVendorSellTurnIn)
        {
            return false;
        }

        if (!MatchesRecipient(npc, def))
        {
            return false;
        }

        var parcel = FindPlayerParcel(pm, instance, def, progress, soldItem);
        if (parcel == null)
        {
            return false;
        }

        if (!isVendorSell && parcel is { Deleted: false })
        {
            parcel.Delete();
        }

        progress.ParcelDelivered = true;
        progress.CurrentCount = 1;
        progress.IsCompleted = true;

        pm.PlaySound(0x5B5);
        pm.SendMessage(0x35, $"Delivered {def.ParcelName ?? def.Description} to {npc.Name}!");
        return true;
    }

    protected override bool OnItemUsedOrInspected(
        PlayerMobile pm,
        Item item,
        QuestInstance instance,
        DeliverParcelObjectiveDefinition def,
        DeliverParcelObjectiveProgress progress
    )
    {
        if (progress.IsCompleted || progress.IsFailed || pm.Map == null || pm.Map == Map.Internal)
        {
            return false;
        }

        if (item is not QuestParcelItem parcel ||
            parcel.OwnerSerial != pm.Serial ||
            !string.Equals(parcel.QuestId, instance.QuestId, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(parcel.ObjectiveId, def.ObjectiveId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Spatial check around player for matching recipient within 4 tiles.
        foreach (var mob in pm.GetMobilesInRange(4))
        {
            if (mob != pm && MatchesRecipient(mob, def))
            {
                return OnNpcInteraction(pm, mob, false, null, instance, def, progress);
            }
        }

        var targetName = def.RecipientName ?? def.RecipientGiverId ?? "the intended recipient";
        pm.SendMessage(0x59, $"Bring this parcel to {targetName} and speak with them or use the parcel nearby.");
        return false;
    }

    protected override void OnAbandonedOrFailed(
        PlayerMobile pm,
        QuestInstance instance,
        DeliverParcelObjectiveDefinition def,
        DeliverParcelObjectiveProgress progress
    )
    {
        if (progress.ParcelSerial != Serial.Zero)
        {
            var parcel = World.FindItem(progress.ParcelSerial);
            if (parcel is { Deleted: false })
            {
                parcel.Delete();
            }

            progress.ParcelSerial = Serial.Zero;
        }

        if (pm != null)
        {
            Predicate<Item> match = item =>
                item is QuestParcelItem p &&
                p.OwnerSerial == pm.Serial &&
                string.Equals(p.QuestId, instance.QuestId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.ObjectiveId, def.ObjectiveId, StringComparison.OrdinalIgnoreCase);

            QuestObjectiveHelpers.DeleteMatchingItems(pm.Backpack, match);
            QuestObjectiveHelpers.DeleteMatchingItems(pm.FindBankNoCreate(), match);
        }
    }

    protected override bool CanComplete(
        PlayerMobile pm,
        QuestInstance instance,
        DeliverParcelObjectiveDefinition def,
        DeliverParcelObjectiveProgress progress,
        out string reason
    )
    {
        if (!progress.ParcelDelivered && !progress.IsCompleted)
        {
            reason = $"Deliver {def.ParcelName ?? def.Description} to {def.RecipientName ?? "the recipient"} first.";
            return false;
        }

        return base.CanComplete(pm, instance, def, progress, out reason);
    }

    public static bool MatchesRecipient(Mobile npc, DeliverParcelObjectiveDefinition def)
    {
        if (npc == null || npc.Deleted || def == null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(def.RecipientGiverId))
        {
            if (npc is not BritanniaQuestGiver giver ||
                !string.Equals(giver.GiverId, def.RecipientGiverId, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (def.RecipientNpcType != null && !def.RecipientNpcType.IsInstanceOfType(npc))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(def.RecipientName))
        {
            var npcName = npc.Name ?? string.Empty;
            if (!npcName.Contains(def.RecipientName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(def.RecipientRegion) &&
            !QuestObjectiveHelpers.MatchesRegionName(npc.Region, def.RecipientRegion))
        {
            return false;
        }

        return true;
    }

    private static Item FindPlayerParcel(
        PlayerMobile pm,
        QuestInstance instance,
        DeliverParcelObjectiveDefinition def,
        DeliverParcelObjectiveProgress progress,
        Item soldItem
    )
    {
        if (soldItem is QuestParcelItem soldParcel &&
            soldParcel.OwnerSerial == pm.Serial &&
            string.Equals(soldParcel.QuestId, instance.QuestId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(soldParcel.ObjectiveId, def.ObjectiveId, StringComparison.OrdinalIgnoreCase))
        {
            return soldParcel;
        }

        if (progress.ParcelSerial != Serial.Zero)
        {
            var bySerial = World.FindItem(progress.ParcelSerial);
            if (bySerial is { Deleted: false } && bySerial.RootParent == pm)
            {
                return bySerial;
            }
        }

        if (pm.Backpack != null)
        {
            var items = pm.Backpack.Items;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is QuestParcelItem p &&
                    p.OwnerSerial == pm.Serial &&
                    string.Equals(p.QuestId, instance.QuestId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(p.ObjectiveId, def.ObjectiveId, StringComparison.OrdinalIgnoreCase))
                {
                    return p;
                }
            }
        }

        return null;
    }
}
