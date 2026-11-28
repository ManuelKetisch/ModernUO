using System;
using System.Buffers;
using System.Reflection;
using Server;
using Server.Accounting;
using Server.Collections;
using Server.Commands;
using Server.ContextMenus;
using Server.Engines.BritanniaEconomy;
using Server.Engines.BritanniaQuests;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Tests;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Engines.BritanniaQuests;

[Collection("Sequential UOContent Tests")]
public sealed class BritanniaQuestUiRadiantTests : IDisposable
{
    private static readonly PropertyInfo _hasVisualElementsProp =
        typeof(BaseGump).GetProperty("HasVisualElements", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly MobileTestHarness _world = new();

    public BritanniaQuestUiRadiantTests()
    {
        BritanniaQuestPersistence.Configure();
        BritanniaEconomyPersistence.Configure();
        QuestObjectiveRegistry.EnsureInitialized();
        QuestRewardCurves.Configure();
        RadiantQuestGenerator.Configure();
        BritanniaQuestManager.Configure();
        BritanniaQuestCommands.Configure();
        BritanniaQuestPersistence.ClearAllForTesting();
        BritanniaEconomyPersistence.ClearAllForTesting();
        RadiantNpcService.ClearThrottleForTesting();
        QuestCatalogBootstrap.RegisterAll(force: true);
    }

    public void Dispose()
    {
        RadiantNpcService.ClearThrottleForTesting();
        BritanniaQuestPersistence.ClearAllForTesting();
        BritanniaEconomyPersistence.ClearAllForTesting();
        QuestCatalogBootstrap.RegisterAll(force: true);
        _world.Dispose();
    }

    private PlayerMobile CreateConnectedPlayer(out NetState netState)
    {
        var pm = _world.NewPlayer();
        pm.Name = "UiTester";
        pm.Account = new TestAccount($"ui_acct_{pm.Serial.Value}");
        pm.AddItem(new Backpack());
        pm.MoveToWorld(new Point3D(1824, 2828, 0), Map.Trammel);

        netState = PacketTestUtilities.CreateTestNetState();
        netState.Account = pm.Account;
        netState.Mobile = pm;
        pm.NetState = netState;
        return pm;
    }

    [Fact]
    public void NpcProfessionClassifierMapsAllFourteenProfessionsAndExcludesQuestEntities()
    {
        (Mobile Npc, NpcProfession Expected)[] cases =
        [
            (_world.Track(new Blacksmith()), NpcProfession.Smith),
            (_world.Track(new Tailor()), NpcProfession.Tailor),
            (_world.Track(new Alchemist()), NpcProfession.Alchemist),
            (_world.Track(new Mage()), NpcProfession.Mage),
            (_world.Track(new Healer()), NpcProfession.Healer),
            (_world.Track(new Carpenter()), NpcProfession.Carpenter),
            (_world.Track(new Bowyer()), NpcProfession.Bowyer),
            (_world.Track(new Tinker()), NpcProfession.Tinker),
            (_world.Track(new Provisioner()), NpcProfession.Merchant),
            (_world.Track(new TavernKeeper()), NpcProfession.Tavern),
            (_world.Track(new AnimalTrainer()), NpcProfession.Beastmaster),
            (_world.Track(new Shipwright()), NpcProfession.Mariner),
            (_world.Track(new WarriorGuard()), NpcProfession.Guard),
            (_world.Track(new TownCrier()), NpcProfession.Scholar),
            (_world.Track(new BritanniaQuestGiver()), NpcProfession.None),
            (_world.Track(new QuestCaptiveMobile()), NpcProfession.None)
        ];

        foreach (var (npc, expected) in cases)
        {
            Assert.Equal(expected, NpcProfessionClassifier.Classify(npc));
        }
    }

    [Fact]
    public void RadiantRotationIsDeterministicWithinWindowScalesByTierAndBlocksDuplicateClaims()
    {
        var pm = _world.NewPlayer();
        pm.Account = new TestAccount($"rad_acct_{pm.Serial.Value}");
        pm.AddItem(new Backpack());
        pm.MoveToWorld(new Point3D(1824, 2828, 0), Map.Trammel);

        // Verify tier determination across skill bands
        pm.Skills[SkillName.Swords].Base = 50.0;
        Assert.Equal(QuestTier.Novice, RadiantQuestGenerator.DeterminePlayerTier(pm));
        pm.Skills[SkillName.Swords].Base = 70.0;
        Assert.Equal(QuestTier.Journeyman, RadiantQuestGenerator.DeterminePlayerTier(pm));
        pm.Skills[SkillName.Swords].Base = 90.0;
        Assert.Equal(QuestTier.Veteran, RadiantQuestGenerator.DeterminePlayerTier(pm));
        pm.Skills[SkillName.Swords].Base = 105.0;
        Assert.Equal(QuestTier.Master, RadiantQuestGenerator.DeterminePlayerTier(pm));
        pm.Skills[SkillName.Swords].Base = 120.0;
        Assert.Equal(QuestTier.Legendary, RadiantQuestGenerator.DeterminePlayerTier(pm));

        var smith = _world.Track(new Blacksmith { Name = "Bram" });
        smith.MoveToWorld(pm.Location, pm.Map);

        var t0 = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var t0Later = t0.AddMinutes(45); // Same 180m window
        var t1NextWindow = t0.AddMinutes(RadiantQuestGenerator.RotationMinutes + 5);

        Assert.True(RadiantQuestGenerator.TryGetOfferForNpc(pm, smith, out var offerA, out var specA, t0));
        Assert.True(RadiantQuestGenerator.TryGetOfferForNpc(pm, smith, out var offerB, out var specB, t0Later));

        // Identical within same window
        Assert.Equal(specA, specB);
        Assert.Equal(offerA.QuestId, offerB.QuestId);

        // Rehydrate produces matching QuestDefinition
        var rehydrated = RadiantQuestGenerator.Rehydrate(specA);
        Assert.NotNull(rehydrated);
        Assert.Equal(offerA.QuestId, rehydrated.QuestId);

        // Accepting claims this NPC window -> blocks spam re-claim in same window
        Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, offerA, QuestModifierFlags.None, out _, out _, specA));
        Assert.False(RadiantQuestGenerator.TryGetOfferForNpc(pm, smith, out _, out _, t0Later));

        // Next 180m window unlocks a fresh offer with new WindowId
        Assert.True(RadiantQuestGenerator.TryGetOfferForNpc(pm, smith, out var offerNext, out var specNext, t1NextWindow));
        Assert.NotEqual(specA.WindowId, specNext.WindowId);
        Assert.NotEqual(offerA.QuestId, offerNext.QuestId);
    }

    [Fact]
    public void RadiantNpcServiceHandlesContextEntriesSpeechAndThrottledOverheadIndicators()
    {
        var pm = CreateConnectedPlayer(out var netState);
        try
        {
            pm.Skills[SkillName.Blacksmith].Base = 100.0;
            var smith = _world.Track(new Blacksmith { Name = "Tormund" });
            smith.MoveToWorld(pm.Location, pm.Map);

            // 1. Context menu preserves vendor entries and inserts Quest Conversation without duplicates
            var list = PooledRefList<ContextMenuEntry>.Create();
            try
            {
                smith.GetContextMenuEntries(pm, ref list);
                Assert.True(list.Count > 0); // Buy / Sell / BOD entries exist

                var hadQuestEntry = false;
                for (var i = 0; i < list.Count; i++)
                {
                    if (list[i].Number == RadiantNpcService.QuestConversationCliloc)
                    {
                        hadQuestEntry = true;
                        break;
                    }
                }

                if (!hadQuestEntry)
                {
                    Assert.True(RadiantNpcService.TryAddRadiantContextEntry(smith, pm, ref list));
                }

                // Calling a second time must never duplicate Quest Conversation
                Assert.False(RadiantNpcService.TryAddRadiantContextEntry(smith, pm, ref list));

                var questEntryCount = 0;
                for (var i = 0; i < list.Count; i++)
                {
                    if (list[i].Number == RadiantNpcService.QuestConversationCliloc)
                    {
                        questEntryCount++;
                    }
                }

                Assert.Equal(1, questEntryCount);
            }
            finally
            {
                list.Dispose();
            }

            // Captives never receive radiant context entries
            var captiveList = PooledRefList<ContextMenuEntry>.Create();
            try
            {
                var captive = _world.Track(new QuestCaptiveMobile());
                Assert.False(RadiantNpcService.TryAddRadiantContextEntry(captive, pm, ref captiveList));
            }
            finally
            {
                captiveList.Dispose();
            }

            // 2. Speech handling ignores unrelated vendor commands, opens offer on "quest"/"contract"
            var vendorBuyArgs = new SpeechEventArgs(pm, "vendor buy", MessageType.Regular, 0, []);
            Assert.False(RadiantNpcService.TryHandleSpeech(smith, vendorBuyArgs));
            Assert.False(vendorBuyArgs.Handled);

            var questSpeechArgs = new SpeechEventArgs(pm, "Got any contract for me?", MessageType.Regular, 0, []);
            Assert.True(RadiantNpcService.TryHandleSpeech(smith, questSpeechArgs));
            Assert.True(questSpeechArgs.Handled);
            Assert.NotNull(pm.FindGump<BritanniaQuestOfferGump>());
            pm.CloseGump<BritanniaQuestOfferGump>();

            // 3. Overhead approach indicator fires once when stepping into range 4, then throttles
            var farOldLoc = new Point3D(smith.X + 10, smith.Y, smith.Z);
            pm.MoveToWorld(new Point3D(smith.X + 2, smith.Y, smith.Z), pm.Map);
            Assert.True(RadiantNpcService.TryShowOverheadIndicator(smith, pm, farOldLoc));
            Assert.False(RadiantNpcService.TryShowOverheadIndicator(smith, pm, farOldLoc));
        }
        finally
        {
            while (pm.CloseGump<BaseGump>())
            {
            }

            pm.NetState = null;
            netState.Mobile = null;
            netState.Dispose();
        }
    }

    [Fact]
    public void CommandsPaperdollPacketAndWorldItemsOpenQuestGumps()
    {
        var pm = CreateConnectedPlayer(out var netState);
        try
        {
            var prefix = string.IsNullOrEmpty(CommandSystem.Prefix) ? "[" : CommandSystem.Prefix;

            // [quests command opens Quest Log
            Assert.True(CommandSystem.Handle(pm, $"{prefix}quests"));
            Assert.NotNull(pm.FindGump<BritanniaQuestLogGump>());
            pm.CloseGump<BritanniaQuestLogGump>();

            // [questlog alias opens Quest Log
            Assert.True(CommandSystem.Handle(pm, $"{prefix}questlog"));
            Assert.NotNull(pm.FindGump<BritanniaQuestLogGump>());
            pm.CloseGump<BritanniaQuestLogGump>();

            // Native paperdoll Quests button packet opens BritanniaQuestLogGump
            IncomingPlayerPackets.QuestGumpRequest(netState, pm, default);
            Assert.NotNull(pm.FindGump<BritanniaQuestLogGump>());
            pm.CloseGump<BritanniaQuestLogGump>();

            // Quest Board opens BritanniaQuestBoardGump
            var board = _world.TrackItem(new BritanniaQuestBoard("Trinsic"));
            board.MoveToWorld(pm.Location, pm.Map);
            board.OnDoubleClick(pm);
            Assert.NotNull(pm.FindGump<BritanniaQuestBoardGump>());
            pm.CloseGump<BritanniaQuestBoardGump>();

            // Quest Journal opens BritanniaQuestLogGump
            var journal = _world.TrackItem(new BritanniaQuestJournal());
            pm.AddToBackpack(journal);
            journal.OnDoubleClick(pm);
            Assert.NotNull(pm.FindGump<BritanniaQuestLogGump>());
        }
        finally
        {
            while (pm.CloseGump<BaseGump>())
            {
            }

            pm.NetState = null;
            netState.Mobile = null;
            netState.Dispose();
        }
    }

    [Fact]
    public void OfferGumpAcceptsWithModifiersAndTurnsInWithSelectedChoice()
    {
        var pm = CreateConnectedPlayer(out var netState);
        try
        {
            var def = new QuestDefinition(
                QuestId: "test_ui_offer_flow",
                Title: "UI Offer Contract",
                Summary: "Slay 1 Giant Rat.",
                LoreText: "Test offer dialog.",
                CompletionText: "Claim your reward.",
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
                Objectives: [new KillObjectiveDefinition("k1", "Slay Giant Rat", 1, [typeof(GiantRat)])],
                Rewards: new QuestRewardDefinition(
                    Gold: 1000,
                    Tokens: 200,
                    BritanniaDollars: 4,
                    ChoiceItems:
                    [
                        new QuestItemReward("Longsword", 0x0F61, 0, _ => new Longsword()),
                        new QuestItemReward("Katana", 0x13FF, 0, _ => new Katana())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless
            );
            QuestRegistry.Register(def);

            BritanniaQuestOfferGump.DisplayOffer(pm, "Trinsic Board", def, null);
            var offerGump = Assert.IsType<BritanniaQuestOfferGump>(pm.FindGump<BritanniaQuestOfferGump>());
            // Button 1 = Accept, Switches 10 (TimedTrial) & 13 (Relentless)
            offerGump.OnResponse(netState, new RelayInfo(1, [10, 13], [], [], []));

            var inst = BritanniaQuestPersistence.FindProfile(pm)?.FindActiveQuest(def.QuestId);
            Assert.NotNull(inst);
            Assert.True(inst.HasModifier(QuestModifierFlags.TimedTrial));
            Assert.True(inst.HasModifier(QuestModifierFlags.Relentless));

            // Complete objective then turn in via OfferGump radio choice 101 (index 1 -> Katana)
            var rat = _world.Track(new GiantRat());
            rat.MoveToWorld(pm.Location, pm.Map);
            BritanniaQuestHooks.OnCreatureKilled(pm, rat, null);
            Assert.Equal(QuestStatus.ReadyToTurnIn, inst.Status);

            BritanniaQuestOfferGump.DisplayTurnIn(pm, "Trinsic Board", def, inst);
            var turnInGump = Assert.IsType<BritanniaQuestOfferGump>(pm.FindGump<BritanniaQuestOfferGump>());
            turnInGump.OnResponse(netState, new RelayInfo(2, [101], [], [], []));

            Assert.Null(BritanniaQuestPersistence.FindProfile(pm)?.FindActiveQuest(def.QuestId));
            Assert.NotNull(pm.Backpack.FindItemByType<Katana>());
            Assert.Null(pm.Backpack.FindItemByType<Longsword>());
        }
        finally
        {
            while (pm.CloseGump<BaseGump>())
            {
            }

            pm.NetState = null;
            netState.Mobile = null;
            netState.Dispose();
        }
    }

    [Fact]
    public void AllQuestGumpsCompileNonEmptyWithVisualElements()
    {
        var pm = CreateConnectedPlayer(out var netState);
        try
        {
            Assert.True(QuestRegistry.TryGetQuest("uoex_rat_apprentice", out var classicDef));
            Assert.True(BritanniaQuestManager.TryAcceptQuest(pm, classicDef, QuestModifierFlags.None, out var inst, out _));

            // 1. Quest Log across all 5 tabs
            for (var tab = 0; tab <= 4; tab++)
            {
                BritanniaQuestLogGump.DisplayTo(pm, tab, inst.QuestId);
                var logGump = Assert.IsType<BritanniaQuestLogGump>(pm.FindGump<BritanniaQuestLogGump>());
                AssertGumpCompilesNonEmpty(logGump);
            }

            // 2. Pinned Tracker HUD
            BritanniaQuestTrackerGump.DisplayTo(pm);
            var trackerGump = Assert.IsType<BritanniaQuestTrackerGump>(pm.FindGump<BritanniaQuestTrackerGump>());
            AssertGumpCompilesNonEmpty(trackerGump);

            // 3. Offer Gump (Offer mode + Turn-In mode)
            BritanniaQuestOfferGump.DisplayOffer(pm, "Joe", classicDef, null);
            var offerGump = Assert.IsType<BritanniaQuestOfferGump>(pm.FindGump<BritanniaQuestOfferGump>());
            AssertGumpCompilesNonEmpty(offerGump);

            BritanniaQuestOfferGump.DisplayTurnIn(pm, "Joe", classicDef, inst);
            var turnInGump = Assert.IsType<BritanniaQuestOfferGump>(pm.FindGump<BritanniaQuestOfferGump>());
            AssertGumpCompilesNonEmpty(turnInGump);

            // 4. Quest Board Gump
            BritanniaQuestBoardGump.DisplayTo(pm, "Trinsic");
            var boardGump = Assert.IsType<BritanniaQuestBoardGump>(pm.FindGump<BritanniaQuestBoardGump>());
            AssertGumpCompilesNonEmpty(boardGump);

            // 5. Abandon Confirm Gump
            QuestAbandonConfirmGump.DisplayTo(pm, classicDef.QuestId, classicDef.Title);
            var abandonGump = Assert.IsType<QuestAbandonConfirmGump>(pm.FindGump<QuestAbandonConfirmGump>());
            AssertGumpCompilesNonEmpty(abandonGump);

            Assert.True(netState.SendBuffer.GetReadSpan().Length > 0);
        }
        finally
        {
            while (pm.CloseGump<BaseGump>())
            {
            }

            pm.NetState = null;
            netState.Mobile = null;
            netState.Dispose();
        }
    }

    [Fact]
    public void QuestCompassHelperComputesBearingDistanceAndCrossFacetFormatting()
    {
        var pm = _world.NewPlayer();
        pm.MoveToWorld(new Point3D(1000, 1000, 0), Map.Trammel);

        Assert.Equal("N", QuestCompassHelper.GetBearing(new Point3D(1000, 1000, 0), new Point3D(1000, 900, 0)));
        Assert.Equal("E", QuestCompassHelper.GetBearing(new Point3D(1000, 1000, 0), new Point3D(1100, 1000, 0)));
        Assert.Equal("SW", QuestCompassHelper.GetBearing(new Point3D(1000, 1000, 0), new Point3D(900, 1100, 0)));
        Assert.Equal(100, QuestCompassHelper.GetDistanceTiles(new Point3D(1000, 1000, 0), new Point3D(1100, 1000, 0)));

        var crossFacet = new QuestWaypoint(new Point3D(500, 500, 0), Map.Malas, "Doom", "Doom Entrance");
        Assert.Contains("Cross-facet", QuestCompassHelper.FormatDetailedCompass(pm, crossFacet));
        Assert.Contains("Malas", QuestCompassHelper.FormatCompactCompass(pm, crossFacet));
    }

    private static void AssertGumpCompilesNonEmpty(DynamicGump gump)
    {
        var buffer = new byte[32768];
        var writer = new SpanWriter(buffer);
        try
        {
            gump.Compile(ref writer);
            Assert.True(writer.BytesWritten > 20);
            Assert.True((bool)_hasVisualElementsProp!.GetValue(gump)!);
        }
        finally
        {
            writer.Dispose();
        }
    }

    private sealed class TestAccount(string username) : MockAccount, IAccount
    {
        string IAccount.Username => username;
    }
}
