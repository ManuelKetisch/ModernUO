using System;
using Server.Engines.BioEngineering;
using Server.Engines.PetBreeding;
using Server.Engines.PetProgression;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class StoryChainQuestsA
{
    private static readonly CraftResource[] _tieredMetals =
    [
        CraftResource.DullCopper,
        CraftResource.ShadowIron,
        CraftResource.Copper,
        CraftResource.Bronze,
        CraftResource.Gold,
        CraftResource.Agapite,
        CraftResource.Verite,
        CraftResource.Valorite,
        CraftResource.Blaze,
        CraftResource.Ice,
        CraftResource.Toxic,
        CraftResource.Electrum,
        CraftResource.Platinum,
        CraftResource.ExcelsiorDullCopper,
        CraftResource.ExcelsiorShadowIron,
        CraftResource.ExcelsiorCopper,
        CraftResource.ExcelsiorBronze,
        CraftResource.ExcelsiorGold,
        CraftResource.ExcelsiorAgapite,
        CraftResource.ExcelsiorVerite,
        CraftResource.ExcelsiorValorite
    ];

    private static readonly CraftResource[] _highMetals =
    [
        CraftResource.Gold,
        CraftResource.Agapite,
        CraftResource.Verite,
        CraftResource.Valorite,
        CraftResource.Blaze,
        CraftResource.Ice,
        CraftResource.Toxic,
        CraftResource.Electrum,
        CraftResource.Platinum,
        CraftResource.ExcelsiorGold,
        CraftResource.ExcelsiorAgapite,
        CraftResource.ExcelsiorVerite,
        CraftResource.ExcelsiorValorite
    ];

    private static readonly CraftResource[] _eliteMetals =
    [
        CraftResource.Verite,
        CraftResource.Valorite,
        CraftResource.Blaze,
        CraftResource.Ice,
        CraftResource.Toxic,
        CraftResource.Electrum,
        CraftResource.Platinum,
        CraftResource.ExcelsiorVerite,
        CraftResource.ExcelsiorValorite
    ];

    private static readonly CraftResource[] _apexMetals =
    [
        CraftResource.Valorite,
        CraftResource.Blaze,
        CraftResource.Ice,
        CraftResource.Toxic,
        CraftResource.Electrum,
        CraftResource.Platinum,
        CraftResource.ExcelsiorValorite
    ];

    private static readonly CraftResource[] _tieredLeathers =
    [
        CraftResource.SpinedLeather,
        CraftResource.HornedLeather,
        CraftResource.BarbedLeather,
        CraftResource.PolarLeather,
        CraftResource.SyntheticLeather,
        CraftResource.BlazeLeather,
        CraftResource.DaemonicLeather,
        CraftResource.ShadowLeather,
        CraftResource.FrostLeather,
        CraftResource.EtherealLeather,
        CraftResource.ExcelsiorSpinedLeather,
        CraftResource.ExcelsiorHornedLeather,
        CraftResource.ExcelsiorBarbedLeather
    ];

    private static readonly CraftResource[] _apexLeathers =
    [
        CraftResource.BarbedLeather,
        CraftResource.PolarLeather,
        CraftResource.SyntheticLeather,
        CraftResource.BlazeLeather,
        CraftResource.DaemonicLeather,
        CraftResource.ShadowLeather,
        CraftResource.FrostLeather,
        CraftResource.EtherealLeather,
        CraftResource.ExcelsiorBarbedLeather
    ];

    private static readonly CraftResource[] _tieredWoods =
    [
        CraftResource.OakWood,
        CraftResource.AshWood,
        CraftResource.YewWood,
        CraftResource.Heartwood,
        CraftResource.Bloodwood,
        CraftResource.Frostwood,
        CraftResource.PineWood,
        CraftResource.MahoganyWood,
        CraftResource.ZircoteWood,
        CraftResource.EbonyWood,
        CraftResource.BambooWood,
        CraftResource.PurpleHeartWood,
        CraftResource.Redwood,
        CraftResource.PetrifiedWood,
        CraftResource.ExcelsiorOakWood,
        CraftResource.ExcelsiorAshWood,
        CraftResource.ExcelsiorYewWood
    ];

    private static readonly CraftResource[] _apexWoods =
    [
        CraftResource.Heartwood,
        CraftResource.Bloodwood,
        CraftResource.Frostwood,
        CraftResource.EbonyWood,
        CraftResource.Redwood,
        CraftResource.PetrifiedWood,
        CraftResource.ExcelsiorAshWood,
        CraftResource.ExcelsiorYewWood
    ];

    public static void RegisterAll()
    {
        RegisterPlacements();
        RegisterChain1AshenCrown();
        RegisterChain2LanternsInTheDark();
        RegisterChain3StarIronAnvil();
        RegisterChain4ChimeraStrain();
    }

    private static void RegisterPlacements()
    {
        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "aldric_trinsic",
                "Paladin-Captain Aldric",
                "of the Order of Trinsic",
                new Point3D(1822, 2831, 0),
                Map.Trammel,
                QuestFactionId.OrderOfTrinsic,
                Female: false,
                Hue: 0x83EA,
                OutfitPreset: 0
            )
        );

        // Placed 2 tiles east of Britain Quest Board (1436, 1696, 0) to prevent tile overlap.
        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "lyra_delvers",
                "Warden Lyra",
                "of the Delvers' League",
                new Point3D(1438, 1696, 0),
                Map.Trammel,
                QuestFactionId.DelversLeague,
                Female: true,
                Hue: 0x83EA,
                OutfitPreset: 1
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "torvald_minoc",
                "Grand Forgemaster Torvald",
                "of the Artisans' Guild",
                new Point3D(2524, 544, 0),
                Map.Trammel,
                QuestFactionId.ArtisansGuild,
                Female: false,
                Hue: 0x83EC,
                OutfitPreset: 2
            )
        );

        QuestRegistry.RegisterGiverPlacement(
            new QuestGiverPlacement(
                "selene_bio",
                "Dr. Selene Voss",
                "Chief Bio-Warden",
                new Point3D(1392, 1657, 30),
                Map.Trammel,
                QuestFactionId.WildsWardens,
                Female: true,
                Hue: 0x83EA,
                OutfitPreset: 3
            )
        );

        QuestRegistry.RegisterInspectablePlacement(
            new QuestInspectablePlacement(
                "deceit_phylactery_altar",
                "Cracked Phylactery Altar",
                0x1183,
                0x455,
                new Point3D(5137, 650, 5),
                Map.Trammel,
                "Cold ash curls from the shattered seal—its necrotic tether points straight toward Covetous."
            )
        );
    }

    private static void RegisterChain1AshenCrown()
    {
        const string chainId = "chain_ashen_crown";

        var graveyardWp = new QuestWaypoint(new Point3D(1384, 1497, 10), Map.Trammel, "Britain Graveyard", "Britain Graveyard");
        var deceitWp = new QuestWaypoint(new Point3D(5137, 650, 5), Map.Trammel, "Deceit", "Deceit Level 3");
        var covetousWp = new QuestWaypoint(new Point3D(5552, 1807, 0), Map.Trammel, "Covetous", "Covetous Torture Chambers");

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_ashen_01",
                Title: "Whispers in the Barrow",
                Summary: "Purge the risen dead in Britain Graveyard and collect five Ashen Seal Shards for Paladin-Captain Aldric.",
                LoreText:
                "Watchmen report ash-branded sigils smoldering on fresh graves outside Britain. Ride to Britain Graveyard, put the restless dead back in the earth, and bring me five Ashen Seal Shards so our clerics can trace who wakes them.",
                CompletionText:
                "These shards are warm with Deceit's necromancy. Prepare your silver and light—the trail descends into the Halls of the False.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Journeyman,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "aldric_trinsic",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 1,
                NextQuestId: "chain_ashen_02",
                Prerequisites: null,
                Objectives:
                [
                    new KillObjectiveDefinition(
                        ObjectiveId: "ashen_01_kill",
                        Description: "Slay undead in Britain Graveyard",
                        TargetCount: 15,
                        TargetTypes: [typeof(Skeleton), typeof(Zombie), typeof(SkeletalKnight)],
                        RequiredRegion: "Britain Graveyard",
                        RequiredMap: Map.Trammel,
                        Waypoint: graveyardWp
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "ashen_01_shards",
                        Description: "Collect Ashen Seal Shards",
                        TargetCount: 5,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(Skeleton), typeof(Zombie), typeof(SkeletalKnight)],
                        DropRegion: "Britain Graveyard",
                        DropMap: Map.Trammel,
                        DropChance: 0.50,
                        DropItemName: "Ashen Seal Shard",
                        DropItemId: 0x1F19,
                        DropHue: 0x455,
                        Waypoint: graveyardWp
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 6000,
                    Tokens: 1500,
                    BritanniaDollars: 10,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 125
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Unassisted,
                TimedTrialLimit: TimeSpan.FromMinutes(20)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_ashen_02",
                Title: "Halls of the False",
                Summary: "Break the undead vanguard in Deceit and inspect the Cracked Phylactery Altar on Level 3.",
                LoreText:
                "The Ashen Seal resonates straight into Deceit's third tier. Cut through the liches and bone knights guarding those halls and examine the Cracked Phylactery Altar before the cult moves its prisoner.",
                CompletionText:
                "So they dragged Brother Cedric into Covetous to bleed his devotion into an abyssal catalyst! Gather your supplies at once—we must bring him out alive.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "aldric_trinsic",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 2,
                NextQuestId: "chain_ashen_03",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_ashen_01"]),
                Objectives:
                [
                    new KillObjectiveDefinition(
                        ObjectiveId: "ashen_02_kill",
                        Description: "Slay Liches, Bone Knights, Bone Magi, or Mummies in Deceit",
                        TargetCount: 12,
                        TargetTypes: [typeof(Lich), typeof(BoneKnight), typeof(BoneMagi), typeof(Mummy)],
                        RequiredRegion: "Deceit",
                        RequiredMap: Map.Trammel,
                        Waypoint: deceitWp
                    ),
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "ashen_02_altar",
                        Description: "Inspect the Cracked Phylactery Altar in Deceit Level 3",
                        TargetLocation: new Point3D(5137, 650, 5),
                        TargetMap: Map.Trammel,
                        Radius: 6,
                        TargetRegion: "Deceit",
                        RequireInteractObject: true,
                        InteractObjectKey: "deceit_phylactery_altar"
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 12500,
                    Tokens: 3500,
                    BritanniaDollars: 20,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 200,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "2,500x Weapon Recycling Tokens",
                            0x0EED,
                            0x482,
                            _ => new WeaponRecyclingToken(2500)
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless,
                TimedTrialLimit: TimeSpan.FromMinutes(25)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_ashen_03",
                Title: "The Sunken Crypts of Covetous",
                Summary: "Recover three Abyssal Catalysts in Covetous and escort Brother Cedric on foot out to the dungeon exit.",
                LoreText:
                "Brother Cedric is chained inside the Covetous torture chambers. Seize three Abyssal Catalysts from the horrors keeping watch, then lead Cedric out to the dungeon entrance on foot—warding runes forbid all recall or gate magic while he walks beside you.",
                CompletionText:
                "Cedric is back in Trinsic's infirmary and already naming the mastermind: Malakor the Ashen Sovereign lurks at the bottom of Hythloth.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "aldric_trinsic",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 3,
                NextQuestId: "chain_ashen_04",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_ashen_02"]),
                Objectives:
                [
                    new FetchObjectiveDefinition(
                        ObjectiveId: "ashen_03_catalysts",
                        Description: "Recover Abyssal Catalysts in Covetous",
                        TargetCount: 3,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(Lich), typeof(RottingCorpse), typeof(ElderGazer)],
                        DropRegion: "Covetous",
                        DropMap: Map.Trammel,
                        DropChance: 0.45,
                        DropItemName: "Abyssal Catalyst",
                        DropItemId: 0x0E24,
                        DropHue: 0x455,
                        Waypoint: covetousWp
                    ),
                    new DungeonRescueEscortObjectiveDefinition(
                        ObjectiveId: "ashen_03_escort",
                        Description: "Escort Brother Cedric out of Covetous without portals",
                        CaptiveName: "Brother Cedric",
                        CaptiveTitle: "the Captive Paladin",
                        CaptiveSpawn: new Point3D(5552, 1807, 0),
                        DungeonMap: Map.Trammel,
                        DungeonRegion: "Covetous",
                        AllowedDungeonRegions: ["Covetous"],
                        ExitZoneCenter: new Point3D(5456, 1864, 0),
                        ExitZoneRadius: 10,
                        CaptiveHits: 600,
                        CaptiveOutfitPreset: 1
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 20000,
                    Tokens: 6000,
                    BritanniaDollars: 32,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 300,
                    ChoiceItems:
                    [
                        new QuestItemReward("Weapon Level Deed", 0x14F0, 0x482, _ => new WeaponLevelDeed()),
                        new QuestItemReward("Stain of Durability", 0x0E24, 0x489, _ => new StainOfDurability())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless,
                TimedTrialLimit: TimeSpan.FromMinutes(30)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_ashen_04",
                Title: "Shatter the Ashen Crown",
                Summary: "Descend to Hythloth Level 4 and destroy the Rift Boss Malakor the Ashen Sovereign.",
                LoreText:
                "Malakor has opened an abyssal tear deep inside Hythloth Level 4. Descend into the fire, draw him from the rift, and shatter the Ashen Crown before Trinsic faces an army of the dead!",
                CompletionText:
                "The Ashen Crown is dust! Trinsic salutes you—wear the title Bane of the Ashen Crown with honor, and return each week should Malakor's echo stir again.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "aldric_trinsic",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 4,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_ashen_03"]),
                Objectives:
                [
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "ashen_04_boss",
                        Description: "Defeat Malakor the Ashen Sovereign in Hythloth Level 4",
                        TargetCount: 1,
                        BossTypes: [typeof(AncientLich)],
                        CustomBossName: "Malakor the Ashen Sovereign",
                        SpawnLocation: new Point3D(6059, 89, 24),
                        SpawnMap: Map.Trammel,
                        RequiredRegion: "Hythloth",
                        SpawnOnApproach: true,
                        BonusHitsScalar: 1.6
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 42000,
                    Tokens: 13000,
                    BritanniaDollars: 60,
                    RenownFaction: QuestFactionId.OrderOfTrinsic,
                    RenownAmount: 500,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Sharpening Blade", 0x0EC4, 0x482, _ => new SharpeningBlade())
                    ],
                    ChoiceItems:
                    [
                        new QuestItemReward("Weapon Level Boost Deed (+10)", 0x14F0, 0x482, _ => new WeaponLevelBoostDeed()),
                        new QuestItemReward("115 Swordsmanship Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Swords, 115.0)),
                        new QuestItemReward("115 Chivalry Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Chivalry, 115.0)),
                        new QuestItemReward("115 Necromancy Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Necromancy, 115.0)),
                        new QuestItemReward("115 Magery Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Magery, 115.0))
                    ],
                    UnlockTitle: "Bane of the Ashen Crown"
                ),
                AllowedModifiers: QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );
    }

    private static void RegisterChain2LanternsInTheDark()
    {
        const string chainId = "chain_lanterns";

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_lanterns_01",
                Title: "Lost in Despise",
                Summary: "Find Pippin the Cartographer on Despise Level 2 and escort him on foot to the dungeon entryway.",
                LoreText:
                "My youngest surveyor, Pippin, went down into Despise Level 2 to chart the bridge caverns and never checked back in. Bring him out step by step—no recall, no gates, just steel and a steady lantern.",
                CompletionText:
                "Pippin's map folio is intact—and more importantly, so is Pippin! Keep these healing draughts for the deeper dungeons ahead.",
                Category: QuestCategory.DungeonEscort,
                Tier: QuestTier.Journeyman,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "lyra_delvers",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 1,
                NextQuestId: "chain_lanterns_02",
                Prerequisites: null,
                Objectives:
                [
                    new DungeonRescueEscortObjectiveDefinition(
                        ObjectiveId: "lanterns_01_escort",
                        Description: "Escort Pippin the Cartographer out of Despise without portals",
                        CaptiveName: "Pippin the Cartographer",
                        CaptiveTitle: "the Trapped Surveyor",
                        CaptiveSpawn: new Point3D(5519, 673, 20),
                        DungeonMap: Map.Trammel,
                        DungeonRegion: "Despise",
                        AllowedDungeonRegions: ["Despise", "Green Acres"],
                        ExitZoneCenter: new Point3D(5588, 631, 30),
                        ExitZoneRadius: 8,
                        CaptiveHits: 550,
                        CaptiveOutfitPreset: 2
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 7500,
                    Tokens: 2000,
                    BritanniaDollars: 12,
                    RenownFaction: QuestFactionId.DelversLeague,
                    RenownAmount: 150,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "Delver's Healing Satchel (10x Greater Heal)",
                            0x0F0C,
                            0x35,
                            _ => CreatePotionPack("Delver's Healing Satchel", 0x35, 10, static () => new GreaterHealPotion())
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless,
                TimedTrialLimit: TimeSpan.FromMinutes(20)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_lanterns_02",
                Title: "The Prisoners of Wrong",
                Summary: "Break the Juka and Golem wardens in Wrong and lead Magistrate Rowan out of Level 3 on foot.",
                LoreText:
                "Juka raiders dragged Magistrate Rowan deep into the cells of Wrong. Thin their wardens and golems, unlock Rowan's shackles on Level 3, and fight your way back to daylight without portal magic.",
                CompletionText:
                "Rowan owes you his life, and the League owes you a debt of honor. Take these pet ointments—you will want every ally healthy for Shame.",
                Category: QuestCategory.DungeonEscort,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "lyra_delvers",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 2,
                NextQuestId: "chain_lanterns_03",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_lanterns_01"]),
                Objectives:
                [
                    new KillObjectiveDefinition(
                        ObjectiveId: "lanterns_02_kill",
                        Description: "Slay Juka and Golem wardens in Wrong",
                        TargetCount: 8,
                        TargetTypes: [typeof(JukaWarrior), typeof(JukaMage), typeof(Golem), typeof(GolemController)],
                        RequiredRegion: "Wrong",
                        RequiredMap: Map.Trammel,
                        Waypoint: new QuestWaypoint(new Point3D(5703, 639, 0), Map.Trammel, "Wrong", "Wrong Level 3")
                    ),
                    new DungeonRescueEscortObjectiveDefinition(
                        ObjectiveId: "lanterns_02_escort",
                        Description: "Escort Magistrate Rowan out of Wrong without portals",
                        CaptiveName: "Magistrate Rowan",
                        CaptiveTitle: "the Imprisoned Magistrate",
                        CaptiveSpawn: new Point3D(5703, 639, 0),
                        DungeonMap: Map.Trammel,
                        DungeonRegion: "Wrong",
                        AllowedDungeonRegions: ["Wrong", "Green Acres"],
                        ExitZoneCenter: new Point3D(5825, 631, 5),
                        ExitZoneRadius: 8,
                        CaptiveHits: 650,
                        CaptiveOutfitPreset: 3
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 16000,
                    Tokens: 4800,
                    BritanniaDollars: 25,
                    RenownFaction: QuestFactionId.DelversLeague,
                    RenownAmount: 250,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "Pack of 5x Restorative Pet Ointment",
                            0x0E24,
                            0x59,
                            _ => CreatePotionPack("Warden's Pet Care Kit", 0x59, 5, static () => new RestorativePetOintment())
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted,
                TimedTrialLimit: TimeSpan.FromMinutes(25)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_lanterns_03",
                Title: "Out of the Shifting Halls",
                Summary: "Descend to Shame Level 3 and guide Magister Vaelen safely up to the Shame Level 1 exit on foot.",
                LoreText:
                "Elemental surges trapped Magister Vaelen three levels down in Shame. Clear the stairs ahead of him and guide him all the way back to the first-level exit without using recall or gates.",
                CompletionText:
                "Vaelen made it out without losing a single scroll! Take this Bag of Resources—one final rescue awaits in the dragon caverns of Destard.",
                Category: QuestCategory.DungeonEscort,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "lyra_delvers",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 3,
                NextQuestId: "chain_lanterns_04",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_lanterns_02"]),
                Objectives:
                [
                    new DungeonRescueEscortObjectiveDefinition(
                        ObjectiveId: "lanterns_03_escort",
                        Description: "Escort Magister Vaelen out of Shame without portals",
                        CaptiveName: "Magister Vaelen",
                        CaptiveTitle: "the Stranded Scholar",
                        CaptiveSpawn: new Point3D(5514, 148, 25),
                        DungeonMap: Map.Trammel,
                        DungeonRegion: "Shame",
                        AllowedDungeonRegions: ["Shame"],
                        ExitZoneCenter: new Point3D(5395, 127, 0),
                        ExitZoneRadius: 8,
                        CaptiveHits: 750,
                        CaptiveOutfitPreset: 4
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 24000,
                    Tokens: 7500,
                    BritanniaDollars: 38,
                    RenownFaction: QuestFactionId.DelversLeague,
                    RenownAmount: 350,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Bag of Resources", 0x0E76, 0x489, _ => new BagOfResources())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted,
                TimedTrialLimit: TimeSpan.FromMinutes(30)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_lanterns_04",
                Title: "The Dragon's Captive",
                Summary: "Brave Destard Level 2 and escort Sir Gareth of Trinsic past drakes and wyrms to the dungeon exit.",
                LoreText:
                "Sir Gareth rode into Destard to recover a fallen banner and was pinned beneath dragonfire on Level 2. Bring him out past drakes, dragons, and shadow wyrms on foot—and earn the highest honor of the Delvers' League!",
                CompletionText:
                "Out of Destard on foot with Sir Gareth still standing—bards will sing of this night! Accept the title Lantern-Bearer of the Deep and this Ankh of Sacrifice.",
                Category: QuestCategory.DungeonEscort,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "lyra_delvers",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 4,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_lanterns_03"]),
                Objectives:
                [
                    new DungeonRescueEscortObjectiveDefinition(
                        ObjectiveId: "lanterns_04_escort",
                        Description: "Escort Sir Gareth of Trinsic out of Destard without portals",
                        CaptiveName: "Sir Gareth of Trinsic",
                        CaptiveTitle: "the Wounded Knight",
                        CaptiveSpawn: new Point3D(5143, 801, 4),
                        DungeonMap: Map.Trammel,
                        DungeonRegion: "Destard",
                        AllowedDungeonRegions: ["Destard"],
                        ExitZoneCenter: new Point3D(5243, 1007, 0),
                        ExitZoneRadius: 10,
                        CaptiveHits: 900,
                        CaptiveOutfitPreset: 1
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 40000,
                    Tokens: 13000,
                    BritanniaDollars: 58,
                    RenownFaction: QuestFactionId.DelversLeague,
                    RenownAmount: 550,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Ankh of Sacrifice Deed", 0x14F0, 0x481, _ => new AnkhOfSacrificeDeed())
                    ],
                    ChoiceItems:
                    [
                        new QuestItemReward("Pet Resurrection Brush", 0x1372, 0x489, _ => new PetResurrectionBrush()),
                        new QuestItemReward("115 Healing Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Healing, 115.0)),
                        new QuestItemReward("115 Tactics Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Tactics, 115.0)),
                        new QuestItemReward("115 Chivalry Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Chivalry, 115.0))
                    ],
                    UnlockTitle: "Lantern-Bearer of the Deep"
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );
    }

    private static void RegisterChain3StarIronAnvil()
    {
        const string chainId = "chain_stariron";

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_stariron_01",
                Title: "Tempering the Basics",
                Summary: "Forge five exceptional tiered Katanas and three exceptional tiered Heater Shields for Grand Forgemaster Torvald.",
                LoreText:
                "Anyone can hammer plain iron, apprentice. Show me your edge rings true: craft five exceptional Katanas and three exceptional Heater Shields from Dull Copper or finer ingots, and I will share my Minoc prospecting charts.",
                CompletionText:
                "Clean bevels and balanced weight! Take this sturdy hammer and prospecting map—next you will test your craft across steel, leather, and bowyer wood.",
                Category: QuestCategory.Artisan,
                Tier: QuestTier.Journeyman,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "torvald_minoc",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 1,
                NextQuestId: "chain_stariron_02",
                Prerequisites: null,
                Objectives:
                [
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_01_katanas",
                        Description: "Craft Exceptional Katanas (Dull Copper+ / Excelsior)",
                        TargetCount: 5,
                        ItemType: typeof(Katana),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _tieredMetals
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_01_shields",
                        Description: "Craft Exceptional Heater Shields (Dull Copper+ / Excelsior)",
                        TargetCount: 3,
                        ItemType: typeof(HeaterShield),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _tieredMetals
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 8500,
                    Tokens: 2200,
                    BritanniaDollars: 12,
                    RenownFaction: QuestFactionId.ArtisansGuild,
                    RenownAmount: 150,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Sturdy Smith Hammer", 0x13E3, 0x482, _ => new SturdySmithHammer()),
                        new QuestItemReward("Minoc Prospecting Map", 0x14EC, 0x489, _ => new MinocProspectingMap())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.IronmanCraft
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_stariron_02",
                Title: "Blood of the Mountain",
                Summary: "Harvest Molten Slag Cores from elementals and craft exceptional high-tier plate, studded armor, and composite bows.",
                LoreText:
                "A Star-Iron master understands how ore, hide, and heartwood work together. Harvest six Molten Slag Cores from earth and fire elementals, then deliver two exceptional high-metal Plate Chests, two Spined+ Studded Chests, and two Oak+ Composite Bows.",
                CompletionText:
                "Now that is guild-master caliber! Take this Meteoric Pickaxe and Sturdy Sewing Kit—we are ready to stoke the Wyrmforge.",
                Category: QuestCategory.Artisan,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "torvald_minoc",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 2,
                NextQuestId: "chain_stariron_03",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_stariron_01"]),
                Objectives:
                [
                    new FetchObjectiveDefinition(
                        ObjectiveId: "stariron_02_slag",
                        Description: "Harvest Molten Slag Cores from elementals",
                        TargetCount: 6,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(EarthElemental), typeof(DullCopperElemental), typeof(FireElemental)],
                        DropChance: 0.50,
                        DropItemName: "Molten Slag Core",
                        DropItemId: 0x1F19,
                        DropHue: 0x489,
                        Waypoint: new QuestWaypoint(new Point3D(5395, 127, 0), Map.Trammel, "Shame", "Shame Elemental Halls")
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_02_plate",
                        Description: "Craft Exceptional Plate Chests (Gold+ / Excelsior)",
                        TargetCount: 2,
                        ItemType: typeof(PlateChest),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _highMetals
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_02_studded",
                        Description: "Craft Exceptional Studded Chests (Spined+ / Excelsior)",
                        TargetCount: 2,
                        ItemType: typeof(StuddedChest),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _tieredLeathers
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_02_bows",
                        Description: "Craft Exceptional Composite Bows (Oak+ / Excelsior)",
                        TargetCount: 2,
                        ItemType: typeof(CompositeBow),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _tieredWoods
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 17000,
                    Tokens: 5000,
                    BritanniaDollars: 26,
                    RenownFaction: QuestFactionId.ArtisansGuild,
                    RenownAmount: 275,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Meteoric Pickaxe", 0x0E86, 0x489, _ => new MeteoricPickaxe()),
                        new QuestItemReward("Sturdy Sewing Kit", 0x0F9D, 0x482, _ => new SturdySewingKit())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.IronmanCraft
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_stariron_03",
                Title: "Heart of the Wyrmforge",
                Summary: "Claim Wyrmfire Embers in Destard and craft an exceptional Verite+ Plate Helm and Halberd.",
                LoreText:
                "True alloys quench only in dragon heat. Claim four Wyrmfire Embers from Destard's drakes and dragons, then forge an exceptional Plate Helm and Halberd in Verite, Valorite, or Excelsior steel.",
                CompletionText:
                "Feel the ring of that steel! Take this Mobile Forge and Sharpening Blade—one final tri-discipline masterwork will seal your rank as Star-Iron Forgemaster.",
                Category: QuestCategory.Artisan,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "torvald_minoc",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 3,
                NextQuestId: "chain_stariron_04",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_stariron_02"]),
                Objectives:
                [
                    new FetchObjectiveDefinition(
                        ObjectiveId: "stariron_03_embers",
                        Description: "Claim Wyrmfire Embers in Destard",
                        TargetCount: 4,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(Drake), typeof(Dragon), typeof(AncientWyrm)],
                        DropRegion: "Destard",
                        DropMap: Map.Trammel,
                        DropChance: 0.45,
                        DropItemName: "Wyrmfire Ember",
                        DropItemId: 0x0F26,
                        DropHue: 0x489,
                        Waypoint: new QuestWaypoint(new Point3D(5143, 801, 4), Map.Trammel, "Destard", "Destard Dragon Caverns")
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_03_helm",
                        Description: "Craft an Exceptional Plate Helm (Verite+ / Excelsior)",
                        TargetCount: 1,
                        ItemType: typeof(PlateHelm),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _eliteMetals
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_03_halberd",
                        Description: "Craft an Exceptional Halberd (Verite+ / Excelsior)",
                        TargetCount: 1,
                        ItemType: typeof(Halberd),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _eliteMetals
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 27000,
                    Tokens: 8500,
                    BritanniaDollars: 42,
                    RenownFaction: QuestFactionId.ArtisansGuild,
                    RenownAmount: 400,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Mobile Forge", 0x0FB1, 0x489, _ => new MobileForge()),
                        new QuestItemReward("Sharpening Blade", 0x0EC4, 0x482, _ => new SharpeningBlade())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.IronmanCraft
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_stariron_04",
                Title: "Masterwork of Britannia",
                Summary: "Complete Torvald's grand showcase in Valorite+ plate, Barbed+ leather, Heartwood+ yumi, and alchemical explosives.",
                LoreText:
                "Every grandmaster leaves a signature showcase for the Minoc Guildhall. Bring me an exceptional Valorite+ Plate Chest, an exceptional Barbed+ Leather Chest, an exceptional Heartwood+ Yumi, and ten freshly brewed Greater Explosion Potions!",
                CompletionText:
                "Flawless from pommel to seam! You have earned the title Star-Iron Forgemaster—claim your workshop centerpiece and artisan scroll.",
                Category: QuestCategory.Artisan,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "torvald_minoc",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 4,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_stariron_03"]),
                Objectives:
                [
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_04_plate",
                        Description: "Craft an Exceptional Plate Chest (Valorite+ / Excelsior)",
                        TargetCount: 1,
                        ItemType: typeof(PlateChest),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _apexMetals
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_04_leather",
                        Description: "Craft an Exceptional Leather Chest (Barbed+ / Excelsior)",
                        TargetCount: 1,
                        ItemType: typeof(LeatherChest),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _apexLeathers
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_04_yumi",
                        Description: "Craft an Exceptional Yumi (Heartwood+ / Excelsior)",
                        TargetCount: 1,
                        ItemType: typeof(Yumi),
                        RequirePlayerConstructed: true,
                        RequireExceptional: true,
                        AllowedResources: _apexWoods
                    ),
                    new CraftDeliverObjectiveDefinition(
                        ObjectiveId: "stariron_04_potions",
                        Description: "Brew Greater Explosion Potions",
                        TargetCount: 10,
                        ItemType: typeof(GreaterExplosionPotion),
                        RequirePlayerConstructed: true,
                        RequireExceptional: false
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 48000,
                    Tokens: 15000,
                    BritanniaDollars: 68,
                    RenownFaction: QuestFactionId.ArtisansGuild,
                    RenownAmount: 600,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "115 Artisan Power Scroll",
                            0x14F0,
                            0x481,
                            _ => CreateArtisanPowerScroll()
                        )
                    ],
                    ChoiceItems:
                    [
                        new QuestItemReward("Colored Forge Deed", 0x14F0, 0x7DA, _ => new ColoredForgeDeed()),
                        new QuestItemReward("Colored Loom Deed", 0x14F0, 0x4A7, _ => new ColoredLoomDeed()),
                        new QuestItemReward("Metalworker's Keys", 0x1011, 0x482, _ => new TradeResourceStorage(TradeSupplyKind.Metalworking))
                    ],
                    UnlockTitle: "Star-Iron Forgemaster"
                ),
                AllowedModifiers: QuestModifierFlags.IronmanCraft
            )
        );
    }

    private static void RegisterChain4ChimeraStrain()
    {
        const string chainId = "chain_chimera";

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_chimera_01",
                Title: "Fresh Specimens",
                Summary: "Bring sixty Bio-Organic Matter and six Volatile Helix Samples to Dr. Selene Voss at Britain Stables.",
                LoreText:
                "Ah, someone who isn't afraid of venom or teeth! My bio-engineering trials require sixty units of Bio-Organic Matter and six Volatile Helix Samples extracted from dread spiders, scorpions, or ant lions. Bring them fresh and I will kit you out with my own laboratory tools.",
                CompletionText:
                "Remarkable stability in these helices! Take this Bio-Engineering Tool and Vial Set—next we need thermal extremes to stabilize the Chimera strain.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Journeyman,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "selene_bio",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 1,
                NextQuestId: "chain_chimera_02",
                Prerequisites: null,
                Objectives:
                [
                    new FetchObjectiveDefinition(
                        ObjectiveId: "chimera_01_organics",
                        Description: "Bring Bio-Organic Matter",
                        TargetCount: 60,
                        ItemType: typeof(BioOrganicMatter),
                        ConsumeOnTurnIn: true
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "chimera_01_helix",
                        Description: "Collect Volatile Helix Samples from spiders, scorpions, or ant lions",
                        TargetCount: 6,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(DreadSpider), typeof(Scorpion), typeof(AntLion)],
                        DropChance: 0.55,
                        DropItemName: "Volatile Helix Sample",
                        DropItemId: 0x0E24,
                        DropHue: 0x489,
                        Waypoint: new QuestWaypoint(new Point3D(5456, 1863, 0), Map.Trammel, "Covetous", "Covetous Arachnid Lair")
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 8000,
                    Tokens: 2000,
                    BritanniaDollars: 12,
                    RenownFaction: QuestFactionId.WildsWardens,
                    RenownAmount: 150,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Bio-Engineering Tool", 0x1EB8, 0x489, _ => new BioEngineeringTool()),
                        new QuestItemReward("Bio Vial Set", 0x0E24, 0x489, _ => new BioVialSet())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(25)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_chimera_02",
                Title: "Bloodlines of Frost and Flame",
                Summary: "Gather Cryo-Marrow Samples from Ice Dungeon and Pyro-Marrow Samples from Fire Dungeon.",
                LoreText:
                "To balance a chimeric genome we need opposing catalysts: four Cryo-Marrow Samples from the beasts of Ice Dungeon and four Pyro-Marrow Samples from the creatures of Fire Dungeon.",
                CompletionText:
                "Sub-zero and incandescent in perfect equilibrium! Take these restorative pet supplies—bad news just arrived from Ilshenar.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Veteran,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "selene_bio",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 2,
                NextQuestId: "chain_chimera_03",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_chimera_01"]),
                Objectives:
                [
                    new FetchObjectiveDefinition(
                        ObjectiveId: "chimera_02_cryo",
                        Description: "Collect Cryo-Marrow Samples in Ice Dungeon",
                        TargetCount: 4,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(WhiteWyrm), typeof(FrostTroll), typeof(IceElemental), typeof(ArcticOgreLord)],
                        DropRegion: "Ice",
                        DropMap: Map.Trammel,
                        DropChance: 0.50,
                        DropItemName: "Cryo-Marrow Sample",
                        DropItemId: 0x0E24,
                        DropHue: 0x47F,
                        Waypoint: new QuestWaypoint(new Point3D(5875, 150, 15), Map.Trammel, "Ice", "Ice Dungeon")
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "chimera_02_pyro",
                        Description: "Collect Pyro-Marrow Samples in Fire Dungeon",
                        TargetCount: 4,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(HellHound), typeof(LavaLizard), typeof(FireElemental), typeof(Efreet)],
                        DropRegion: "Fire",
                        DropMap: Map.Trammel,
                        DropChance: 0.50,
                        DropItemName: "Pyro-Marrow Sample",
                        DropItemId: 0x0E24,
                        DropHue: 0x489,
                        Waypoint: new QuestWaypoint(new Point3D(5790, 1416, 40), Map.Trammel, "Fire", "Fire Dungeon")
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 17000,
                    Tokens: 5000,
                    BritanniaDollars: 26,
                    RenownFaction: QuestFactionId.WildsWardens,
                    RenownAmount: 275,
                    GuaranteedItems:
                    [
                        new QuestItemReward(
                            "Pack of 3x Restorative Pet Ointment",
                            0x0E24,
                            0x59,
                            _ => CreatePotionPack("Chimera Ointment Pack", 0x59, 3, static () => new RestorativePetOintment())
                        ),
                        new QuestItemReward(
                            "Pack of 3x Pet Resurrection Draught",
                            0x0E24,
                            0x48C,
                            _ => CreatePotionPack("Chimera Revival Pack", 0x48C, 3, static () => new PetResurrectionDraught())
                        )
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge,
                TimedTrialLimit: TimeSpan.FromMinutes(30)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_chimera_03",
                Title: "Sanctuary Under Siege",
                Summary: "Survey Ilshenar's Spirituality Shrine and Ancient Lair, then purge Blood Dungeon and collect Tainted Ichor Vials.",
                LoreText:
                "A rogue mutagen leaked across Ilshenar! Check the perimeter at the Ilshenar Shrine of Spirituality and the Ancient Lair entrance, then enter Blood Dungeon to cull ten tainted horrors and collect five Tainted Ichor Vials.",
                CompletionText:
                "Worse than I feared—Specimen IX broke containment and burrowed into the Ice Demon Lair! Take these bonding and breeding deeds, and prepare to terminate the apex construct.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.OneTime,
                Cooldown: TimeSpan.Zero,
                GiverId: "selene_bio",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 3,
                NextQuestId: "chain_chimera_04",
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_chimera_02"]),
                Objectives:
                [
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "chimera_03_shrine",
                        Description: "Survey the Ilshenar Shrine of Spirituality",
                        TargetLocation: new Point3D(1532, 1341, -3),
                        TargetMap: Map.Ilshenar,
                        Radius: 10
                    ),
                    new ExploreVisitObjectiveDefinition(
                        ObjectiveId: "chimera_03_lair",
                        Description: "Survey the Ancient Lair Entrance in Ilshenar",
                        TargetLocation: new Point3D(940, 504, -30),
                        TargetMap: Map.Ilshenar,
                        Radius: 12
                    ),
                    new KillObjectiveDefinition(
                        ObjectiveId: "chimera_03_blood_kill",
                        Description: "Slay Blood Elementals, Succubi, or Daemons in Blood Dungeon",
                        TargetCount: 10,
                        TargetTypes: [typeof(BloodElemental), typeof(Succubus), typeof(Daemon)],
                        RequiredRegion: "Blood Dungeon",
                        RequiredMap: Map.Ilshenar,
                        Waypoint: new QuestWaypoint(new Point3D(2114, 834, -28), Map.Ilshenar, "Blood Dungeon", "Ilshenar Blood Dungeon")
                    ),
                    new FetchObjectiveDefinition(
                        ObjectiveId: "chimera_03_ichor",
                        Description: "Collect Tainted Ichor Vials in Blood Dungeon",
                        TargetCount: 5,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(BloodElemental), typeof(Succubus), typeof(Daemon)],
                        DropRegion: "Blood Dungeon",
                        DropMap: Map.Ilshenar,
                        DropChance: 0.60,
                        DropItemName: "Tainted Ichor Vial",
                        DropItemId: 0x0E24,
                        DropHue: 0x21,
                        Waypoint: new QuestWaypoint(new Point3D(2114, 834, -28), Map.Ilshenar, "Blood Dungeon", "Ilshenar Blood Dungeon")
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 26000,
                    Tokens: 8000,
                    BritanniaDollars: 38,
                    RenownFaction: QuestFactionId.WildsWardens,
                    RenownAmount: 375,
                    GuaranteedItems:
                    [
                        new QuestItemReward("Pet Bonding Deed", 0x14F0, 0x489, _ => new PetBondingDeed()),
                        new QuestItemReward("Pet Breeding Delay Reduction Deed", 0x14F0, 0x48C, _ => new PetBreedingDelayReductionDeed())
                    ]
                ),
                AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );

        QuestRegistry.Register(
            new QuestDefinition(
                QuestId: "chain_chimera_04",
                Title: "Apex Containment",
                Summary: "Track escaped mutant Rift Boss Specimen IX — The Rift Hydra to the Ice Demon Lair and neutralize it.",
                LoreText:
                "Specimen IX has nested inside the Ice Demon Lair! Approach its den to force it into the open and put it down before it spawns a second brood across the northern tundra.",
                CompletionText:
                "Containment restored! Take these two hundred Bio-Organic Matter units, your choice of beastmaster relic, and the title Apex Bio-Sovereign.",
                Category: QuestCategory.StoryChain,
                Tier: QuestTier.Master,
                Repeatability: QuestRepeatability.Weekly,
                Cooldown: TimeSpan.FromDays(7),
                GiverId: "selene_bio",
                TurnInGiverId: null,
                ChainId: chainId,
                ChainStage: 4,
                NextQuestId: null,
                Prerequisites: new QuestPrerequisites(RequiredCompletedQuestIds: ["chain_chimera_03"]),
                Objectives:
                [
                    new BossSlayObjectiveDefinition(
                        ObjectiveId: "chimera_04_boss",
                        Description: "Defeat Specimen IX — The Rift Hydra in Ice Demon Lair",
                        TargetCount: 1,
                        BossTypes: [typeof(ShadowWyrm)],
                        CustomBossName: "Specimen IX - The Rift Hydra",
                        SpawnLocation: new Point3D(5700, 305, 0),
                        SpawnMap: Map.Trammel,
                        RequiredRegion: "Ice",
                        SpawnOnApproach: true,
                        BonusHitsScalar: 1.7
                    )
                ],
                Rewards: new QuestRewardDefinition(
                    Gold: 44000,
                    Tokens: 14000,
                    BritanniaDollars: 62,
                    RenownFaction: QuestFactionId.WildsWardens,
                    RenownAmount: 550,
                    GuaranteedItems:
                    [
                        new QuestItemReward("200x Bio-Organic Matter", 0x0E24, 0x489, _ => new BioOrganicMatter(200))
                    ],
                    ChoiceItems:
                    [
                        new QuestItemReward("Personal Pet Trainer Deed", 0x14F0, 0x489, _ => new PersonalPetTrainerDeed()),
                        new QuestItemReward("115 Animal Taming Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.AnimalTaming, 115.0)),
                        new QuestItemReward("115 Animal Lore Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.AnimalLore, 115.0)),
                        new QuestItemReward("115 Veterinary Power Scroll", 0x14F0, 0x481, _ => new PowerScroll(SkillName.Veterinary, 115.0))
                    ],
                    UnlockTitle: "Apex Bio-Sovereign"
                ),
                AllowedModifiers: QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless | QuestModifierFlags.TimedTrial,
                TimedTrialLimit: TimeSpan.FromMinutes(35)
            )
        );
    }

    private static Bag CreatePotionPack(string name, int hue, int count, Func<Item> itemFactory)
    {
        var bag = new Bag
        {
            Name = name,
            Hue = hue
        };

        for (var i = 0; i < count; i++)
        {
            bag.DropItem(itemFactory());
        }

        return bag;
    }

    private static PowerScroll CreateArtisanPowerScroll()
    {
        var skill = Utility.Random(4) switch
        {
            0 => SkillName.Blacksmith,
            1 => SkillName.Tailoring,
            2 => SkillName.Carpentry,
            _ => SkillName.Tinkering
        };

        return new PowerScroll(skill, 115.0);
    }
}
