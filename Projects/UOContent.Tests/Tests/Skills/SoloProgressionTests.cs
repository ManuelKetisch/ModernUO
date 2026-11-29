using System;
using System.Buffers.Binary;
using Server.Engines.BritanniaEconomy;
using Server.Items;
using Server.Misc;
using Server.Mobiles;
using Server.Network;
using Xunit;

namespace Server.Tests;

[Collection("Sequential UOContent Tests")]
public class SoloProgressionTests : IDisposable
{
    private readonly MobileTestHarness _world = new();
    private readonly bool _previous = ServerConfiguration.GetSetting("progression.soloEnabled", false);

    public SoloProgressionTests()
    {
        ServerConfiguration.SetSetting("progression.soloEnabled", true);
        SoloProgression.Configure();
        SkillCheck.Configure();
    }

    [Fact]
    public void EverySkillCanReachItsOwnCapWithoutLosingAnotherSkill()
    {
        var player = _world.NewPlayer();
        player.Player = true;
        SoloProgression.Apply(player);
        Assert.Equal(69600, player.SkillsCap);

        for (var index = 0; index < player.Skills.Length; index++)
        {
            var skill = player.Skills[index];
            Assert.Equal(100.0, skill.Cap);
            skill.BaseFixedPoint = 999;
            SkillCheck.Gain(player, skill);
            Assert.Equal(1000, skill.BaseFixedPoint);
            SkillCheck.Gain(player, skill);
            Assert.Equal(1000, skill.BaseFixedPoint);
        }

        Assert.Equal(58000, player.SkillsTotal);
    }

    [Fact]
    public void AllStatsCanReach250AndTheTopScrollUnlocks275Each()
    {
        var player = _world.NewPlayer();
        player.Player = true;
        player.MoveToWorld(new Point3D(100, 100, 0), Map.Felucca);
        SoloProgression.Apply(player);
        Assert.Equal(750, player.StatCap);

        player.RawStr = player.RawDex = player.RawInt = 249;
        foreach (var stat in new[] { Stat.Str, Stat.Dex, Stat.Int })
        {
            SkillCheck.IncreaseStat(player, stat, true);
            Assert.False(SkillCheck.CanRaise(player, stat));
        }
        Assert.Equal(750, player.RawStatTotal);

        var pack = _world.TrackItem(new Backpack());
        player.AddItem(pack);
        var scroll = _world.TrackItem(new StatCapScroll(250));
        pack.DropItem(scroll);
        Assert.True(scroll.CanUse(player));
        scroll.Use(player);
        Assert.True(scroll.Deleted);
        Assert.Equal(825, player.StatCap);
        Assert.Equal(750, player.RawStatTotal);
        Assert.Equal(25, BritanniaEconomyPersistence.FindCharacter(player).SoloStatScrollBonus);

        player.RawStr = player.RawDex = player.RawInt = 274;
        foreach (var stat in new[] { Stat.Str, Stat.Dex, Stat.Int })
        {
            Assert.True(SkillCheck.CanRaise(player, stat));
            SkillCheck.IncreaseStat(player, stat, true);
            Assert.False(SkillCheck.CanRaise(player, stat));
        }
        Assert.Equal(825, player.RawStatTotal);

        var weaker = _world.TrackItem(new StatCapScroll(245));
        pack.DropItem(weaker);
        weaker.Use(player);
        Assert.False(weaker.Deleted);
        Assert.Equal(825, player.StatCap);
    }

    [Theory]
    [InlineData(250)]
    [InlineData(275)]
    public void EffectiveStatsAndTheStatusPacketFollowSoloTrainingCeilings(int limit)
    {
        var expansion = Core.Expansion;
        try
        {
            Core.Expansion = Expansion.EJ;
            var player = _world.NewPlayer();
            BritanniaEconomyPersistence.GetOrCreateCharacter(player).SoloStatScrollBonus = limit - 250;
            SoloProgression.Apply(player);
            player.RawStr = player.RawDex = player.RawInt = 175;
            foreach (var stat in new[] { Stat.Str, Stat.Dex, Stat.Int })
            {
                SkillCheck.IncreaseStat(player, stat, false);
            }

            Assert.Equal((176, 176, 176), (player.RawStr, player.RawDex, player.RawInt));
            Assert.Equal((176, 176, 176), (player.Str, player.Dex, player.Int));
            Span<byte> status = stackalloc byte[OutgoingMobilePackets.MobileStatusLength];
            status.Clear();
            OutgoingMobilePackets.CreateMobileStatus(status, player, 1, false);
            Assert.Equal(176, BinaryPrimitives.ReadInt16BigEndian(status[44..]));
            Assert.Equal(176, BinaryPrimitives.ReadInt16BigEndian(status[46..]));
            Assert.Equal(176, BinaryPrimitives.ReadInt16BigEndian(status[48..]));

            player.RawStr = player.RawDex = player.RawInt = limit;
            Assert.Equal((limit, limit, limit), (player.Str, player.Dex, player.Int));
            player.AddStatMod(new StatMod(StatType.Str, "Test Str", 75, TimeSpan.Zero));
            player.AddStatMod(new StatMod(StatType.Dex, "Test Dex", 75, TimeSpan.Zero));
            player.AddStatMod(new StatMod(StatType.Int, "Test Int", 75, TimeSpan.Zero));
            Assert.Equal((limit + 50, limit + 50, limit + 50), (player.Str, player.Dex, player.Int));

            ServerConfiguration.SetSetting("progression.soloEnabled", false);
            SoloProgression.Configure();
            Assert.Equal((175, 175, 175), (player.Str, player.Dex, player.Int));
        }
        finally
        {
            Core.Expansion = expansion;
        }
    }

    [Fact]
    public void EquippedBackpackAcceptsWeightUpToTheSoloCarryCapacity()
    {
        var expansion = Core.Expansion;
        try
        {
            Core.Expansion = Expansion.EJ;
            var player = _world.NewPlayer();
            player.Race = Race.Human;
            var pack = _world.TrackItem(new Backpack());
            player.AddItem(pack);
            Assert.Equal(550, pack.MaxWeight);

            player.RawStr = 225;
            player.AddStatMod(new StatMod(StatType.Str, "Test equipment", 5, TimeSpan.Zero));
            Assert.Equal(905, player.MaxWeight);
            var load = _world.TrackItem(new Item(0x1F14)
            {
                Weight = player.MaxWeight - Mobile.BodyWeight - player.TotalWeight
            });

            Assert.True(pack.TryDropItem(player, load, false));
            Assert.Equal(905, Mobile.BodyWeight + player.TotalWeight);
            Assert.Equal(905, pack.MaxWeight);
            Assert.True(BritanniaEconomyState.TryAddBonusBackpackWeight(player));
            Assert.Equal(930, player.MaxWeight);
            Assert.Equal(930, pack.MaxWeight);
            Assert.Equal(1600, _world.TrackItem(new StrongBackpack()).MaxWeight);

            ServerConfiguration.SetSetting("progression.soloEnabled", false);
            SoloProgression.Configure();
            Assert.Equal(575, pack.MaxWeight);
        }
        finally
        {
            Core.Expansion = expansion;
        }
    }

    [Theory]
    [InlineData(SkillName.Mining)]
    [InlineData(SkillName.Lumberjacking)]
    public void CompletedCappedHarvestCanRaiseAStatOnceAndRespectsLocks(SkillName skillName)
    {
        using var random = new PredictableRandom(0);
        var player = _world.NewPlayer();
        player.MoveToWorld(new Point3D(100, 100, 0), Map.Felucca);
        player.InitStats(45, 45, 45);
        player.StrLock = StatLockType.Locked;
        player.DexLock = StatLockType.Up;
        player.IntLock = StatLockType.Locked;
        var skill = player.Skills[skillName];
        skill.Base = 100;

        Assert.True(SkillCheck.CheckSkillForAction(player, skillName, 0, 100, out var pending));
        Assert.Equal(45, player.RawDex);
        Assert.Same(skill, pending);

        SkillCheck.GainCompletedActionStat(player, pending);
        Assert.Equal(46, player.RawDex);
        Assert.Equal(100.0, skill.Base);

        SkillCheck.GainCompletedActionStat(player, pending);
        Assert.Equal(46, player.RawDex);

        player.LastDexGain = DateTime.MinValue;
        skill.SetLockNoRelay(SkillLock.Locked);
        SkillCheck.GainCompletedActionStat(player, pending);
        Assert.Equal(46, player.RawDex);
    }

    [Fact]
    public void GatheringRaisesStrengthPast150UntilTheSoloCap()
    {
        using var random = new PredictableRandom(0);
        var player = _world.NewPlayer();
        player.MoveToWorld(new Point3D(100, 100, 0), Map.Felucca);
        SoloProgression.Apply(player);
        player.RawStr = 150;
        player.StrLock = StatLockType.Up;
        player.DexLock = StatLockType.Locked;
        var mining = player.Skills.Mining;
        mining.Base = 100;

        Assert.True(SkillCheck.CheckSkillForAction(player, SkillName.Mining, 0, 100, out var pending));
        SkillCheck.GainCompletedActionStat(player, pending);
        Assert.Equal(151, player.RawStr);
        Assert.Equal(100.0, mining.Base);

        player.LastStrGain = DateTime.MinValue;
        player.RawStr = 250;
        SkillCheck.GainCompletedActionStat(player, pending);
        Assert.Equal(250, player.RawStr);
    }

    [Fact]
    public void FailedActionDoesNotGainStatsEvenWhenTheStatRollWouldPass()
    {
        var saved = ServerConfiguration.GetSetting("stats.gainChanceMultiplier", 1.0);
        try
        {
            ServerConfiguration.SetSetting("stats.gainChanceMultiplier", 20.0);
            SkillCheck.Configure();
            var player = _world.NewPlayer();
            player.MoveToWorld(new Point3D(100, 100, 0), Map.Felucca);
            player.InitStats(45, 45, 45);
            player.StrLock = StatLockType.Up;
            player.DexLock = player.IntLock = StatLockType.Locked;
            player.Skills.Mining.Base = 100;

            using var random = new PredictableRandom(10);
            Assert.False(SkillCheck.Mobile_SkillCheckDirectLocation(player, SkillName.Mining, 0.25));
            Assert.Equal(45, player.RawStr);
            Assert.True(SkillCheck.Mobile_SkillCheckDirectLocation(player, SkillName.Mining, 0.75));
            Assert.Equal(46, player.RawStr);
        }
        finally
        {
            ServerConfiguration.SetSetting("stats.gainChanceMultiplier", saved);
            SkillCheck.Configure();
        }
    }

    [Theory]
    [InlineData(225, false, 0)]
    [InlineData(245, false, 20)]
    [InlineData(250, true, 20)]
    [InlineData(255, true, 25)]
    [InlineData(375, false, 0)]
    [InlineData(390, false, 5)]
    [InlineData(450, false, 25)]
    [InlineData(675, false, 0)]
    [InlineData(735, true, 20)]
    [InlineData(750, false, 0)]
    [InlineData(825, false, 0)]
    public void OnlyRecognizedLegacyScrollTiersAreMigrated(int original, bool veteran, int bonus)
    {
        var player = _world.NewPlayer();
        player.RawStr = 230;
        player.StatCap = original;
        player.HasStatReward = veteran;
        SoloProgression.Apply(player);
        var expected = 3 * (250 + bonus);
        Assert.Equal(expected, player.StatCap);
        Assert.Equal(bonus, BritanniaEconomyPersistence.FindCharacter(player).SoloStatScrollBonus);
        Assert.Equal(230, player.RawStr);

        player.StatCap = 450;
        SoloProgression.Apply(player);
        Assert.Equal(expected, player.StatCap);
    }

    [Fact]
    public void EveryConfiguredSkillHasAnEligibleScrollAndOnlyThatSkillUnlocks()
    {
        var player = _world.NewPlayer();
        player.MoveToWorld(new Point3D(100, 100, 0), Map.Felucca);
        var pack = _world.TrackItem(new Backpack());
        player.AddItem(pack);

        Assert.Equal(player.Skills.Length, PowerScroll.Skills.Length);
        for (var index = 0; index < player.Skills.Length; index++)
        {
            Assert.Contains(player.Skills[index].SkillName, PowerScroll.Skills);
        }

        var scroll = _world.TrackItem(new PowerScroll(SkillName.Imbuing, 120));
        pack.DropItem(scroll);
        scroll.Use(player);
        Assert.True(scroll.Deleted);
        Assert.Equal(120.0, player.Skills[SkillName.Imbuing].Cap);
        Assert.Equal(100.0, player.Skills[SkillName.Alchemy].Cap);
        Assert.Equal(0.0, player.Skills[SkillName.Imbuing].Base);
    }

    [Fact]
    public void All58SkillsCanTrainTo120AfterTheirScroll()
    {
        var player = _world.Track(new PlayerMobile());
        player.Player = true;
        player.MoveToWorld(new Point3D(100, 100, 0), Map.Felucca);
        Assert.Equal(69600, player.SkillsCap);
        Assert.Equal(750, player.StatCap);
        var pack = _world.TrackItem(new Backpack());
        player.AddItem(pack);

        for (var index = 0; index < player.Skills.Length; index++)
        {
            var skill = player.Skills[index];
            var scroll = _world.TrackItem(new PowerScroll(skill.SkillName, 120));
            pack.DropItem(scroll);
            scroll.Use(player);
            Assert.True(scroll.Deleted);

            skill.BaseFixedPoint = 1199;
            SkillCheck.Gain(player, skill);
            SkillCheck.Gain(player, skill);
            Assert.Equal(1200, skill.BaseFixedPoint);
        }

        Assert.Equal(69600, player.SkillsTotal);
    }

    [Fact]
    public void ADownLockDoesNotMakeAnotherSkillOrStatAtrophy()
    {
        var player = _world.NewPlayer();
        player.Player = true;
        SoloProgression.Apply(player);

        player.Skills.Alchemy.BaseFixedPoint = 1000;
        player.Skills.Alchemy.SetLockNoRelay(SkillLock.Down);
        player.Skills.Mining.BaseFixedPoint = 999;
        player.SkillsCap = player.SkillsTotal;
        SkillCheck.Gain(player, player.Skills.Mining);
        Assert.Equal(1000, player.Skills.Alchemy.BaseFixedPoint);
        Assert.Equal(1000, player.Skills.Mining.BaseFixedPoint);

        player.RawStr = 124;
        player.RawDex = 80;
        player.DexLock = StatLockType.Down;
        SkillCheck.IncreaseStat(player, Stat.Str, true);
        Assert.Equal(125, player.RawStr);
        Assert.Equal(80, player.RawDex);
    }

    [Fact]
    public void DisabledModeKeepsStockCapsAndScrollPool()
    {
        ServerConfiguration.SetSetting("progression.soloEnabled", false);
        SoloProgression.Configure();
        var player = _world.Track(new PlayerMobile());
        SoloProgression.Apply(player);

        Assert.Equal(225, player.StatCap);
        Assert.Equal(7000, player.SkillsCap);
        Assert.DoesNotContain(SkillName.Imbuing, PowerScroll.Skills);
    }

    public void Dispose()
    {
        _world.Dispose();
        ServerConfiguration.SetSetting("progression.soloEnabled", _previous);
        SoloProgression.Configure();
    }
}
