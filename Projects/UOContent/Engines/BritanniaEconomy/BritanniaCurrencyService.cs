using System;
using Server.Accounting;
using Server.Collections;
using Server.Engines.BulkOrders;
using Server.Engines.Craft;
using Server.Items;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.BritanniaEconomy;

public enum CurrencySource
{
    MonsterKill,
    Crafting,
    VendorCraftSale,
    BulkOrder,
    TrashBag,
    QuestReward,
    MilestoneRebate,
    TokenExchange,
    AdminGrant
}

public readonly record struct CurrencyAwardResult(
    int RequestedAmount,
    int DeliveredAmount,
    bool DeliveredToLedger,
    bool DeliveredToBankOverflow,
    int MilestonesTriggered
);

public enum BdStoneCategory
{
    CharacterAndProgression = 1,
    EquipmentAndRelayers = 2,
    MagicBagsAndMounts = 3,
    HousingAndServices = 4,
    BritanniaOriginalsAndMilestones = 5
}

public readonly record struct CreatureKillRewardPreview(
    bool Eligible,
    double ThreatScore,
    int Tokens,
    double BdChance,
    int MinBd,
    int MaxBd
);

public static class BritanniaCurrencyService
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(BritanniaCurrencyService));

    public const int KillRangeTiles = 32;
    public const int BigBdDropEffectThreshold = 10;

    public const int CraftPointsPerBd = 100;
    public const int CraftHourlySoftCapBd = 60;
    public const double CraftPostCapMultiplier = 0.25;

    public const int VendorSellPointsPerBd = 2500;
    public const int VendorSellTokensPerBd = 25;
    public const int VendorSellHourlySoftCapBd = 35;
    public const double VendorSellPostCapMultiplier = 0.20;

    public const long HourlyWindowMs = 3_600_000L;

    public const int UniDyeMilestoneStep = 100;
    public const int BlessDeedMilestoneStep = 500;
    public const int RebateMilestoneStep = 1000;
    public const int RebateMilestoneAmount = 100;

    public static int AwardTokens(
        PlayerMobile player,
        int amount,
        string reason,
        CurrencySource source = CurrencySource.QuestReward
    ) => AwardTokensDetailed(player, amount, reason, source).DeliveredAmount;

    public static int AwardBritanniaDollars(
        PlayerMobile player,
        int amount,
        string reason,
        CurrencySource source = CurrencySource.QuestReward
    ) => AwardBritanniaDollarsDetailed(player, amount, reason, source).DeliveredAmount;

    public static CurrencyAwardResult AwardTokensDetailed(
        PlayerMobile player,
        int amount,
        string reason,
        CurrencySource source = CurrencySource.QuestReward
    )
    {
        if (player is not { Deleted: false } || amount <= 0)
        {
            return new CurrencyAwardResult(amount, 0, false, false, 0);
        }

        var remaining = amount;
        var deliveredToLedger = false;
        var deliveredToBankOverflow = false;

        // 1. Top-level backpack ledger auto-collect
        var activeLedger = FindTopLevelTokenLedger(player);
        if (activeLedger != null)
        {
            var added = (int)activeLedger.AddTokens(remaining);
            if (added > 0)
            {
                remaining -= added;
                deliveredToLedger = true;
            }
        }

        // 2. Physical weightless stacks in backpack
        if (remaining > 0 && player.Backpack != null)
        {
            remaining -= DepositPhysicalTokens(player, player.Backpack, remaining, false);
        }

        // 3. BankBox overflow (never drop earned currency on full pack)
        if (remaining > 0)
        {
            var bank = player.BankBox;
            if (bank != null)
            {
                var bankLedger = bank.FindItemByType<TokenLedger>(false);
                if (bankLedger is { Deleted: false })
                {
                    var added = (int)bankLedger.AddTokens(remaining);
                    if (added > 0)
                    {
                        remaining -= added;
                        deliveredToBankOverflow = true;
                    }
                }

                if (remaining > 0)
                {
                    var overflowAdded = DepositPhysicalTokens(player, bank, remaining, true);
                    if (overflowAdded > 0)
                    {
                        remaining -= overflowAdded;
                        deliveredToBankOverflow = true;
                    }
                }
            }
        }

        var delivered = amount - remaining;
        if (delivered > 0 && source is not CurrencySource.TrashBag and not CurrencySource.Crafting)
        {
            var label = string.IsNullOrEmpty(reason) ? "reward" : reason;
            if (deliveredToBankOverflow)
            {
                player.SendMessage(
                    BritanniaToken.TokenHue,
                    $"You received {delivered:N0} Britannia tokens ({label}; overflow placed in bank)."
                );
            }
            else if (source is not CurrencySource.MonsterKill || delivered >= 50)
            {
                player.SendMessage(
                    BritanniaToken.TokenHue,
                    $"You received {delivered:N0} Britannia tokens ({label})."
                );
            }
        }

        return new CurrencyAwardResult(amount, delivered, deliveredToLedger, deliveredToBankOverflow, 0);
    }

    public static CurrencyAwardResult AwardBritanniaDollarsDetailed(
        PlayerMobile player,
        int amount,
        string reason,
        CurrencySource source = CurrencySource.QuestReward
    )
    {
        if (player is not { Deleted: false } || amount <= 0)
        {
            return new CurrencyAwardResult(amount, 0, false, false, 0);
        }

        var remaining = amount;
        var deliveredToLedger = false;
        var deliveredToBankOverflow = false;

        // 1. Top-level backpack BD ledger / pouch auto-collect
        var activeLedger = FindTopLevelDollarLedger(player);
        if (activeLedger != null)
        {
            var added = (int)activeLedger.AddDollars(remaining);
            if (added > 0)
            {
                remaining -= added;
                deliveredToLedger = true;
            }
        }

        // 2. Physical weightless stacks in backpack
        if (remaining > 0 && player.Backpack != null)
        {
            remaining -= DepositPhysicalDollars(player, player.Backpack, remaining, false);
        }

        // 3. BankBox overflow
        if (remaining > 0)
        {
            var bank = player.BankBox;
            if (bank != null)
            {
                var bankLedger = bank.FindItemByType<BritanniaDollarLedger>(false);
                if (bankLedger is { Deleted: false })
                {
                    var added = (int)bankLedger.AddDollars(remaining);
                    if (added > 0)
                    {
                        remaining -= added;
                        deliveredToBankOverflow = true;
                    }
                }

                if (remaining > 0)
                {
                    var overflowAdded = DepositPhysicalDollars(player, bank, remaining, true);
                    if (overflowAdded > 0)
                    {
                        remaining -= overflowAdded;
                        deliveredToBankOverflow = true;
                    }
                }
            }
        }

        var delivered = amount - remaining;
        var milestonesTriggered = 0;

        if (delivered > 0)
        {
            var label = string.IsNullOrEmpty(reason) ? "reward" : reason;
            if (deliveredToBankOverflow)
            {
                player.SendMessage(
                    BritanniaDollar.DollarHue,
                    $"You received {delivered:N0} Britannia Dollars ({label}; overflow placed in bank)!"
                );
            }
            else
            {
                player.SendMessage(
                    BritanniaDollar.DollarHue,
                    $"You received {delivered:N0} Britannia Dollars ({label})!"
                );
            }

            if (source != CurrencySource.MilestoneRebate && player.Account != null)
            {
                milestonesTriggered = RecordLifetimeBdAndGrantMilestones(player, delivered);
            }
        }

        return new CurrencyAwardResult(
            amount,
            delivered,
            deliveredToLedger,
            deliveredToBankOverflow,
            milestonesTriggered
        );
    }

    public static long GetTokenBalance(PlayerMobile player)
    {
        if (player is not { Deleted: false })
        {
            return 0;
        }

        long total = 0;
        if (player.Backpack != null)
        {
            total += SumTokenContainer(player.Backpack);
        }

        var bank = player.FindBankNoCreate();
        if (bank != null)
        {
            total += SumTokenContainer(bank);
        }

        return total;
    }

    public static long GetBritanniaDollarBalance(PlayerMobile player)
    {
        if (player is not { Deleted: false })
        {
            return 0;
        }

        long total = 0;
        if (player.Backpack != null)
        {
            total += SumDollarContainer(player.Backpack);
        }

        var bank = player.FindBankNoCreate();
        if (bank != null)
        {
            total += SumDollarContainer(bank);
        }

        return total;
    }

    public static long GetGoldBalance(PlayerMobile player)
    {
        if (player is not { Deleted: false })
        {
            return 0;
        }

        long total = 0;
        if (player.Backpack != null)
        {
            total += player.Backpack.GetAmount(typeof(Gold));
        }

        total += Banker.GetBalance(player);
        return total;
    }

    public static bool TryConsumeTokens(PlayerMobile player, int amount)
    {
        if (player is not { Deleted: false } || amount <= 0)
        {
            return false;
        }

        if (GetTokenBalance(player) < amount)
        {
            return false;
        }

        long remaining = amount;

        // 1. Top-level backpack ledger first
        var topLedger = FindTopLevelTokenLedger(player);
        if (topLedger != null)
        {
            remaining -= topLedger.ConsumeUpTo(remaining);
        }

        // 2. Remaining backpack physical stacks, then nested backpack ledgers
        if (remaining > 0 && player.Backpack != null)
        {
            remaining -= ConsumePhysicalItems<BritanniaToken>(player.Backpack, remaining);
        }

        if (remaining > 0 && player.Backpack != null)
        {
            remaining -= ConsumeTokenLedgers(player.Backpack, remaining, topLedger);
        }

        // 3. BankBox ledgers, then BankBox physical stacks
        var bank = player.FindBankNoCreate();
        if (remaining > 0 && bank != null)
        {
            remaining -= ConsumeTokenLedgers(bank, remaining, null);
        }

        if (remaining > 0 && bank != null)
        {
            remaining -= ConsumePhysicalItems<BritanniaToken>(bank, remaining);
        }

        return remaining == 0;
    }

    public static bool TryConsumeBritanniaDollars(PlayerMobile player, int amount)
    {
        if (player is not { Deleted: false } || amount <= 0)
        {
            return false;
        }

        if (GetBritanniaDollarBalance(player) < amount)
        {
            return false;
        }

        long remaining = amount;

        // 1. Top-level backpack ledger / pouch first
        var topLedger = FindTopLevelDollarLedger(player);
        if (topLedger != null)
        {
            remaining -= topLedger.ConsumeUpTo(remaining);
        }

        // 2. Backpack physical stacks, then nested backpack ledgers
        if (remaining > 0 && player.Backpack != null)
        {
            remaining -= ConsumePhysicalItems<BritanniaDollar>(player.Backpack, remaining);
        }

        if (remaining > 0 && player.Backpack != null)
        {
            remaining -= ConsumeDollarLedgers(player.Backpack, remaining, topLedger);
        }

        // 3. BankBox ledgers, then BankBox physical stacks
        var bank = player.FindBankNoCreate();
        if (remaining > 0 && bank != null)
        {
            remaining -= ConsumeDollarLedgers(bank, remaining, null);
        }

        if (remaining > 0 && bank != null)
        {
            remaining -= ConsumePhysicalItems<BritanniaDollar>(bank, remaining);
        }

        if (remaining == 0)
        {
            var accountRecord = BritanniaEconomyPersistence.GetOrCreateAccount(player.Account?.Username);
            if (accountRecord != null)
            {
                accountRecord.LifetimeBdSpent += amount;
            }

            return true;
        }

        return false;
    }

    public static bool TryConsumeGold(PlayerMobile player, int amount)
    {
        if (player is not { Deleted: false } || amount <= 0)
        {
            return false;
        }

        var packGold = player.Backpack?.GetAmount(typeof(Gold)) ?? 0;
        var bankGold = Banker.GetBalance(player);
        if ((long)packGold + bankGold < amount)
        {
            return false;
        }

        var fromPack = Math.Min(packGold, amount);
        if (fromPack > 0 && player.Backpack != null)
        {
            if (!player.Backpack.ConsumeTotal(typeof(Gold), fromPack))
            {
                return false;
            }
        }

        var fromBank = amount - fromPack;
        if (fromBank > 0)
        {
            if (!Banker.Withdraw(player, fromBank))
            {
                if (fromPack > 0)
                {
                    AwardGold(player, fromPack);
                }

                return false;
            }
        }

        return true;
    }

    public static void AwardGold(PlayerMobile player, int amount, string reason = null)
    {
        if (player is not { Deleted: false } || amount <= 0)
        {
            return;
        }

        if (AccountGold.Enabled && player.Account?.DepositGold(amount) == true)
        {
            if (!string.IsNullOrEmpty(reason))
            {
                player.SendMessage($"You received {amount:N0} gold ({reason}) in your account.");
            }

            return;
        }

        var remaining = amount;
        var overflowToBank = false;

        while (remaining > 0)
        {
            Item payout;
            if (remaining > 5000)
            {
                var worth = Math.Min(1_000_000, remaining);
                payout = new BankCheck(worth);
                remaining -= worth;
            }
            else
            {
                var stack = Math.Min(60_000, remaining);
                payout = new Gold(stack);
                remaining -= stack;
            }

            if (player.Backpack != null && player.Backpack.TryDropItem(player, payout, false))
            {
                continue;
            }

            var bank = player.BankBox;
            if (bank != null)
            {
                bank.DropItem(payout);
                overflowToBank = true;
            }
            else
            {
                payout.Delete();
                break;
            }
        }

        if (!string.IsNullOrEmpty(reason))
        {
            if (overflowToBank)
            {
                player.SendMessage($"You received {amount:N0} gold ({reason}; overflow placed in your bank box).");
            }
            else
            {
                player.SendMessage($"You received {amount:N0} gold ({reason}).");
            }
        }
    }

    public static CreatureKillRewardPreview EvaluateCreatureKillReward(BaseCreature creature)
    {
        if (creature == null || creature.Controlled || creature.Summoned || creature.NoKillAwards ||
            creature.IsBonded || creature.LastOwner != null || creature is BaseVendor)
        {
            return new CreatureKillRewardPreview(false, 0.0, 0, 0.0, 0, 0);
        }

        var isChampion = creature is BaseChampion;
        var isPeerlessTier = IsPeerlessTierBoss(creature);
        if (creature.Karma >= 0 && !creature.IsParagon && !isChampion && !isPeerlessTier)
        {
            return new CreatureKillRewardPreview(false, 0.0, 0, 0.0, 0, 0);
        }

        var threat = Math.Max(0, creature.Fame) / 1000.0
            + creature.HitsMax / 250.0
            + (creature.IsParagon ? 8.0 : 0.0)
            + (isChampion ? 40.0 : 0.0)
            + (isPeerlessTier ? 50.0 : 0.0);

        var tokens = Math.Clamp((int)Math.Round(10.0 + threat * 9.0), 10, 1500);
        var bdChance = isChampion || isPeerlessTier
            ? 1.0
            : Math.Clamp(0.03 + threat * 0.015, 0.03, 1.0);

        var minBd = Math.Max(1, (int)(threat / 8.0));
        var maxBd = Math.Max(minBd, (int)(threat / 4.5) + 1);

        if (creature.IsParagon)
        {
            minBd = Math.Max(minBd, 3);
            maxBd = Math.Max(maxBd, 6);
        }

        if (isChampion)
        {
            minBd = Math.Max(minBd, 25);
            maxBd = Math.Max(maxBd, 40);
        }

        if (isPeerlessTier)
        {
            minBd = Math.Max(minBd, 35);
            maxBd = Math.Max(maxBd, 55);
        }

        minBd = Math.Min(minBd, 75);
        maxBd = Math.Clamp(maxBd, minBd, 75);

        return new CreatureKillRewardPreview(true, threat, tokens, bdChance, minBd, maxBd);
    }

    public static void OnCreatureKilled(BaseCreature creature, PlayerMobile killer)
    {
        if (creature == null || killer is not { Deleted: false, Alive: true })
        {
            return;
        }

        if (creature.Map == null || creature.Map == Map.Internal ||
            killer.Map != creature.Map || !killer.InRange(creature.Location, KillRangeTiles))
        {
            return;
        }

        var preview = EvaluateCreatureKillReward(creature);
        if (!preview.Eligible)
        {
            return;
        }

        var creatureLabel = string.IsNullOrWhiteSpace(creature.Name) ? "monster kill" : creature.Name;
        AwardTokens(killer, preview.Tokens, creatureLabel, CurrencySource.MonsterKill);

        if (preview.BdChance >= 1.0 || Utility.RandomDouble() < preview.BdChance)
        {
            var bd = Utility.RandomMinMax(preview.MinBd, preview.MaxBd);
            var delivered = AwardBritanniaDollars(killer, bd, creatureLabel, CurrencySource.MonsterKill);
            if (delivered >= BigBdDropEffectThreshold || creature is BaseChampion || IsPeerlessTierBoss(creature))
            {
                PlayBigDropEffects(killer);
            }
        }
    }

    public static void OnItemCrafted(
        PlayerMobile crafter,
        CraftItem craftItem,
        Item crafted,
        int endQuality,
        Type typeRes
    )
    {
        if (crafter is not { Deleted: false } || craftItem == null || crafted == null)
        {
            return;
        }

        var primaryResAmount = craftItem.Resources.Count > 0 ? craftItem.Resources[0].Amount : 0;
        var minSkill = 0.0;
        for (var i = 0; i < craftItem.Skills.Count; i++)
        {
            if (craftItem.Skills[i].MinSkill > minSkill)
            {
                minSkill = craftItem.Skills[i].MinSkill;
            }
        }

        if (primaryResAmount < 4 && minSkill < 50.0)
        {
            return;
        }

        var resource = CraftResources.GetFromType(typeRes);
        if (resource == CraftResource.None)
        {
            resource = GetItemCraftResource(crafted);
        }

        var skillFactor = Math.Clamp(minSkill / 25.0, 0.5, 5.0);
        var materialTier = GetCraftMaterialTierMultiplier(resource);
        var qtyFactor = Math.Clamp(primaryResAmount / 8.0, 0.5, 4.0);
        var excMult = endQuality == 2 ? 1.5 : 1.0;
        var charmMult = MasterCraftersCharm.HasInBackpack(crafter) ? 1.15 : 1.0;

        var points = Math.Clamp(
            (int)Math.Round(6.0 * skillFactor * materialTier * qtyFactor * excMult * charmMult),
            4,
            160
        );

        var record = BritanniaEconomyPersistence.GetOrCreateCharacter(crafter);
        if (record == null)
        {
            return;
        }

        var now = Core.TickCount;
        if (!record.CraftWindowInitialized || now - record.CraftWindowStartTick >= HourlyWindowMs)
        {
            record.CraftWindowInitialized = true;
            record.CraftWindowStartTick = now;
            record.HourlyCraftBd = 0;
        }

        if (record.HourlyCraftBd >= CraftHourlySoftCapBd)
        {
            points = Math.Max(1, (int)Math.Round(points * CraftPostCapMultiplier));
        }

        var tokens = Math.Max(1, points / 2);
        AwardTokens(crafter, tokens, "crafting", CurrencySource.Crafting);

        record.CraftBdPoints += points;
        var bdEarned = record.CraftBdPoints / CraftPointsPerBd;
        if (bdEarned > 0)
        {
            record.CraftBdPoints %= CraftPointsPerBd;
            record.HourlyCraftBd += bdEarned;
            AwardBritanniaDollars(crafter, bdEarned, "crafting mastery", CurrencySource.Crafting);
        }
    }

    public static void OnCraftedItemSold(PlayerMobile seller, Item item, int amountSold, int totalGoldValue)
    {
        if (seller is not { Deleted: false } || item == null || amountSold <= 0 || totalGoldValue <= 0)
        {
            return;
        }

        if (!item.PlayerConstructed)
        {
            return;
        }

        // Clear PlayerConstructed immediately before buyback storage so an item can never be bought back and resold for BD.
        item.PlayerConstructed = false;

        var mult = 1.0;
        if (IsExceptionalEquipment(item))
        {
            mult += 0.25;
        }

        var res = GetItemCraftResource(item);
        if (res != CraftResource.None && !CraftResources.IsStandard(res))
        {
            mult += 0.25;
        }

        mult = Math.Clamp(mult, 1.0, 1.5);
        var effectiveGold = Math.Max(1, (int)Math.Round(totalGoldValue * mult));

        var record = BritanniaEconomyPersistence.GetOrCreateCharacter(seller);
        if (record == null)
        {
            return;
        }

        var now = Core.TickCount;
        if (!record.SellWindowInitialized || now - record.SellWindowStartTick >= HourlyWindowMs)
        {
            record.SellWindowInitialized = true;
            record.SellWindowStartTick = now;
            record.HourlySellBd = 0;
        }

        if (record.HourlySellBd >= VendorSellHourlySoftCapBd)
        {
            effectiveGold = Math.Max(1, (int)Math.Round(effectiveGold * VendorSellPostCapMultiplier));
        }

        record.VendorSellBdPoints += effectiveGold;
        var bdEarned = record.VendorSellBdPoints / VendorSellPointsPerBd;
        if (bdEarned > 0)
        {
            record.VendorSellBdPoints %= VendorSellPointsPerBd;
            record.HourlySellBd += bdEarned;
            AwardBritanniaDollars(seller, bdEarned, "crafted item sale", CurrencySource.VendorCraftSale);
            AwardTokens(seller, bdEarned * VendorSellTokensPerBd, "crafted item sale", CurrencySource.VendorCraftSale);
        }
    }

    public static void OnBulkOrderRedeemed(PlayerMobile player, BaseBOD deed, int goldAwarded, int fameAwarded)
    {
        if (player is not { Deleted: false } || deed == null)
        {
            return;
        }

        var isLarge = deed is LargeBOD;
        var gold = Math.Max(0, goldAwarded);
        var tokens = Math.Clamp(150 + gold / 12 + (isLarge ? 350 : 0), 150, 4000);
        var bd = Math.Clamp(
            (int)Math.Round(
                (isLarge ? 12.0 : 2.5)
                + gold / (isLarge ? 1800.0 : 1400.0)
                + (deed.RequireExceptional ? (isLarge ? 8.0 : 2.5) : 0.0)
            ),
            3,
            60
        );

        var reason = isLarge ? "Large Bulk Order Deed" : "Bulk Order Deed";
        AwardTokens(player, tokens, reason, CurrencySource.BulkOrder);
        AwardBritanniaDollars(player, bd, reason, CurrencySource.BulkOrder);
    }

    public static double GetCraftMaterialTierMultiplier(CraftResource resource) => resource switch
    {
        CraftResource.None
            or CraftResource.Iron
            or CraftResource.RegularLeather
            or CraftResource.RegularWood
            or CraftResource.ExcelsiorIron
            or CraftResource.ExcelsiorRegularLeather => 1.0,

        CraftResource.DullCopper
            or CraftResource.SpinedLeather
            or CraftResource.OakWood
            or CraftResource.PineWood
            or CraftResource.ExcelsiorDullCopper
            or CraftResource.ExcelsiorSpinedLeather
            or CraftResource.ExcelsiorOakWood
            or CraftResource.RedScales
            or CraftResource.YellowScales => 1.3,

        CraftResource.ShadowIron
            or CraftResource.Copper
            or CraftResource.Bronze
            or CraftResource.HornedLeather
            or CraftResource.AshWood
            or CraftResource.MahoganyWood
            or CraftResource.ZircoteWood
            or CraftResource.ExcelsiorShadowIron
            or CraftResource.ExcelsiorCopper
            or CraftResource.ExcelsiorBronze
            or CraftResource.ExcelsiorHornedLeather
            or CraftResource.ExcelsiorAshWood
            or CraftResource.BlackScales
            or CraftResource.GreenScales => 1.7,

        CraftResource.Gold
            or CraftResource.Agapite
            or CraftResource.BarbedLeather
            or CraftResource.YewWood
            or CraftResource.EbonyWood
            or CraftResource.BambooWood
            or CraftResource.ExcelsiorGold
            or CraftResource.ExcelsiorAgapite
            or CraftResource.ExcelsiorBarbedLeather
            or CraftResource.ExcelsiorYewWood
            or CraftResource.WhiteScales
            or CraftResource.BlueScales => 2.2,

        CraftResource.Verite
            or CraftResource.Valorite
            or CraftResource.Heartwood
            or CraftResource.Bloodwood
            or CraftResource.PurpleHeartWood
            or CraftResource.Redwood
            or CraftResource.ExcelsiorVerite
            or CraftResource.ExcelsiorValorite => 2.8,

        CraftResource.Blaze
            or CraftResource.Ice
            or CraftResource.Toxic
            or CraftResource.Electrum
            or CraftResource.Platinum
            or CraftResource.Frostwood
            or CraftResource.PetrifiedWood
            or CraftResource.PolarLeather
            or CraftResource.SyntheticLeather
            or CraftResource.BlazeLeather
            or CraftResource.DaemonicLeather
            or CraftResource.ShadowLeather
            or CraftResource.FrostLeather
            or CraftResource.EtherealLeather => 3.5,

        _ => 1.0
    };

    private static int RecordLifetimeBdAndGrantMilestones(PlayerMobile player, int deliveredBd)
    {
        var record = BritanniaEconomyPersistence.GetOrCreateAccount(player.Account?.Username);
        if (record == null)
        {
            return 0;
        }

        record.LifetimeBdEarned += deliveredBd;
        var triggered = 0;

        var target100 = (int)(record.LifetimeBdEarned / UniDyeMilestoneStep);
        while (record.NextUniDyeMilestoneIndex < target100)
        {
            record.NextUniDyeMilestoneIndex++;
            triggered++;
            DeliverMilestoneItem(player, new UniversalDyeTub(), "100 BD Lifetime Milestone: Universal Dye Tub");
        }

        var target500 = (int)(record.LifetimeBdEarned / BlessDeedMilestoneStep);
        while (record.NextBlessMilestoneIndex < target500)
        {
            record.NextBlessMilestoneIndex++;
            triggered++;
            DeliverMilestoneItem(player, new ItemBlessDeed(), "500 BD Lifetime Milestone: Item Bless Deed");
        }

        var rebateTotal = 0;
        var target1000 = (int)(record.LifetimeBdEarned / RebateMilestoneStep);
        while (record.NextRebateMilestoneIndex < target1000)
        {
            record.NextRebateMilestoneIndex++;
            triggered++;
            rebateTotal += RebateMilestoneAmount;
        }

        if (rebateTotal > 0)
        {
            AwardBritanniaDollarsDetailed(
                player,
                rebateTotal,
                "1,000 BD Lifetime Milestone (+10% Rebate)",
                CurrencySource.MilestoneRebate
            );
        }

        if (triggered > 0)
        {
            PlayBigDropEffects(player);
        }

        return triggered;
    }

    private static void DeliverMilestoneItem(PlayerMobile player, Item item, string announcement)
    {
        var bank = player.BankBox;
        if (bank != null)
        {
            bank.DropItem(item);
            player.SendMessage(BritanniaDollar.DollarHue, $"[Milestone] {announcement} placed in your bank box!");
            return;
        }

        if (player.Backpack != null && player.Backpack.TryDropItem(player, item, false))
        {
            player.SendMessage(BritanniaDollar.DollarHue, $"[Milestone] {announcement} placed in your backpack!");
            return;
        }

        item.Delete();
        _logger.Warning(
            "Unable to deliver milestone item {Announcement} to player {Serial} (no bank or backpack).",
            announcement,
            player.Serial
        );
    }

    private static void PlayBigDropEffects(PlayerMobile player)
    {
        if (player is not { Deleted: false } || player.Map == null || player.Map == Map.Internal)
        {
            return;
        }

        Effects.SendLocationParticles(
            EffectItem.Create(player.Location, player.Map, EffectItem.DefaultDuration),
            0,
            0,
            0,
            0,
            0,
            5060,
            0
        );
        Effects.PlaySound(player.Location, player.Map, 0x243);
        Effects.SendTargetParticles(
            player,
            0x375A,
            35,
            90,
            BritanniaDollar.DollarHue,
            0x00,
            9502,
            (EffectLayer)255,
            0x100
        );
    }

    private static bool IsPeerlessTierBoss(BaseCreature creature) =>
        creature is Harrower ||
        (creature is not BaseChampion && creature.HitsMax >= 25000 && creature.Fame >= 20000);

    private static CraftResource GetItemCraftResource(Item item) => item switch
    {
        BaseWeapon weapon     => weapon.Resource,
        BaseArmor armor       => armor.Resource,
        BaseClothing clothing => clothing.Resource,
        _                     => CraftResource.None
    };

    private static bool IsExceptionalEquipment(Item item) => item switch
    {
        BaseWeapon weapon     => weapon.Quality == WeaponQuality.Exceptional,
        BaseArmor armor       => armor.Quality == ArmorQuality.Exceptional,
        BaseClothing clothing => clothing.Quality == ClothingQuality.Exceptional,
        _                     => false
    };

    private static TokenLedger FindTopLevelTokenLedger(PlayerMobile player)
    {
        var pack = player?.Backpack;
        if (pack == null)
        {
            return null;
        }

        for (var i = 0; i < pack.Items.Count; i++)
        {
            if (pack.Items[i] is TokenLedger { Deleted: false } ledger)
            {
                return ledger;
            }
        }

        return null;
    }

    private static BritanniaDollarLedger FindTopLevelDollarLedger(PlayerMobile player)
    {
        var pack = player?.Backpack;
        if (pack == null)
        {
            return null;
        }

        for (var i = 0; i < pack.Items.Count; i++)
        {
            if (pack.Items[i] is BritanniaDollarLedger { Deleted: false } ledger)
            {
                return ledger;
            }
        }

        return null;
    }

    private static int DepositPhysicalTokens(PlayerMobile player, Container container, int amount, bool forceDrop)
    {
        var remaining = amount;

        using (var existing = container.ListItemsByType<BritanniaToken>(false))
        {
            for (var i = 0; i < existing.Count && remaining > 0; i++)
            {
                var stack = existing[i];
                if (stack.Deleted || !stack.Movable || stack.Amount >= BritanniaToken.MaxStack)
                {
                    continue;
                }

                var space = BritanniaToken.MaxStack - stack.Amount;
                var add = Math.Min(space, remaining);
                stack.Amount += add;
                remaining -= add;
            }
        }

        while (remaining > 0)
        {
            var chunk = Math.Min(BritanniaToken.MaxStack, remaining);
            var stack = new BritanniaToken(chunk);

            if (forceDrop)
            {
                container.DropItem(stack);
                remaining -= chunk;
            }
            else if (container.TryDropItem(player, stack, false))
            {
                remaining -= chunk;
            }
            else
            {
                stack.Delete();
                break;
            }
        }

        return amount - remaining;
    }

    private static int DepositPhysicalDollars(PlayerMobile player, Container container, int amount, bool forceDrop)
    {
        var remaining = amount;

        using (var existing = container.ListItemsByType<BritanniaDollar>(false))
        {
            for (var i = 0; i < existing.Count && remaining > 0; i++)
            {
                var stack = existing[i];
                if (stack.Deleted || !stack.Movable || stack.Amount >= BritanniaDollar.MaxStack)
                {
                    continue;
                }

                var space = BritanniaDollar.MaxStack - stack.Amount;
                var add = Math.Min(space, remaining);
                stack.Amount += add;
                remaining -= add;
            }
        }

        while (remaining > 0)
        {
            var chunk = Math.Min(BritanniaDollar.MaxStack, remaining);
            var stack = new BritanniaDollar(chunk);

            if (forceDrop)
            {
                container.DropItem(stack);
                remaining -= chunk;
            }
            else if (container.TryDropItem(player, stack, false))
            {
                remaining -= chunk;
            }
            else
            {
                stack.Delete();
                break;
            }
        }

        return amount - remaining;
    }

    private static long SumTokenContainer(Container container)
    {
        long total = 0;

        using (var ledgers = container.ListItemsByType<TokenLedger>(true))
        {
            for (var i = 0; i < ledgers.Count; i++)
            {
                if (!ledgers[i].Deleted)
                {
                    total += ledgers[i].Tokens;
                }
            }
        }

        using (var stacks = container.ListItemsByType<BritanniaToken>(true))
        {
            for (var i = 0; i < stacks.Count; i++)
            {
                if (!stacks[i].Deleted && stacks[i].Movable)
                {
                    total += stacks[i].Amount;
                }
            }
        }

        return total;
    }

    private static long SumDollarContainer(Container container)
    {
        long total = 0;

        using (var ledgers = container.ListItemsByType<BritanniaDollarLedger>(true))
        {
            for (var i = 0; i < ledgers.Count; i++)
            {
                if (!ledgers[i].Deleted)
                {
                    total += ledgers[i].Dollars;
                }
            }
        }

        using (var stacks = container.ListItemsByType<BritanniaDollar>(true))
        {
            for (var i = 0; i < stacks.Count; i++)
            {
                if (!stacks[i].Deleted && stacks[i].Movable)
                {
                    total += stacks[i].Amount;
                }
            }
        }

        return total;
    }

    private static long ConsumePhysicalItems<T>(Container container, long amount) where T : Item
    {
        if (amount <= 0)
        {
            return 0;
        }

        long consumed = 0;
        using var stacks = container.ListItemsByType<T>(true);
        for (var i = 0; i < stacks.Count && consumed < amount; i++)
        {
            var stack = stacks[i];
            if (stack.Deleted || !stack.Movable)
            {
                continue;
            }

            var needed = amount - consumed;
            if (stack.Amount <= needed)
            {
                consumed += stack.Amount;
                stack.Delete();
            }
            else
            {
                stack.Amount -= (int)needed;
                consumed += needed;
            }
        }

        return consumed;
    }

    private static long ConsumeTokenLedgers(Container container, long amount, TokenLedger skip)
    {
        if (amount <= 0)
        {
            return 0;
        }

        long consumed = 0;
        using var ledgers = container.ListItemsByType<TokenLedger>(true);
        for (var i = 0; i < ledgers.Count && consumed < amount; i++)
        {
            var ledger = ledgers[i];
            if (ledger.Deleted || ledger == skip)
            {
                continue;
            }

            consumed += ledger.ConsumeUpTo(amount - consumed);
        }

        return consumed;
    }

    private static long ConsumeDollarLedgers(Container container, long amount, BritanniaDollarLedger skip)
    {
        if (amount <= 0)
        {
            return 0;
        }

        long consumed = 0;
        using var ledgers = container.ListItemsByType<BritanniaDollarLedger>(true);
        for (var i = 0; i < ledgers.Count && consumed < amount; i++)
        {
            var ledger = ledgers[i];
            if (ledger.Deleted || ledger == skip)
            {
                continue;
            }

            consumed += ledger.ConsumeUpTo(amount - consumed);
        }

        return consumed;
    }
}
