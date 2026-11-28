using System;
using Server.Engines.BioEngineering;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class RadiantTemplatesCatalog
{
    private readonly record struct LocationOption(string Label, Point3D Location, Map Map, string RegionName);
    private readonly record struct CraftOption(string Label, Type ItemType, int MinCount, int MaxCount);
    private readonly record struct EscortRoute(
        string CaptiveName,
        string CaptiveTitle,
        string DungeonLabel,
        Point3D CaptiveSpawn,
        Point3D ExitCenter,
        Map Map,
        string DungeonRegion,
        string[] AllowedRegions,
        int CaptiveHits,
        int OutfitPreset
    );
    private readonly record struct BossVariant(
        string Label,
        Type[] BossTypes,
        string RegionName,
        Point3D WaypointLoc,
        Map Map
    );

    private static readonly LocationOption[] _trammelShrines =
    [
        new("Shrine of Compassion", new Point3D(1856, 872, -1), Map.Trammel, "Shrine of Compassion"),
        new("Shrine of Honesty", new Point3D(4217, 564, 36), Map.Trammel, "Shrine of Honesty"),
        new("Shrine of Honor", new Point3D(1730, 3528, 3), Map.Trammel, "Shrine of Honor"),
        new("Shrine of Humility", new Point3D(4276, 3699, 0), Map.Trammel, "Shrine of Humility"),
        new("Shrine of Justice", new Point3D(1301, 639, 16), Map.Trammel, "Shrine of Justice"),
        new("Shrine of Sacrifice", new Point3D(3355, 299, 9), Map.Trammel, "Shrine of Sacrifice"),
        new("Shrine of Spirituality", new Point3D(1589, 2485, 5), Map.Trammel, "Shrine of Spirituality"),
        new("Shrine of Valor", new Point3D(2496, 3932, 0), Map.Trammel, "Shrine of Valor")
    ];

    private static readonly LocationOption[] _dungeonDepths =
    [
        new("Despise Level 2", new Point3D(5519, 673, 20), Map.Trammel, "Despise"),
        new("Covetous Level 2", new Point3D(5614, 1997, 0), Map.Trammel, "Covetous"),
        new("Deceit Level 3", new Point3D(5137, 650, 5), Map.Trammel, "Deceit"),
        new("Wrong Level 2", new Point3D(5690, 569, 25), Map.Trammel, "Wrong"),
        new("Shame Level 3", new Point3D(5514, 148, 25), Map.Trammel, "Shame"),
        new("Destard Level 2", new Point3D(5143, 801, 4), Map.Trammel, "Destard")
    ];

    private static readonly LocationOption[] _ilshenarShrines =
    [
        new("Ilshenar Shrine of Compassion", new Point3D(1217, 469, -13), Map.Ilshenar, "Shrine of Compassion"),
        new("Ilshenar Shrine of Honesty", new Point3D(720, 1356, -60), Map.Ilshenar, "Shrine of Honesty"),
        new("Ilshenar Shrine of Honor", new Point3D(748, 728, -29), Map.Ilshenar, "Shrine of Honor"),
        new("Ilshenar Shrine of Humility", new Point3D(287, 1016, 0), Map.Ilshenar, "Shrine of Humility"),
        new("Ilshenar Shrine of Justice", new Point3D(987, 1007, -35), Map.Ilshenar, "Shrine of Justice"),
        new("Ilshenar Shrine of Sacrifice", new Point3D(1175, 1287, -30), Map.Ilshenar, "Shrine of Sacrifice"),
        new("Ilshenar Shrine of Spirituality", new Point3D(1532, 1341, -3), Map.Ilshenar, "Shrine of Spirituality"),
        new("Ilshenar Shrine of Valor", new Point3D(527, 218, -44), Map.Ilshenar, "Shrine of Valor")
    ];

    private static readonly LocationOption[] _khaldunDoomSites =
    [
        new("Khaldun Level 1 (Felucca)", new Point3D(5571, 1302, 0), Map.Felucca, "Khaldun"),
        new("Doom Lamp Room (Malas)", new Point3D(470, 95, -1), Map.Malas, "Doom")
    ];

    private static readonly LocationOption[] _trammelBanks =
    [
        new("Trinsic Bank", new Point3D(1813, 2825, 0), Map.Trammel, "Trinsic"),
        new("Britain Bank", new Point3D(1425, 1690, 0), Map.Trammel, "Britain"),
        new("Minoc Bank", new Point3D(2503, 552, 0), Map.Trammel, "Minoc"),
        new("Vesper Bank", new Point3D(2881, 684, 0), Map.Trammel, "Vesper"),
        new("Moonglow Bank", new Point3D(4471, 1156, 0), Map.Trammel, "Moonglow"),
        new("Skara Brae Bank", new Point3D(587, 2146, 0), Map.Trammel, "Skara Brae"),
        new("Yew Bank", new Point3D(652, 820, 0), Map.Trammel, "Yew"),
        new("Jhelom Bank", new Point3D(1317, 3773, 0), Map.Trammel, "Jhelom")
    ];

    private static readonly LocationOption[] _antidoteDestinations =
    [
        new("Cove Bank", new Point3D(2227, 1198, 0), Map.Trammel, "Cove"),
        new("Magincia Bank", new Point3D(3734, 2149, 20), Map.Trammel, "Magincia"),
        new("Serpent's Hold", new Point3D(2880, 3472, 15), Map.Trammel, "Serpent's Hold")
    ];

    private static readonly LocationOption[] _harborDocks =
    [
        new("Trinsic East Docks", new Point3D(2071, 2855, -3), Map.Trammel, "Trinsic"),
        new("Vesper Docks", new Point3D(3013, 828, -3), Map.Trammel, "Vesper"),
        new("Moonglow Docks", new Point3D(4406, 1045, -2), Map.Trammel, "Moonglow"),
        new("Jhelom East Docks", new Point3D(1492, 3696, -3), Map.Trammel, "Jhelom"),
        new("Nujel'm Docks", new Point3D(3803, 1279, 5), Map.Trammel, "Nujel'm")
    ];

    private static readonly LocationOption[] _feluccaSmuggleDestinations =
    [
        new("Jhelom Port (Felucca)", new Point3D(1414, 3816, 0), Map.Felucca, "Jhelom"),
        new("Trinsic East Docks (Felucca)", new Point3D(2071, 2855, -3), Map.Felucca, "Trinsic"),
        new("Nujel'm Docks (Felucca)", new Point3D(3803, 1279, 5), Map.Felucca, "Nujel'm")
    ];

    private static readonly CraftOption[] _smithItems =
    [
        new("Katanas", typeof(Katana), 3, 6),
        new("Longswords", typeof(Longsword), 3, 6),
        new("Halberds", typeof(Halberd), 3, 5),
        new("War Hammers", typeof(WarHammer), 3, 5),
        new("Plate Chests", typeof(PlateChest), 2, 4),
        new("Plate Helms", typeof(PlateHelm), 3, 5),
        new("Heater Shields", typeof(HeaterShield), 3, 5)
    ];

    private static readonly CraftOption[] _tailorItems =
    [
        new("Cloaks", typeof(Cloak), 4, 8),
        new("Robes", typeof(Robe), 4, 8),
        new("Leather Chests", typeof(LeatherChest), 3, 6),
        new("Studded Chests", typeof(StuddedChest), 3, 6),
        new("Bone Chests", typeof(BoneChest), 2, 4),
        new("Elven Quivers", typeof(ElvenQuiver), 2, 4)
    ];

    private static readonly CraftOption[] _carpenterItems =
    [
        new("Quarter Staves", typeof(QuarterStaff), 3, 5),
        new("Gnarled Staves", typeof(GnarledStaff), 3, 5),
        new("Wooden Chests", typeof(WoodenChest), 2, 4),
        new("Armoires", typeof(Armoire), 2, 3),
        new("Small Forge Deeds", typeof(SmallForgeDeed), 2, 3),
        new("Arcane Circle Deeds", typeof(ArcaneCircleDeed), 1, 2)
    ];

    private static readonly CraftOption[] _alchemyItems =
    [
        new("Greater Heal Potions", typeof(GreaterHealPotion), 10, 20),
        new("Greater Cure Potions", typeof(GreaterCurePotion), 10, 20),
        new("Greater Explosion Potions", typeof(GreaterExplosionPotion), 10, 18),
        new("Deadly Poison Potions", typeof(DeadlyPoisonPotion), 8, 14),
        new("Total Refresh Potions", typeof(TotalRefreshPotion), 10, 20)
    ];

    private static readonly CraftOption[] _tinkerItems =
    [
        new("Lockpicks", typeof(Lockpick), 10, 15),
        new("Spyglasses", typeof(Spyglass), 6, 10),
        new("Sextants", typeof(Sextant), 6, 10),
        new("Clock Frames", typeof(ClockFrame), 6, 12),
        new("Clock Parts", typeof(ClockParts), 6, 12),
        new("Smith Hammers", typeof(SmithHammer), 6, 10),
        new("Sewing Kits", typeof(SewingKit), 6, 10)
    ];

    private static readonly CraftOption[] _bowyerItems =
    [
        new("Bows", typeof(Bow), 3, 5),
        new("Composite Bows", typeof(CompositeBow), 2, 5),
        new("Heavy Crossbows", typeof(HeavyCrossbow), 2, 5),
        new("Repeating Crossbows", typeof(RepeatingCrossbow), 2, 4),
        new("Yumis", typeof(Yumi), 2, 4)
    ];

    private static readonly CraftOption[] _scribeItems =
    [
        new("Recall Scrolls", typeof(RecallScroll), 6, 12),
        new("Gate Travel Scrolls", typeof(GateTravelScroll), 5, 10),
        new("Flamestrike Scrolls", typeof(FlamestrikeScroll), 5, 10),
        new("Energy Bolt Scrolls", typeof(EnergyBoltScroll), 6, 12),
        new("Mark Scrolls", typeof(MarkScroll), 6, 12),
        new("Runebooks", typeof(Runebook), 2, 2),
        new("Spellbooks", typeof(Spellbook), 2, 2)
    ];

    private static readonly EscortRoute[] _covetousEscorts =
    [
        new(
            "Scholar Aldous",
            "the Trapped Delver",
            "Covetous Level 2",
            new Point3D(5614, 1997, 0),
            new Point3D(5456, 1864, 0),
            Map.Trammel,
            "Covetous",
            ["Covetous", "Covetous Entrance"],
            480,
            2
        ),
        new(
            "Surveyor Mira",
            "the Stranded Explorer",
            "Covetous Level 3",
            new Point3D(5579, 1924, 0),
            new Point3D(5456, 1864, 0),
            Map.Trammel,
            "Covetous",
            ["Covetous", "Covetous Entrance"],
            520,
            3
        )
    ];

    private static readonly EscortRoute[] _wrongEscorts =
    [
        new(
            "Clerk Dunstan",
            "the Wrongful Prisoner",
            "Wrong Level 2",
            new Point3D(5690, 569, 25),
            new Point3D(5825, 631, 5),
            Map.Trammel,
            "Wrong",
            ["Wrong", "Wrong Entrance"],
            550,
            0
        ),
        new(
            "Captain Hollis",
            "the Captured Scout",
            "Wrong Level 3",
            new Point3D(5703, 639, 0),
            new Point3D(5825, 631, 5),
            Map.Trammel,
            "Wrong",
            ["Wrong", "Wrong Entrance"],
            600,
            1
        )
    ];

    private static readonly EscortRoute[] _shameDestardEscorts =
    [
        new(
            "Arcanist Corin",
            "the Stranded Geomancer",
            "Shame Level 3",
            new Point3D(5514, 148, 25),
            new Point3D(5395, 127, 0),
            Map.Trammel,
            "Shame",
            ["Shame"],
            650,
            3
        ),
        new(
            "Ranger Cassian",
            "the Cornered Dragon-Hunter",
            "Destard Level 2",
            new Point3D(5143, 801, 4),
            new Point3D(5243, 1007, 0),
            Map.Trammel,
            "Destard",
            ["Destard"],
            700,
            1
        )
    ];

    private static readonly BossVariant[] _elderLichVariants =
    [
        new("Deceit Level 4", [typeof(LichLord), typeof(AncientLich)], "Deceit", new Point3D(5306, 652, 2), Map.Trammel),
        new("Fire Level 2", [typeof(LichLord), typeof(AncientLich)], "Fire", new Point3D(5702, 1316, 1), Map.Trammel),
        new("Khaldun (Felucca)", [typeof(LichLord), typeof(AncientLich)], "Khaldun", new Point3D(5571, 1302, 0), Map.Felucca)
    ];

    private static readonly BossVariant[] _wyrmVariants =
    [
        new("Ice Demon Lair", [typeof(WhiteWyrm), typeof(ShadowWyrm), typeof(AncientWyrm)], "Ice", new Point3D(5700, 305, 0), Map.Trammel),
        new("Destard Level 3", [typeof(WhiteWyrm), typeof(ShadowWyrm), typeof(AncientWyrm)], "Destard", new Point3D(5137, 986, 5), Map.Trammel)
    ];

    private static readonly BossVariant[] _abyssalVariants =
    [
        new("Hythloth Level 4", [typeof(Balron), typeof(IceFiend), typeof(BloodElemental)], "Hythloth", new Point3D(6059, 89, 24), Map.Trammel),
        new("Ice Demon Lair", [typeof(Balron), typeof(IceFiend), typeof(BloodElemental)], "Ice", new Point3D(5700, 305, 0), Map.Trammel),
        new("Blood Dungeon (Ilshenar)", [typeof(Balron), typeof(IceFiend), typeof(BloodElemental)], "Blood Dungeon", new Point3D(2114, 834, -28), Map.Ilshenar)
    ];

    public static void RegisterAll()
    {
        RegisterSlayTemplates();
        RegisterFetchTemplates();
        RegisterExploreTemplates();
        RegisterCraftTemplates();
        RegisterEscortTemplates();
        RegisterDeliveryTemplates();
        RegisterBossBountyTemplates();
    }

    // Archetype A: Slay Contracts (10 Templates)
    private static void RegisterSlayTemplates()
    {
        RegisterSlay(
            "rad_slay_vermin",
            [NpcProfession.Guard, NpcProfession.Tavern, NpcProfession.Merchant],
            QuestTier.Novice, QuestTier.Novice,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Unassisted,
            "Outskirts Vermin Sweep",
            "Giant Rats, Sewer Rats, Headless Ones, or Mongbats",
            10, 16,
            [typeof(GiantRat), typeof(SewerRat), typeof(HeadlessOne), typeof(Mongbat)],
            requiredRegion: null,
            requiredMap: Map.Trammel,
            waypoint: new QuestWaypoint(new Point3D(1298, 1080, 0), Map.Trammel, "Despise Entrance", "Britannia Outskirts / Despise")
        );

        RegisterSlay(
            "rad_slay_graveyard",
            [NpcProfession.Healer, NpcProfession.Guard, NpcProfession.Mage],
            QuestTier.Novice, QuestTier.Novice,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Unassisted,
            "Graveyard Cleansing",
            "Skeletons, Zombies, or Ghouls",
            10, 15,
            [typeof(Skeleton), typeof(Zombie), typeof(Ghoul)],
            requiredRegion: null,
            requiredMap: Map.Trammel,
            waypoint: new QuestWaypoint(new Point3D(1384, 1497, 10), Map.Trammel, "Britain Graveyard", "Britain Graveyard")
        );

        RegisterSlay(
            "rad_slay_despise",
            [NpcProfession.Guard, NpcProfession.Tavern, NpcProfession.Smith],
            QuestTier.Novice, QuestTier.Journeyman,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Unassisted | QuestModifierFlags.Relentless,
            "Despise Brute Cull",
            "Lizardmen, Ettins, Trolls, or Ogres in Despise",
            10, 16,
            [typeof(Lizardman), typeof(Ettin), typeof(Troll), typeof(Ogre)],
            requiredRegion: "Despise",
            requiredMap: Map.Trammel,
            waypoint: new QuestWaypoint(new Point3D(5501, 570, 59), Map.Trammel, "Despise", "Despise")
        );

        RegisterSlay(
            "rad_slay_orc_cave",
            [NpcProfession.Guard, NpcProfession.Smith, NpcProfession.Bowyer],
            QuestTier.Journeyman, QuestTier.Journeyman,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Unassisted | QuestModifierFlags.Relentless,
            "Orc Cave Warband",
            "Orcs, Orc Captains, Orcish Mages, or Orcish Lords in Orc Cave",
            12, 18,
            [typeof(Orc), typeof(OrcCaptain), typeof(OrcishMage), typeof(OrcishLord)],
            requiredRegion: "Orc Cave",
            requiredMap: Map.Trammel,
            waypoint: new QuestWaypoint(new Point3D(5137, 2014, 0), Map.Trammel, "Orc Cave", "Orc Cave")
        );

        RegisterSlay(
            "rad_slay_covetous",
            [NpcProfession.Tavern, NpcProfession.Bowyer, NpcProfession.Beastmaster],
            QuestTier.Journeyman, QuestTier.Veteran,
            QuestFactionId.DelversLeague,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Unassisted,
            "Covetous Roost Purge",
            "Harpies, Stone Harpies, Gazers, or Dread Spiders in Covetous",
            10, 15,
            [typeof(Harpy), typeof(StoneHarpy), typeof(Gazer), typeof(DreadSpider)],
            requiredRegion: "Covetous",
            requiredMap: Map.Trammel,
            waypoint: new QuestWaypoint(new Point3D(5456, 1863, 0), Map.Trammel, "Covetous", "Covetous")
        );

        RegisterSlay(
            "rad_slay_deceit",
            [NpcProfession.Mage, NpcProfession.Healer, NpcProfession.Scholar],
            QuestTier.Veteran, QuestTier.Veteran,
            QuestFactionId.ArcaneCircle,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless,
            "Deceit Ossuary Purge",
            "Liches, Bone Knights, Bone Magi, Mummies, or Skeletal Knights in Deceit",
            10, 14,
            [typeof(Lich), typeof(BoneKnight), typeof(BoneMagi), typeof(Mummy), typeof(SkeletalKnight)],
            requiredRegion: "Deceit",
            requiredMap: Map.Trammel,
            waypoint: new QuestWaypoint(new Point3D(5137, 650, 5), Map.Trammel, "Deceit", "Deceit")
        );

        RegisterSlay(
            "rad_slay_shame",
            [NpcProfession.Smith, NpcProfession.Alchemist, NpcProfession.Mage],
            QuestTier.Veteran, QuestTier.Veteran,
            QuestFactionId.ArtisansGuild,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Unassisted,
            "Shame Elemental Surge",
            "Elementals in Shame",
            10, 14,
            [typeof(EarthElemental), typeof(AirElemental), typeof(WaterElemental), typeof(PoisonElemental), typeof(BloodElemental)],
            requiredRegion: "Shame",
            requiredMap: Map.Trammel,
            waypoint: new QuestWaypoint(new Point3D(5514, 148, 25), Map.Trammel, "Shame", "Shame")
        );

        RegisterSlay(
            "rad_slay_wrong",
            [NpcProfession.Guard, NpcProfession.Tinker, NpcProfession.Smith],
            QuestTier.Veteran, QuestTier.Master,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Relentless,
            "Wrong Garrison Sweep",
            "Juka Warriors, Juka Mages, Juka Lords, Golems, or Golem Controllers in Wrong",
            10, 14,
            [typeof(JukaWarrior), typeof(JukaMage), typeof(JukaLord), typeof(Golem), typeof(GolemController)],
            requiredRegion: "Wrong",
            requiredMap: Map.Trammel,
            waypoint: new QuestWaypoint(new Point3D(5690, 569, 25), Map.Trammel, "Wrong", "Wrong")
        );

        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: "rad_slay_ice_fire",
            Professions: [NpcProfession.Mage, NpcProfession.Alchemist, NpcProfession.Beastmaster],
            MinTier: QuestTier.Master,
            MaxTier: QuestTier.Master,
            Category: QuestCategory.WorldBounty,
            Faction: QuestFactionId.DelversLeague,
            AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Unassisted | QuestModifierFlags.Relentless,
            Materializer: spec =>
            {
                var useIce = (Mix(spec.Seed, 1) & 1) == 0;
                var count = Range(spec.Seed, 2, 8, 12);
                var region = useIce ? "Ice" : "Fire";
                var targets = useIce
                    ? new[] { typeof(ArcticOgreLord), typeof(IceElemental), typeof(IceFiend), typeof(WhiteWyrm) }
                    : new[] { typeof(Efreet), typeof(FireElemental), typeof(Daemon), typeof(LichLord) };
                var wp = useIce
                    ? new QuestWaypoint(new Point3D(5875, 150, 15), Map.Trammel, "Ice", "Dungeon Ice")
                    : new QuestWaypoint(new Point3D(5790, 1416, 40), Map.Trammel, "Fire", "Dungeon Fire");
                var title = useIce ? "Frostfront Cull: Dungeon Ice" : "Cinderfront Cull: Dungeon Fire";
                var desc = useIce
                    ? "Slay Arctic Ogre Lords, Ice Elementals, Ice Fiends, or White Wyrms in Ice"
                    : "Slay Efreets, Fire Elementals, Daemons, or Lich Lords in Fire";

                return BuildRadiantDefinition(
                    spec,
                    title,
                    $"Eliminate {count} elite threats inside Dungeon {region}.",
                    $"Reports from Dungeon {region} warn of surging monsters pushing toward the upper halls. Put down {count} of them and report back for full bounty pay.",
                    $"Dungeon {region} breathes easier thanks to your steel. Here is your bounty!",
                    QuestCategory.WorldBounty,
                    QuestFactionId.DelversLeague,
                    QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Unassisted | QuestModifierFlags.Relentless,
                    [
                        new KillObjectiveDefinition("slay_target", desc, count, targets, RequiredRegion: region, RequiredMap: Map.Trammel, Waypoint: wp)
                    ]
                );
            }
        ));

        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: "rad_slay_destard_hythloth",
            Professions: [NpcProfession.Guard, NpcProfession.Tavern, NpcProfession.Scholar],
            MinTier: QuestTier.Master,
            MaxTier: QuestTier.Legendary,
            Category: QuestCategory.WorldBounty,
            Faction: QuestFactionId.DelversLeague,
            AllowedModifiers: QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Unassisted | QuestModifierFlags.Relentless,
            Materializer: spec =>
            {
                var useDestard = (Mix(spec.Seed, 1) & 1) == 0;
                var count = Range(spec.Seed, 2, 6, 10);
                var region = useDestard ? "Destard" : "Hythloth";
                var targets = useDestard
                    ? new[] { typeof(Drake), typeof(Dragon), typeof(ShadowWyrm) }
                    : new[] { typeof(Daemon), typeof(FireGargoyle), typeof(Balron), typeof(ElderGazer) };
                var wp = useDestard
                    ? new QuestWaypoint(new Point3D(5143, 801, 4), Map.Trammel, "Destard", "Dungeon Destard")
                    : new QuestWaypoint(new Point3D(6059, 89, 24), Map.Trammel, "Hythloth", "Dungeon Hythloth");
                var title = useDestard ? "Dragonscale Bounty: Destard" : "Abyssal Bounty: Hythloth";
                var desc = useDestard
                    ? "Slay Drakes, Dragons, or Shadow Wyrms in Destard"
                    : "Slay Daemons, Fire Gargoyles, Balrons, or Elder Gazers in Hythloth";

                return BuildRadiantDefinition(
                    spec,
                    title,
                    $"Cull {count} apex monsters inside Dungeon {region}.",
                    $"Only seasoned hunters walk back out of {region}. Clear {count} apex threats inside {region} and collect a heavyweight Britannia payout.",
                    $"Apex prey felled—every coin and Britannia Dollar of this bounty is well earned!",
                    QuestCategory.WorldBounty,
                    QuestFactionId.DelversLeague,
                    QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge | QuestModifierFlags.Unassisted | QuestModifierFlags.Relentless,
                    [
                        new KillObjectiveDefinition("slay_target", desc, count, targets, RequiredRegion: region, RequiredMap: Map.Trammel, Waypoint: wp)
                    ]
                );
            }
        ));
    }

    // Archetype B: Fetch & Rare Quest-Drop Contracts (6 Templates)
    private static void RegisterFetchTemplates()
    {
        RegisterMobDropFetch(
            "rad_fetch_venom",
            [NpcProfession.Alchemist, NpcProfession.Healer],
            QuestTier.Journeyman, QuestTier.Journeyman,
            QuestFactionId.ArcaneCircle,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.NoFastTravel,
            "Venom Extraction Contract",
            "Glistening Venom Sac",
            5, 8, 0.55, 0x0E24, 0x44,
            [typeof(Scorpion), typeof(GiantSpider), typeof(DreadSpider)],
            dropRegion: null,
            waypoint: new QuestWaypoint(new Point3D(5456, 1863, 0), Map.Trammel, "Covetous", "Covetous / Shame")
        );

        RegisterMobDropFetch(
            "rad_fetch_ectoplasm",
            [NpcProfession.Mage, NpcProfession.Scholar],
            QuestTier.Veteran, QuestTier.Veteran,
            QuestFactionId.ArcaneCircle,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless,
            "Resonant Ectoplasm Harvest",
            "Resonant Ectoplasm",
            5, 8, 0.50, 0x0F8E, 0x480,
            [typeof(Spectre), typeof(Wraith), typeof(Shade), typeof(Lich)],
            dropRegion: "Deceit",
            waypoint: new QuestWaypoint(new Point3D(5137, 650, 5), Map.Trammel, "Deceit", "Deceit")
        );

        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: "rad_fetch_bio_samples",
            Professions: [NpcProfession.Beastmaster, NpcProfession.Alchemist],
            MinTier: QuestTier.Journeyman,
            MaxTier: QuestTier.Master,
            Category: QuestCategory.WorldBounty,
            Faction: QuestFactionId.WildsWardens,
            AllowedModifiers: QuestModifierFlags.TimedTrial,
            Materializer: spec =>
            {
                var useOrganics = (Mix(spec.Seed, 1) & 1) == 0;
                QuestObjectiveDefinition obj;
                string summary;
                if (useOrganics)
                {
                    var qty = spec.Tier switch
                    {
                        QuestTier.Journeyman => 40,
                        QuestTier.Veteran    => 70,
                        _                    => 100
                    };
                    summary = $"Deliver {qty} Bio-Organic Matter to fuel Britannia's bio-engineering benches.";
                    obj = new FetchObjectiveDefinition(
                        "fetch_bio_organics",
                        $"Deliver {qty} Bio-Organic Matter",
                        qty,
                        ItemType: typeof(BioOrganicMatter),
                        ConsumeOnTurnIn: true,
                        Waypoint: new QuestWaypoint(new Point3D(1392, 1657, 30), Map.Trammel, "Britain", "Britain Stables")
                    );
                }
                else
                {
                    var qty = 5;
                    summary = "Harvest 5 Pristine Genetic Tissue samples from Ogre Lords, Ant Lions, or Dragons.";
                    obj = new FetchObjectiveDefinition(
                        "fetch_genetic_tissue",
                        "Collect Pristine Genetic Tissue from Ogre Lords, Ant Lions, or Dragons",
                        qty,
                        IsMobQuestDrop: true,
                        DropSourceMobTypes: [typeof(OgreLord), typeof(AntLion), typeof(Dragon)],
                        DropChance: 0.60,
                        DropItemName: "Pristine Genetic Tissue",
                        DropItemId: 0x0E24,
                        DropHue: 0x489,
                        DirectToBackpack: true,
                        ConsumeOnTurnIn: true,
                        Waypoint: new QuestWaypoint(new Point3D(5143, 801, 4), Map.Trammel, "Destard", "Destard / Despise")
                    );
                }

                return BuildRadiantDefinition(
                    spec,
                    "Bio-Specimen Requisition",
                    summary,
                    $"Our breeders and alchemists are short on viable bio-samples. {summary}",
                    "Fresh and uncontaminated—the Wilds Wardens thank you!",
                    QuestCategory.WorldBounty,
                    QuestFactionId.WildsWardens,
                    QuestModifierFlags.TimedTrial,
                    [obj]
                );
            }
        ));

        RegisterMobDropFetch(
            "rad_fetch_ore_hearts",
            [NpcProfession.Smith, NpcProfession.Tinker],
            QuestTier.Veteran, QuestTier.Master,
            QuestFactionId.ArtisansGuild,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge,
            "Crystalline Ore Heart Extraction",
            "Crystalline Ore Heart",
            5, 7, 0.50, 0x19B9, 0x489,
            [typeof(EarthElemental), typeof(DullCopperElemental), typeof(ShadowIronElemental), typeof(ValoriteElemental)],
            dropRegion: "Shame",
            waypoint: new QuestWaypoint(new Point3D(5514, 148, 25), Map.Trammel, "Shame", "Shame")
        );

        RegisterMobDropFetch(
            "rad_fetch_daemon_horns",
            [NpcProfession.Mage, NpcProfession.Guard, NpcProfession.Tavern],
            QuestTier.Master, QuestTier.Master,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless,
            "Charred Daemon Horn Collection",
            "Charred Daemon Horn",
            5, 8, 0.45, 0x0F78, 0x21,
            [typeof(Daemon), typeof(Gargoyle), typeof(FireGargoyle), typeof(HellHound)],
            dropRegion: null,
            waypoint: new QuestWaypoint(new Point3D(6059, 89, 24), Map.Trammel, "Hythloth", "Hythloth / Fire")
        );

        RegisterMobDropFetch(
            "rad_fetch_sea_pearls",
            [NpcProfession.Mariner, NpcProfession.Tavern, NpcProfession.Merchant],
            QuestTier.Veteran, QuestTier.Veteran,
            QuestFactionId.ShadowSyndicate,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Unassisted,
            "Leviathan Pearl Salvage",
            "Leviathan Pearl",
            4, 6, 0.50, 0x3196, 0x481,
            [typeof(SeaSerpent), typeof(DeepSeaSerpent), typeof(Kraken)],
            dropRegion: null,
            waypoint: new QuestWaypoint(new Point3D(5514, 148, 25), Map.Trammel, "Shame", "Shame Waters / Open Sea")
        );
    }

    // Archetype C: Exploration, Shrine Survey & Scout Contracts (4 Templates)
    private static void RegisterExploreTemplates()
    {
        RegisterRotatingExplore(
            "rad_explore_trammel_shrine",
            [NpcProfession.Healer, NpcProfession.Scholar, NpcProfession.Mage],
            QuestTier.Novice, QuestTier.Journeyman,
            QuestFactionId.ArcaneCircle,
            QuestModifierFlags.NoFastTravel | QuestModifierFlags.TimedTrial,
            "Trammel Shrine Pilgrimage",
            _trammelShrines,
            radius: 10
        );

        RegisterRotatingExplore(
            "rad_explore_dungeon_depth",
            [NpcProfession.Scholar, NpcProfession.Guard, NpcProfession.Tavern],
            QuestTier.Journeyman, QuestTier.Master,
            QuestFactionId.DelversLeague,
            QuestModifierFlags.NoFastTravel | QuestModifierFlags.Relentless | QuestModifierFlags.TimedTrial,
            "Deep Dungeon Cartography",
            _dungeonDepths,
            radius: 10
        );

        RegisterRotatingExplore(
            "rad_explore_ilshenar_shrine",
            [NpcProfession.Mage, NpcProfession.Scholar, NpcProfession.Healer],
            QuestTier.Veteran, QuestTier.Master,
            QuestFactionId.ArcaneCircle,
            QuestModifierFlags.NoFastTravel | QuestModifierFlags.TimedTrial,
            "Ilshenar Ley-Shrine Survey",
            _ilshenarShrines,
            radius: 10
        );

        RegisterRotatingExplore(
            "rad_explore_khaldun_doom",
            [NpcProfession.Scholar, NpcProfession.Guard],
            QuestTier.Master, QuestTier.Legendary,
            QuestFactionId.DelversLeague,
            QuestModifierFlags.Relentless | QuestModifierFlags.TimedTrial,
            "Forbidden Reliquary Recon",
            _khaldunDoomSites,
            radius: 12
        );
    }

    // Archetype D: Artisan Craft & Deliver Contracts (7 Templates — all 7 craft disciplines!)
    private static void RegisterCraftTemplates()
    {
        RegisterCraftTemplate(
            "rad_craft_smith",
            [NpcProfession.Smith],
            QuestTier.Novice, QuestTier.Master,
            QuestFactionId.ArtisansGuild,
            "Blacksmithy Guild Commission",
            _smithItems,
            CraftResourceType.Metal
        );

        RegisterCraftTemplate(
            "rad_craft_tailor",
            [NpcProfession.Tailor],
            QuestTier.Novice, QuestTier.Master,
            QuestFactionId.ArtisansGuild,
            "Tailoring Guild Commission",
            _tailorItems,
            CraftResourceType.Leather
        );

        RegisterCraftTemplate(
            "rad_craft_carpenter",
            [NpcProfession.Carpenter],
            QuestTier.Novice, QuestTier.Master,
            QuestFactionId.ArtisansGuild,
            "Carpentry Guild Commission",
            _carpenterItems,
            CraftResourceType.Wood
        );

        RegisterCraftTemplate(
            "rad_craft_alchemy",
            [NpcProfession.Alchemist, NpcProfession.Healer],
            QuestTier.Novice, QuestTier.Master,
            QuestFactionId.ArtisansGuild,
            "Alchemical Brew Commission",
            _alchemyItems,
            CraftResourceType.None
        );

        RegisterCraftTemplate(
            "rad_craft_tinker",
            [NpcProfession.Tinker, NpcProfession.Merchant],
            QuestTier.Novice, QuestTier.Veteran,
            QuestFactionId.ArtisansGuild,
            "Tinkering Supply Commission",
            _tinkerItems,
            CraftResourceType.None
        );

        RegisterCraftTemplate(
            "rad_craft_bowyer",
            [NpcProfession.Bowyer, NpcProfession.Guard],
            QuestTier.Novice, QuestTier.Master,
            QuestFactionId.ArtisansGuild,
            "Bowcraft Armory Commission",
            _bowyerItems,
            CraftResourceType.Wood
        );

        RegisterCraftTemplate(
            "rad_craft_scribe",
            [NpcProfession.Mage, NpcProfession.Scholar],
            QuestTier.Journeyman, QuestTier.Master,
            QuestFactionId.ArcaneCircle,
            "Inscription Ledger Commission",
            _scribeItems,
            CraftResourceType.None
        );
    }

    // Archetype E: No-Portal Dungeon Rescue Escort Contracts (5 Templates)
    private static void RegisterEscortTemplates()
    {
        RegisterEscortTemplate(
            "rad_escort_despise",
            [NpcProfession.Healer, NpcProfession.Guard, NpcProfession.Tavern],
            QuestTier.Novice, QuestTier.Journeyman,
            QuestFactionId.DelversLeague,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless,
            [
                new EscortRoute(
                    "Scout Tomas",
                    "the Lost Delver",
                    "Despise Level 2",
                    new Point3D(5519, 673, 20),
                    new Point3D(5588, 631, 30),
                    Map.Trammel,
                    "Despise",
                    ["Despise", "Despise Entrance", "Despise Passage"],
                    380,
                    2
                )
            ]
        );

        RegisterEscortTemplate(
            "rad_escort_covetous",
            [NpcProfession.Healer, NpcProfession.Scholar, NpcProfession.Merchant],
            QuestTier.Journeyman, QuestTier.Veteran,
            QuestFactionId.DelversLeague,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted,
            _covetousEscorts
        );

        RegisterEscortTemplate(
            "rad_escort_deceit",
            [NpcProfession.Healer, NpcProfession.Mage, NpcProfession.Guard],
            QuestTier.Veteran, QuestTier.Veteran,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted,
            [
                new EscortRoute(
                    "Acolyte Brann",
                    "the Trapped Initiate",
                    "Deceit Level 3",
                    new Point3D(5137, 650, 5),
                    new Point3D(5188, 639, 0),
                    Map.Trammel,
                    "Deceit",
                    ["Deceit"],
                    520,
                    3
                )
            ]
        );

        RegisterEscortTemplate(
            "rad_escort_wrong",
            [NpcProfession.Guard, NpcProfession.Tinker, NpcProfession.Healer],
            QuestTier.Veteran, QuestTier.Master,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted,
            _wrongEscorts
        );

        RegisterEscortTemplate(
            "rad_escort_shame_destard",
            [NpcProfession.Guard, NpcProfession.Scholar, NpcProfession.Beastmaster],
            QuestTier.Master, QuestTier.Master,
            QuestFactionId.DelversLeague,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.Relentless | QuestModifierFlags.Unassisted,
            _shameDestardEscorts
        );
    }

    // Archetype F: Urgent Delivery & Freighting Contracts (4 Templates)
    private static void RegisterDeliveryTemplates()
    {
        RegisterDeliveryTemplate(
            "rad_deliver_town_satchel",
            [NpcProfession.Merchant, NpcProfession.Tavern, NpcProfession.Tinker, NpcProfession.Tailor, NpcProfession.Carpenter],
            QuestTier.Novice, QuestTier.Journeyman,
            QuestFactionId.ArtisansGuild,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.NoFastTravel,
            "Town Bank Courier Satchel",
            "Sealed Bank Satchel",
            0x0E76, 0x59,
            typeof(Banker),
            _trammelBanks,
            hazardBonusMultiplier: 1.0,
            requireNoFastTravel: false
        );

        RegisterDeliveryTemplate(
            "rad_deliver_antidote_rush",
            [NpcProfession.Alchemist, NpcProfession.Healer],
            QuestTier.Journeyman, QuestTier.Journeyman,
            QuestFactionId.OrderOfTrinsic,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.NoFastTravel,
            "Urgent Antidote Dispatch",
            "Chilled Antidote Crate",
            0x0E7E, 0x44,
            typeof(BaseVendor),
            _antidoteDestinations,
            hazardBonusMultiplier: 1.0,
            requireNoFastTravel: false
        );

        RegisterDeliveryTemplate(
            "rad_deliver_harbor_manifest",
            [NpcProfession.Mariner, NpcProfession.Merchant],
            QuestTier.Journeyman, QuestTier.Veteran,
            QuestFactionId.ShadowSyndicate,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.NoFastTravel,
            "Harbor Manifest Run",
            "Maritime Trade Ledger",
            0x0FF0, 0x489,
            typeof(BaseVendor),
            _harborDocks,
            hazardBonusMultiplier: 1.0,
            requireNoFastTravel: false
        );

        RegisterDeliveryTemplate(
            "rad_deliver_felucca_smuggle",
            [NpcProfession.Merchant, NpcProfession.Tavern, NpcProfession.Mariner],
            QuestTier.Veteran, QuestTier.Master,
            QuestFactionId.ShadowSyndicate,
            QuestModifierFlags.TimedTrial | QuestModifierFlags.NoFastTravel | QuestModifierFlags.Relentless,
            "Felucca Black-Market Freight",
            "Sealed Felucca Contraband Crate",
            0x0E7F, 0x21,
            typeof(BaseVendor),
            _feluccaSmuggleDestinations,
            hazardBonusMultiplier: 1.35,
            requireNoFastTravel: true
        );
    }

    // Archetype G: Path of Exile-Style Modified Boss & Elite Bounty Contracts (5 Templates)
    private static void RegisterBossBountyTemplates()
    {
        RegisterBossBounty(
            "rad_boss_titan_lord",
            [NpcProfession.Guard, NpcProfession.Tavern],
            QuestTier.Journeyman, QuestTier.Veteran,
            QuestFactionId.OrderOfTrinsic,
            "Colossus Bounty",
            "Slay Ogre Lords, Cyclopes, or Titans",
            minCount: 1, maxCount: 2,
            [
                new BossVariant("Despise Level 3", [typeof(OgreLord), typeof(Cyclops), typeof(Titan)], null, new Point3D(5407, 859, 45), Map.Trammel)
            ]
        );

        RegisterBossBounty(
            "rad_boss_elder_lich",
            [NpcProfession.Mage, NpcProfession.Healer, NpcProfession.Scholar],
            QuestTier.Veteran, QuestTier.Master,
            QuestFactionId.ArcaneCircle,
            "Elder Lich Bounty",
            "Slay Lich Lords or Ancient Liches",
            minCount: 1, maxCount: 2,
            _elderLichVariants
        );

        RegisterBossBounty(
            "rad_boss_wyrm_bounty",
            [NpcProfession.Guard, NpcProfession.Beastmaster, NpcProfession.Tavern],
            QuestTier.Master, QuestTier.Legendary,
            QuestFactionId.WildsWardens,
            "Elder Wyrm Bounty",
            "Slay a White Wyrm, Shadow Wyrm, or Ancient Wyrm",
            minCount: 1, maxCount: 1,
            _wyrmVariants
        );

        RegisterBossBounty(
            "rad_boss_abyssal_lord",
            [NpcProfession.Guard, NpcProfession.Mage, NpcProfession.Scholar],
            QuestTier.Master, QuestTier.Legendary,
            QuestFactionId.DelversLeague,
            "Abyssal Lord Bounty",
            "Slay a Balron, Ice Fiend, or Blood Elemental",
            minCount: 1, maxCount: 1,
            _abyssalVariants
        );

        RegisterBossBounty(
            "rad_boss_pinnacle_gauntlet",
            [NpcProfession.Guard, NpcProfession.Scholar],
            QuestTier.Legendary, QuestTier.Legendary,
            QuestFactionId.OrderOfTrinsic,
            "Pinnacle Gauntlet / Champion Contract",
            "Defeat a Doom Gauntlet Boss or Champion Spawn Lord",
            minCount: 1, maxCount: 1,
            [
                new BossVariant(
                    "Doom Gauntlet / Champion Altars",
                    [
                        typeof(DemonKnight), typeof(DarknightCreeper), typeof(FleshRenderer), typeof(Impaler), typeof(ShadowKnight),
                        typeof(Barracoon), typeof(Mephitis), typeof(Neira), typeof(Rikktor),
                        typeof(Semidar), typeof(LordOaks), typeof(Serado), typeof(Ilhenir)
                    ],
                    null,
                    new Point3D(433, 331, -2),
                    Map.Malas
                )
            ]
        );
    }

    private static void RegisterSlay(
        string templateId,
        NpcProfession[] professions,
        QuestTier minTier,
        QuestTier maxTier,
        QuestFactionId faction,
        QuestModifierFlags modifiers,
        string title,
        string targetLabel,
        int minCount,
        int maxCount,
        Type[] targets,
        string requiredRegion,
        Map requiredMap,
        QuestWaypoint waypoint
    )
    {
        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: templateId,
            Professions: professions,
            MinTier: minTier,
            MaxTier: maxTier,
            Category: QuestCategory.WorldBounty,
            Faction: faction,
            AllowedModifiers: modifiers,
            Materializer: spec =>
            {
                var count = Range(spec.Seed, 1, minCount, maxCount);
                return BuildRadiantDefinition(
                    spec,
                    title,
                    $"Slay {count} {targetLabel}.",
                    $"Our scouts posted a fresh bounty: thin out {count} {targetLabel} before they overrun the nearby roads.",
                    "Clean work! Here is your bounty in gold, tokens, and Britannia Dollars.",
                    QuestCategory.WorldBounty,
                    faction,
                    modifiers,
                    [
                        new KillObjectiveDefinition(
                            "slay_target",
                            $"Slay {targetLabel}",
                            count,
                            targets,
                            RequiredRegion: requiredRegion,
                            RequiredMap: requiredMap,
                            Waypoint: waypoint
                        )
                    ]
                );
            }
        ));
    }

    private static void RegisterMobDropFetch(
        string templateId,
        NpcProfession[] professions,
        QuestTier minTier,
        QuestTier maxTier,
        QuestFactionId faction,
        QuestModifierFlags modifiers,
        string title,
        string dropName,
        int minCount,
        int maxCount,
        double dropChance,
        int itemId,
        int hue,
        Type[] sourceMobs,
        string dropRegion,
        QuestWaypoint waypoint
    )
    {
        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: templateId,
            Professions: professions,
            MinTier: minTier,
            MaxTier: maxTier,
            Category: QuestCategory.WorldBounty,
            Faction: faction,
            AllowedModifiers: modifiers,
            Materializer: spec =>
            {
                var count = Range(spec.Seed, 1, minCount, maxCount);
                return BuildRadiantDefinition(
                    spec,
                    title,
                    $"Recover {count}x {dropName}.",
                    $"We urgently need {count} samples of {dropName} for Britannia's guilds. Hunt the creatures carrying them and return the batch.",
                    $"Every {dropName} accounted for! Take your full guild payout.",
                    QuestCategory.WorldBounty,
                    faction,
                    modifiers,
                    [
                        new FetchObjectiveDefinition(
                            "fetch_drop",
                            $"Collect {dropName}",
                            count,
                            IsMobQuestDrop: true,
                            DropSourceMobTypes: sourceMobs,
                            DropRegion: dropRegion,
                            DropChance: dropChance,
                            DropItemName: dropName,
                            DropItemId: itemId,
                            DropHue: hue,
                            DirectToBackpack: true,
                            ConsumeOnTurnIn: true,
                            Waypoint: waypoint
                        )
                    ]
                );
            }
        ));
    }

    private static void RegisterRotatingExplore(
        string templateId,
        NpcProfession[] professions,
        QuestTier minTier,
        QuestTier maxTier,
        QuestFactionId faction,
        QuestModifierFlags modifiers,
        string titlePrefix,
        LocationOption[] options,
        int radius
    )
    {
        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: templateId,
            Professions: professions,
            MinTier: minTier,
            MaxTier: maxTier,
            Category: QuestCategory.Exploration,
            Faction: faction,
            AllowedModifiers: modifiers,
            Materializer: spec =>
            {
                var site = Pick(spec.Seed, 1, options);
                return BuildRadiantDefinition(
                    spec,
                    $"{titlePrefix}: {site.Label}",
                    $"Travel to {site.Label} and survey the site.",
                    $"Cartographers and sages need a fresh reading from {site.Label}. Reach the landmark safely and return with your report.",
                    $"Your survey of {site.Label} is recorded in Britannia's ledgers. Well traveled!",
                    QuestCategory.Exploration,
                    faction,
                    modifiers,
                    [
                        new ExploreVisitObjectiveDefinition(
                            "visit_site",
                            $"Survey {site.Label}",
                            site.Location,
                            site.Map,
                            Radius: radius,
                            Waypoint: new QuestWaypoint(site.Location, site.Map, site.RegionName, site.Label)
                        )
                    ]
                );
            }
        ));
    }

    private static void RegisterCraftTemplate(
        string templateId,
        NpcProfession[] professions,
        QuestTier minTier,
        QuestTier maxTier,
        QuestFactionId faction,
        string titlePrefix,
        CraftOption[] items,
        CraftResourceType resourceType
    )
    {
        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: templateId,
            Professions: professions,
            MinTier: minTier,
            MaxTier: maxTier,
            Category: QuestCategory.Artisan,
            Faction: faction,
            AllowedModifiers: QuestModifierFlags.IronmanCraft | QuestModifierFlags.TimedTrial,
            Materializer: spec =>
            {
                var option = Pick(spec.Seed, 1, items);
                var count = Range(spec.Seed, 2, option.MinCount, option.MaxCount);
                var requireExceptional = spec.Tier >= QuestTier.Veteran;
                var allowedResources = GetTierCraftResources(resourceType, spec.Tier);
                var qualityLabel = requireExceptional ? "Exceptional " : string.Empty;
                var tierNote = allowedResources != null ? $" ({GetResourceTierLabel(resourceType, spec.Tier)})" : string.Empty;

                return BuildRadiantDefinition(
                    spec,
                    $"{titlePrefix}: {option.Label}",
                    $"Craft and deliver {count}x {qualityLabel}{option.Label}{tierNote}.",
                    $"The guild workshop has an urgent order for {count}x {qualityLabel}{option.Label}{tierNote}. Every piece must be handcrafted by you—vendor goods will be refused!",
                    "First-rate craftsmanship! The guild pays promptly for true artisan work.",
                    QuestCategory.Artisan,
                    faction,
                    QuestModifierFlags.IronmanCraft | QuestModifierFlags.TimedTrial,
                    [
                        new CraftDeliverObjectiveDefinition(
                            "craft_order",
                            $"Craft {count}x {qualityLabel}{option.Label}{tierNote}",
                            count,
                            option.ItemType,
                            RequirePlayerConstructed: true,
                            RequireExceptional: requireExceptional,
                            AllowedResources: allowedResources,
                            ConsumeOnTurnIn: true
                        )
                    ]
                );
            }
        ));
    }

    private static void RegisterEscortTemplate(
        string templateId,
        NpcProfession[] professions,
        QuestTier minTier,
        QuestTier maxTier,
        QuestFactionId faction,
        QuestModifierFlags modifiers,
        EscortRoute[] routes
    )
    {
        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: templateId,
            Professions: professions,
            MinTier: minTier,
            MaxTier: maxTier,
            Category: QuestCategory.DungeonEscort,
            Faction: faction,
            AllowedModifiers: modifiers,
            Materializer: spec =>
            {
                var route = Pick(spec.Seed, 1, routes);
                return BuildRadiantDefinition(
                    spec,
                    $"Dungeon Rescue: {route.DungeonLabel}",
                    $"Find {route.CaptiveName} in {route.DungeonLabel} and escort them to the exit on foot (No Portals).",
                    $"{route.CaptiveName} sent a distress flare from {route.DungeonLabel}! Fight down to them and lead them out stair by stair—portals, recalls, and moongates are strictly blocked during dungeon rescues.",
                    $"{route.CaptiveName} made it out alive! Britannia honors those who never leave a traveler in the dark.",
                    QuestCategory.DungeonEscort,
                    faction,
                    modifiers,
                    [
                        new DungeonRescueEscortObjectiveDefinition(
                            "escort_captive",
                            $"Escort {route.CaptiveName} from {route.DungeonLabel} to the exit (No Portals)",
                            route.CaptiveName,
                            route.CaptiveTitle,
                            route.CaptiveSpawn,
                            route.Map,
                            route.DungeonRegion,
                            route.AllowedRegions,
                            route.ExitCenter,
                            ExitZoneRadius: 10,
                            ExitRegion: route.DungeonRegion,
                            CaptiveHits: route.CaptiveHits,
                            CaptiveOutfitPreset: route.OutfitPreset
                        )
                    ],
                    payoutScale: 1.15
                );
            }
        ));
    }

    private static void RegisterDeliveryTemplate(
        string templateId,
        NpcProfession[] professions,
        QuestTier minTier,
        QuestTier maxTier,
        QuestFactionId faction,
        QuestModifierFlags modifiers,
        string titlePrefix,
        string parcelName,
        int parcelItemId,
        int parcelHue,
        Type recipientType,
        LocationOption[] destinations,
        double hazardBonusMultiplier,
        bool requireNoFastTravel
    )
    {
        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: templateId,
            Professions: professions,
            MinTier: minTier,
            MaxTier: maxTier,
            Category: QuestCategory.WorldBounty,
            Faction: faction,
            AllowedModifiers: modifiers,
            Materializer: spec =>
            {
                var dest = Pick(spec.Seed, 1, destinations);
                return BuildRadiantDefinition(
                    spec,
                    $"{titlePrefix}: {dest.Label}",
                    $"Deliver {parcelName} to {dest.Label}.",
                    $"Take this {parcelName} straight to {dest.Label} and hand it off to the local agent there. Keep it safe along the road!",
                    $"Delivered to {dest.Label} right on schedule! Here is your courier fee.",
                    QuestCategory.WorldBounty,
                    faction,
                    modifiers,
                    [
                        new DeliverParcelObjectiveDefinition(
                            "deliver_parcel",
                            $"Deliver {parcelName} to {dest.Label}",
                            parcelName,
                            parcelItemId,
                            parcelHue,
                            RecipientNpcType: recipientType,
                            RecipientName: null,
                            RecipientRegion: dest.RegionName,
                            RequireNoFastTravel: requireNoFastTravel,
                            Waypoint: new QuestWaypoint(dest.Location, dest.Map, dest.RegionName, dest.Label)
                        )
                    ],
                    payoutScale: hazardBonusMultiplier
                );
            }
        ));
    }

    private static void RegisterBossBounty(
        string templateId,
        NpcProfession[] professions,
        QuestTier minTier,
        QuestTier maxTier,
        QuestFactionId faction,
        string titlePrefix,
        string objectiveDescription,
        int minCount,
        int maxCount,
        BossVariant[] variants
    )
    {
        const QuestModifierFlags bossMods =
            QuestModifierFlags.TimedTrial | QuestModifierFlags.ParagonSurge |
            QuestModifierFlags.Unassisted | QuestModifierFlags.Relentless;

        QuestRegistry.RegisterRadiantTemplate(new RadiantQuestTemplate(
            TemplateId: templateId,
            Professions: professions,
            MinTier: minTier,
            MaxTier: maxTier,
            Category: QuestCategory.PinnacleBoss,
            Faction: faction,
            AllowedModifiers: bossMods,
            Materializer: spec =>
            {
                var variant = Pick(spec.Seed, 1, variants);
                var count = Range(spec.Seed, 2, minCount, maxCount);
                return BuildRadiantDefinition(
                    spec,
                    $"{titlePrefix}: {variant.Label}",
                    $"{objectiveDescription} ({count}x) at {variant.Label}.",
                    $"An apex threat has been sighted near {variant.Label}. Hunt it down—and stack Trial Modifiers if you want maximum Tokens and Britannia Dollars!",
                    $"A legendary kill! Every guild across Britannia will hear of your triumph at {variant.Label}.",
                    QuestCategory.PinnacleBoss,
                    faction,
                    bossMods,
                    [
                        new BossSlayObjectiveDefinition(
                            "slay_boss",
                            objectiveDescription,
                            count,
                            variant.BossTypes,
                            RequiredRegion: variant.RegionName,
                            Waypoint: new QuestWaypoint(variant.WaypointLoc, variant.Map, variant.RegionName ?? variant.Label, variant.Label)
                        )
                    ],
                    payoutScale: 1.25
                );
            }
        ));
    }

    private static QuestDefinition BuildRadiantDefinition(
        RadiantSpec spec,
        string title,
        string summary,
        string lore,
        string completion,
        QuestCategory category,
        QuestFactionId faction,
        QuestModifierFlags allowedModifiers,
        QuestObjectiveDefinition[] objectives,
        double payoutScale = 1.0
    )
    {
        var (baseGold, baseTokens, baseBd, baseRenown) = QuestRewardCurves.GetRadiantBase(spec.Tier);
        var gold = Math.Max(500, (int)Math.Round(baseGold * payoutScale));
        var tokens = Math.Max(100, (int)Math.Round(baseTokens * payoutScale));
        var bd = Math.Max(1, (int)Math.Round(baseBd * payoutScale));
        var renown = Math.Max(25, (int)Math.Round(baseRenown * payoutScale));

        var giverId = spec.GiverSerial != Serial.Zero ? $"npc:{spec.GiverSerial.Value:X8}" : "board";

        return new QuestDefinition(
            QuestId: spec.BuildQuestId(),
            Title: title,
            Summary: summary,
            LoreText: lore,
            CompletionText: completion,
            Category: category,
            Tier: spec.Tier,
            Repeatability: QuestRepeatability.Radiant,
            Cooldown: TimeSpan.Zero,
            GiverId: giverId,
            TurnInGiverId: null,
            ChainId: null,
            ChainStage: 0,
            NextQuestId: null,
            Prerequisites: new QuestPrerequisites(),
            Objectives: objectives,
            Rewards: new QuestRewardDefinition(
                Gold: gold,
                Tokens: tokens,
                BritanniaDollars: bd,
                RenownFaction: faction,
                RenownAmount: renown
            ),
            AllowedModifiers: allowedModifiers,
            TimedTrialLimit: QuestRewardCurves.GetDefaultTimedTrialLimit(spec.Tier),
            AutoCompleteOnObjectivesDone: spec.GiverSerial == Serial.Zero
        );
    }

    private static CraftResource[] GetTierCraftResources(CraftResourceType type, QuestTier tier)
    {
        if (type == CraftResourceType.None || tier <= QuestTier.Novice)
        {
            return null;
        }

        return (type, tier) switch
        {
            (CraftResourceType.Metal, QuestTier.Journeyman) =>
            [
                CraftResource.DullCopper, CraftResource.ShadowIron, CraftResource.Copper, CraftResource.Bronze,
                CraftResource.Gold, CraftResource.Agapite, CraftResource.Verite, CraftResource.Valorite,
                CraftResource.Blaze, CraftResource.Ice, CraftResource.Toxic, CraftResource.Electrum, CraftResource.Platinum,
                CraftResource.ExcelsiorDullCopper, CraftResource.ExcelsiorShadowIron, CraftResource.ExcelsiorCopper,
                CraftResource.ExcelsiorBronze, CraftResource.ExcelsiorGold, CraftResource.ExcelsiorAgapite,
                CraftResource.ExcelsiorVerite, CraftResource.ExcelsiorValorite
            ],
            (CraftResourceType.Metal, QuestTier.Veteran) =>
            [
                CraftResource.Gold, CraftResource.Agapite, CraftResource.Verite, CraftResource.Valorite,
                CraftResource.Blaze, CraftResource.Ice, CraftResource.Toxic, CraftResource.Electrum, CraftResource.Platinum,
                CraftResource.ExcelsiorGold, CraftResource.ExcelsiorAgapite, CraftResource.ExcelsiorVerite,
                CraftResource.ExcelsiorValorite
            ],
            (CraftResourceType.Metal, >= QuestTier.Master) =>
            [
                CraftResource.Verite, CraftResource.Valorite,
                CraftResource.Blaze, CraftResource.Ice, CraftResource.Toxic, CraftResource.Electrum, CraftResource.Platinum,
                CraftResource.ExcelsiorVerite, CraftResource.ExcelsiorValorite
            ],
            (CraftResourceType.Leather, QuestTier.Journeyman) =>
            [
                CraftResource.SpinedLeather, CraftResource.HornedLeather, CraftResource.BarbedLeather,
                CraftResource.PolarLeather, CraftResource.SyntheticLeather, CraftResource.BlazeLeather,
                CraftResource.DaemonicLeather, CraftResource.ShadowLeather, CraftResource.FrostLeather,
                CraftResource.EtherealLeather, CraftResource.ExcelsiorSpinedLeather,
                CraftResource.ExcelsiorHornedLeather, CraftResource.ExcelsiorBarbedLeather
            ],
            (CraftResourceType.Leather, QuestTier.Veteran) =>
            [
                CraftResource.HornedLeather, CraftResource.BarbedLeather,
                CraftResource.PolarLeather, CraftResource.SyntheticLeather, CraftResource.BlazeLeather,
                CraftResource.DaemonicLeather, CraftResource.ShadowLeather, CraftResource.FrostLeather,
                CraftResource.EtherealLeather, CraftResource.ExcelsiorHornedLeather, CraftResource.ExcelsiorBarbedLeather
            ],
            (CraftResourceType.Leather, >= QuestTier.Master) =>
            [
                CraftResource.BarbedLeather, CraftResource.PolarLeather, CraftResource.SyntheticLeather,
                CraftResource.BlazeLeather, CraftResource.DaemonicLeather, CraftResource.ShadowLeather,
                CraftResource.FrostLeather, CraftResource.EtherealLeather, CraftResource.ExcelsiorBarbedLeather
            ],
            (CraftResourceType.Wood, QuestTier.Journeyman) =>
            [
                CraftResource.OakWood, CraftResource.AshWood, CraftResource.YewWood, CraftResource.Heartwood,
                CraftResource.Bloodwood, CraftResource.Frostwood, CraftResource.PineWood, CraftResource.MahoganyWood,
                CraftResource.ZircoteWood, CraftResource.EbonyWood, CraftResource.BambooWood, CraftResource.PurpleHeartWood,
                CraftResource.Redwood, CraftResource.PetrifiedWood, CraftResource.ExcelsiorOakWood,
                CraftResource.ExcelsiorAshWood, CraftResource.ExcelsiorYewWood
            ],
            (CraftResourceType.Wood, QuestTier.Veteran) =>
            [
                CraftResource.YewWood, CraftResource.Heartwood, CraftResource.Bloodwood, CraftResource.Frostwood,
                CraftResource.PineWood, CraftResource.MahoganyWood, CraftResource.ZircoteWood, CraftResource.EbonyWood,
                CraftResource.BambooWood, CraftResource.PurpleHeartWood, CraftResource.Redwood,
                CraftResource.PetrifiedWood, CraftResource.ExcelsiorAshWood, CraftResource.ExcelsiorYewWood
            ],
            (CraftResourceType.Wood, >= QuestTier.Master) =>
            [
                CraftResource.Heartwood, CraftResource.Bloodwood, CraftResource.Frostwood, CraftResource.PineWood,
                CraftResource.MahoganyWood, CraftResource.ZircoteWood, CraftResource.EbonyWood,
                CraftResource.BambooWood, CraftResource.PurpleHeartWood, CraftResource.Redwood,
                CraftResource.PetrifiedWood, CraftResource.ExcelsiorYewWood
            ],
            _ => null
        };
    }

    private static string GetResourceTierLabel(CraftResourceType type, QuestTier tier) => (type, tier) switch
    {
        (CraftResourceType.Metal, QuestTier.Journeyman)   => "Dull Copper+",
        (CraftResourceType.Metal, QuestTier.Veteran)      => "Gold+",
        (CraftResourceType.Metal, >= QuestTier.Master)    => "Verite+",
        (CraftResourceType.Leather, QuestTier.Journeyman) => "Spined+",
        (CraftResourceType.Leather, QuestTier.Veteran)    => "Horned+",
        (CraftResourceType.Leather, >= QuestTier.Master)  => "Barbed+",
        (CraftResourceType.Wood, QuestTier.Journeyman)    => "Oak+",
        (CraftResourceType.Wood, QuestTier.Veteran)       => "Yew+",
        (CraftResourceType.Wood, >= QuestTier.Master)     => "Heartwood+",
        _                                                 => "Any Material"
    };

    private static uint Mix(int seed, int salt)
    {
        unchecked
        {
            var h = (uint)seed ^ ((uint)salt * 0x9E3779B9u);
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return h;
        }
    }

    private static int Range(int seed, int salt, int minInclusive, int maxInclusive)
    {
        if (maxInclusive <= minInclusive)
        {
            return minInclusive;
        }

        var span = (uint)(maxInclusive - minInclusive + 1);
        return minInclusive + (int)(Mix(seed, salt) % span);
    }

    private static T Pick<T>(int seed, int salt, T[] items) =>
        items[(int)(Mix(seed, salt) % (uint)items.Length)];
}
