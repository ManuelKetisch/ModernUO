using System;
using Server.Engines.BritanniaEconomy;
using Server.Items;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class BritanniaQuestRewardService
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(BritanniaQuestRewardService));

    public const int BankCheckThreshold = 5000;

    public static QuestTurnInResult GrantRewards(
        PlayerMobile pm,
        PlayerQuestProfile profile,
        QuestDefinition def,
        QuestInstance instance,
        int selectedChoiceIndex
    )
    {
        var rewards = def.Rewards ?? new QuestRewardDefinition();
        var faction = rewards.RenownFaction;
        var prevRank = faction != QuestFactionId.None ? profile.GetRenownRank(faction) : 0;

        var payout = QuestRewardCurves.ComputePayout(rewards, instance.ActiveModifiers, prevRank);

        // Hard safety guard on single-turn-in BD cap.
        var clampedBd = Math.Min(QuestRewardCurves.MaxSingleTurnInBd, payout.BritanniaDollars);
        if (clampedBd != payout.BritanniaDollars)
        {
            payout = payout with { BritanniaDollars = clampedBd };
        }

        var goldOverflow = false;
        if (payout.Gold > 0)
        {
            Item goldItem = payout.Gold > BankCheckThreshold
                ? new BankCheck(payout.Gold)
                : new Gold(payout.Gold);

            DeliverItemSafely(pm, goldItem, out goldOverflow);
        }

        var tokensDelivered = 0;
        if (payout.Tokens > 0)
        {
            tokensDelivered = BritanniaCurrencyService.AwardTokens(
                pm,
                payout.Tokens,
                $"Quest: {def.Title}",
                CurrencySource.QuestReward
            );
        }

        var bdDelivered = 0;
        if (payout.BritanniaDollars > 0)
        {
            bdDelivered = BritanniaCurrencyService.AwardBritanniaDollars(
                pm,
                payout.BritanniaDollars,
                $"Quest: {def.Title}",
                CurrencySource.QuestReward
            );
        }

        var itemsDelivered = 0;
        var itemsOverflow = 0;

        if (rewards.GuaranteedItems != null)
        {
            for (var i = 0; i < rewards.GuaranteedItems.Length; i++)
            {
                var itemReward = rewards.GuaranteedItems[i];
                if (TryDeliverRewardFactory(pm, def.QuestId, itemReward, out var toBank))
                {
                    itemsDelivered++;
                    if (toBank)
                    {
                        itemsOverflow++;
                    }
                }
            }
        }

        if (rewards.ChoiceItems is { Length: > 0 })
        {
            var clampedIndex = Math.Clamp(selectedChoiceIndex, 0, rewards.ChoiceItems.Length - 1);
            var chosen = rewards.ChoiceItems[clampedIndex];
            if (TryDeliverRewardFactory(pm, def.QuestId, chosen, out var toBank))
            {
                itemsDelivered++;
                if (toBank)
                {
                    itemsOverflow++;
                }
            }
        }

        if (rewards.PowerScrollSkill.HasValue && rewards.PowerScrollValue >= 105.0)
        {
            var scroll = new PowerScroll(rewards.PowerScrollSkill.Value, rewards.PowerScrollValue);
            if (DeliverItemSafely(pm, scroll, out var toBank))
            {
                itemsDelivered++;
                if (toBank)
                {
                    itemsOverflow++;
                }
            }
        }

        var newRank = prevRank;
        string unlockedTitle = null;

        if (faction != QuestFactionId.None && payout.Renown > 0)
        {
            var currentPoints = profile.GetRenownPoints(faction);
            var updatedPoints = currentPoints + payout.Renown;
            profile.RenownPoints[faction] = updatedPoints;
            newRank = QuestRewardCurves.GetRenownRank(updatedPoints);

            if (newRank > prevRank)
            {
                var factionName = QuestRewardCurves.GetFactionDisplayName(faction);
                pm.SendMessage(0x35, $"Your {factionName} renown increased to Rank {newRank}!");

                var rankTitle = QuestRewardCurves.GetFactionRankTitle(faction, newRank);
                if (!string.IsNullOrEmpty(rankTitle) && profile.UnlockedTitles.Add(rankTitle))
                {
                    unlockedTitle = rankTitle;
                    pm.SendMessage(0x44, $"New quest title unlocked: {rankTitle}!");
                }
            }
        }

        if (!string.IsNullOrEmpty(rewards.UnlockTitle) && profile.UnlockedTitles.Add(rewards.UnlockTitle))
        {
            unlockedTitle = rewards.UnlockTitle;
            pm.SendMessage(0x44, $"New quest title unlocked: {rewards.UnlockTitle}!");
        }

        if (goldOverflow || itemsOverflow > 0)
        {
            pm.SendMessage(0x35, "Your backpack was full; overflow quest rewards were safely placed in your bank box.");
        }

        return new QuestTurnInResult(
            def.QuestId,
            def.Title,
            payout,
            tokensDelivered,
            bdDelivered,
            goldOverflow,
            itemsDelivered,
            itemsOverflow,
            faction,
            prevRank,
            newRank,
            unlockedTitle,
            def.NextQuestId
        );
    }

    public static bool DeliverItemSafely(PlayerMobile pm, Item item, out bool deliveredToBank)
    {
        deliveredToBank = false;
        if (pm == null || pm.Deleted || item == null || item.Deleted)
        {
            return false;
        }

        if (pm.PlaceInBackpack(item))
        {
            return true;
        }

        var bank = pm.BankBox;
        if (bank != null && bank.TryDropItem(pm, item, false))
        {
            deliveredToBank = true;
            return true;
        }

        // Last-resort safe drop into bank even if over soft limit, never leave reward on ground.
        if (bank != null)
        {
            bank.DropItem(item);
            deliveredToBank = true;
            return true;
        }

        if (pm.Backpack != null)
        {
            pm.Backpack.DropItem(item);
            return true;
        }

        pm.SendMessage(0x22, "Warning: neither backpack nor bank box was available to receive a quest reward.");
        item.Delete();
        return false;
    }

    private static bool TryDeliverRewardFactory(
        PlayerMobile pm,
        string questId,
        QuestItemReward reward,
        out bool deliveredToBank
    )
    {
        deliveredToBank = false;
        if (reward?.Factory == null)
        {
            return false;
        }

        Item item;
        try
        {
            item = reward.Factory(pm);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Quest reward factory failed for quest '{QuestId}' reward '{Reward}'.", questId, reward.DisplayName);
            return false;
        }

        if (item == null || item.Deleted)
        {
            return false;
        }

        return DeliverItemSafely(pm, item, out deliveredToBank);
    }
}
