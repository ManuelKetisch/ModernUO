using System;
using System.Runtime.CompilerServices;
using Server.Engines.BritanniaEconomy;
using Server.Factions;
using Server.Mobiles;

namespace Server.Misc;

public static class SkillCheck
{
    private static int _statMax;
    private static double _statGainChanceMultiplier;
    private static bool _usePub45StatGain;
    private static double _primaryStatGainChance;
    private static TimeSpan _statGainDelay;
    private static TimeSpan _petStatGainDelay;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool RollStatIncreaseChance(double statGain) =>
        statGain / 33.3 * _statGainChanceMultiplier > Utility.RandomDouble();

    public static void Configure()
    {
        _statMax = ServerConfiguration.GetOrUpdateSetting("stats.statMax", Core.LBR ? 125 : 100);
        _statGainChanceMultiplier = ServerConfiguration.GetOrUpdateSetting("stats.gainChanceMultiplier", 1.0);
        _primaryStatGainChance = ServerConfiguration.GetSetting("stats.primaryStatGainChance", 0.75);
        _statGainDelay = ServerConfiguration.GetSetting("stats.gainDelay", TimeSpan.FromMinutes(Core.ML ? 0.05 : 10));
        _petStatGainDelay = ServerConfiguration.GetSetting("stats.petGainDelay", TimeSpan.FromMinutes(5.0));

        // Publish 45 - Preparation for UOKR
        _usePub45StatGain = ServerConfiguration.GetSetting("stats.usePub45StatGain", Core.ML);
    }

    public static void Initialize()
    {
        Mobile.SkillCheckLocationHandler = Mobile_SkillCheckLocation;
        Mobile.SkillCheckDirectLocationHandler = Mobile_SkillCheckDirectLocation;

        Mobile.SkillCheckTargetHandler = Mobile_SkillCheckTarget;
        Mobile.SkillCheckDirectTargetHandler = Mobile_SkillCheckDirectTarget;
    }

    public static bool Mobile_SkillCheckLocation(Mobile from, SkillName skillName, double minSkill, double maxSkill)
        => CheckLocation(from, skillName, minSkill, maxSkill, false, out _);

    // Crafting has a separate success roll. The caller awards the pending stat only after delivering the result.
    internal static bool CheckSkillForAction(
        Mobile from, SkillName skillName, double minSkill, double maxSkill, out Skill statSkill
    ) => CheckLocation(from, skillName, minSkill, maxSkill, true, out statSkill);

    private static bool CheckLocation(
        Mobile from, SkillName skillName, double minSkill, double maxSkill, bool deferStats, out Skill statSkill
    )
    {
        statSkill = null;
        var skill = from.Skills[skillName];

        if (skill == null)
        {
            return false;
        }

        var value = skill.Value;
        if (value < minSkill)
        {
            SkillEvents.InvokeSkillUsed(from, skill, false);
            return false;
        }

        var chance = value >= maxSkill || minSkill >= maxSkill ? 1.0 : (value - minSkill) / (maxSkill - minSkill);
        var success = ResolveSkillCheck(from, skill, GetSkillLocation(from), chance, out var eligibleForStats);
        if (eligibleForStats)
        {
            if (deferStats)
            {
                statSkill = skill;
            }
            else if (success)
            {
                GainCompletedActionStat(from, skill);
            }
        }

        SkillEvents.InvokeSkillUsed(from, skill, success);
        return success;
    }

    private static Point2D GetSkillLocation(Mobile from)
    {
        var size = AntiMacroSystem.Settings?.LocationSize ?? 5;
        return new Point2D(from.Location.X / size, from.Location.Y / size);
    }

    public static bool Mobile_SkillCheckDirectLocation(Mobile from, SkillName skillName, double chance)
    {
        var skill = from.Skills[skillName];

        if (skill == null)
        {
            return false;
        }

        var success = CheckSkill(from, skill, GetSkillLocation(from), chance);
        SkillEvents.InvokeSkillUsed(from, skill, success);
        return success;
    }

    public static bool CheckSkill(Mobile from, Skill skill, object amObj, double chance)
    {
        var success = ResolveSkillCheck(from, skill, amObj, chance, out var eligibleForStats);
        if (success && eligibleForStats)
        {
            GainCompletedActionStat(from, skill);
        }

        return success;
    }

    private static bool ResolveSkillCheck(Mobile from, Skill skill, object amObj, double chance, out bool eligibleForStats)
    {
        eligibleForStats = false;
        var guaranteed = chance >= 1.0;
        var solo = SoloProgression.AppliesTo(from);
        if (chance < 0)
        {
            return false;
        }

        if (guaranteed && !solo)
        {
            return true;
        }

        if (from.Skills.Cap == 0)
        {
            return guaranteed;
        }

        var success = guaranteed || chance >= Utility.RandomDouble();

        var region = from.Region;
        if (from.Alive && region.AllowGain(from, skill, amObj))
        {
            var beginner = skill.Base < 10.0;
            // Beginner skill gains keep their bypass. Completed-action stat gains still honor anti-macro rules.
            var checkAllowance = solo || !beginner;
            var allowed = checkAllowance && AllowGain(from, skill, amObj);
            eligibleForStats = solo && allowed;

            if (!guaranteed && beginner)
            {
                Gain(from, skill, !solo);
            }
            else if (!guaranteed && allowed)
            {
                var gc = solo
                    ? 1.0
                    : (double)(from.Skills.Cap - from.Skills.Total) / from.Skills.Cap;
                gc += (skill.Cap - skill.Base) / skill.Cap;
                gc /= 2;

                gc += (1.0 - chance) * (success ? 0.5 : Core.AOS ? 0.0 : 0.2);
                gc /= 2;

                gc *= skill.Info.GainFactor;

                if (gc < 0.01)
                {
                    gc = 0.01;
                }

                if (from is BaseCreature { Controlled: true })
                {
                    gc *= 2;
                }

                if (gc >= Utility.RandomDouble())
                {
                    Gain(from, skill, !solo);
                }
            }

            // Gain one stat per 10 minutes, regardless of whether you gain in the skill
            if (!solo && !_usePub45StatGain && success)
            {
                LegacyGain(from, skill.Info);
            }
        }

        return success;
    }

    public static bool Mobile_SkillCheckTarget(
        Mobile from, SkillName skillName, object target, double minSkill,
        double maxSkill
    )
    {
        var skill = from.Skills[skillName];

        if (skill == null)
        {
            return false;
        }

        var success = CheckTarget(from, skill, target, minSkill, maxSkill);
        SkillEvents.InvokeSkillUsed(from, skill, success);
        return success;
    }

    private static bool CheckTarget(Mobile from, Skill skill, object target, double minSkill, double maxSkill)
    {
        var value = skill.Value;

        if (value < minSkill)
        {
            return false; // Too difficult
        }

        var chance = value >= maxSkill || minSkill >= maxSkill ? 1.0 : (value - minSkill) / (maxSkill - minSkill);
        return CheckSkill(from, skill, target, chance);
    }

    public static bool Mobile_SkillCheckDirectTarget(Mobile from, SkillName skillName, object target, double chance)
    {
        var skill = from.Skills[skillName];

        if (skill == null)
        {
            return false;
        }

        var success = CheckSkill(from, skill, target, chance);
        SkillEvents.InvokeSkillUsed(from, skill, success);
        return success;
    }

    private static bool AllowGain(Mobile from, Skill skill, object obj)
    {
        if (Core.AOS && Faction.InSkillLoss(from)) // Changed some time between the introduction of AoS and SE.
        {
            return false;
        }

        return from is not PlayerMobile mobile || AntiMacroSystem.Settings is not { Enabled: true } ||
               AntiMacroSystem.AntiMacroCheck(mobile, skill, obj);
    }

    public static void Gain(Mobile from, Skill skill) => Gain(from, skill, true);

    private static void Gain(Mobile from, Skill skill, bool includeStats)
    {
        if (from is BaseCreature { IsDeadPet: true })
        {
            return;
        }

        if (skill.SkillName == SkillName.Focus && from is BaseCreature)
        {
            return;
        }

        var solo = SoloProgression.AppliesTo(from);
        var cap = solo ? Math.Min(skill.CapFixedPoint, SoloProgression.MaxSkill * 10) : skill.CapFixedPoint;

        if (skill.BaseFixedPoint < cap && skill.Lock == SkillLock.Up)
        {
            var toGain = 1;

            if (skill.Base <= 10.0)
            {
                toGain = Utility.Random(4) + 1;
            }

            var skills = from.Skills;

            if (!solo && from.Player && skills.Total / (double)skills.Cap >= Utility.RandomDouble())
            {
                for (var i = 0; i < skills.Length; ++i)
                {
                    var toLower = skills[i];

                    if (toLower != skill && toLower.Lock == SkillLock.Down && toLower.BaseFixedPoint >= toGain)
                    {
                        toLower.BaseFixedPoint = Math.Max(toLower.BaseFixedPoint - toGain, 0);
                        break;
                    }
                }
            }

            if (from is PlayerMobile pm && skill.SkillName == pm.AcceleratedSkill && pm.AcceleratedStart > Core.Now)
            {
                toGain *= Utility.RandomMinMax(2, 5);
            }

            if (solo || !from.Player || skills.Total < skills.Cap)
            {
                skill.BaseFixedPoint = Math.Min(skill.BaseFixedPoint + toGain, cap);
            }
        }

        if (includeStats && _usePub45StatGain && skill.Lock == SkillLock.Up)
        {
            var info = skill.Info;

            var primaryStat = info.PrimaryStat;
            var secondaryStat = info.SecondaryStat;

            var primaryStatLock = primaryStat.ToLock(from);
            var secondaryStatLock = secondaryStat.ToLock(from);

            if (primaryStatLock != StatLockType.Up && secondaryStatLock != StatLockType.Up)
            {
                return;
            }

            // Flat 1 in 20 chance to gain anything
            if (0.05 * _statGainChanceMultiplier > Utility.RandomDouble())
            {
                // 75% for primary, 25% for secondary - Unless primary is not set to gain.
                var statToGain = primaryStatLock is StatLockType.Up && _primaryStatGainChance > Utility.RandomDouble()
                    ? primaryStat
                    : secondaryStat;

                GainStat(from, statToGain);
            }
        }
    }

    internal static void GainCompletedActionStat(Mobile from, Skill skill)
    {
        if (skill == null || !from.Alive || skill.Lock != SkillLock.Up)
        {
            return;
        }

        var info = skill.Info;
        var primary = CanRaise(from, info.PrimaryStat);
        var secondary = CanRaise(from, info.SecondaryStat);
        if (!(primary || secondary) || 0.05 * _statGainChanceMultiplier <= Utility.RandomDouble())
        {
            return;
        }

        var stat = primary && (!secondary || _primaryStatGainChance > Utility.RandomDouble())
            ? info.PrimaryStat
            : info.SecondaryStat;
        GainStat(from, stat);
    }

    public static void LegacyGain(Mobile from, SkillInfo info)
    {
        if (info.StrGain > 0 && from.StrLock == StatLockType.Up && RollStatIncreaseChance(info.StrGain))
        {
            GainStat(from, Stat.Str);
        }

        if (info.DexGain > 0 && from.DexLock == StatLockType.Up && RollStatIncreaseChance(info.DexGain))
        {
            GainStat(from, Stat.Dex);
        }

        if (info.IntGain > 0 && from.IntLock == StatLockType.Up && RollStatIncreaseChance(info.IntGain))
        {
            GainStat(from, Stat.Int);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StatLockType ToLock(this Stat stat, Mobile from) =>
        stat switch
        {
            Stat.Str => from.StrLock,
            Stat.Dex => from.DexLock,
            Stat.Int => from.IntLock,
            _ => StatLockType.Up
        };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool CanLower(Mobile from, Stat stat)
    {
        return stat switch
        {
            Stat.Str => from.StrLock == StatLockType.Down && from.RawStr > 10,
            Stat.Dex => from.DexLock == StatLockType.Down && from.RawDex > 10,
            Stat.Int => from.IntLock == StatLockType.Down && from.RawInt > 10,
            _        => false
        };
    }

    public static int GetStatMax(Mobile from, Stat stat)
    {
        if (from is PlayerMobile player)
        {
            var baseMax = SoloProgression.Enabled ? SoloProgression.GetStatLimit(player) : _statMax;
            var bonus = BritanniaEconomyState.GetBonusIndividualStatCap(player, stat);
            return Math.Min(BritanniaEconomyState.MaxIndividualStatCap, baseMax + bonus);
        }

        return _statMax;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool CanRaise(Mobile from, Stat stat)
    {
        if (!SoloProgression.AppliesTo(from) && !(from is BaseCreature creature && creature.Controlled))
        {
            if (from.RawStatTotal >= from.StatCap)
            {
                return false;
            }
        }

        var statMax = GetStatMax(from, stat);
        return stat switch
        {
            Stat.Str => from.StrLock == StatLockType.Up && from.RawStr < statMax,
            Stat.Dex => from.DexLock == StatLockType.Up && from.RawDex < statMax,
            Stat.Int => from.IntLock == StatLockType.Up && from.RawInt < statMax,
            _        => false
        };
    }

    public static void IncreaseStat(Mobile from, Stat stat, bool atrophy)
    {
        atrophy = !SoloProgression.AppliesTo(from) && (atrophy || from.RawStatTotal >= from.StatCap);
        var statMax = GetStatMax(from, stat);

        switch (stat)
        {
            case Stat.Str:
                {
                    if (atrophy)
                    {
                        if (CanLower(from, Stat.Dex) && (from.RawDex < from.RawInt || !CanLower(from, Stat.Int)))
                        {
                            from.RawDex -= 1;
                        }
                        else if (CanLower(from, Stat.Int))
                        {
                            from.RawInt -= 1;
                        }
                    }

                    if (CanRaise(from, Stat.Str))
                    {
                        from.RawStr = Math.Min(from.RawStr + 1, statMax);
                    }

                    break;
                }
            case Stat.Dex:
                {
                    if (atrophy)
                    {
                        if (CanLower(from, Stat.Str) && (from.RawStr < from.RawInt || !CanLower(from, Stat.Int)))
                        {
                            from.RawStr -= 1;
                        }
                        else if (CanLower(from, Stat.Int))
                        {
                            from.RawInt -= 1;
                        }
                    }

                    if (CanRaise(from, Stat.Dex))
                    {
                        from.RawDex = Math.Min(from.RawDex + 1, statMax);
                    }

                    break;
                }
            case Stat.Int:
                {
                    if (atrophy)
                    {
                        if (CanLower(from, Stat.Str) && (from.RawStr < from.RawDex || !CanLower(from, Stat.Dex)))
                        {
                            from.RawStr -= 1;
                        }
                        else if (CanLower(from, Stat.Dex))
                        {
                            from.RawDex -= 1;
                        }
                    }

                    if (CanRaise(from, Stat.Int))
                    {
                        from.RawInt = Math.Min(from.RawInt + 1, statMax);
                    }

                    break;
                }
        }
    }

    public static void GainStat(Mobile from, Stat stat)
    {
        switch (stat)
        {
            case Stat.Str:
                {
                    if (from is BaseCreature creature && creature.Controlled)
                    {
                        if (creature.LastStrGain + _petStatGainDelay >= Core.Now)
                        {
                            return;
                        }
                    }
                    else if (from.LastStrGain + _statGainDelay >= Core.Now)
                    {
                        return;
                    }

                    from.LastStrGain = Core.Now;
                    break;
                }
            case Stat.Dex:
                {
                    if (from is BaseCreature creature && creature.Controlled)
                    {
                        if (creature.LastDexGain + _petStatGainDelay >= Core.Now)
                        {
                            return;
                        }
                    }
                    else if (from.LastDexGain + _statGainDelay >= Core.Now)
                    {
                        return;
                    }

                    from.LastDexGain = Core.Now;
                    break;
                }
            case Stat.Int:
                {
                    if (from is BaseCreature creature && creature.Controlled)
                    {
                        if (creature.LastIntGain + _petStatGainDelay >= Core.Now)
                        {
                            return;
                        }
                    }
                    else if (from.LastIntGain + _statGainDelay >= Core.Now)
                    {
                        return;
                    }

                    from.LastIntGain = Core.Now;
                    break;
                }
        }

        var atrophy = !SoloProgression.AppliesTo(from) &&
                      from.RawStatTotal / (double)from.StatCap >= Utility.RandomDouble();

        IncreaseStat(from, stat, atrophy);
    }
}
