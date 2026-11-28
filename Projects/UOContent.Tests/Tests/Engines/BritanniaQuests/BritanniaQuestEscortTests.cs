using System;
using Server;
using Server.Accounting;
using Server.Engines.BritanniaEconomy;
using Server.Engines.BritanniaQuests;
using Server.Gumps;
using Server.Items;
using Server.Menus.Questions;
using Server.Mobiles;
using Server.Spells;
using Server.Tests;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Engines.BritanniaQuests;

[Collection("Sequential UOContent Tests")]
public sealed class BritanniaQuestEscortTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public BritanniaQuestEscortTests()
    {
        BritanniaQuestPersistence.Configure();
        BritanniaEconomyPersistence.Configure();
        QuestObjectiveRegistry.EnsureInitialized();
        QuestRewardCurves.Configure();
        BritanniaQuestManager.Configure();
        BritanniaQuestPersistence.ClearAllForTesting();
        BritanniaEconomyPersistence.ClearAllForTesting();
        BritanniaQuestEscortService.AllowOfflineTickForTesting = true;
    }

    public void Dispose()
    {
        BritanniaQuestEscortService.AllowOfflineTickForTesting = false;
        BritanniaQuestPersistence.ClearAllForTesting();
        BritanniaEconomyPersistence.ClearAllForTesting();
        QuestCatalogBootstrap.RegisterAll(force: true);
        _world.Dispose();
    }

    private (PlayerMobile Player, QuestDefinition Def, QuestInstance Instance, QuestCaptiveMobile Captive) StartActiveEscort()
    {
        var pm = _world.NewPlayer();
        pm.Name = "EscortHero";
        pm.Account = new TestAccount($"escort_acct_{pm.Serial.Value}");
        pm.AddItem(new Backpack());

        // Deep inside Covetous (Trammel) -> Exit at Covetous entrance outside
        var spawnLoc = new Point3D(5456, 1862, 0);
        var exitLoc = new Point3D(2498, 921, 0);
        pm.MoveToWorld(new Point3D(5454, 1862, 0), Map.Trammel);

        var def = new QuestDefinition(
            QuestId: "test_dungeon_escort",
            Title: "Rescue Brother Alaric",
            Summary: "Lead Brother Alaric out of Covetous on foot.",
            LoreText: "Magic portals will fail during the rescue.",
            CompletionText: "Alaric is safe!",
            Category: QuestCategory.DungeonEscort,
            Tier: QuestTier.Veteran,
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
                new DungeonRescueEscortObjectiveDefinition(
                    ObjectiveId: "escort_alaric",
                    Description: "Escort Brother Alaric out of Covetous",
                    CaptiveName: "Brother Alaric",
                    CaptiveTitle: "the wounded scout",
                    CaptiveSpawn: spawnLoc,
                    DungeonMap: Map.Trammel,
                    DungeonRegion: "Covetous",
                    AllowedDungeonRegions: ["Covetous"],
                    ExitZoneCenter: exitLoc,
                    ExitZoneRadius: 10,
                    ExitRegion: null,
                    CaptiveHits: 800,
                    CaptiveOutfitPreset: 1,
                    MaxAbandonDistance: 24,
                    AbandonGraceSeconds: 45
                )
            ],
            Rewards: new QuestRewardDefinition(Gold: 12000, Tokens: 2500, BritanniaDollars: 20)
        );

        QuestRegistry.Register(def);
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, def, QuestModifierFlags.None, out var inst, out _));

        var prog = Assert.IsType<DungeonRescueEscortObjectiveProgress>(inst.FindProgress("escort_alaric"));
        Assert.True(prog.CaptiveSpawned);
        var captive = Assert.IsType<QuestCaptiveMobile>(World.FindMobile(prog.CaptiveSerial));
        _world.Track(captive);

        var followersBefore = pm.Followers;
        Assert.True(BritanniaQuestEscortService.TryInitiateRescue(pm, captive));
        Assert.Equal(followersBefore, pm.Followers); // ControlSlots = 0!
        Assert.Equal(0, captive.ControlSlots);
        Assert.False(captive.Commandable);
        Assert.False(captive.IsBondable);
        Assert.False(captive.CanBeRenamedBy(pm));
        Assert.False(captive.Blessed);
        Assert.True(BritanniaQuestEscortService.HasActiveEscort(pm));

        return (pm, def, inst, captive);
    }

    [Fact]
    public void AllFiveAntiPortalLayersBlockFastTravelWhileAllowingIntraDungeonStairs()
    {
        var (pm, _, _, captive) = StartActiveEscort();

        // LAYER 1: SpellHelper.CheckTravel blocks ALL 7 travel check types
        // (covers Recall, GateTravel, SacredJourney, Runebook, Teleport, ShadowJump, BraceletOfBinding, Druid portals)
        TravelCheckType[] allTypes =
        [
            TravelCheckType.RecallFrom,
            TravelCheckType.RecallTo,
            TravelCheckType.GateFrom,
            TravelCheckType.GateTo,
            TravelCheckType.Mark,
            TravelCheckType.TeleportFrom,
            TravelCheckType.TeleportTo
        ];

        var britain = new Point3D(1436, 1696, 0);
        foreach (var checkType in allTypes)
        {
            Assert.False(
                SpellHelper.CheckTravel(pm, Map.Trammel, britain, checkType, out var msg),
                $"Expected SpellHelper.CheckTravel to block {checkType} during active escort."
            );
            Assert.NotNull(msg);
        }

        // LAYER 2: Moongate.UseGate blocks player from warping out (covers GateTravelMoongate & ConfirmationMoongate)
        var gate = _world.TrackItem(new Moongate(britain, Map.Trammel, false));
        gate.MoveToWorld(pm.Location, pm.Map);
        var posBeforeGate = pm.Location;
        gate.UseGate(pm);
        Assert.Equal(posBeforeGate, pm.Location);

        var confirmGate = _world.TrackItem(new ConfirmationMoongate(britain, Map.Trammel));
        confirmGate.MoveToWorld(pm.Location, pm.Map);
        confirmGate.UseGate(pm);
        Assert.Equal(posBeforeGate, pm.Location);

        // LAYER 3: PublicMoongate.UseGate blocks player
        var pubGate = _world.TrackItem(new PublicMoongate());
        pubGate.MoveToWorld(pm.Location, pm.Map);
        Assert.False(pubGate.UseGate(pm));

        // LAYER 4: StuckMenu service check AND StuckMenu.OnResponse both block during active escort
        Assert.False(BritanniaQuestEscortService.CanUseStuckMenu(pm, out var stuckMsg));
        Assert.False(string.IsNullOrWhiteSpace(stuckMsg));

        using (var state = PacketTestUtilities.CreateTestNetState())
        {
            state.Account = pm.Account;
            state.Mobile = pm;
            pm.NetState = state;
            try
            {
                var stuckMenu = new StuckMenu(pm, pm, markUse: false);
                stuckMenu.OnResponse(state, new RelayInfo(1, [], [], [], []));
                Assert.Equal(posBeforeGate, pm.Location);
            }
            finally
            {
                pm.NetState = null;
                state.Mobile = null;
            }
        }

        // LAYER 5A: Non-stair teleport / external town or cross-facet teleporter refuses to carry captive
        var townTeleporter = _world.TrackItem(new Teleporter(britain, Map.Trammel));
        townTeleporter.MoveToWorld(pm.Location, pm.Map);
        Assert.False(BritanniaQuestEscortService.CanTeleporterCarryEscort(townTeleporter, pm, britain, Map.Trammel));
        Assert.False(BritanniaQuestEscortService.CanTeleporterCarryEscort(townTeleporter, pm, new Point3D(2498, 921, 0), Map.Felucca));
        Assert.False(captive.CanTeleportWithMaster(Map.Trammel, britain));
        Assert.False(BritanniaQuestEscortService.CanPetTeleportWithMaster(captive, Map.Trammel, britain));

        // LAYER 5B: Intra-dungeon stair teleporter (towards exit zone / within Covetous) ALLOWS captive during scope ONLY!
        var exitStairDest = new Point3D(2498, 922, 0);
        var stairTeleporter = _world.TrackItem(new Teleporter(exitStairDest, Map.Trammel));
        stairTeleporter.MoveToWorld(pm.Location, pm.Map);
        Assert.True(BritanniaQuestEscortService.CanTeleporterCarryEscort(stairTeleporter, pm, exitStairDest, Map.Trammel));

        using (BritanniaQuestEscortService.EnterDungeonStairScope(stairTeleporter, pm, exitStairDest, Map.Trammel))
        {
            Assert.True(captive.CanTeleportWithMaster(Map.Trammel, exitStairDest));
            Assert.True(BritanniaQuestEscortService.CanPetTeleportWithMaster(captive, Map.Trammel, exitStairDest));
            // Scope is destination-exact: a different destination is still blocked!
            Assert.False(captive.CanTeleportWithMaster(Map.Trammel, britain));
        }

        // Scope automatically revoked after Dispose()
        Assert.False(captive.CanTeleportWithMaster(Map.Trammel, exitStairDest));

        // Executing Teleporter.DoTeleport carries player & adjacent captive cleanly through the exit stair!
        captive.MoveToWorld(pm.Location, pm.Map);
        stairTeleporter.DoTeleport(pm);
        Assert.Equal(exitStairDest, pm.Location);
        Assert.Equal(exitStairDest, captive.Location);
    }

    [Fact]
    public void CaptiveCanBeHealedAndDiesCleanlyFailingEscort()
    {
        var (pm, _, inst, captive) = StartActiveEscort();

        // Captive is !Blessed so can take damage and be healed
        var startHits = captive.Hits;
        captive.Hits = Math.Max(1, startHits - 200);
        captive.Heal(100, pm, false);
        Assert.Equal(startHits - 100, captive.Hits);

        // Killing captive fails escort cleanly and restores player mobility
        captive.Kill();
        Assert.Equal(QuestStatus.Failed, inst.Status);
        Assert.False(BritanniaQuestEscortService.HasActiveEscort(pm));

        // Player can abandon and retry
        Assert.True(BritanniaQuestManager.TryAbandonQuest(pm, inst.QuestId, out _));
        Assert.Null(BritanniaQuestPersistence.FindProfile(pm).FindActiveQuest(inst.QuestId));
    }

    [Fact]
    public void WatchdogHandlesFacetJumpIllicitWarpRecoveryAndAbandonGraceExpiry()
    {
        // Case A: Facet jump fails immediately
        var (pm1, _, inst1, captive1) = StartActiveEscort();
        pm1.MoveToWorld(new Point3D(1436, 1696, 0), Map.Felucca);
        BritanniaQuestEscortService.EvaluateEscortTick(captive1);
        Assert.Equal(QuestStatus.Failed, inst1.Status);
        Assert.False(BritanniaQuestEscortService.HasActiveEscort(pm1));

        // Case B: Illicit > 120 tile jump on same facet fails immediately
        var (pmWarp, _, instWarp, captiveWarp) = StartActiveEscort();
        pmWarp.MoveToWorld(new Point3D(captiveWarp.X + 200, captiveWarp.Y, captiveWarp.Z), Map.Trammel);
        BritanniaQuestEscortService.EvaluateEscortTick(captiveWarp);
        Assert.Equal(QuestStatus.Failed, instWarp.Status);
        Assert.False(BritanniaQuestEscortService.HasActiveEscort(pmWarp));

        // Case C: Exceeding MaxAbandonDistance starts grace timer; returning resets it; expiring fails cleanly
        var (pm2, _, inst2, captive2) = StartActiveEscort();
        var prog2 = Assert.IsType<DungeonRescueEscortObjectiveProgress>(inst2.FindProgress("escort_alaric"));
        pm2.MoveToWorld(new Point3D(captive2.X + 40, captive2.Y, captive2.Z), Map.Trammel);
        BritanniaQuestEscortService.EvaluateEscortTick(captive2);
        Assert.NotNull(prog2.OutOfRangeSinceUtc);
        Assert.Equal(QuestStatus.Active, inst2.Status);

        // Returning within range clears out-of-range warning state
        pm2.MoveToWorld(new Point3D(captive2.X + 2, captive2.Y, captive2.Z), Map.Trammel);
        BritanniaQuestEscortService.EvaluateEscortTick(captive2);
        Assert.Null(prog2.OutOfRangeSinceUtc);

        // Move away again and simulate 50 seconds elapsed (> 45s grace)
        pm2.MoveToWorld(new Point3D(captive2.X + 40, captive2.Y, captive2.Z), Map.Trammel);
        prog2.OutOfRangeSinceUtc = Core.Now - TimeSpan.FromSeconds(50);
        BritanniaQuestEscortService.EvaluateEscortTick(captive2);
        Assert.Equal(QuestStatus.Failed, inst2.Status);
        Assert.False(BritanniaQuestEscortService.HasActiveEscort(pm2));
    }

    [Fact]
    public void PersistenceRebuildsActiveEscortStateOnPostDeserialize()
    {
        var (pm, _, _, captive) = StartActiveEscort();

        var writer = new BufferWriter(true);
        BritanniaQuestPersistence.Instance.Serialize(writer);

        BritanniaQuestPersistence.ClearAllForTesting();
        Assert.False(BritanniaQuestEscortService.HasActiveEscort(pm));

        var reader = new BufferReader(writer.Buffer.AsSpan(0, (int)writer.Position).ToArray());
        BritanniaQuestPersistence.Instance.Deserialize(reader);
        BritanniaQuestPersistence.Instance.PostDeserialize();

        Assert.True(BritanniaQuestEscortService.HasActiveEscort(pm));
        Assert.Equal(captive.Serial, BritanniaQuestEscortService.GetActiveEscort(pm).CaptiveSerial);
        Assert.False(SpellHelper.CheckTravel(pm, Map.Trammel, new Point3D(1436, 1696, 0), TravelCheckType.RecallFrom, out _));
    }

    [Fact]
    public void WalkingToExitZoneCompletesEscortRestoresFastTravelAndAllowsTurnIn()
    {
        var (pm, def, inst, captive) = StartActiveEscort();

        using var state = PacketTestUtilities.CreateTestNetState();
        state.Account = pm.Account;
        state.Mobile = pm;
        pm.NetState = state;
        try
        {
            var exitLoc = new Point3D(2498, 921, 0);
            pm.MoveToWorld(exitLoc, Map.Trammel);
            captive.MoveToWorld(new Point3D(2499, 921, 0), Map.Trammel);

            BritanniaQuestHooks.OnPlayerLocationChanged(pm, new Point3D(5454, 1862, 0), Map.Trammel);

            Assert.Equal(QuestStatus.ReadyToTurnIn, inst.Status);
            Assert.False(BritanniaQuestEscortService.HasActiveEscort(pm));

            // Fast travel is immediately restored after rescue completes!
            Assert.True(SpellHelper.CheckTravel(pm, Map.Trammel, new Point3D(1436, 1696, 0), TravelCheckType.RecallFrom, out _));

            // Turn-in succeeds and awards currency
            Assert.True(BritanniaQuestManager.TryTurnInQuest(pm, def.QuestId, 0, out var result, out _));
            Assert.Equal(20, result.BdDelivered);
        }
        finally
        {
            pm.NetState = null;
            state.Mobile = null;
        }
    }

    private sealed class TestAccount(string username) : MockAccount, IAccount
    {
        string IAccount.Username => username;
    }
}
