using System;
using Server.Engines.BioEngineering;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class UoexClassicQuests
{
    public static void RegisterAll()
    {
        RegisterPlacements();
        RegisterRatApprentice();
        RegisterDyingWish();
        RegisterSolenWarrior();
        RegisterDebrasLostCrafts();
        RegisterCrystalFreighting();
    }

    private static void RegisterPlacements()
    {
        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "joe_apprentice",
                "Joe the Apprentice",
                "the Apprentice",
                new Point3D(1845, 2838, 0),
                Map.Trammel,
                QuestFactionId.WildsWardens,
                Female: false,
                Hue: 0x83EA,
                OutfitPreset: 7
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "samus_mcnealson",
                "Samus McNealson",
                "the Ailing Gravedigger",
                new Point3D(3746, 2175, 20),
                Map.Trammel,
                QuestFactionId.OrderOfTrinsic,
                Female: false,
                Hue: 0x83EC,
                OutfitPreset: 7
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "solen_warrior_giver",
                "Chitinous Vanguard",
                "the Solen Emissary",
                new Point3D(5774, 1896, 20),
                Map.Trammel,
                QuestFactionId.WildsWardens,
                Female: false,
                Hue: 0x455,
                OutfitPreset: 4
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "debra_artificer",
                "Debra the Artificer",
                "the Arcane Artificer",
                new Point3D(1415, 1701, 0),
                Map.Trammel,
                QuestFactionId.ArcaneCircle,
                Female: true,
                Hue: 0x83EA,
                OutfitPreset: 5
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "bram_minoc_fel",
                "Foreman Bram",
                "the Crystal Foreman",
                new Point3D(2583, 528, 15),
                Map.Felucca,
                QuestFactionId.ShadowSyndicate,
                Female: false,
                Hue: 0x83EB,
                OutfitPreset: 2
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "cora_light_wizard",
                "Cora the Light Wizard",
                "the Light Wizard",
                new Point3D(1414, 3816, 0),
                Map.Felucca,
                QuestFactionId.ShadowSyndicate,
                Female: true,
                Hue: 0x83EA,
                OutfitPreset: 5
            )
        );

        QuestRegistry.RegisterInspectablePlacement(
            new QuestInspectablePlacement(
                "solen_charge_node",
                "Humming Solen Resonance Crystal",
                0x1F19,
                0x489,
                new Point3D(1589, 2485, 5),
                Map.Trammel,
                "The Solen coil drinks deeply from the Shrine of Spirituality and hums with bound translocation magic."
            )
        );

        QuestRegistry.RegisterInspectablePlacement(
            new QuestInspectablePlacement(
                "debra_ransacked_camp",
                "Debra's Ransacked Satchel",
                0x0E76,
                0x21,
                new Point3D(1298, 1080, 0),
                Map.Trammel,
                "Tracks of muddy boots and claw prints drag Debra's missing Spell Caster's Keys straight into Despise."
            )
        );
    }

    private static void RegisterRatApprentice()
    {
        var storehouseWaypoint = new QuestWaypoint(
            new Point3D(1862, 2838, 0),
            Map.Trammel,
            "Trinsic",
            "Joe's East Storehouse"
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "uoex_rat_apprentice",
                Title: "Joe the Apprentice (The Rat Quest)",
                Summary: "Clear oversized rats from Joe's east storehouse and gather plagued rat tails for bio-organic scraps.",
                LoreText:
                "Psst! New in town, eh? My master left me to sweep out the east storehouse—just due east of here, mind you, NOT south!—and the blessed place is crawling with oversized rats chewing on bio-alchemical scraps. Clear 'em out and scoop up every tail and ounce of organic matter they drop!",
                CompletionText:
                "Ha! You cleared the rafters clean! Take these bio-organics and starter reagents—fill up a set of Spell Caster's Keys when you get your hands on one!",
                Category: QuestCategory.UoexClassic,
                Tier: QuestTier.Novice,
                Repeatability: QuestRepeatability.Cooldown,
                Cooldown: TimeSpan.FromMinutes(30),
                GiverId: "joe_apprentice",
                TurnInGiverId: null,
                ChainId: null,
                ChainStage: 0,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(MaxAccountAgeDays: 21),
                Objectives:
                [
                    new KillObjectiveDefinition(
                        ObjectiveId: "slay_rats",
                        Description: "Slay Giant Rats or Sewer Rats",
                        TargetCount: 12,
                        TargetTypes: [typeof(GiantRat), typeof(SewerRat)],
                        Waypoint: storehouseWaypoint
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "rat_tails",
                        Description: "Collect Plagued Rat Tails",
                        TargetCount: 8,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(GiantRat), typeof(SewerRat)],
                        DropChance: 0.75,
                        DropItemName: "Plagued Rat Tail",
                        DropItemId: 0x0DF8,
                        DropHue: 0x455,
                        DirectToBackpack: true,
                        ConsumeOnTurnIn: true,
                        Waypoint: storehouseWaypoint
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 3000,
                    Tokens: 600,
                    BritanniaDollars: 4,
                    RenownFaction: QuestFactionId.WildsWardens,
                    RenownAmount: 75,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "25x Bio-Organic Matter",
                            0x0E24,
                            0x489,
                            _ => new BioOrganicMatter(25)
                        ),
                        new QuestItemReward(
                            "Starter Magery Reagent Pack (30x each)",
                            0x0E76,
                            0x489,
                            _ => CreateMageryReagentPack(30)
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Unassisted,
                TimedTrialLimit: TimeSpan.FromMinutes(15)
            )
        );
    }

    private static void RegisterDyingWish()
    {
        var graveyardWaypoint = new QuestWaypoint(
            new Point3D(1384, 1497, 10),
            Map.Trammel,
            "Britain Graveyard",
            "Britain Graveyard"
        );

        var spiderWaypoint = new QuestWaypoint(
            new Point3D(5456, 1863, 0),
            Map.Trammel,
            "Covetous",
            "Covetous Level 1"
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "uoex_dying_wish",
                Title: "A Dying Wish",
                Summary: "Gather barrow ichor, arachnid fangs, ginseng, and garlic to brew a restorative draught for Samus McNealson.",
                LoreText:
                "Cough... forgive an old man's tremor, traveler. A grave-rot curse eats at my lungs, and the healers say only a bitter draught of barrow ichor, spider venom, and wild healing herbs can buy me another sunrise. Bring them, and my gravedigger's spade—and whatever strange relics I unearthed—are yours.",
                CompletionText:
                "By the Virtues, the chill in my chest is already easing! Take my gravedigger's spade and this old keepsake bundle—use them well in the barrows.",
                Category: QuestCategory.UoexClassic,
                Tier: QuestTier.Journeyman,
                Repeatability: QuestRepeatability.Cooldown,
                Cooldown: TimeSpan.FromHours(24),
                GiverId: "samus_mcnealson",
                TurnInGiverId: null,
                ChainId: null,
                ChainStage: 0,
                NextQuestId: null,
                Prerequisites: null,
                Objectives:
                [
                    new FetchObjectiveDefinition(
                        ObjectiveId: "grave_ichor",
                        Description: "Collect Vials of Grave Ichor from undead",
                        TargetCount: 6,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(Zombie), typeof(Ghoul), typeof(Mummy), typeof(Skeleton)],
                        DropChance: 0.60,
                        DropItemName: "Vial of Grave Ichor",
                        DropItemId: 0x0E24,
                        DropHue: 0x455,
                        DirectToBackpack: true,
                        ConsumeOnTurnIn: true,
                        Waypoint: graveyardWaypoint
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "venom_fangs",
                        Description: "Collect Venomous Fangs from spiders or scorpions",
                        TargetCount: 4,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(GiantSpider), typeof(DreadSpider), typeof(Scorpion)],
                        DropChance: 0.55,
                        DropItemName: "Venomous Fang",
                        DropItemId: 0x0F78,
                        DropHue: 0x44,
                        DirectToBackpack: true,
                        ConsumeOnTurnIn: true,
                        Waypoint: spiderWaypoint
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "fetch_ginseng",
                        Description: "Bring Ginseng",
                        TargetCount: 25,
                        ItemType: typeof(Ginseng),
                        ConsumeOnTurnIn: true
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "fetch_garlic",
                        Description: "Bring Garlic",
                        TargetCount: 25,
                        ItemType: typeof(Garlic),
                        ConsumeOnTurnIn: true
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 8500,
                    Tokens: 2000,
                    BritanniaDollars: 12,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 150,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "Gravedigger's Shovel (10–20 uses)",
                            0x0F39,
                            0x455,
                            _ => new GravediggersShovel()
                        ),
                        new QuestItemReward(
                            "Samus's Barrow Keepsake (25% Bloody Pentagram Deed)",
                            0x14F0,
                            0x21,
                            _ => CreateSamusRelicRoll()
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(25)
            )
        );
    }

    private static void RegisterSolenWarrior()
    {
        var solenWaypoint = new QuestWaypoint(
            new Point3D(5774, 1896, 20),
            Map.Trammel,
            "Solen Hives",
            "Solen Hives Central"
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "uoex_solen_warrior",
                Title: "Quest of the Solen Warrior",
                Summary: "Honor the Solen Matriarch with zoogi fungus, thin rival Solen forces, and charge the Solen coil at the Shrine of Spirituality.",
                LoreText:
                "*Click-clack!* Outsider! The rival colony grows bold, and our diggers uncovered a humming crystal coil we cannot fathom. Bring zoogi fungus to honor our Matriarch, thin the rival workers and warriors, and carry this coil to the Shrine of Spirituality to awaken its binding magic!",
                CompletionText:
                "*Click-clack!* The coil sings with the Shrine's light! Take this Bracelet of Sha'am and translocation powder—walk safely across the tunnels, friend of the hive.",
                Category: QuestCategory.UoexClassic,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "solen_warrior_giver",
                TurnInGiverId: null,
                ChainId: null,
                ChainStage: 0,
                NextQuestId: null,
                Prerequisites: null,
                Objectives:
                [
                    new FetchObjectiveDefinition(
                        ObjectiveId: "zoogi_fungus",
                        Description: "Bring Zoogi Fungus",
                        TargetCount: 10,
                        ItemType: typeof(ZoogiFungus),
                        ConsumeOnTurnIn: true,
                        Waypoint: solenWaypoint
                    ),
                    // Solen Hives has no dedicated region polygon in regions.json, so scope by Trammel map + Solen types.
                    new KillObjectiveDefinition(
                        ObjectiveId: "thin_solen",
                        Description: "Slay Solen Workers and Warriors",
                        TargetCount: 15,
                        TargetTypes:
                        [
                            typeof(RedSolenWorker),
                            typeof(RedSolenWarrior),
                            typeof(BlackSolenWorker),
                            typeof(BlackSolenWarrior)
                        ],
                        RequiredRegion: null,
                        RequiredMap: Map.Trammel,
                        Waypoint: solenWaypoint
                    ),
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "charge_solen_coil",
                        Description: "Charge the Solen Coil at the Shrine of Spirituality",
                        TargetLocation: new Point3D(1589, 2485, 5),
                        TargetMap: Map.Trammel,
                        Radius: 6,
                        RequireInteractObject: true,
                        InteractObjectKey: "solen_charge_node"
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 16000,
                    Tokens: 4500,
                    BritanniaDollars: 24,
                    RenownFaction: QuestFactionId.WildsWardens,
                    RenownAmount: 250,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "Bracelet of Sha'am (20/20 Charges)",
                            0x1086,
                            0x489,
                            _ => new BraceletOfBinding
                            {
                                Name = "Bracelet of Sha'am",
                                Inscription = "Sha'am",
                                Charges = 20
                            }
                        ),
                        new QuestItemReward(
                            "15x Powder of Translocation",
                            0x26B8,
                            0,
                            _ => new PowderOfTranslocation(15)
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.NoFastTravel | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(25)
            )
        );
    }

    private static void RegisterDebrasLostCrafts()
    {
        var despiseWaypoint = new QuestWaypoint(
            new Point3D(5501, 570, 59),
            Map.Trammel,
            "Despise",
            "Despise Level 1"
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "uoex_debras_lost_crafts",
                Title: "Debra's Lost Crafts",
                Summary: "Track Debra's ransacked camp outside Despise and recover her missing Spell Caster's Keys from dungeon thieves.",
                LoreText:
                "Oh, thank the Virtues! I was organizing a masterwork set of Spell Caster's Keys near Despise when brigands and cave-dwellers scattered my pack! If you track down my camp and pry those enchanted keys from the thieves inside Despise, you may keep them—I've already forged another ring for myself!",
                CompletionText:
                "You actually found them! Keep those Spell Caster's Keys with my gratitude—they will hold thousands of reagents without weighing down your pack.",
                Category: QuestCategory.UoexClassic,
                Tier: QuestTier.Novice,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "debra_artificer",
                TurnInGiverId: null,
                ChainId: null,
                ChainStage: 0,
                NextQuestId: null,
                Prerequisites: null,
                Objectives:
                [
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "inspect_debra_camp",
                        Description: "Inspect Debra's ransacked camp outside Despise",
                        TargetLocation: new Point3D(1298, 1080, 0),
                        TargetMap: Map.Trammel,
                        Radius: 10,
                        RequireInteractObject: true,
                        InteractObjectKey: "debra_ransacked_camp"
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "recover_spell_keys",
                        Description: "Recover Debra's Lost Spell Caster's Keys inside Despise",
                        TargetCount: 1,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(Lizardman), typeof(Ettin), typeof(Troll), typeof(Brigand)],
                        DropRegion: "Despise",
                        DropMap: Map.Trammel,
                        DropChance: 0.35,
                        DropItemName: "Debra's Lost Spell Caster's Keys",
                        DropItemId: 0x1011,
                        DropHue: 0x21,
                        DirectToBackpack: true,
                        ConsumeOnTurnIn: true,
                        Waypoint: despiseWaypoint
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 5000,
                    Tokens: 1200,
                    BritanniaDollars: 10,
                    RenownFaction: QuestFactionId.ArcaneCircle,
                    RenownAmount: 125,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "Spell Caster's Keys",
                            0x1011,
                            0x21,
                            _ => new TradeResourceStorage(TradeSupplyKind.Spellcasting)
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(20)
            )
        );
    }

    private static void RegisterCrystalFreighting()
    {
        var coraWaypoint = new QuestWaypoint(
            new Point3D(1414, 3816, 0),
            Map.Felucca,
            "Jhelom",
            "Cora the Light Wizard (Felucca Jhelom)"
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "uoex_crystal_freighting",
                Title: "Crystal Freighting",
                Summary: "Haul a volatile crate of Felucca Minoc energy crystals to Cora the Light Wizard in Felucca Jhelom.",
                LoreText:
                "These Minoc energy crystals hum so hot they'll crack a moongate if you're careless—and the Felucca roads aren't friendly. Haul this sealed crystal crate to Cora the Light Wizard on Jhelom Island, and she'll pay top gold and Britannia Dollars for every shard!",
                CompletionText:
                "Not a single fracture in the lattice! Here is your freight payment—come back whenever Foreman Bram cuts another vein in Minoc.",
                Category: QuestCategory.UoexClassic,
                Tier: QuestTier.Journeyman,
                Repeatability: QuestRepeatability.Cooldown,
                Cooldown: TimeSpan.FromHours(1),
                GiverId: "bram_minoc_fel",
                TurnInGiverId: "cora_light_wizard",
                ChainId: null,
                ChainStage: 0,
                NextQuestId: null,
                Prerequisites: null,
                Objectives:
                [
                    new DeliverParcelObjectiveDefinition(
                        ObjectiveId: "deliver_minoc_crystals",
                        Description: "Deliver the Crate of Minoc Energy Crystals to Cora the Light Wizard in Felucca Jhelom",
                        ParcelName: "Crate of Minoc Energy Crystals",
                        ParcelItemId: 0x1F19,
                        ParcelHue: 0x489,
                        RecipientName: "Cora the Light Wizard",
                        RecipientRegion: "Jhelom",
                        RecipientGiverId: "cora_light_wizard",
                        AllowVendorSellTurnIn: true,
                        Waypoint: coraWaypoint
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 12000,
                    Tokens: 2500,
                    BritanniaDollars: 15,
                    RenownFaction: QuestFactionId.ShadowSyndicate,
                    RenownAmount: 150
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.NoFastTravel | QuestModifierFlags.Relentless,
                TimedTrialLimit: TimeSpan.FromMinutes(20)
            )
        );
    }

    internal static Bag CreateMageryReagentPack(int amountEach)
    {
        var bag = new Bag
        {
            Name = $"Magery Reagent Pack ({amountEach}x each)",
            Hue = 0x489
        };

        bag.DropItem(new BlackPearl(amountEach));
        bag.DropItem(new Bloodmoss(amountEach));
        bag.DropItem(new Garlic(amountEach));
        bag.DropItem(new Ginseng(amountEach));
        bag.DropItem(new MandrakeRoot(amountEach));
        bag.DropItem(new Nightshade(amountEach));
        bag.DropItem(new SpidersSilk(amountEach));
        bag.DropItem(new SulfurousAsh(amountEach));
        return bag;
    }

    private static Item CreateSamusRelicRoll()
    {
        if (Utility.Random(100) < 25)
        {
            return new BloodyPentagramDeed();
        }

        var cache = new Bag
        {
            Name = "Samus's Barrow Keepsake",
            Hue = 0x455
        };

        cache.DropItem(new BonePile());
        cache.DropItem(new Gold(500));
        return cache;
    }
}
