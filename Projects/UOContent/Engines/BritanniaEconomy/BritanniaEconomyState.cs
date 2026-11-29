using System;
using Server.Accounting;
using Server.Mobiles;

namespace Server.Engines.BritanniaEconomy;

public static class BritanniaEconomyState
{
    public const int BaseIndividualStatCap = 125;
    public const int MaxIndividualStatCap = 150;
    public const int MaxBonusIndividualStatCap = MaxIndividualStatCap - BaseIndividualStatCap; // +25 (5 deeds of +5)

    public const int BaseStatTotalCap = 300;
    public const int MaxBonusStatTotalCap = 50; // Raises 300 -> 350

    public const int BasePetSlots = 5;
    public const int MaxPetSlots = 10;

    public const int MaxBonusHouseSlots = 15; // Up to 16 houses per account
    public const int MaxAccountCharacterLimit = 7; // UO client maximum
    public const int MaxBonusBackpackWeight = 500;
    public const int MaxBonusStashTabs = 8;

    public static int GetBonusIndividualStatCap(PlayerMobile player, Stat stat)
    {
        var record = BritanniaEconomyPersistence.FindCharacter(player);
        if (record == null)
        {
            return 0;
        }

        var bonus = stat switch
        {
            Stat.Str => record.BonusStrCap,
            Stat.Dex => record.BonusDexCap,
            Stat.Int => record.BonusIntCap,
            _        => 0
        };

        return Math.Clamp(bonus, 0, MaxBonusIndividualStatCap);
    }

    public static int GetBonusIndividualStatCap(PlayerMobile player, StatType stat) => stat switch
    {
        StatType.Str => GetBonusIndividualStatCap(player, Stat.Str),
        StatType.Dex => GetBonusIndividualStatCap(player, Stat.Dex),
        StatType.Int => GetBonusIndividualStatCap(player, Stat.Int),
        _            => 0
    };

    public static int IndividualStatCeiling => SoloProgression.Enabled ? SoloProgression.MaxStat : MaxIndividualStatCap;

    public static int GetIndividualStatCap(PlayerMobile player, Stat stat, int standardCap = BaseIndividualStatCap)
    {
        var baseCap = SoloProgression.AppliesTo(player) ? SoloProgression.GetStatLimit(player) : standardCap;
        return Math.Min(IndividualStatCeiling, baseCap + GetBonusIndividualStatCap(player, stat));
    }

    public static bool TryAddBonusIndividualStatCap(PlayerMobile player, Stat stat, int delta = 5)
    {
        if (delta <= 0 || player is not { Deleted: false })
        {
            return false;
        }

        var room = IndividualStatCeiling - Server.Misc.SkillCheck.GetStatMax(player, stat);
        if (room <= 0)
        {
            return false;
        }

        var record = BritanniaEconomyPersistence.GetOrCreateCharacter(player);
        if (record == null)
        {
            return false;
        }

        var current = stat switch
        {
            Stat.Str => record.BonusStrCap,
            Stat.Dex => record.BonusDexCap,
            Stat.Int => record.BonusIntCap,
            _        => MaxBonusIndividualStatCap
        };

        if (current >= MaxBonusIndividualStatCap)
        {
            return false;
        }

        var updated = Math.Min(MaxBonusIndividualStatCap, current + Math.Min(delta, room));
        switch (stat)
        {
            case Stat.Str:
                {
                    record.BonusStrCap = updated;
                    break;
                }
            case Stat.Dex:
                {
                    record.BonusDexCap = updated;
                    break;
                }
            case Stat.Int:
                {
                    record.BonusIntCap = updated;
                    break;
                }
            default:
                {
                    return false;
                }
        }

        return true;
    }

    public static bool TryAddBonusIndividualStatCap(PlayerMobile player, StatType stat, int delta = 5) => stat switch
    {
        StatType.Str => TryAddBonusIndividualStatCap(player, Stat.Str, delta),
        StatType.Dex => TryAddBonusIndividualStatCap(player, Stat.Dex, delta),
        StatType.Int => TryAddBonusIndividualStatCap(player, Stat.Int, delta),
        _            => false
    };

    public static int GetBonusStatTotalCap(PlayerMobile player)
    {
        var record = BritanniaEconomyPersistence.FindCharacter(player);
        return record == null ? 0 : Math.Clamp(record.BonusStatTotalCap, 0, MaxBonusStatTotalCap);
    }

    public static bool TryAddBonusStatTotalCap(PlayerMobile player, int delta = 50)
    {
        if (delta <= 0 || player is not { Deleted: false })
        {
            return false;
        }

        var record = BritanniaEconomyPersistence.GetOrCreateCharacter(player);
        if (record == null || record.BonusStatTotalCap >= MaxBonusStatTotalCap)
        {
            return false;
        }

        record.BonusStatTotalCap = Math.Min(MaxBonusStatTotalCap, record.BonusStatTotalCap + delta);

        // Harmonize StatCap cleanly for both classic/UOEX (300 -> 350) and SoloProgression (375 -> 450).
        var targetCap = SoloProgression.AppliesTo(player)
            ? Math.Max(player.StatCap, SoloProgression.MaxStat * 3)
            : Math.Max(player.StatCap, BaseStatTotalCap + record.BonusStatTotalCap);

        if (player.StatCap < targetCap)
        {
            player.StatCap = targetCap;
        }

        return true;
    }

    public static int GetBonusPetSlots(PlayerMobile player)
    {
        var record = BritanniaEconomyPersistence.FindCharacter(player);
        return record == null ? 0 : Math.Clamp(record.BonusPetSlots, 0, MaxPetSlots - BasePetSlots);
    }

    public static bool TryAddBonusPetSlot(PlayerMobile player)
    {
        if (player is not { Deleted: false })
        {
            return false;
        }

        var record = BritanniaEconomyPersistence.GetOrCreateCharacter(player);
        if (record == null)
        {
            return false;
        }

        var effectiveMax = Math.Max(player.FollowersMax, BasePetSlots + record.BonusPetSlots);
        if (effectiveMax >= MaxPetSlots || record.BonusPetSlots >= MaxPetSlots - BasePetSlots)
        {
            return false;
        }

        record.BonusPetSlots++;
        ApplyCharacterBonuses(player);
        return true;
    }

    public static void ApplyCharacterBonuses(PlayerMobile player)
    {
        if (player is not { Deleted: false })
        {
            return;
        }

        var record = BritanniaEconomyPersistence.FindCharacter(player);
        if (record == null)
        {
            return;
        }

        if (record.BonusPetSlots > 0)
        {
            var desiredFollowers = Math.Min(MaxPetSlots, BasePetSlots + record.BonusPetSlots);
            if (player.FollowersMax < desiredFollowers)
            {
                player.FollowersMax = desiredFollowers;
            }
        }

        if (record.BonusStatTotalCap > 0)
        {
            var desiredStatCap = SoloProgression.AppliesTo(player)
                ? SoloProgression.MaxStat * 3
                : BaseStatTotalCap + record.BonusStatTotalCap;

            if (player.StatCap < desiredStatCap)
            {
                player.StatCap = desiredStatCap;
            }
        }
    }

    public static int GetBonusHouseSlots(IAccount account)
    {
        var record = BritanniaEconomyPersistence.FindAccount(account?.Username);
        return record == null ? 0 : Math.Clamp(record.BonusHouseSlots, 0, MaxBonusHouseSlots);
    }

    public static bool TryAddBonusHouseSlot(IAccount account)
    {
        var record = BritanniaEconomyPersistence.GetOrCreateAccount(account?.Username);
        if (record == null || record.BonusHouseSlots >= MaxBonusHouseSlots)
        {
            return false;
        }

        record.BonusHouseSlots++;
        return true;
    }

    public static int GetBonusCharacterSlots(IAccount account)
    {
        var record = BritanniaEconomyPersistence.FindAccount(account?.Username);
        return record == null ? 0 : Math.Max(0, record.BonusCharacterSlots);
    }

    public static bool TryAddBonusCharacterSlot(IAccount account)
    {
        if (account == null)
        {
            return false;
        }

        var baseLimit = Core.SA ? 7 : Core.AOS ? 6 : 5;
        var record = BritanniaEconomyPersistence.GetOrCreateAccount(account.Username);
        if (record == null)
        {
            return false;
        }

        var currentLimit = Math.Min(MaxAccountCharacterLimit, baseLimit + record.BonusCharacterSlots);
        if (currentLimit >= MaxAccountCharacterLimit)
        {
            return false;
        }

        record.BonusCharacterSlots++;
        return true;
    }

    public static int GetBonusBackpackWeight(PlayerMobile player)
    {
        var record = BritanniaEconomyPersistence.FindCharacter(player);
        return record == null ? 0 : Math.Clamp(record.BonusBackpackWeight, 0, MaxBonusBackpackWeight);
    }

    public static bool TryAddBonusBackpackWeight(PlayerMobile player, int delta = 25)
    {
        if (delta <= 0 || player is not { Deleted: false })
        {
            return false;
        }

        var record = BritanniaEconomyPersistence.GetOrCreateCharacter(player);
        if (record == null || record.BonusBackpackWeight >= MaxBonusBackpackWeight)
        {
            return false;
        }

        record.BonusBackpackWeight = Math.Min(MaxBonusBackpackWeight, record.BonusBackpackWeight + delta);
        player.Backpack?.InvalidateProperties();
        return true;
    }

    public static int GetBonusStashTabs(IAccount account)
    {
        var record = BritanniaEconomyPersistence.FindAccount(account?.Username);
        return record == null ? 0 : Math.Clamp(record.BonusStashTabs, 0, MaxBonusStashTabs);
    }

    public static bool TryAddBonusStashTab(IAccount account)
    {
        var record = BritanniaEconomyPersistence.GetOrCreateAccount(account?.Username);
        if (record == null || record.BonusStashTabs >= MaxBonusStashTabs)
        {
            return false;
        }

        record.BonusStashTabs++;
        return true;
    }

    public static long GetLifetimeBdEarned(IAccount account) =>
        BritanniaEconomyPersistence.FindAccount(account?.Username)?.LifetimeBdEarned ?? 0;

    public static long GetLifetimeBdSpent(IAccount account) =>
        BritanniaEconomyPersistence.FindAccount(account?.Username)?.LifetimeBdSpent ?? 0;

    public static AccountEconomyRecord GetAccountRecord(IAccount account) =>
        BritanniaEconomyPersistence.FindAccount(account?.Username);

    public static CharacterEconomyRecord GetCharacterRecord(PlayerMobile player) =>
        BritanniaEconomyPersistence.FindCharacter(player);
}
