using System;
using Server;
using Server.Accounting;
using Server.Engines.BritanniaEconomy;
using Server.Engines.BritanniaQuests;
using Server.Engines.Craft;
using Server.Items;
using Server.Mobiles;
using Server.Spells;
using Server.Tests;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Engines.BritanniaQuests;

[Collection("Sequential UOContent Tests")]
public sealed class BritanniaQuestEngineTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public BritanniaQuestEngineTests()
    {
        BritanniaQuestPersistence.Configure();
        BritanniaEconomyPersistence.Configure();
        QuestObjectiveRegistry.EnsureInitialized();
        QuestRewardCurves.Configure();
        BritanniaQuestManager.Configure();
        BritanniaQuestPersistence.ClearAllForTesting();
        BritanniaEconomyPersistence.ClearAllForTesting();
        QuestCatalogBootstrap.RegisterAll(force: true);
    }

    public void Dispose()
    {
        BritanniaQuestPersistence.ClearAllForTesting();
        BritanniaEconomyPersistence.ClearAllForTesting();
        QuestCatalogBootstrap.RegisterAll(force: true);
        _world.Dispose();
    }

    private PlayerMobile CreatePreparedPlayer(Point3D loc = default, Map map = null)
    {
        var pm = _world.NewPlayer();
        pm.Name = "TestAdventurer";
        pm.Account = new TestAccount($"quest_acct_{pm.Serial.Value}");
        pm.AddItem(new Backpack());
        pm.MoveToWorld(loc == default ? new Point3D(1824, 2828, 0) : loc, map ?? Map.Trammel);
        return pm;
    }

    private static int CountItemsInContainer<T>(Container container) where T : Item
    {
        if (container == null)
        {
            return 0;
        }

        var count = 0;
        foreach (var _ in container.FindItemsByType<T>())
        {
            count++;
        }

        return count;
    }

    [Fact]
    public void KillLifecycleGrantsGoldTokensBdRenownChoiceItemAndEnforcesOneTime()
    {
        var pm = CreatePreparedPlayer();
        var def = new QuestDefinition(
            QuestId: "test_kill_lifecycle",
            Title: "Slay the Cave Rats",
            Summary: "Clear out 2 giant rats.",
            LoreText: "Rats infest the cellar.",
            CompletionText: "Well fought!",
            Category: QuestCategory.StoryChain,
            Tier: QuestTier.Novice,
            Repeatability: QuestRepeatability.OneTime,
            Cooldown: TimeSpan.Zero,
            GiverId: "test_giver",
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: null,
            Objectives:
            [
                new KillObjectiveDefinition("kill_rats", "Slay Giant Rats", 2, [typeof(GiantRat)])
            ],
            Rewards: new QuestRewardDefinition(
                Gold: 8000,
                Tokens: 1000,
                BritanniaDollars: 10,
                RenownFaction: QuestFactionId.OrderOfTrinsic,
                RenownAmount: 1100, // Jumps straight to Rank 3 -> unlocks Warden of Trinsic!
                ChoiceItems:
                [
                    new QuestItemReward("Iron Longsword", 0x0F61, 0, _ => new Longsword()),
                    new QuestItemReward("Steel Katana", 0x13FF, 0, _ => new Katana())
                ],
                UnlockTitle: "Ratbane"
            )
        );

        QuestRegistry.Register(def);

        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, def, QuestModifierFlags.None, out var inst, out _));
        Assert.Equal(QuestStatus.Active, inst.Status);

        var rat1 = _world.Track(new GiantRat());
        rat1.MoveToWorld(pm.Location, pm.Map);
        BritanniaQuestHooks.OnCreatureKilled(pm, rat1, null);
        Assert.Equal(1, inst.FindProgress("kill_rats").CurrentCount);
        Assert.Equal(QuestStatus.Active, inst.Status);

        var rat2 = _world.Track(new GiantRat());
        rat2.MoveToWorld(pm.Location, pm.Map);
        BritanniaQuestHooks.OnCreatureKilled(pm, rat2, null);
        Assert.Equal(2, inst.FindProgress("kill_rats").CurrentCount);
        Assert.Equal(QuestStatus.ReadyToTurnIn, inst.Status);

        Assert.True(BritanniaQuestManager.TryTurnInQuest(pm, def.QuestId, choiceIndex: 1, out var result, out _));
        Assert.Equal(8000, result.Payout.Gold);
        Assert.Equal(1000, result.TokensDelivered);
        Assert.Equal(10, result.BdDelivered);
        Assert.Equal(3, result.NewRenownRank);
        Assert.Equal(1000, BritanniaCurrencyService.GetTokenBalance(pm));
        Assert.Equal(10, BritanniaCurrencyService.GetBritanniaDollarBalance(pm));

        // > 5000g delivers as BankCheck, choice index 1 delivers Katana
        Assert.NotNull(pm.Backpack.FindItemByType<BankCheck>());
        Assert.NotNull(pm.Backpack.FindItemByType<Katana>());
        Assert.Null(pm.Backpack.FindItemByType<Longsword>());

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        Assert.Contains("Warden of Trinsic", profile.UnlockedTitles);
        Assert.Contains("Ratbane", profile.UnlockedTitles);

        // OneTime repeatability blocks re-accept
        Assert.False(BritanniaQuestManager.CanAcceptQuest(pm, def, out var rejectReason));
        Assert.Contains("already completed", rejectReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ChainsPrerequisitesAndSequentialFlowEnforceOrder()
    {
        var pm = CreatePreparedPlayer();

        var stage1 = new QuestDefinition(
            QuestId: "test_chain_s1",
            Title: "Chain Stage 1",
            Summary: "Complete two sequential tasks.",
            LoreText: "First step.",
            CompletionText: "Step 1 done.",
            Category: QuestCategory.StoryChain,
            Tier: QuestTier.Novice,
            Repeatability: QuestRepeatability.OneTime,
            Cooldown: TimeSpan.Zero,
            GiverId: "test_giver",
            TurnInGiverId: null,
            ChainId: "test_chain",
            ChainStage: 1,
            NextQuestId: "test_chain_s2",
            Prerequisites: null,
            Objectives:
            [
                new KillObjectiveDefinition("step_1", "Slay Giant Rat", 1, [typeof(GiantRat)]),
                new KillObjectiveDefinition("step_2", "Slay Orc", 1, [typeof(Orc)])
            ],
            Rewards: new QuestRewardDefinition(
                Gold: 1000,
                Tokens: 150,
                BritanniaDollars: 3,
                RenownFaction: QuestFactionId.DelversLeague,
                RenownAmount: 300
            ),
            ObjectiveFlow: QuestObjectiveFlow.Sequential
        );

        var stage2 = new QuestDefinition(
            QuestId: "test_chain_s2",
            Title: "Chain Stage 2",
            Summary: "Requires stage 1, renown rank 1, and 60 Swords.",
            LoreText: "Second step.",
            CompletionText: "Chain finished.",
            Category: QuestCategory.StoryChain,
            Tier: QuestTier.Journeyman,
            Repeatability: QuestRepeatability.OneTime,
            Cooldown: TimeSpan.Zero,
            GiverId: "test_giver",
            TurnInGiverId: null,
            ChainId: "test_chain",
            ChainStage: 2,
            NextQuestId: null,
            Prerequisites: new QuestPrerequisites(
                RequiredCompletedQuestIds: ["test_chain_s1"],
                RequiredFaction: QuestFactionId.DelversLeague,
                MinRenownRank: 1,
                RequiredSkills: [new SkillRequirement(SkillName.Swords, 60.0)]
            ),
            Objectives: [new KillObjectiveDefinition("s2_k1", "Slay Orc", 1, [typeof(Orc)])],
            Rewards: new QuestRewardDefinition(Gold: 2000, Tokens: 300, BritanniaDollars: 5)
        );

        QuestRegistry.Register(stage1);
        QuestRegistry.Register(stage2);

        // Stage 2 blocked before Stage 1 completion
        Assert.False(BritanniaQuestManager.CanAcceptQuest(pm, stage2, out var prereqReason));
        Assert.Contains("Chain Stage 1", prereqReason);

        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, stage1, QuestModifierFlags.None, out var inst1, out _));

        // Sequential flow: killing an Orc before Step 1 completes must NOT credit Step 2
        var earlyOrc = _world.Track(new Orc());
        earlyOrc.MoveToWorld(pm.Location, pm.Map);
        BritanniaQuestHooks.OnCreatureKilled(pm, earlyOrc, null);
        Assert.Equal(0, inst1.FindProgress("step_2").CurrentCount);

        // Complete Step 1 -> unlocks Step 2
        var rat = _world.Track(new GiantRat());
        rat.MoveToWorld(pm.Location, pm.Map);
        BritanniaQuestHooks.OnCreatureKilled(pm, rat, null);
        Assert.True(inst1.FindProgress("step_1").IsCompleted);
        Assert.Equal(QuestStatus.Active, inst1.Status);

        var orc = _world.Track(new Orc());
        orc.MoveToWorld(pm.Location, pm.Map);
        BritanniaQuestHooks.OnCreatureKilled(pm, orc, null);
        Assert.Equal(QuestStatus.ReadyToTurnIn, inst1.Status);

        Assert.True(BritanniaQuestManager.TryTurnInQuest(pm, stage1.QuestId, 0, out var res1, out _));
        Assert.Equal("test_chain_s2", res1.NextQuestId);
        Assert.Equal(1, res1.NewRenownRank);

        // Still blocked on Swords < 60
        pm.Skills[SkillName.Swords].Base = 40.0;
        Assert.False(BritanniaQuestManager.CanAcceptQuest(pm, stage2, out var skillReason));
        Assert.Contains("Swords", skillReason);

        // Satisfying Swords >= 60 unlocks Stage 2
        pm.Skills[SkillName.Swords].Base = 65.0;
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, stage2, QuestModifierFlags.None, out _, out _));
    }

    [Fact]
    public void ModifiersScalePayoutAndRespectHardSingleTurnInBdCap()
    {
        // Place in Covetous dungeon (non-guarded) so Damage() records DamageEntries cleanly
        var pm = CreatePreparedPlayer(new Point3D(5456, 1862, 0), Map.Trammel);
        var def = new QuestDefinition(
            QuestId: "test_bd_cap",
            Title: "Pinnacle Trial",
            Summary: "Test hard BD cap.",
            LoreText: "High stakes.",
            CompletionText: "Victory!",
            Category: QuestCategory.PinnacleBoss,
            Tier: QuestTier.Legendary,
            Repeatability: QuestRepeatability.Weekly,
            Cooldown: TimeSpan.Zero,
            GiverId: "board",
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: null,
            Objectives: [new KillObjectiveDefinition("k1", "Slay Liches", 1, [typeof(Lich)])],
            Rewards: new QuestRewardDefinition(
                Gold: 20000,
                Tokens: 10000,
                BritanniaDollars: 200,
                RenownFaction: QuestFactionId.OrderOfTrinsic,
                RenownAmount: 500
            ),
            AllowedModifiers: QuestModifierFlags.TimedTrial
                | QuestModifierFlags.ParagonSurge
                | QuestModifierFlags.Unassisted
                | QuestModifierFlags.Relentless
                | QuestModifierFlags.NoFastTravel
        );

        QuestRegistry.Register(def);
        var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);
        profile.RenownPoints[QuestFactionId.OrderOfTrinsic] = 12000; // Rank 10 (+25%)

        var allMods = def.AllowedModifiers;
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, def, allMods, out var inst, out _));

        // NoFastTravel modifier blocks Recall/Gate/Mark and Moongates, but still permits Teleport
        Assert.False(SpellHelper.CheckTravel(pm, Map.Trammel, new Point3D(1436, 1696, 0), TravelCheckType.RecallFrom, out _));
        Assert.False(SpellHelper.CheckTravel(pm, Map.Trammel, new Point3D(1436, 1696, 0), TravelCheckType.GateFrom, out _));
        Assert.False(BritanniaQuestEscortService.CanUseMoongate(pm, out _));
        Assert.False(BritanniaQuestEscortService.IsFastTravelBlocked(pm, TravelCheckType.TeleportFrom, out _));

        // Non-paragon lich rejected when ParagonSurge active
        var normalLich = _world.Track(new Lich());
        normalLich.MoveToWorld(pm.Location, pm.Map);
        BritanniaQuestHooks.OnCreatureKilled(pm, normalLich, null);
        Assert.Equal(0, inst.FindProgress("k1").CurrentCount);

        // Paragon lich assisted by player's pet rejected when Unassisted active
        var assistedLich = _world.Track(new Lich { IsParagon = true });
        assistedLich.MoveToWorld(pm.Location, pm.Map);
        assistedLich.Hits = assistedLich.HitsMax;
        var pet = _world.Track(new TimberWolf());
        pet.SetControlMaster(pm);
        pet.MoveToWorld(pm.Location, pm.Map);
        assistedLich.Damage(50, pet);
        Assert.True(assistedLich.DamageEntries.Count > 0);
        BritanniaQuestHooks.OnCreatureKilled(pm, assistedLich, null);
        Assert.Equal(0, inst.FindProgress("k1").CurrentCount);

        // Solo Paragon lich counts
        var soloParagon = _world.Track(new Lich { IsParagon = true });
        soloParagon.MoveToWorld(pm.Location, pm.Map);
        BritanniaQuestHooks.OnCreatureKilled(pm, soloParagon, null);
        Assert.Equal(QuestStatus.ReadyToTurnIn, inst.Status);

        Assert.True(BritanniaQuestManager.TryTurnInQuest(pm, def.QuestId, 0, out var result, out _));
        Assert.Equal(2.50, result.Payout.ModifierMultiplier, 2);
        Assert.Equal(QuestRewardCurves.MaxSingleTurnInBd, result.Payout.BritanniaDollars); // Capped at 250 BD!
        Assert.Equal(250, result.BdDelivered);
    }

    [Fact]
    public void RelentlessAndTimedTrialModifiersFailCleanlyOnViolation()
    {
        var pm = CreatePreparedPlayer();
        var def = new QuestDefinition(
            QuestId: "test_relentless_timed",
            Title: "No Death Contract",
            Summary: "Survive before time runs out.",
            LoreText: "Do not fall.",
            CompletionText: "Done.",
            Category: QuestCategory.WorldBounty,
            Tier: QuestTier.Veteran,
            Repeatability: QuestRepeatability.Daily,
            Cooldown: TimeSpan.Zero,
            GiverId: "board",
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: null,
            Objectives: [new KillObjectiveDefinition("k1", "Slay Orcs", 3, [typeof(Orc)])],
            Rewards: new QuestRewardDefinition(Gold: 1000, Tokens: 100, BritanniaDollars: 2),
            AllowedModifiers: QuestModifierFlags.Relentless | QuestModifierFlags.TimedTrial
        );

        QuestRegistry.Register(def);
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, def, QuestModifierFlags.Relentless, out var inst, out _));

        BritanniaQuestHooks.OnPlayerDeath(pm);
        Assert.Equal(QuestStatus.Failed, inst.Status);
        Assert.False(BritanniaQuestManager.CanTurnInQuest(pm, inst, out _));

        // Abandon and re-accept with TimedTrial -> simulate expired deadline
        Assert.True(BritanniaQuestManager.TryAbandonQuest(pm, def.QuestId, out _));
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, def, QuestModifierFlags.TimedTrial, out var timedInst, out _));
        Assert.NotNull(timedInst.ExpiresUtc);
        timedInst.ExpiresUtc = Core.Now - TimeSpan.FromMinutes(1);

        Assert.False(BritanniaQuestManager.CanTurnInQuest(pm, timedInst, out var expiredReason));
        Assert.Equal(QuestStatus.Failed, timedInst.Status);
        Assert.Contains("expired", expiredReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FetchObjectiveSupportsMobQuestDropsWorldItemsAndAbandonCleanup()
    {
        var pm = CreatePreparedPlayer();
        var def = new QuestDefinition(
            QuestId: "test_fetch_both",
            Title: "Gather Components",
            Summary: "Collect mob drops and iron ingots.",
            LoreText: "Bring both.",
            CompletionText: "Thanks!",
            Category: QuestCategory.WorldBounty,
            Tier: QuestTier.Novice,
            Repeatability: QuestRepeatability.Daily,
            Cooldown: TimeSpan.Zero,
            GiverId: "board",
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: null,
            Objectives:
            [
                new FetchObjectiveDefinition(
                    "drop_fang", "Wolf Fang", 2,
                    IsMobQuestDrop: true, DropSourceMobTypes: [typeof(TimberWolf)],
                    DropChance: 1.0, DropItemName: "Wolf Fang", DirectToBackpack: true, ConsumeOnTurnIn: true
                ),
                new FetchObjectiveDefinition(
                    "world_ingots", "Iron Ingots", 10,
                    ItemType: typeof(IronIngot), IsMobQuestDrop: false, ConsumeOnTurnIn: true
                )
            ],
            Rewards: new QuestRewardDefinition(Gold: 1000, Tokens: 200, BritanniaDollars: 2)
        );

        QuestRegistry.Register(def);
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, def, QuestModifierFlags.None, out var inst, out _));

        // Kill 1 wolf -> spawns 1 drop; abandoning deletes orphaned quest drops
        var wolf0 = _world.Track(new TimberWolf());
        wolf0.MoveToWorld(pm.Location, pm.Map);
        BritanniaQuestHooks.OnCreatureKilled(pm, wolf0, null);
        Assert.Equal(1, CountItemsInContainer<QuestDropItem>(pm.Backpack));

        Assert.True(BritanniaQuestManager.TryAbandonQuest(pm, def.QuestId, out _));
        Assert.Equal(0, CountItemsInContainer<QuestDropItem>(pm.Backpack));

        // Re-accept and complete end-to-end
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, def, QuestModifierFlags.None, out inst, out _));
        for (var i = 0; i < 2; i++)
        {
            var wolf = _world.Track(new TimberWolf());
            wolf.MoveToWorld(pm.Location, pm.Map);
            BritanniaQuestHooks.OnCreatureKilled(pm, wolf, null);
        }

        Assert.True(inst.FindProgress("drop_fang").IsCompleted);
        Assert.Equal(2, CountItemsInContainer<QuestDropItem>(pm.Backpack));

        // Add 15 iron ingots -> recounts and completes fetch objective
        pm.AddToBackpack(new IronIngot(15));
        BritanniaQuestHooks.OnPlayerInventoryChanged(pm);
        Assert.Equal(QuestStatus.ReadyToTurnIn, inst.Status);

        // Turn in consumes 2 drops and exactly 10 ingots (leaving 5)
        Assert.True(BritanniaQuestManager.TryTurnInQuest(pm, def.QuestId, 0, out _, out _));
        Assert.Equal(0, CountItemsInContainer<QuestDropItem>(pm.Backpack));
        Assert.Equal(5, pm.Backpack.GetAmount(typeof(IronIngot)));
    }

    [Fact]
    public void CraftDeliverObjectiveRejectsVendorBoughtAndEnforcesResourceQualityAndIronmanCraft()
    {
        var pm = CreatePreparedPlayer();
        var def = new QuestDefinition(
            QuestId: "test_craft_deliver",
            Title: "Valorite Blades",
            Summary: "Forge 2 Valorite longswords (Ironman upgrades to Exceptional).",
            LoreText: "Only player-forged steel.",
            CompletionText: "Masterful work!",
            Category: QuestCategory.Artisan,
            Tier: QuestTier.Master,
            Repeatability: QuestRepeatability.Daily,
            Cooldown: TimeSpan.Zero,
            GiverId: "board",
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: null,
            Objectives:
            [
                new CraftDeliverObjectiveDefinition(
                    "forge_blades", "Valorite Longsword", 2, typeof(Longsword),
                    RequirePlayerConstructed: true, RequireExceptional: false,
                    RequiredResource: CraftResource.Valorite, ConsumeOnTurnIn: true
                )
            ],
            Rewards: new QuestRewardDefinition(Gold: 5000, Tokens: 1000, BritanniaDollars: 10),
            AllowedModifiers: QuestModifierFlags.IronmanCraft
        );

        QuestRegistry.Register(def);
        // IronmanCraft upgrades RequireExceptional = false -> true!
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, def, QuestModifierFlags.IronmanCraft, out var inst, out _));

        // Vendor-bought (PlayerConstructed == false) must be rejected!
        var bought = new Longsword { PlayerConstructed = false, Quality = WeaponQuality.Exceptional, Resource = CraftResource.Valorite };
        pm.AddToBackpack(bought);
        BritanniaQuestHooks.OnPlayerInventoryChanged(pm);
        Assert.Equal(0, inst.FindProgress("forge_blades").CurrentCount);

        // Wrong resource (Iron) rejected
        var ironSword = new Longsword { PlayerConstructed = true, Quality = WeaponQuality.Exceptional, Resource = CraftResource.Iron };
        pm.AddToBackpack(ironSword);
        BritanniaQuestHooks.OnItemCrafted(pm, ironSword, DefBlacksmithy.CraftSystem, 2, CraftResource.Iron);
        Assert.Equal(0, inst.FindProgress("forge_blades").CurrentCount);

        // Non-exceptional Valorite rejected because IronmanCraft modifier is active
        var regVal = new Longsword { PlayerConstructed = true, Quality = WeaponQuality.Regular, Resource = CraftResource.Valorite };
        pm.AddToBackpack(regVal);
        BritanniaQuestHooks.OnItemCrafted(pm, regVal, DefBlacksmithy.CraftSystem, 1, CraftResource.Valorite);
        Assert.Equal(0, inst.FindProgress("forge_blades").CurrentCount);

        // 2 valid player-constructed exceptional Valorite longswords succeed & consume cleanly
        var good1 = new Longsword { PlayerConstructed = true, Quality = WeaponQuality.Exceptional, Resource = CraftResource.Valorite };
        var good2 = new Longsword { PlayerConstructed = true, Quality = WeaponQuality.Exceptional, Resource = CraftResource.Valorite };
        pm.AddToBackpack(good1);
        pm.AddToBackpack(good2);
        BritanniaQuestHooks.OnItemCrafted(pm, good2, DefBlacksmithy.CraftSystem, 2, CraftResource.Valorite);
        Assert.Equal(QuestStatus.ReadyToTurnIn, inst.Status);

        Assert.True(BritanniaQuestManager.TryTurnInQuest(pm, def.QuestId, 0, out var result, out _));
        Assert.Equal(1.25, result.Payout.ModifierMultiplier, 2);
        Assert.True(good1.Deleted);
        Assert.True(good2.Deleted);
        Assert.False(bought.Deleted); // Untouched!
    }

    [Fact]
    public void ExploreParcelAndBossApproachObjectivesWorkEndToEnd()
    {
        var pm = CreatePreparedPlayer(new Point3D(1800, 2800, 0), Map.Trammel);

        // 1. Explore coordinate + inspectable object
        var altar = _world.TrackItem(new QuestInspectableObject("test_altar", "Ancient Altar", 0x1184, 0, "Runes glow."));
        altar.MoveToWorld(new Point3D(1802, 2800, 0), Map.Trammel);

        var exploreDef = new QuestDefinition(
            QuestId: "test_explore",
            Title: "Survey & Inspect",
            Summary: "Visit site and inspect altar.",
            LoreText: "Explore.",
            CompletionText: "Found.",
            Category: QuestCategory.Exploration,
            Tier: QuestTier.Novice,
            Repeatability: QuestRepeatability.OneTime,
            Cooldown: TimeSpan.Zero,
            GiverId: "board",
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: null,
            Objectives:
            [
                new ExploreVisitObjectiveDefinition("visit_loc", "Reach Overlook", new Point3D(1810, 2800, 0), Map.Trammel, Radius: 4, ZTolerance: 10),
                new ExploreVisitObjectiveDefinition("use_altar", "Inspect Altar", new Point3D(1802, 2800, 0), Map.Trammel, RequireInteractObject: true, InteractObjectKey: "test_altar")
            ],
            Rewards: new QuestRewardDefinition(Gold: 500, Tokens: 100, BritanniaDollars: 1)
        );
        QuestRegistry.Register(exploreDef);
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, exploreDef, QuestModifierFlags.None, out var expInst, out _));

        pm.MoveToWorld(new Point3D(1810, 2800, 0), Map.Trammel);
        BritanniaQuestHooks.OnPlayerLocationChanged(pm, new Point3D(1800, 2800, 0), Map.Trammel);
        Assert.True(expInst.FindProgress("visit_loc").IsCompleted);

        pm.MoveToWorld(new Point3D(1802, 2801, 0), Map.Trammel);
        altar.OnDoubleClick(pm);
        Assert.Equal(QuestStatus.ReadyToTurnIn, expInst.Status);

        // 2. DeliverParcel with AllowVendorSellTurnIn (Crystal Freighting style) + abandon cleanup check
        var vendor = _world.Track(new Mage { Name = "Cora" });
        vendor.MoveToWorld(new Point3D(1805, 2805, 0), Map.Trammel);

        var parcelDef = new QuestDefinition(
            QuestId: "test_parcel",
            Title: "Crystal Freight",
            Summary: "Deliver crystals to Cora.",
            LoreText: "Deliver safely.",
            CompletionText: "Delivered!",
            Category: QuestCategory.UoexClassic,
            Tier: QuestTier.Novice,
            Repeatability: QuestRepeatability.Daily,
            Cooldown: TimeSpan.Zero,
            GiverId: "board",
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: null,
            Objectives:
            [
                new DeliverParcelObjectiveDefinition(
                    "deliver_crystals", "Deliver Crystal Crate", "Crystal Crate", 0x0E76, 0x481,
                    RecipientNpcType: typeof(Mage), RecipientName: "Cora", AllowVendorSellTurnIn: true
                )
            ],
            Rewards: new QuestRewardDefinition(Gold: 1500, Tokens: 250, BritanniaDollars: 3)
        );
        QuestRegistry.Register(parcelDef);
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, parcelDef, QuestModifierFlags.None, out var parcelInst, out _));
        var parcelItem = pm.Backpack.FindItemByType<QuestParcelItem>();
        Assert.NotNull(parcelItem);

        // Abandon deletes bound parcel cleanly
        Assert.True(BritanniaQuestManager.TryAbandonQuest(pm, parcelDef.QuestId, out _));
        Assert.True(parcelItem.Deleted);

        // Re-accept and deliver via vendor sell hook
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, parcelDef, QuestModifierFlags.None, out parcelInst, out _));
        parcelItem = pm.Backpack.FindItemByType<QuestParcelItem>();
        Assert.NotNull(parcelItem);

        BritanniaQuestHooks.OnVendorItemSold(pm, vendor, parcelItem, 1);
        Assert.Equal(QuestStatus.ReadyToTurnIn, parcelInst.Status);

        // 3. BossSlay SpawnOnApproach spawns QuestRiftBoss once, kill completes
        var bossDef = new QuestDefinition(
            QuestId: "test_rift_boss",
            Title: "Close the Rift",
            Summary: "Slay the Rift Boss.",
            LoreText: "A tear opens.",
            CompletionText: "Rift closed.",
            Category: QuestCategory.PinnacleBoss,
            Tier: QuestTier.Legendary,
            Repeatability: QuestRepeatability.Weekly,
            Cooldown: TimeSpan.Zero,
            GiverId: "board",
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: null,
            Objectives:
            [
                new BossSlayObjectiveDefinition(
                    "slay_rift", "Slay Malakor", 1, [typeof(QuestRiftBoss)],
                    CustomBossName: "Malakor", SpawnLocation: new Point3D(1850, 2850, 0),
                    SpawnMap: Map.Trammel, SpawnOnApproach: true, BonusHitsScalar: 1.5
                )
            ],
            Rewards: new QuestRewardDefinition(Gold: 10000, Tokens: 2000, BritanniaDollars: 25)
        );
        QuestRegistry.Register(bossDef);
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, bossDef, QuestModifierFlags.None, out var bossInst, out _));

        pm.MoveToWorld(new Point3D(1845, 2848, 0), Map.Trammel);
        BritanniaQuestHooks.OnPlayerLocationChanged(pm, new Point3D(1802, 2801, 0), Map.Trammel);

        var bossProg = Assert.IsType<BossSlayObjectiveProgress>(bossInst.FindProgress("slay_rift"));
        Assert.NotEqual(Serial.Zero, bossProg.SpawnedBossSerial);
        var boss = Assert.IsType<QuestRiftBoss>(World.FindMobile(bossProg.SpawnedBossSerial));
        _world.Track(boss);

        // Second move does NOT double-spawn
        var originalSerial = boss.Serial;
        BritanniaQuestHooks.OnPlayerLocationChanged(pm, new Point3D(1845, 2848, 0), Map.Trammel);
        Assert.Equal(originalSerial, bossProg.SpawnedBossSerial);

        BritanniaQuestHooks.OnCreatureKilled(pm, boss, null);
        Assert.Equal(QuestStatus.ReadyToTurnIn, bossInst.Status);
    }

    [Fact]
    public void PersistenceBinaryRoundtripsHandcraftedAndRadiantQuestsAndPrunesOrphans()
    {
        var pm = CreatePreparedPlayer();
        var npc = _world.Track(new Blacksmith { Name = "Garrick" });
        npc.MoveToWorld(pm.Location, pm.Map);

        Assert.True(QuestRegistry.TryGetQuest("uoex_rat_apprentice", out var classicDef));
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, classicDef, QuestModifierFlags.None, out _, out _));

        Assert.True(RadiantQuestGenerator.TryGetOfferForNpc(pm, npc, out var radiantDef, out var radiantSpec));
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, radiantDef, QuestModifierFlags.None, out _, out _, radiantSpec));

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        profile.RenownPoints[QuestFactionId.ArtisansGuild] = 1500;
        profile.UnlockedTitles.Add("Guild Masterwright");
        profile.ActiveQuestTitle = "Guild Masterwright";
        profile.TrackerX = 120;
        profile.TrackerY = 240;

        // Inject an orphaned recycled-serial record to verify PostDeserialize pruning
        var staleSerial = World.NewMobile;
        BritanniaQuestPersistence.InjectRawProfileForTesting(staleSerial, new PlayerQuestProfile
        {
            TypeHash = 0xDEADBEEF,
            CreatedTicks = 12345,
            ActiveQuestTitle = "Ghost"
        });

        var writer = new BufferWriter(true);
        BritanniaQuestPersistence.Instance.Serialize(writer);

        BritanniaQuestPersistence.ClearAllForTesting();
        Assert.Equal(0, BritanniaQuestPersistence.ProfileCountForTesting);

        var reader = new BufferReader(writer.Buffer.AsSpan(0, (int)writer.Position).ToArray());
        BritanniaQuestPersistence.Instance.Deserialize(reader);
        Assert.Equal(writer.Position, reader.Position);

        BritanniaQuestPersistence.Instance.PostDeserialize();
        Assert.Equal(1, BritanniaQuestPersistence.ProfileCountForTesting); // Stale orphan pruned!

        var reloaded = BritanniaQuestPersistence.FindProfile(pm);
        Assert.NotNull(reloaded);
        Assert.Equal(2, reloaded.ActiveQuests.Count);
        Assert.NotNull(reloaded.FindActiveQuest("uoex_rat_apprentice"));
        Assert.NotNull(reloaded.FindActiveQuest(radiantDef.QuestId));
        Assert.NotNull(reloaded.FindActiveQuest(radiantDef.QuestId).ResolveDefinition()); // Radiant rehydrated!
        Assert.Equal(1500, reloaded.GetRenownPoints(QuestFactionId.ArtisansGuild));
        Assert.Equal("Guild Masterwright", reloaded.ActiveQuestTitle);
        Assert.Equal(120, reloaded.TrackerX);
        Assert.Equal(240, reloaded.TrackerY);

        // PlayerDeletedEvent removes profile cleanly
        BritanniaQuestPersistence.OnPlayerDeleted(pm);
        Assert.Equal(0, BritanniaQuestPersistence.ProfileCountForTesting);
    }

    private sealed class TestAccount(string username) : MockAccount, IAccount
    {
        string IAccount.Username => username;
    }
}
