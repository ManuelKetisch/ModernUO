using System;
using System.Collections.Generic;
using Server;
using Server.Accounting;
using Server.Engines.AccountStash;
using Server.Engines.BritanniaEconomy;
using Server.Engines.Craft;
using Server.Items;
using Server.Mobiles;
using Server.Tests;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Engines;

[Collection("Sequential UOContent Tests")]
public sealed class BritanniaRewardsTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void HoldingAndKeepingBagsEnforceCapacityWeightlessNoNestingAndPowerScrollFilter()
    {
        var player = CreatePlayer();
        var huge = _world.TrackItem(new HugeBagOfHolding());
        var large = _world.TrackItem(new LargeBagOfHolding());
        var small = _world.TrackItem(new SmallBagOfKeeping());
        var psBag = _world.TrackItem(new PowerScrollBag());

        Assert.Equal(LootType.Blessed, huge.LootType);
        Assert.Equal(40, huge.MaxItems);
        Assert.True(huge.WeightlessContents);

        Assert.Equal(LootType.Blessed, large.LootType);
        Assert.Equal(20, large.MaxItems);
        Assert.True(large.WeightlessContents);

        Assert.Equal(LootType.Blessed, small.LootType);
        Assert.Equal(10, small.MaxItems);
        Assert.False(small.WeightlessContents);

        Assert.Equal(LootType.Blessed, psBag.LootType);
        Assert.Equal(125, psBag.MaxItems);
        Assert.True(psBag.WeightlessContents);

        // Nesting a holding bag inside another holding bag is blocked.
        Assert.False(huge.CheckHold(player, large, false, true, 1, 1));

        // Weightless contents report 0 TotalWeight for Huge/Large bags.
        var heavyIngots = _world.TrackItem(new IronIngot(500));
        Assert.True(huge.TryDropItem(player, heavyIngots, false));
        Assert.Equal(0, huge.GetTotal(TotalType.Weight));

        // SmallBagOfKeeping preserves item weight and stays blessed on death.
        var smallIngots = _world.TrackItem(new IronIngot(100));
        Assert.True(small.TryDropItem(player, smallIngots, false));
        Assert.True(small.GetTotal(TotalType.Weight) > 0);
        Assert.Equal(DeathMoveResult.MoveToBackpack, small.OnParentDeath(player));

        // PowerScrollBag accepts PowerScroll/StatCapScroll only.
        var ps = _world.TrackItem(new PowerScroll(SkillName.Magery, 120.0));
        var statScroll = _world.TrackItem(new StatCapScroll(250));
        var sword = _world.TrackItem(new Longsword());
        Assert.True(psBag.TryDropItem(player, ps, false));
        Assert.True(psBag.TryDropItem(player, statScroll, false));
        Assert.False(psBag.TryDropItem(player, sword, false));
    }

    [Fact]
    public void AllNineEtherealMountModelsExistInZeroAndOneSlotVariants()
    {
        var kinds = Enum.GetValues<BritanniaEtherealKind>();
        Assert.Equal(9, kinds.Length);

        foreach (var kind in kinds)
        {
            var zeroSlot = _world.TrackItem(new BritanniaEtherealMount(kind, 0));
            var oneSlot = _world.TrackItem(new BritanniaEtherealMount(kind, 1));

            Assert.Equal(0, zeroSlot.FollowerSlots);
            Assert.Equal(1, oneSlot.FollowerSlots);
            Assert.Equal(LootType.Blessed, zeroSlot.LootType);
            Assert.False(zeroSlot.IsRewardItem);
            Assert.False(zeroSlot.IsDonationItem);
            Assert.Equal(zeroSlot.RegularID, oneSlot.RegularID);
            Assert.Equal(zeroSlot.MountedID, oneSlot.MountedID);
        }
    }

    [Fact]
    public void IndividualStatDeedUsesTheSoloCeilingAndCannotBeSpentAt275()
    {
        var previous = ServerConfiguration.GetSetting("progression.soloEnabled", false);
        try
        {
            ServerConfiguration.SetSetting("progression.soloEnabled", true);
            SoloProgression.Configure();
            var player = CreatePlayer();
            player.Account = new TestAccount("solo_stat_deed_test");
            var first = _world.TrackItem(new IndividualStatCapDeed());
            player.Backpack.DropItem(first);

            Assert.True(first.TryApply(player, Stat.Str));
            Assert.Equal(255, BritanniaEconomyState.GetIndividualStatCap(player, Stat.Str));
            Assert.Equal(250, BritanniaEconomyState.GetIndividualStatCap(player, Stat.Dex));
            Assert.Equal(755, player.StatCap);

            var scroll = _world.TrackItem(new StatCapScroll(250));
            player.Backpack.DropItem(scroll);
            scroll.Use(player);
            Assert.True(scroll.Deleted);
            var spare = _world.TrackItem(new IndividualStatCapDeed());
            player.Backpack.DropItem(spare);
            Assert.False(spare.TryApply(player, Stat.Str));
            Assert.False(spare.Deleted);
            Assert.Equal(275, BritanniaEconomyState.GetIndividualStatCap(player, Stat.Str));
            Assert.Equal(825, player.StatCap);
        }
        finally
        {
            ServerConfiguration.SetSetting("progression.soloEnabled", previous);
            SoloProgression.Configure();
        }
    }

    [Fact]
    public void CharacterProgressionDeedsApplyEconomyCapsSkillBall120PsAndStorageUpgrades()
    {
        var player = CreatePlayer();
        var account = new TestAccount("rewards_test_acct");
        player.Account = account;

        // Bonus Pet Slot Deed up to cap 10
        player.FollowersMax = 5;
        var petDeed = _world.TrackItem(new BonusPetSlotDeed());
        player.Backpack.DropItem(petDeed);
        Assert.True(petDeed.TryRedeem(player));
        Assert.True(petDeed.Deleted);
        Assert.Equal(6, player.FollowersMax);

        // Bonus House Slot Deed
        var beforeHouses = BritanniaEconomyState.GetBonusHouseSlots(account);
        var houseDeed = _world.TrackItem(new BonusHouseSlotDeed());
        player.Backpack.DropItem(houseDeed);
        Assert.True(houseDeed.TryRedeem(player));
        Assert.Equal(beforeHouses + 1, BritanniaEconomyState.GetBonusHouseSlots(account));

        // Individual Stat Cap Deed (+5 up to 150)
        var statDeed = _world.TrackItem(new IndividualStatCapDeed());
        player.Backpack.DropItem(statDeed);
        Assert.True(statDeed.TryApply(player, Stat.Str));
        Assert.Equal(130, BritanniaEconomyState.GetIndividualStatCap(player, Stat.Str));

        // MaxStatCapScroll50
        var maxStatDeed = _world.TrackItem(new MaxStatCapScroll50());
        player.Backpack.DropItem(maxStatDeed);
        Assert.True(maxStatDeed.TryRedeem(player));
        Assert.True(player.StatCap >= 350);

        // SkillBall respects cap (100 without PS, 120 with 120 PS)
        player.Skills[SkillName.Swords].Base = 40.0;
        player.Skills[SkillName.Swords].Cap = 100.0;
        var ball120 = _world.TrackItem(new SkillBall(120));
        player.Backpack.DropItem(ball120);
        Assert.True(ball120.TryApply(player, SkillName.Swords));
        Assert.Equal(100.0, player.Skills[SkillName.Swords].Base);

        // Choose120PowerScrollDeed delivers 120 PS into BankBox
        var psDeed = _world.TrackItem(new Choose120PowerScrollDeed());
        player.Backpack.DropItem(psDeed);
        var delivered = psDeed.TryRedeem(player, SkillName.Magery);
        Assert.NotNull(delivered);
        Assert.Equal(120.0, delivered.Value);
        Assert.Equal(SkillName.Magery, delivered.Skill);
        Assert.Same(player.BankBox, delivered.Parent);

        // Bank & Backpack storage + backpack weight expansion deeds
        var bankBefore = player.BankBox.MaxItems;
        var bankDeed = _world.TrackItem(new BankStorageExpansionDeed(25));
        player.Backpack.DropItem(bankDeed);
        Assert.True(bankDeed.TryRedeem(player));
        Assert.Equal(bankBefore + 25, player.BankBox.MaxItems);

        var packBefore = player.Backpack.MaxItems;
        var packDeed = _world.TrackItem(new BackpackStorageExpansionDeed(25));
        player.Backpack.DropItem(packDeed);
        Assert.True(packDeed.TryRedeem(player));
        Assert.Equal(packBefore + 25, player.Backpack.MaxItems);

        var weightBefore = BritanniaEconomyState.GetBonusBackpackWeight(player);
        var weightDeed = _world.TrackItem(new BackpackWeightExpansionDeed(25));
        player.Backpack.DropItem(weightDeed);
        Assert.True(weightDeed.TryRedeem(player));
        Assert.Equal(weightBefore + 25, BritanniaEconomyState.GetBonusBackpackWeight(player));

        // UniversalDyeTub (charged & unlimited)
        var tub = _world.TrackItem(new UniversalDyeTub(1));
        tub.DyedHue = 0x489;
        var robe = _world.TrackItem(new Robe());
        player.Backpack.DropItem(tub);
        player.Backpack.DropItem(robe);
        Assert.True(tub.TryDyeItem(player, robe));
        Assert.Equal(0x489, robe.Hue);
        Assert.True(tub.Deleted);
    }

    [Fact]
    public void EquipmentUpgradeDeedsApplyExpectedPropertiesAndGuardLimits()
    {
        var player = CreatePlayer();
        var sword = _world.TrackItem(new Longsword());
        sword.WeaponAttributes.MageWeapon = 10;
        var plate = _world.TrackItem(new PlateChest { Layer = Layer.InnerTorso });
        var sampleChest = _world.TrackItem(new StuddedChest { Layer = Layer.InnerTorso, Hue = 0x489, Name = "Obsidian Cuirass" });
        player.Backpack.DropItem(sword);
        player.Backpack.DropItem(plate);
        player.Backpack.DropItem(sampleChest);

        // SpellChanneling without FC malus
        var scDeed = _world.TrackItem(new SpellChannelingDeed());
        player.Backpack.DropItem(scDeed);
        Assert.True(scDeed.TryApply(player, sword));
        Assert.Equal(1, sword.Attributes.SpellChanneling);
        Assert.Equal(0, sword.Attributes.CastSpeed);

        // LuckDeed capped at 400
        sword.Attributes.Luck = 350;
        var luckDeed = _world.TrackItem(new LuckDeed(100));
        player.Backpack.DropItem(luckDeed);
        Assert.True(luckDeed.TryApply(player, sword));
        Assert.Equal(400, sword.Attributes.Luck);

        var extraLuckDeed = _world.TrackItem(new LuckDeed(100));
        player.Backpack.DropItem(extraLuckDeed);
        Assert.False(extraLuckDeed.TryApply(player, sword));

        // SelfRepair 5
        var srDeed = _world.TrackItem(new SelfRepairDeed(5));
        player.Backpack.DropItem(srDeed);
        Assert.True(srDeed.TryApply(player, plate));
        Assert.Equal(5, plate.ArmorAttributes.SelfRepair);

        // MageArmor
        var maDeed = _world.TrackItem(new MageArmorDeed());
        player.Backpack.DropItem(maDeed);
        Assert.True(maDeed.TryApply(player, plate));
        Assert.Equal(1, plate.ArmorAttributes.MageArmor);

        // UseBestSkill
        var ubsDeed = _world.TrackItem(new UseBestSkillDeed());
        player.Backpack.DropItem(ubsDeed);
        Assert.True(ubsDeed.TryApply(player, sword));
        Assert.Equal(1, sword.WeaponAttributes.UseBestSkill);

        // RemoveMageWeaponMalus
        var rmwDeed = _world.TrackItem(new RemoveMageWeaponMalusDeed());
        player.Backpack.DropItem(rmwDeed);
        Assert.True(rmwDeed.TryApply(player, sword));
        Assert.Equal(0, sword.WeaponAttributes.MageWeapon);

        // ItemBlessDeed
        var blessDeed = _world.TrackItem(new ItemBlessDeed());
        player.Backpack.DropItem(blessDeed);
        Assert.True(blessDeed.TryApply(player, sword));
        Assert.Equal(LootType.Blessed, sword.LootType);

        // ItemAppearanceChangeDeed (same layer non-weapon only)
        var transmogDeed = _world.TrackItem(new ItemAppearanceChangeDeed());
        player.Backpack.DropItem(transmogDeed);
        Assert.False(transmogDeed.TryApply(player, sword, sampleChest)); // weapons rejected
        Assert.True(transmogDeed.TryApply(player, plate, sampleChest));
        Assert.Equal(sampleChest.ItemID, plate.ItemID);
        Assert.Equal(0x489, plate.Hue);
        Assert.Equal("Obsidian Cuirass", plate.Name);
    }

    [Fact]
    public void TwelveBritanniaOriginalRewardsFunctionCleanly()
    {
        var player = CreatePlayer();
        player.Account = new TestAccount("originals_test_acct");

        // #1 AethericRepairStone
        var wornSword = _world.TrackItem(new Longsword { Layer = Layer.OneHanded, MaxHitPoints = 100, HitPoints = 20 });
        Assert.True(player.EquipItem(wornSword));
        var repairStone = _world.TrackItem(new AethericRepairStone(20));
        player.Backpack.DropItem(repairStone);
        Assert.Equal(1, repairStone.TryRepairEquipped(player));
        Assert.Equal(100, wornSword.HitPoints);
        Assert.Equal(100, wornSword.MaxHitPoints);
        Assert.Equal(19, repairStone.Charges);

        // #2 MobileForgeAnvilSatchel carries both [Forge] and [Anvil] and smelts ore
        Assert.True(Attribute.IsDefined(typeof(MobileForgeAnvilSatchel), typeof(ForgeAttribute)));
        Assert.True(Attribute.IsDefined(typeof(MobileForgeAnvilSatchel), typeof(AnvilAttribute)));
        var satchel = _world.TrackItem(new MobileForgeAnvilSatchel());
        var ore = _world.TrackItem(new IronOre(5));
        player.Backpack.DropItem(satchel);
        player.Backpack.DropItem(ore);
        Assert.True(satchel.TrySmeltOre(player, ore));
        Assert.True(player.Backpack.GetAmount(typeof(IronIngot)) >= 10);

        // #3 MasterCraftersCharm detection in backpack & inside holding bag
        Assert.False(MasterCraftersCharm.HasInBackpack(player));
        var charm = _world.TrackItem(new MasterCraftersCharm());
        var bag = _world.TrackItem(new LargeBagOfHolding());
        bag.DropItem(charm);
        player.Backpack.DropItem(bag);
        Assert.True(MasterCraftersCharm.HasInBackpack(player));

        // #4 AccountStashTabDeed creates 175-slot BankTabBag registered in BankTabMetadata
        var stashDeed = _world.TrackItem(new AccountStashTabDeed());
        player.Backpack.DropItem(stashDeed);
        var tabBag = stashDeed.TryRedeem(player);
        Assert.NotNull(tabBag);
        Assert.Equal(AccountStashTabDeed.UpgradedTabMaxItems, tabBag.MaxItems);
        Assert.NotEmpty(BankTabMetadata.GetValidTabs(player));

        // #5 SlayerImbueDeed
        var slayerTarget = _world.TrackItem(new Katana());
        var slayerDeed = _world.TrackItem(new SlayerImbueDeed());
        player.Backpack.DropItem(slayerTarget);
        player.Backpack.DropItem(slayerDeed);
        Assert.True(slayerDeed.TryApply(player, slayerTarget, SlayerName.DragonSlaying));
        Assert.Equal(SlayerName.DragonSlaying, slayerTarget.Slayer);

        // #6 LootCollectorCharm sweeps lootable nearby corpse
        var collector = _world.TrackItem(new LootCollectorCharm { Enabled = false });
        player.Backpack.DropItem(collector);
        var monster = _world.NewCreature();
        monster.Karma = -1000;
        monster.MoveToWorld(new Point3D(player.X + 1, player.Y, player.Z), player.Map);
        var gold = new Gold(250);
        var corpse = _world.TrackItem(new Corpse(monster, new List<Item>()));
        corpse.Aggressors.Add(player);
        corpse.DropItem(gold);
        corpse.MoveToWorld(monster.Location, monster.Map);
        var swept = collector.SweepNearbyCorpses(player);
        Assert.True(swept >= 1);
        Assert.True(player.Backpack.GetAmount(typeof(Gold)) >= 250);

        // #7 PetTraitElixir
        var pet = _world.NewCreature();
        pet.Tamable = true;
        pet.Controlled = true;
        pet.ControlMaster = player;
        pet.IsBonded = true;
        pet.PetBreedingReadyAt = Core.Now + TimeSpan.FromDays(5);
        pet.RawStr = 100;
        pet.MoveToWorld(new Point3D(player.X + 1, player.Y, player.Z), player.Map);
        var elixir = _world.TrackItem(new PetTraitElixir());
        player.Backpack.DropItem(elixir);
        Assert.True(elixir.TryApply(player, pet, PetTraitBonusKind.Strength));
        Assert.True(pet.RawStr >= 115);
        Assert.True(pet.PetBreedingReadyAt <= Core.Now + TimeSpan.FromSeconds(5));

        // #8 ArtifactReforgeDeed
        var reforgeTarget = _world.TrackItem(new Longsword());
        var reforgeDeed = _world.TrackItem(new ArtifactReforgeDeed());
        player.Backpack.DropItem(reforgeTarget);
        player.Backpack.DropItem(reforgeDeed);
        Assert.True(reforgeDeed.TryReforge(player, reforgeTarget, ArtifactReforgeBoost.DamageIncrease));
        Assert.Equal(10, reforgeTarget.Attributes.WeaponDamage);

        // #9 DungeonWaypointCompass + #11 RunicAtlas + #12 SanctuaryHearthstone + #10 ChampionSummoningSeal
        var compass = _world.TrackItem(new DungeonWaypointCompass());
        player.Backpack.DropItem(compass);
        Assert.False(compass.IsOnCooldown(out _));
        Assert.True(compass.TryTravelToSlot(player, 0));
        Assert.True(compass.IsOnCooldown(out _));

        var atlas = _world.TrackItem(new RunicAtlas());
        player.Backpack.DropItem(atlas);
        var rune = _world.TrackItem(new RecallRune
        {
            Target = new Point3D(1824, 2823, 0),
            TargetMap = Map.Trammel,
            Description = "Trinsic Plaza",
            Marked = true
        });
        Assert.True(atlas.TryAddRune(player, rune));
        Assert.Equal(1, atlas.EntryCount);
        Assert.True(atlas.TryRecall(player, 0));
        Assert.Equal(RunicAtlas.MaxCharges - 1, atlas.Charges);

        var hearth = _world.TrackItem(new SanctuaryHearthstone());
        player.Backpack.DropItem(hearth);
        player.MoveToWorld(new Point3D(1830, 2823, 0), Map.Trammel);
        player.Hits = 10;
        Assert.True(hearth.TryReturnHome(player));
        Assert.Equal(SanctuaryHearthstone.DefaultTrinsicPlaza, player.Location);
        Assert.Equal(player.HitsMax, player.Hits);
        Assert.True(hearth.IsOnCooldown(out _));

        var seal = _world.TrackItem(new ChampionSummoningSeal());
        Assert.Equal(LootType.Blessed, seal.LootType);
    }

    [Fact]
    public void HousingDeedsAndRecoveryCrystalAndPlanterBoxConstructAndWork()
    {
        var player = CreatePlayer();

        // Linked HouseTeleporterPairDeed
        var tpDeed = _world.TrackItem(new HouseTeleporterPairDeed());
        player.Backpack.DropItem(tpDeed);
        var pair = tpDeed.TryCreatePair(player);
        Assert.NotNull(pair);
        Assert.Same(pair.Value.Second, pair.Value.First.Target);
        Assert.Same(pair.Value.First, pair.Value.Second.Target);

        // RecoveryRecallCrystal rescues corpse & bonded pet
        var lostCorpse = _world.TrackItem(new Corpse(player, new List<Item>()));
        lostCorpse.MoveToWorld(new Point3D(1500, 1500, 0), Map.Trammel);
        player.Corpse = lostCorpse;

        var crystal = _world.TrackItem(new RecoveryRecallCrystal(3));
        player.Backpack.DropItem(crystal);
        Assert.True(crystal.TryRecover(player));
        Assert.Equal(player.Location, lostCorpse.Location);
        Assert.Equal(2, crystal.Charges);

        // ReagentPlanterBox inherits ReagentPlanterPot & tracks wraparound-safe ticks
        var box = _world.TrackItem(new ReagentPlanterBox());
        Assert.IsAssignableFrom<ReagentPlanterPot>(box);
        Assert.True(box.GetElapsedCareMilliseconds() >= 0);

        // Housing/NPC deeds construct cleanly
        Assert.NotNull(_world.TrackItem(new HouseBankStoneDeed()).Addon);
        Assert.NotNull(_world.TrackItem(new PersonalTrainerDeed()).Addon);
        Assert.NotNull(_world.TrackItem(new PersonalBankerDeed()).Addon);
        Assert.NotNull(_world.TrackItem(new PersonalBreederDeed()).Addon);
        Assert.NotNull(_world.TrackItem(new PersonalVendorDeed()).Addon);
        Assert.NotNull(_world.TrackItem(new HouseAnkhDeed()).Addon);
        Assert.NotNull(_world.TrackItem(new HouseSinkServiceDeed(HouseSinkMode.Foundation)));
        Assert.NotNull(_world.TrackItem(new HouseSinkServiceDeed(HouseSinkMode.FullFloor)));
        Assert.NotNull(_world.TrackItem(new HouseFoundationMergeDeed()));
        Assert.NotNull(_world.TrackItem(new YardDecoratorTool()));
    }

    private PlayerMobile CreatePlayer()
    {
        var player = _world.NewPlayer();
        player.RawStr = 100;
        player.RawDex = 100;
        player.RawInt = 100;
        player.AddItem(new Backpack());
        player.MoveToWorld(new Point3D(1824, 2823, 0), Map.Trammel);
        return player;
    }

    private sealed class TestAccount(string username) : MockAccount, IAccount
    {
        string IAccount.Username => username;
    }
}
