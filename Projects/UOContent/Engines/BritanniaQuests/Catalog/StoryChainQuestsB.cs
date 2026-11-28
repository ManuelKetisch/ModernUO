using System;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class StoryChainQuestsB
{
    public static void RegisterAll()
    {
        RegisterPlacements();
        RegisterChain5RootsOfTheEightVirtues();
        RegisterChain6TheCrimsonLedger();
        RegisterChain7EchoesOfKhaldun();
        RegisterChain8TheTrialsOfBritannia();
    }

    private static void RegisterPlacements()
    {
        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "thalor_yew",
                "Archdruid Thalor",
                "of the Arcane Circle",
                new Point3D(635, 860, 0),
                Map.Trammel,
                QuestFactionId.ArcaneCircle,
                Female: false,
                Hue: 0x83EA,
                OutfitPreset: 4
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "vex_buccden",
                "Captain Vex \"Two-Coins\"",
                "of the Shadow Syndicate",
                new Point3D(2736, 2166, 0),
                Map.Trammel,
                QuestFactionId.ShadowSyndicate,
                Female: false,
                Hue: 0x83EC,
                OutfitPreset: 6
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "vesper_harbor_contact",
                "Quartermaster Vance",
                "the Harbor Contact",
                new Point3D(3013, 828, -3),
                Map.Trammel,
                QuestFactionId.ShadowSyndicate,
                Female: false,
                Hue: 0x83EB,
                OutfitPreset: 6
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "nujelm_fence",
                "Sable the Fence",
                "the Syndicate Broker",
                new Point3D(3803, 1279, 5),
                Map.Felucca,
                QuestFactionId.ShadowSyndicate,
                Female: true,
                Hue: 0x83EA,
                OutfitPreset: 6
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "elena_museum",
                "Curator Elena Thorne",
                "of the Royal Reliquary",
                new Point3D(1475, 1645, 20),
                Map.Trammel,
                QuestFactionId.DelversLeague,
                Female: true,
                Hue: 0x83EA,
                OutfitPreset: 1
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "valerius_trials",
                "High Arbiter Valerius",
                "Keeper of the Trials",
                new Point3D(1826, 2828, 0),
                Map.Trammel,
                QuestFactionId.OrderOfTrinsic,
                Female: false,
                Hue: 0x83EA,
                OutfitPreset: 0
            )
        );

        QuestRegistry.RegisterInspectablePlacement(
            new QuestInspectablePlacement(
                "chaos_shrine_rift",
                "Fractured Ley-Rift Obelisk",
                0x1F19,
                0x48C,
                new Point3D(1456, 854, 0),
                Map.Trammel,
                "Violet entropy arcs across the Shrine of Chaos as Xar'veth tears through the ley-line!"
            )
        );

        QuestRegistry.RegisterInspectablePlacement(
            new QuestInspectablePlacement(
                "khaldun_camp_journal",
                "Lysander's Weatherworn Journal",
                0x0FEF,
                0x455,
                new Point3D(5571, 1302, 0),
                Map.Felucca,
                "The margin notes describe Dr. Marcus Vance retreating deeper into Khaldun's shadow halls."
            )
        );
    }

    private static void RegisterChain5RootsOfTheEightVirtues()
    {
        const string chainId = "chain_virtues";

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_virtues_01",
                Title: "Pilgrimage of Trammel",
                Summary: "Visit the Trammel Shrines of Justice, Compassion, and Spirituality to re-attune the Druid ley-lines.",
                LoreText:
                "The roots beneath Empath Abbey tremble, traveler. Walk to the Shrines of Justice, Compassion, and Spirituality in Trammel so our circle can measure where the ley-lines are fraying.",
                CompletionText:
                "The three shrines hum again—yet darkness is siphoning their mana from Shame and Wind. Take these Magery and Druid reagents for the cleansing ahead.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Journeyman,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "thalor_yew",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 1,
                NextQuestId: "chain_virtues_02",
                Prerequisites: null,
                Objectives:
                [
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "virtues_01_justice",
                        Description: "Visit the Shrine of Justice (Trammel)",
                        TargetLocation: new Point3D(1301, 639, 16),
                        TargetMap: Map.Trammel,
                        Radius: 8
                    ),
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "virtues_01_compassion",
                        Description: "Visit the Shrine of Compassion (Trammel)",
                        TargetLocation: new Point3D(1856, 872, -1),
                        TargetMap: Map.Trammel,
                        Radius: 8
                    ),
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "virtues_01_spirituality",
                        Description: "Visit the Shrine of Spirituality (Trammel)",
                        TargetLocation: new Point3D(1589, 2485, 5),
                        TargetMap: Map.Trammel,
                        Radius: 8
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 7000,
                    Tokens: 1800,
                    BritanniaDollars: 12,
                    RenownFaction: QuestFactionId.ArcaneCircle,
                    RenownAmount: 150,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "Magery Reagent Pack (50x each)",
                            0x0E76,
                            0x489,
                            _ => UoexClassicQuests.CreateMageryReagentPack(50)
                        ),
                        new QuestItemReward(
                            "Druid Reagent Starter Pack",
                            0x0E76,
                            0x48C,
                            _ => CreateDruidReagentPack(25)
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.NoFastTravel | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(25)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_virtues_02",
                Title: "Cleansing the Blight",
                Summary: "Purge rogue mages and elder gazers, recover Corrupted Ley Crystals, and scribe five Recall Scrolls.",
                LoreText:
                "Renegade mages and elder gazers in Shame and Wind are tapping the Virtue lines for forbidden power. Cut down twelve of them, reclaim six Corrupted Ley Crystals, and scribe five Recall Scrolls so our druids can bridge the fracture.",
                CompletionText:
                "The blight recedes from Trammel! Accept this Arcane Circle deed—now we must trace the fracture across Ilshenar.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "thalor_yew",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 2,
                NextQuestId: "chain_virtues_03",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_virtues_01"]),
                Objectives:
                [
                    new KillObjectiveDefinition(
                        ObjectiveId: "virtues_02_kill",
                        Description: "Slay Evil Mages, Evil Mage Lords, or Elder Gazers",
                        TargetCount: 12,
                        TargetTypes: [typeof(EvilMage), typeof(EvilMageLord), typeof(ElderGazer)],
                        Waypoint: new QuestWaypoint(new Point3D(5395, 127, 0), Map.Trammel, "Shame", "Shame / Wind")
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "virtues_02_crystals",
                        Description: "Recover Corrupted Ley Crystals",
                        TargetCount: 6,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(EvilMage), typeof(EvilMageLord), typeof(ElderGazer)],
                        DropChance: 0.55,
                        DropItemName: "Corrupted Ley Crystal",
                        DropItemId: 0x1F19,
                        DropHue: 0x48C,
                        Waypoint: new QuestWaypoint(new Point3D(5395, 127, 0), Map.Trammel, "Shame", "Shame / Wind")
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "virtues_02_scrolls",
                        Description: "Scribe Recall Scrolls",
                        TargetCount: 5,
                        ItemType: typeof(RecallScroll),
                        RequirePlayerConstructed: true,
                        RequireExceptional: false
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 15500,
                    Tokens: 4600,
                    BritanniaDollars: 24,
                    RenownFaction: QuestFactionId.ArcaneCircle,
                    RenownAmount: 250,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Arcane Circle Deed", 0x14F0, 0x48C, _ => new ArcaneCircleDeed())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge,
                TimedTrialLimit: TimeSpan.FromMinutes(30)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_virtues_03",
                Title: "The Ilshenar Crossing",
                Summary: "Attune three Ilshenar Virtue Shrines and purge entropic foes inside Sorcerer's Dungeon.",
                LoreText:
                "The deepest roots cross beneath Ilshenar. Visit the Shrines of Honesty, Valor, and Humility in Ilshenar, then clear ten arcane horrors lurking inside Sorcerer's Dungeon.",
                CompletionText:
                "The circle is aligned—only the Shrine of Chaos remains torn open. Choose your arcane scroll and prepare to face the Herald of Entropy.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "thalor_yew",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 3,
                NextQuestId: "chain_virtues_04",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_virtues_02"]),
                Objectives:
                [
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "virtues_03_honesty",
                        Description: "Visit the Shrine of Honesty (Ilshenar)",
                        TargetLocation: new Point3D(720, 1356, -60),
                        TargetMap: Map.Ilshenar,
                        Radius: 8
                    ),
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "virtues_03_valor",
                        Description: "Visit the Shrine of Valor (Ilshenar)",
                        TargetLocation: new Point3D(527, 218, -44),
                        TargetMap: Map.Ilshenar,
                        Radius: 8
                    ),
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "virtues_03_humility",
                        Description: "Visit the Shrine of Humility (Ilshenar)",
                        TargetLocation: new Point3D(287, 1016, 0),
                        TargetMap: Map.Ilshenar,
                        Radius: 8
                    ),
                    new KillObjectiveDefinition(
                        ObjectiveId: "virtues_03_sorcerer",
                        Description: "Slay Arcane Daemons, Chaos Daemons, Liches, or Evil Mage Lords in Sorcerer's Dungeon",
                        TargetCount: 10,
                        TargetTypes: [typeof(ArcaneDaemon), typeof(ChaosDaemon), typeof(Lich), typeof(EvilMageLord)],
                        RequiredRegion: "Sorcerer's Dungeon",
                        RequiredMap: Map.Ilshenar,
                        Waypoint: new QuestWaypoint(new Point3D(428, 109, -28), Map.Ilshenar, "Sorcerer's Dungeon", "Sorcerer's Dungeon")
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 25000,
                    Tokens: 7800,
                    BritanniaDollars: 38,
                    RenownFaction: QuestFactionId.ArcaneCircle,
                    RenownAmount: 375,
                    ChoiceItems:
                    [
                        new QuestItemReward("115 Magery Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Magery, 115.0)),
                        new QuestItemReward("115 Evaluating Intelligence Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.EvalInt, 115.0)),
                        new QuestItemReward("115 Meditation Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Meditation, 115.0)),
                        new QuestItemReward("115 Spellweaving Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Spellweaving, 115.0))
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.NoFastTravel | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_virtues_04",
                Title: "Heart of Chaos",
                Summary: "Inspect the ley-rift at the Shrine of Chaos and banish Rift Boss Xar'veth, Herald of Entropy.",
                LoreText:
                "At the Shrine of Chaos in Trammel, Xar'veth tears at the knot binding all Eight Virtues. Touch the Fractured Ley-Rift Obelisk to pull him into the mortal plane and banish him from Britannia!",
                CompletionText:
                "The Eight Virtues breathe in harmony once more! Take this Tome of Nature—the sacred Druid Spellbook of our circle—and walk henceforth as Warden of the Eight Virtues.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "thalor_yew",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 4,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_virtues_03"]),
                Objectives:
                [
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "virtues_04_rift",
                        Description: "Inspect the Fractured Ley-Rift Obelisk at the Shrine of Chaos",
                        TargetLocation: new Point3D(1456, 854, 0),
                        TargetMap: Map.Trammel,
                        Radius: 8,
                        RequireInteractObject: true,
                        InteractObjectKey: "chaos_shrine_rift"
                    ),
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "virtues_04_boss",
                        Description: "Banish Xar'veth, Herald of Entropy at the Shrine of Chaos",
                        TargetCount: 1,
                        BossTypes: [typeof(ArcaneDaemon)],
                        CustomBossName: "Xar'veth, Herald of Entropy",
                        SpawnLocation: new Point3D(1456, 854, 0),
                        SpawnMap: Map.Trammel,
                        SpawnOnApproach: true,
                        BonusHitsScalar: 1.8
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 42000,
                    Tokens: 13000,
                    BritanniaDollars: 60,
                    RenownFaction: QuestFactionId.ArcaneCircle,
                    RenownAmount: 550,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "Tome of Nature (Druid Spellbook)",
                            0x0EFA,
                            0x48C,
                            _ => new Server.Items.DruidSpellbook()
                        ),
                        new QuestItemReward(
                            "Viridian Metal Dye Tub",
                            0x0FAB,
                            0x48C,
                            _ => new MetalDyeTub { Redyable = true, DyedHue = 0x48C }
                        )
                    ],
                    UnlockTitle: "Warden of the Eight Virtues"
                ),
                AllowedModifiers: QuestModifierFlags.Unassisted | QuestModifierFlags.Relentless | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );
    }

    private static void RegisterChain6TheCrimsonLedger()
    {
        const string chainId = "chain_crimson";

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_crimson_01",
                Title: "Port-to-Port Manifest",
                Summary: "Deliver Captain Vex's Sealed Spice Ledger to Vesper Docks and inspect the Moonglow shipping post.",
                LoreText:
                "Every empire runs on ledgers, friend—and the Shadow Syndicate keeps two sets. Carry this Sealed Spice Ledger to Quartermaster Vance on Vesper Docks, then check our Moonglow pier for late cargo.",
                CompletionText:
                "Right on schedule! You've got sea legs and quiet boots—now let's deal with the orcs taxing our overland wagons.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Journeyman,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "vex_buccden",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 1,
                NextQuestId: "chain_crimson_02",
                Prerequisites: null,
                Objectives:
                [
                    new DeliverParcelObjectiveDefinition(
                        ObjectiveId: "crimson_01_parcel",
                        Description: "Deliver the Sealed Spice Ledger to Quartermaster Vance at Vesper Docks",
                        ParcelName: "Sealed Spice Ledger",
                        ParcelItemId: 0x0FF0,
                        ParcelHue: 0x21,
                        RecipientName: "Quartermaster Vance",
                        RecipientRegion: "Vesper",
                        RecipientGiverId: "vesper_harbor_contact",
                        Waypoint: new QuestWaypoint(new Point3D(3013, 828, -3), Map.Trammel, "Vesper", "Vesper Docks")
                    ),
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "crimson_01_moonglow",
                        Description: "Check the shipping post at Moonglow Docks",
                        TargetLocation: new Point3D(4406, 1045, -2),
                        TargetMap: Map.Trammel,
                        Radius: 10,
                        TargetRegion: "Moonglow"
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 9000,
                    Tokens: 2200,
                    BritanniaDollars: 13,
                    RenownFaction: QuestFactionId.ShadowSyndicate,
                    RenownAmount: 150
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.NoFastTravel,
                TimedTrialLimit: TimeSpan.FromMinutes(20)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_crimson_02",
                Title: "Orcish Toll Collectors",
                Summary: "Raid Orc Cave to eliminate fifteen orcish highwaymen and recover six Stamped Merchant Crates.",
                LoreText:
                "The Orc Cave brutes hijacked two of our overland spice carts. Put down fifteen of them and haul back six Stamped Merchant Crates before they drink the inventory.",
                CompletionText:
                "Good haul! Take this Arrow Dip Tub for your trouble—next run takes you across the dark waters of Felucca.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "vex_buccden",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 2,
                NextQuestId: "chain_crimson_03",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_crimson_01"]),
                Objectives:
                [
                    new KillObjectiveDefinition(
                        ObjectiveId: "crimson_02_orcs",
                        Description: "Slay Orcs, Orc Captains, Orcish Lords, or Orc Brutes in Orc Cave",
                        TargetCount: 15,
                        TargetTypes: [typeof(Orc), typeof(OrcCaptain), typeof(OrcishLord), typeof(OrcBrute)],
                        RequiredRegion: "Orc Cave",
                        RequiredMap: Map.Trammel,
                        Waypoint: new QuestWaypoint(new Point3D(5137, 2014, 0), Map.Trammel, "Orc Cave", "Orc Cave")
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "crimson_02_crates",
                        Description: "Recover Stamped Merchant Crates in Orc Cave",
                        TargetCount: 6,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(Orc), typeof(OrcCaptain), typeof(OrcishLord), typeof(OrcBrute)],
                        DropRegion: "Orc Cave",
                        DropMap: Map.Trammel,
                        DropChance: 0.50,
                        DropItemName: "Stamped Merchant Crate",
                        DropItemId: 0x0E7E,
                        DropHue: 0x44,
                        Waypoint: new QuestWaypoint(new Point3D(5137, 2014, 0), Map.Trammel, "Orc Cave", "Orc Cave")
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 15000,
                    Tokens: 4200,
                    BritanniaDollars: 22,
                    RenownFaction: QuestFactionId.ShadowSyndicate,
                    RenownAmount: 250,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Arrow Dip Tub", 0x0FAB, 0x44, _ => new ArrowDipTub())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Unassisted,
                TimedTrialLimit: TimeSpan.FromMinutes(25)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_crimson_03",
                Title: "The Felucca Black Run",
                Summary: "Smuggle a Contraband Star-Sapphire Cask to Nujel'm Docks in Felucca without fast travel and clear six brigands.",
                LoreText:
                "Time to earn real coin. Cross into Felucca, keep your boots off recall portals, and haul this Contraband Star-Sapphire Cask to Sable the Fence at Nujel'm Docks—and silence six rival brigands or executioners along the way.",
                CompletionText:
                "Not a single sapphire lost on Felucca roads! Take five Dark Sapphires—and sharpen your steel for Dread Captain Kael.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "vex_buccden",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 3,
                NextQuestId: "chain_crimson_04",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_crimson_02"]),
                Objectives:
                [
                    new DeliverParcelObjectiveDefinition(
                        ObjectiveId: "crimson_03_cask",
                        Description: "Smuggle the Contraband Star-Sapphire Cask to Sable the Fence at Felucca Nujel'm Docks",
                        ParcelName: "Contraband Star-Sapphire Cask",
                        ParcelItemId: 0x0E77,
                        ParcelHue: 0x489,
                        RecipientName: "Sable the Fence",
                        RecipientRegion: "Nujel'm",
                        RecipientGiverId: "nujelm_fence",
                        RequireNoFastTravel: true,
                        Waypoint: new QuestWaypoint(new Point3D(3803, 1279, 5), Map.Felucca, "Nujel'm", "Felucca Nujel'm Docks")
                    ),
                    new KillObjectiveDefinition(
                        ObjectiveId: "crimson_03_brigands",
                        Description: "Eliminate Brigands or Executioners",
                        TargetCount: 6,
                        TargetTypes: [typeof(Brigand), typeof(Executioner)],
                        Waypoint: new QuestWaypoint(new Point3D(2071, 2855, -3), Map.Felucca, "Trinsic", "Felucca Trade Roads")
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 30000,
                    Tokens: 8500,
                    BritanniaDollars: 44,
                    RenownFaction: QuestFactionId.ShadowSyndicate,
                    RenownAmount: 400,
                    GuaranteedItems:
                    [
                        new QuestItemReward("5x Dark Sapphire", 0x3192, 0x489, _ => new DarkSapphire(5))
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.NoFastTravel | QuestModifierFlags.Relentless,
                TimedTrialLimit: TimeSpan.FromMinutes(30)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_crimson_04",
                Title: "Sinking the Rival Captain",
                Summary: "Hunt Dread Captain Kael outside Felucca Fire Entrance near Serpent's Hold and claim his Crimson Master Seal.",
                LoreText:
                "Dread Captain Kael has been raiding Syndicate ships from the cliffs outside Felucca's Fire Dungeon entrance near Serpent's Hold. Meet him in open steel, put him down, and bring back his Crimson Master Seal.",
                CompletionText:
                "Kael's fleet is scattered to the four winds! Raise a glass, Lord of the Black Tides—this Commodity Deed Box and Crimson Dye Tub are yours.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "vex_buccden",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 4,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_crimson_03"]),
                Objectives:
                [
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "crimson_04_kael",
                        Description: "Eliminate Dread Captain Kael at Felucca Fire Entrance",
                        TargetCount: 1,
                        BossTypes: [typeof(Executioner)],
                        CustomBossName: "Dread Captain Kael",
                        SpawnLocation: new Point3D(2923, 3406, 8),
                        SpawnMap: Map.Felucca,
                        SpawnOnApproach: true,
                        BonusHitsScalar: 2.2
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "crimson_04_seal",
                        Description: "Claim the Crimson Master Seal in Felucca",
                        TargetCount: 1,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(Executioner)],
                        DropMap: Map.Felucca,
                        DropChance: 1.0,
                        DropItemName: "Crimson Master Seal",
                        DropItemId: 0x1F19,
                        DropHue: 0x21,
                        Waypoint: new QuestWaypoint(new Point3D(2923, 3406, 8), Map.Felucca, "Serpent's Hold", "Felucca Fire Entrance")
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 52000,
                    Tokens: 14500,
                    BritanniaDollars: 66,
                    RenownFaction: QuestFactionId.ShadowSyndicate,
                    RenownAmount: 600,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Commodity Deed Box", 0x09AA, 0x482, _ => new CommodityDeedBox()),
                        new QuestItemReward(
                            "Crimson Metal Dye Tub",
                            0x0FAB,
                            0x21,
                            _ => new MetalDyeTub { Redyable = true, DyedHue = 0x21 }
                        )
                    ],
                    UnlockTitle: "Lord of the Black Tides"
                ),
                AllowedModifiers: QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );
    }

    private static void RegisterChain7EchoesOfKhaldun()
    {
        const string chainId = "chain_khaldun";

        var khaldunWp = new QuestWaypoint(new Point3D(5571, 1302, 0), Map.Felucca, "Khaldun", "Khaldun Level 1");
        var doomWp = new QuestWaypoint(new Point3D(470, 95, -1), Map.Malas, "Doom", "Doom Lamp Room");
        var gauntletWp = new QuestWaypoint(new Point3D(433, 331, -2), Map.Malas, "Doom Gauntlet", "Doom Gauntlet");

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_khaldun_01",
                Title: "The First Expedition's Trail",
                Summary: "Inspect Lysander's journal inside Felucca Khaldun and recover five Torn Expedition Folios.",
                LoreText:
                "My colleague Dr. Marcus Vance followed the journals of Lysander Gathenwale into Felucca's Khaldun and vanished. Inspect Lysander's camp journal inside Level 1 and recover five Torn Expedition Folios from the zealots stalking those corridors.",
                CompletionText:
                "Marcus is alive, trapped in the deep shadow halls! Take this treasure map and lockpicks, then ride back to Khaldun to bring him out.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "elena_museum",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 1,
                NextQuestId: "chain_khaldun_02",
                Prerequisites: null,
                Objectives:
                [
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "khaldun_01_journal",
                        Description: "Inspect Lysander's Weatherworn Journal in Khaldun",
                        TargetLocation: new Point3D(5571, 1302, 0),
                        TargetMap: Map.Felucca,
                        Radius: 10,
                        TargetRegion: "Khaldun",
                        RequireInteractObject: true,
                        InteractObjectKey: "khaldun_camp_journal"
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "khaldun_01_folios",
                        Description: "Recover Torn Expedition Folios in Khaldun",
                        TargetCount: 5,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(KhaldunZealot), typeof(KhaldunSummoner), typeof(SpectralArmour), typeof(Cursed)],
                        DropRegion: "Khaldun",
                        DropMap: Map.Felucca,
                        DropChance: 0.50,
                        DropItemName: "Torn Expedition Folio",
                        DropItemId: 0x0FEF,
                        DropHue: 0x455,
                        Waypoint: khaldunWp
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 18500,
                    Tokens: 5500,
                    BritanniaDollars: 28,
                    RenownFaction: QuestFactionId.DelversLeague,
                    RenownAmount: 275,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Level 4 Treasure Map", 0x14EC, 0, _ => new TreasureMap(4, Map.Trammel)),
                        new QuestItemReward("25x Lockpicks", 0x14FC, 0, _ => new Lockpick(25))
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless,
                TimedTrialLimit: TimeSpan.FromMinutes(30)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_khaldun_02",
                Title: "Names Carved in Bone",
                Summary: "Break the Khaldun cultists and escort archaeologist Dr. Marcus Vance on foot out to the Khaldun exit.",
                LoreText:
                "Dr. Vance is pinned down in Khaldun's inner vaults. Cut down twelve zealots, summoners, or bone knights, then escort Marcus back to the Khaldun exit on foot—no recall magic works within those cursed walls.",
                CompletionText:
                "Marcus brought out an obsidian rubbing pointing straight to Malas's Dungeon Doom! Take this Level 5 map and prepare to cross the ferry.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "elena_museum",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 2,
                NextQuestId: "chain_khaldun_03",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_khaldun_01"]),
                Objectives:
                [
                    new KillObjectiveDefinition(
                        ObjectiveId: "khaldun_02_kill",
                        Description: "Slay Khaldun cultists and undead in Khaldun",
                        TargetCount: 12,
                        TargetTypes: [typeof(KhaldunZealot), typeof(KhaldunSummoner), typeof(AncientLich), typeof(BoneKnight)],
                        RequiredRegion: "Khaldun",
                        RequiredMap: Map.Felucca,
                        Waypoint: khaldunWp
                    ),
                    new DungeonRescueEscortObjectiveDefinition(
                        ObjectiveId: "khaldun_02_escort",
                        Description: "Escort Dr. Marcus Vance out of Khaldun without portals",
                        CaptiveName: "Dr. Marcus Vance",
                        CaptiveTitle: "the Trapped Archaeologist",
                        CaptiveSpawn: new Point3D(5450, 1370, 0),
                        DungeonMap: Map.Felucca,
                        DungeonRegion: "Khaldun",
                        AllowedDungeonRegions: ["Khaldun"],
                        ExitZoneCenter: new Point3D(5571, 1302, 0),
                        ExitZoneRadius: 10,
                        CaptiveHits: 800,
                        CaptiveOutfitPreset: 4
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 29000,
                    Tokens: 9200,
                    BritanniaDollars: 45,
                    RenownFaction: QuestFactionId.DelversLeague,
                    RenownAmount: 425,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Level 5 Treasure Map", 0x14EC, 0, _ => new TreasureMap(5, Map.Trammel))
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.Relentless | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_khaldun_03",
                Title: "The Sunken Vault of Doom",
                Summary: "Reach the Doom Lamp Room in Malas, slay twelve Doom guardians, and gather four Obsidian Reliquary Shards.",
                LoreText:
                "The final cipher lies beyond the Golden Skull ferry in Malas's Dungeon Doom. Survey the Lamp Room, destroy twelve bone demons, flesh golems, devourers, or lich lords, and recover four Obsidian Reliquary Shards.",
                CompletionText:
                "These shards unlock the true history of the Gauntlet! Take these weapon recycling tokens—only the Dark Father himself stands between us and the archive's crown jewel.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "elena_museum",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 3,
                NextQuestId: "chain_khaldun_04",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_khaldun_02"]),
                Objectives:
                [
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "khaldun_03_lamp",
                        Description: "Reach the Doom Lamp Room in Malas",
                        TargetLocation: new Point3D(470, 95, -1),
                        TargetMap: Map.Malas,
                        Radius: 10,
                        TargetRegion: "Doom"
                    ),
                    new KillObjectiveDefinition(
                        ObjectiveId: "khaldun_03_kill",
                        Description: "Slay Bone Demons, Flesh Golems, Devourers, or Lich Lords in Doom",
                        TargetCount: 12,
                        TargetTypes: [typeof(BoneDemon), typeof(FleshGolem), typeof(Devourer), typeof(LichLord)],
                        RequiredRegion: "Doom",
                        RequiredMap: Map.Malas,
                        Waypoint: doomWp
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "khaldun_03_shards",
                        Description: "Collect Obsidian Reliquary Shards in Doom",
                        TargetCount: 4,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(BoneDemon), typeof(FleshGolem), typeof(Devourer), typeof(LichLord)],
                        DropRegion: "Doom",
                        DropMap: Map.Malas,
                        DropChance: 0.50,
                        DropItemName: "Obsidian Reliquary Shard",
                        DropItemId: 0x1F19,
                        DropHue: 0x455,
                        Waypoint: doomWp
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 40000,
                    Tokens: 13000,
                    BritanniaDollars: 58,
                    RenownFaction: QuestFactionId.DelversLeague,
                    RenownAmount: 500,
                    GuaranteedItems:
                    [
                        new QuestItemReward("7,500x Weapon Recycling Tokens", 0x0EED, 0x482, _ => new WeaponRecyclingToken(7500))
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.Relentless | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(40)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_khaldun_04",
                Title: "The Gauntlet of the Dark Father",
                Summary: "Enter the Doom Gauntlet in Malas and vanquish both a Gauntlet Guardian and the Dark Father himself.",
                LoreText:
                "Step into the Doom Gauntlet of Malas! Vanquish at least one of its dread guardians and topple the Dark Father so the Royal Reliquary can seal the Khaldun dossier forever.",
                CompletionText:
                "You conquered the Dark Father! Accept the title Relic Hunter of Khaldun, this Level 6 Malas map, an Exalted Stat Cap Scroll, and your choice of weapon service deed.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Legendary,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "elena_museum",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 4,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_khaldun_03"]),
                Objectives:
                [
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "khaldun_04_guardian",
                        Description: "Defeat a Doom Gauntlet Guardian",
                        TargetCount: 1,
                        BossTypes: [typeof(DarknightCreeper), typeof(FleshRenderer), typeof(Impaler), typeof(ShadowKnight)],
                        RequiredRegion: "Doom Gauntlet",
                        Waypoint: gauntletWp
                    ),
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "khaldun_04_darkfather",
                        Description: "Defeat the Dark Father (Demon Knight) in Doom Gauntlet",
                        TargetCount: 1,
                        BossTypes: [typeof(DemonKnight)],
                        RequiredRegion: "Doom Gauntlet",
                        Waypoint: gauntletWp
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 68000,
                    Tokens: 22000,
                    BritanniaDollars: 95,
                    RenownFaction: QuestFactionId.DelversLeague,
                    RenownAmount: 750,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Level 6 Malas Treasure Map", 0x14EC, 0, _ => new TreasureMap(6, Map.Malas)),
                        new QuestItemReward("Exalted Stat Cap Scroll (+10)", 0x14F0, 0x481, _ => new StatCapScroll(235))
                    ],
                    ChoiceItems:
                    [
                        new QuestItemReward("Weapon Relayer Deed", 0x14F0, 0x482, _ => new WeaponRelayerDeed()),
                        new QuestItemReward("Weapon Change Deed", 0x14F0, 0x482, _ => new WeaponChangeDeed())
                    ],
                    UnlockTitle: "Relic Hunter of Khaldun"
                ),
                AllowedModifiers: QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(45)
            )
        );
    }

    private static void RegisterChain8TheTrialsOfBritannia()
    {
        const string chainId = "chain_trials";

        var destardWp = new QuestWaypoint(new Point3D(5137, 986, 5), Map.Trammel, "Destard", "Destard Level 3");
        var hythlothWp = new QuestWaypoint(new Point3D(6059, 89, 24), Map.Trammel, "Hythloth", "Hythloth Level 4");
        var bloodWp = new QuestWaypoint(new Point3D(2114, 834, -28), Map.Ilshenar, "Blood Dungeon", "Ilshenar Blood Dungeon");
        var dojoWp = new QuestWaypoint(new Point3D(977, 218, 23), Map.Tokuno, "Fan Dancer's Dojo", "Fan Dancer's Dojo");
        var yomotsuWp = new QuestWaypoint(new Point3D(259, 785, 64), Map.Tokuno, "Yomotsu Mines", "Yomotsu Mines");
        var gauntletWp = new QuestWaypoint(new Point3D(433, 331, -2), Map.Malas, "Doom Gauntlet", "Champion Spawns / Doom Gauntlet");

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_trials_01",
                Title: "Trial I — Scales of the Elder Wyrm",
                Summary: "Slay two Ancient Wyrms or Shadow Wyrms in Destard and claim two Elder Wyrm Hearts.",
                LoreText:
                "Only champions tested against every facet may stand for the Trials of Britannia. Begin in Destard: fell two Ancient Wyrms or Shadow Wyrms and bring back their Elder Wyrm Hearts. Add Trial Modifiers if you dare multiply your spoils!",
                CompletionText:
                "First trial passed in fire and wing! Ready your wards—the Abyssal Crucible awaits in Hythloth and Ilshenar.",
                Category: QuestCategory.PinnacleBoss,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "valerius_trials",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 1,
                NextQuestId: "chain_trials_02",
                Prerequisites: null,
                Objectives:
                [
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "trials_01_wyrms",
                        Description: "Slay Ancient Wyrms or Shadow Wyrms in Destard",
                        TargetCount: 2,
                        BossTypes: [typeof(AncientWyrm), typeof(ShadowWyrm)],
                        RequiredRegion: "Destard",
                        Waypoint: destardWp
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "trials_01_hearts",
                        Description: "Claim Elder Wyrm Hearts in Destard",
                        TargetCount: 2,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(AncientWyrm), typeof(ShadowWyrm)],
                        DropRegion: "Destard",
                        DropMap: Map.Trammel,
                        DropChance: 1.0,
                        DropItemName: "Elder Wyrm Heart",
                        DropItemId: 0x0F91,
                        DropHue: 0x21,
                        Waypoint: destardWp
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 35000,
                    Tokens: 10500,
                    BritanniaDollars: 48,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 350
                ),
                AllowedModifiers: QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_trials_02",
                Title: "Trial II — The Abyssal Crucible",
                Summary: "Defeat two Balrons in Hythloth and six Blood Elementals in Ilshenar's Blood Dungeon.",
                LoreText:
                "For the second trial, strike the abyssal lords across two facets: slay two Balrons in Hythloth Level 4 and six Blood Elementals inside Ilshenar's Blood Dungeon.",
                CompletionText:
                "Neither hellfire nor blood magic slowed your blade! Take this Weapon Level Deed and set sail for the Tokuno Islands.",
                Category: QuestCategory.PinnacleBoss,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "valerius_trials",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 2,
                NextQuestId: "chain_trials_03",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_trials_01"]),
                Objectives:
                [
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "trials_02_balrons",
                        Description: "Slay Balrons in Hythloth",
                        TargetCount: 2,
                        BossTypes: [typeof(Balron)],
                        RequiredRegion: "Hythloth",
                        Waypoint: hythlothWp
                    ),
                    new KillObjectiveDefinition(
                        ObjectiveId: "trials_02_blood",
                        Description: "Slay Blood Elementals in Ilshenar's Blood Dungeon",
                        TargetCount: 6,
                        TargetTypes: [typeof(BloodElemental)],
                        RequiredRegion: "Blood Dungeon",
                        RequiredMap: Map.Ilshenar,
                        Waypoint: bloodWp
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 46000,
                    Tokens: 14500,
                    BritanniaDollars: 62,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 450,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Weapon Level Deed", 0x14F0, 0x482, _ => new WeaponLevelDeed())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(40)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_trials_03",
                Title: "Trial III — Shadows of the East",
                Summary: "Purge Fan Dancer's Dojo and Yomotsu Mines, then defeat Rift Boss Kurogane the Shogun's Bane.",
                LoreText:
                "In the eastern reaches of Tokuno, ancient blades still test the worthy. Defeat ten foes in Fan Dancer's Dojo, ten Yomotsu elders or priests from the mines, and strike down the rift warlord Kurogane the Shogun's Bane!",
                CompletionText:
                "The eastern warlord kneels! Claim your choice of 115 Power Scroll—next, the Champions of the Shards await.",
                Category: QuestCategory.PinnacleBoss,
                Tier: QuestTier.Legendary,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "valerius_trials",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 3,
                NextQuestId: "chain_trials_04",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_trials_02"]),
                Objectives:
                [
                    // Fan Dancer's Dojo spans Tokuno entrance and Malas interior, so keep RequiredMap null.
                    new KillObjectiveDefinition(
                        ObjectiveId: "trials_03_dojo",
                        Description: "Slay Fan Dancers or Oni in Fan Dancer's Dojo",
                        TargetCount: 10,
                        TargetTypes: [typeof(FanDancer), typeof(Oni)],
                        RequiredRegion: "Fan Dancer's Dojo",
                        RequiredMap: null,
                        Waypoint: dojoWp
                    ),
                    // Yomotsu Mines interior lives on Malas while the entrance is on Tokuno, so match by creature types.
                    new KillObjectiveDefinition(
                        ObjectiveId: "trials_03_yomotsu",
                        Description: "Slay Yomotsu Elders or Yomotsu Priests",
                        TargetCount: 10,
                        TargetTypes: [typeof(YomotsuElder), typeof(YomotsuPriest)],
                        RequiredRegion: null,
                        RequiredMap: null,
                        Waypoint: yomotsuWp
                    ),
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "trials_03_kurogane",
                        Description: "Defeat Kurogane the Shogun's Bane at Fan Dancer's Dojo",
                        TargetCount: 1,
                        BossTypes: [typeof(Oni)],
                        CustomBossName: "Kurogane the Shogun's Bane",
                        SpawnLocation: new Point3D(977, 218, 23),
                        SpawnMap: Map.Tokuno,
                        RequiredRegion: "Fan Dancer's Dojo",
                        SpawnOnApproach: true,
                        BonusHitsScalar: 2.0
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 58000,
                    Tokens: 18500,
                    BritanniaDollars: 78,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 550,
                    ChoiceItems:
                    [
                        new QuestItemReward("115 Swordsmanship Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Swords, 115.0)),
                        new QuestItemReward("115 Archery Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Archery, 115.0)),
                        new QuestItemReward("115 Magery Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Magery, 115.0)),
                        new QuestItemReward("115 Chivalry Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Chivalry, 115.0)),
                        new QuestItemReward("115 Bushido Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Bushido, 115.0)),
                        new QuestItemReward("115 Necromancy Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Necromancy, 115.0))
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(45)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_trials_04",
                Title: "Trial IV — Champions of the Shards",
                Summary: "Defeat two Shard Champions (Barracoon, Mephitis, Neira, Rikktor, Semidar, Lord Oaks, Serado, Ilhenir, Demon Knight, or Skeletal Dragon).",
                LoreText:
                "Few mortals ever topple the true overlords of the shard. Slay any two Champion Spawn Lords—or prove your might against the Demon Knight and Skeletal Dragon—and claim a 120 Legendary Power Scroll.",
                CompletionText:
                "Two shard overlords fallen before a single hero! Claim your 120 Power Scroll—now step forward for the final reckoning.",
                Category: QuestCategory.PinnacleBoss,
                Tier: QuestTier.Legendary,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "valerius_trials",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 4,
                NextQuestId: "chain_trials_05",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_trials_03"]),
                Objectives:
                [
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "trials_04_champions",
                        Description: "Defeat Shard Champions, Demon Knights, or Skeletal Dragons",
                        TargetCount: 2,
                        BossTypes:
                        [
                            typeof(Barracoon),
                            typeof(Mephitis),
                            typeof(Neira),
                            typeof(Rikktor),
                            typeof(Semidar),
                            typeof(LordOaks),
                            typeof(Serado),
                            typeof(Ilhenir),
                            typeof(DemonKnight),
                            typeof(SkeletalDragon)
                        ],
                        Waypoint: gauntletWp
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 85000,
                    Tokens: 28000,
                    BritanniaDollars: 110,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 750,
                    ChoiceItems:
                    [
                        new QuestItemReward("120 Swordsmanship Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Swords, 120.0)),
                        new QuestItemReward("120 Archery Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Archery, 120.0)),
                        new QuestItemReward("120 Magery Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Magery, 120.0)),
                        new QuestItemReward("120 Chivalry Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Chivalry, 120.0)),
                        new QuestItemReward("120 Animal Taming Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.AnimalTaming, 120.0)),
                        new QuestItemReward("120 Necromancy Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Necromancy, 120.0))
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(45)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_trials_05",
                Title: "Trial V — The Sovereign's Reckoning",
                Summary: "Enter the Starroom of Terathan Keep and vanquish The Echo of Mondain (or the Harrower) in the ultimate pinnacle trial.",
                LoreText:
                "This is the pinnacle of Britannia. Step into the Starroom beneath Terathan Keep to summon The Echo of Mondain—or fell the Harrower himself! Stack Trial Modifiers for legendary payouts, and claim the Sovereign's Aegis.",
                CompletionText:
                "All of Sosaria bows to your victory! Receive the Aegis of the Trials, an Ultimate +25 Stat Cap Scroll, a Ten-Level Weapon Boost Deed, and the eternal title Sovereign Champion of Britannia!",
                Category: QuestCategory.PinnacleBoss,
                Tier: QuestTier.Legendary,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "valerius_trials",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 5,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_trials_04"]),
                Objectives:
                [
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "trials_05_pinnacle",
                        Description: "Defeat The Echo of Mondain in Terathan Keep Starroom (or the Harrower)",
                        TargetCount: 1,
                        BossTypes: [typeof(DemonKnight), typeof(Harrower)],
                        CustomBossName: "The Echo of Mondain",
                        SpawnLocation: new Point3D(5139, 1767, 0),
                        SpawnMap: Map.Trammel,
                        RequiredRegion: "Terathan Keep",
                        SpawnOnApproach: true,
                        BonusHitsScalar: 2.5
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 150000,
                    Tokens: 45000,
                    BritanniaDollars: 150,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 1000,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Aegis of the Trials", 0x1515, 0x8A5, _ => new AegisOfTheTrials()),
                        new QuestItemReward("Ultimate Stat Cap Scroll (+25)", 0x14F0, 0x481, _ => new StatCapScroll(250)),
                        new QuestItemReward("Weapon Level Boost Deed (+10)", 0x14F0, 0x482, _ => new WeaponLevelBoostDeed())
                    ],
                    UnlockTitle: "Sovereign Champion of Britannia"
                ),
                AllowedModifiers: QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(45)
            )
        );
    }

    private static Bag CreateDruidReagentPack(int amountEach)
    {
        var bag = new Bag
        {
            Name = $"Druid Reagent Starter Pack ({amountEach}x each)",
            Hue = 0x48C
        };

        bag.DropItem(new SpringWater(amountEach));
        bag.DropItem(new PetrifiedWood(amountEach));
        bag.DropItem(new DestroyingAngel(amountEach));
        bag.DropItem(new FertileDirt(amountEach));
        bag.DropItem(new DeadWood(amountEach));
        return bag;
    }
}
