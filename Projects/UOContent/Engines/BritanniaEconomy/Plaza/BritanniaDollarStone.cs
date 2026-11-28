using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaEconomy;

[SerializationGenerator(0)]
public sealed partial class BritanniaDollarStone : BritanniaVendorStone
{
    public const int StoneHue = BritanniaDollar.DollarHue;

    private static readonly VendorStoneEntry[] _characterCatalog = BuildCharacterCatalog();
    private static readonly VendorStoneEntry[] _equipmentCatalog = BuildEquipmentCatalog();
    private static readonly VendorStoneEntry[] _bagsAndMountsCatalog = BuildBagsAndMountsCatalog();
    private static readonly VendorStoneEntry[] _housingCatalog = BuildHousingCatalog();
    private static readonly VendorStoneEntry[] _originalsCatalog = BuildOriginalsCatalog();

    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private BdStoneCategory _category;

    [Constructible]
    public BritanniaDollarStone(BdStoneCategory category = BdStoneCategory.CharacterAndProgression)
        : base(0x0ED4, StoneHue) =>
        _category = category;

    public override string DefaultName => _category switch
    {
        BdStoneCategory.CharacterAndProgression         => "BD stone: character & progression",
        BdStoneCategory.EquipmentAndRelayers            => "BD stone: equipment, spellbooks & relayers",
        BdStoneCategory.MagicBagsAndMounts              => "BD stone: holding bags & ethereal mounts",
        BdStoneCategory.HousingAndServices              => "BD stone: housing & personal NPCs",
        BdStoneCategory.BritanniaOriginalsAndMilestones => "BD stone: Britannia originals & starter ledger",
        _                                               => "Britannia dollar reward stone"
    };

    public override VendorCurrencyType Currency => VendorCurrencyType.BritanniaDollars;

    public override string StoneTitle => _category switch
    {
        BdStoneCategory.CharacterAndProgression         => "BD Stone — Character & Progression",
        BdStoneCategory.EquipmentAndRelayers            => "BD Stone — Equipment, Spellbooks & Relayers",
        BdStoneCategory.MagicBagsAndMounts              => "BD Stone — Magic Bags & Ethereal Mounts",
        BdStoneCategory.HousingAndServices              => "BD Stone — Housing & Personal Services",
        BdStoneCategory.BritanniaOriginalsAndMilestones => "BD Stone — Britannia Originals & Milestones",
        _                                               => "Britannia Dollar Reward Stone"
    };

    public override string StoneSubtitle => _category switch
    {
        BdStoneCategory.CharacterAndProgression         => "Stat Caps, Pet Slots, Character Slots, Skill Balls & Storage",
        BdStoneCategory.EquipmentAndRelayers            => "Omni/Ultimate/Druid Spellbooks, Relayers & Gear Upgrade Deeds",
        BdStoneCategory.MagicBagsAndMounts              => "Weightless Bags of Holding, Bag of Keeping & All 18 Ethereals",
        BdStoneCategory.HousingAndServices              => "Personal Trainers/NPCs, Bank Stones, Ankhs, Sinking & Rescue",
        BdStoneCategory.BritanniaOriginalsAndMilestones => "12 Solo Britannia Originals, Free Starter Ledger & Milestones",
        _                                               => "Britannia Dollar Rewards"
    };

    public override string FooterNote =>
        "Lifetime BD Milestones auto-deliver: 100 BD Uni-Dye | 500 BD Bless Deed | 1,000 BD +100 BD Rebate.";

    public override IReadOnlyList<VendorStoneEntry> Catalog => GetCatalog(_category);

    public static IReadOnlyList<VendorStoneEntry> GetCatalog(BdStoneCategory category) => category switch
    {
        BdStoneCategory.CharacterAndProgression         => _characterCatalog,
        BdStoneCategory.EquipmentAndRelayers            => _equipmentCatalog,
        BdStoneCategory.MagicBagsAndMounts              => _bagsAndMountsCatalog,
        BdStoneCategory.HousingAndServices              => _housingCatalog,
        BdStoneCategory.BritanniaOriginalsAndMilestones => _originalsCatalog,
        _                                               => _characterCatalog
    };

    private static VendorStoneEntry[] BuildCharacterCatalog() =>
    [
        new(
            "bd_bonus_pet_slot",
            "Progression",
            "Bonus Pet Slot Deed (+1 Follower Cap)",
            "Permanently increases your character's maximum follower slots by +1 (up to a total cap of 10 pet slots).",
            500,
            0x14F0,
            0x481,
            _ => new BonusPetSlotDeed()
        ),
        new(
            "bd_max_stat_50",
            "Stats",
            "Maximum Stat +50 Scroll",
            "Raises your character's total stat cap by +50 (300 -> 350, harmonized with Solo Progression). Does not stack.",
            500,
            0x14F0,
            0x481,
            _ => new MaxStatCapScroll50()
        ),
        new(
            "bd_skill_ball_120",
            "Skills",
            "Skill Ball +120",
            "Fully trains one chosen skill up to your skill cap (up to 120.0 when a 120 Power Scroll is applied).",
            300,
            0x0E73,
            0x481,
            _ => new SkillBall(120)
        ),
        new(
            "bd_skill_ball_50",
            "Skills",
            "Skill Ball +50",
            "Raises one chosen skill by up to +50.0 points (respecting your skill cap).",
            200,
            0x0E73,
            0x489,
            _ => new SkillBall(50)
        ),
        new(
            "bd_choose_120_ps",
            "Skills",
            "120 PowerScroll Selector Deed",
            "Choose any skill to receive a Legendary 120 Power Scroll delivered directly into your bank box.",
            200,
            0x14F0,
            0x481,
            _ => new Choose120PowerScrollDeed()
        ),
        new(
            "bd_skill_ball_20",
            "Skills",
            "Skill Ball +20",
            "Raises one chosen skill by up to +20.0 points (respecting your skill cap).",
            100,
            0x0E73,
            0x59,
            _ => new SkillBall(20)
        ),
        new(
            "bd_universal_dye_tub",
            "Cosmetics",
            "Universal Dye Tub (Unlimited)",
            "Blessed unlimited-use Universal Dye Tub usable on armor, weapons, clothing, containers, and furniture.",
            100,
            0x0FAB,
            0x489,
            _ => new UniversalDyeTub(-1)
        ),
        new(
            "bd_individual_stat_5",
            "Stats",
            "+5 To Individual Stat Cap Deed",
            "Raises your cap for Str, Dex, or Int by +5 (up to 150 max per stat; maximum 5 deeds per stat).",
            50,
            0x14F0,
            0x481,
            _ => new IndividualStatCapDeed()
        ),
        new(
            "bd_6th_char_slot",
            "Account",
            "Deed for Extra Character Slot",
            "Permanently unlocks +1 character slot on your account (up to the UO client maximum of 7 slots).",
            50,
            0x14F0,
            0x481,
            _ => new BonusCharacterSlotDeed()
        ),
        new(
            "bd_bank_items_25",
            "Storage",
            "+25 Items to Bank Box Deed",
            "Permanently expands your character's Bank Box item capacity by +25 items.",
            25,
            0x14F0,
            0x59,
            _ => new BankStorageExpansionDeed(25)
        ),
        new(
            "bd_pack_items_25",
            "Storage",
            "+25 Items to Backpack Deed",
            "Permanently expands your character's Backpack item capacity by +25 items.",
            25,
            0x14F0,
            0x59,
            _ => new BackpackStorageExpansionDeed(25)
        ),
        new(
            "bd_pack_weight_25",
            "Storage",
            "+25 Weight to Backpack Deed",
            "Permanently increases your character's backpack and carrying weight capacity by +25 stones.",
            25,
            0x14F0,
            0x59,
            _ => new BackpackWeightExpansionDeed(25)
        )
    ];

    private static VendorStoneEntry[] BuildEquipmentCatalog() =>
    [
        new(
            "bd_omni_magis_spellbook",
            "Spellbooks",
            "Omni Magis Spellbook (All 6 Schools)",
            "Blessed master tome: FCR 3, FC 2, Int +15, LMC 20%, LRC 100%, Luck 200, Mana +15, MR 6, SDI 20%. Casts Magery, Necromancy, Chivalry, Bushido, Ninjitsu, AND Druid spells.",
            600,
            0x0EFA,
            0x481,
            _ => new OmniMagisSpellbook()
        ),
        new(
            "bd_relayer_deed",
            "Weapon Deeds",
            "Weapon Relayer Deed",
            "Relayers a leveled weapon onto another wearable equipment layer while keeping its properties.",
            500,
            0x14F0,
            0x482,
            _ => new WeaponRelayerDeed()
        ),
        new(
            "bd_ultimate_spellbook",
            "Spellbooks",
            "Ultimate Spellbook (64 Magery)",
            "Blessed Magery tome with all 64 Magery spells: FCR 3, FC 2, Int +15, LMC 20%, LRC 100%, Luck 200, Mana +15, MR 6, SDI 20%.",
            400,
            0x0EFA,
            0x489,
            _ => new UltimateSpellbook()
        ),
        new(
            "bd_weapon_type_change",
            "Weapon Deeds",
            "Weapon Type Change Deed",
            "Changes a weapon's base type and special moves while keeping all stats and clearing its Artifact Rarity tag.",
            200,
            0x14F0,
            0x482,
            _ => new WeaponChangeDeed()
        ),
        new(
            "bd_druid_spellbook",
            "Spellbooks",
            "Druid Spellbook (Tome of Nature)",
            "Blessed Druid spellbook holding all 16 Druid spells (starts empty; scribe scrolls found in quests or the Token Stone).",
            200,
            0x0EFA,
            0x48C,
            _ => new DruidSpellbook()
        ),
        new(
            "bd_weapon_plus_10_levels",
            "Weapon Deeds",
            "+10 Levels to a Weapon Deed",
            "Advances a leveled weapon by +10 levels and awards bonus spending points.",
            100,
            0x14F0,
            0x482,
            _ => new WeaponLevelBoostDeed()
        ),
        new(
            "bd_spell_channeling",
            "Upgrades",
            "Spell Channeling Deed",
            "Adds Spell Channeling without a Faster Casting penalty to a weapon or shield.",
            100,
            0x14F0,
            0x481,
            _ => new SpellChannelingDeed()
        ),
        new(
            "bd_luck_100",
            "Upgrades",
            "Luck Deed (+100 Luck)",
            "Adds +100 Luck to an equipment item (up to a maximum of 400 Luck on that item).",
            100,
            0x14F0,
            0x481,
            _ => new LuckDeed(100)
        ),
        new(
            "bd_appearance_change",
            "Upgrades",
            "Item Appearance Change Deed",
            "Changes a non-weapon item's appearance and name to match a sample item occupying the same equipment layer.",
            100,
            0x14F0,
            0x481,
            _ => new ItemAppearanceChangeDeed()
        ),
        new(
            "bd_self_repair_5",
            "Upgrades",
            "Self Repair 5 Deed",
            "Adds Self Repair 5 to a weapon, armor piece, or shield so it repairs itself automatically in use.",
            50,
            0x14F0,
            0x481,
            _ => new SelfRepairDeed(5)
        ),
        new(
            "bd_mage_armor",
            "Upgrades",
            "Mage Armor Deed",
            "Adds Mage Armor to an armor piece so it allows full meditation.",
            50,
            0x14F0,
            0x481,
            _ => new MageArmorDeed()
        ),
        new(
            "bd_item_bless",
            "Upgrades",
            "Item Bless Deed",
            "Permanently blesses any eligible item so it remains with you upon death.",
            50,
            0x14F0,
            0x481,
            _ => new ItemBlessDeed()
        ),
        new(
            "bd_use_best_skill",
            "Weapon Deeds",
            "Use Best Weapon Skill Deed",
            "Attaches the Use Best Weapon Skill property to a weapon.",
            50,
            0x14F0,
            0x481,
            _ => new UseBestSkillDeed()
        ),
        new(
            "bd_remove_mage_malus",
            "Weapon Deeds",
            "Remove Mage Weapon Malus Deed",
            "Removes the -Magery skill penalty from any Mage Weapon.",
            50,
            0x14F0,
            0x481,
            _ => new RemoveMageWeaponMalusDeed()
        )
    ];

    private static VendorStoneEntry[] BuildBagsAndMountsCatalog() =>
    [
        // Holding & Keeping Bags
        new(
            "bd_huge_bag_of_holding",
            "Magic Bags",
            "Huge Bag of Holding (40 Items)",
            "Blessed weightless container holding up to 40 items at zero weight. All items inside remain safely with you on death.",
            600,
            0x0E76,
            0x481,
            _ => new HugeBagOfHolding()
        ),
        new(
            "bd_large_bag_of_holding",
            "Magic Bags",
            "Large Bag of Holding (20 Items)",
            "Blessed weightless container holding up to 20 items at zero weight. All items inside remain safely with you on death.",
            400,
            0x0E76,
            0x489,
            _ => new LargeBagOfHolding()
        ),
        new(
            "bd_small_bag_of_keeping",
            "Magic Bags",
            "Small Bag of Keeping (10 Items)",
            "Blessed container holding up to 10 items as if blessed (normal item weight). All items inside stay with you on death.",
            100,
            0x0E76,
            0x59,
            _ => new SmallBagOfKeeping()
        ),

        // All 9 Ethereal Mounts — 0-Slot Variants (200 BD premium over 1-slot)
        new(
            "bd_eth_polar_bear_0",
            "0-Slot Mounts",
            "Ethereal Polar Bear (0-Slot)",
            "Any-age ethereal Polar Bear statuette taking 0 follower slots.",
            700,
            0x20E1,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.PolarBear, 0)
        ),
        new(
            "bd_eth_charger_0",
            "0-Slot Mounts",
            "Ethereal Charger of the Fallen (0-Slot)",
            "Any-age ethereal Charger statuette taking 0 follower slots.",
            600,
            0x2D9C,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.Charger, 0)
        ),
        new(
            "bd_eth_kirin_0",
            "0-Slot Mounts",
            "Ethereal Ki-Rin (0-Slot)",
            "Any-age ethereal Ki-Rin statuette taking 0 follower slots.",
            500,
            0x25A0,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.Kirin, 0)
        ),
        new(
            "bd_eth_unicorn_0",
            "0-Slot Mounts",
            "Ethereal Unicorn (0-Slot)",
            "Any-age ethereal Unicorn statuette taking 0 follower slots.",
            500,
            0x25CE,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.Unicorn, 0)
        ),
        new(
            "bd_eth_cusidhe_0",
            "0-Slot Mounts",
            "Ethereal Cu Sidhe (0-Slot)",
            "Any-age ethereal Cu Sidhe statuette taking 0 follower slots.",
            500,
            0x2D96,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.CuSidhe, 0)
        ),
        new(
            "bd_eth_ridgeback_0",
            "0-Slot Mounts",
            "Ethereal Ridgeback (0-Slot)",
            "Any-age ethereal Ridgeback statuette taking 0 follower slots.",
            400,
            0x2615,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.Ridgeback, 0)
        ),
        new(
            "bd_eth_swamp_dragon_0",
            "0-Slot Mounts",
            "Ethereal Swamp Dragon (0-Slot)",
            "Any-age ethereal Swamp Dragon statuette taking 0 follower slots.",
            400,
            0x2619,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.SwampDragon, 0)
        ),
        new(
            "bd_eth_forest_ostard_0",
            "0-Slot Mounts",
            "Ethereal Forest Ostard (0-Slot)",
            "Any-age ethereal Forest Ostard statuette taking 0 follower slots.",
            400,
            0x2137,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.ForestOstard, 0)
        ),
        new(
            "bd_eth_desert_ostard_0",
            "0-Slot Mounts",
            "Ethereal Desert Ostard (0-Slot)",
            "Any-age ethereal Desert Ostard statuette taking 0 follower slots.",
            400,
            0x2135,
            0x481,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.DesertOstard, 0)
        ),

        // All 9 Ethereal Mounts — 1-Slot Variants
        new(
            "bd_eth_polar_bear_1",
            "1-Slot Mounts",
            "Ethereal Polar Bear (1-Slot)",
            "Any-age ethereal Polar Bear statuette taking 1 follower slot.",
            500,
            0x20E1,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.PolarBear, 1)
        ),
        new(
            "bd_eth_charger_1",
            "1-Slot Mounts",
            "Ethereal Charger of the Fallen (1-Slot)",
            "Any-age ethereal Charger statuette taking 1 follower slot.",
            400,
            0x2D9C,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.Charger, 1)
        ),
        new(
            "bd_eth_kirin_1",
            "1-Slot Mounts",
            "Ethereal Ki-Rin (1-Slot)",
            "Any-age ethereal Ki-Rin statuette taking 1 follower slot.",
            300,
            0x25A0,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.Kirin, 1)
        ),
        new(
            "bd_eth_unicorn_1",
            "1-Slot Mounts",
            "Ethereal Unicorn (1-Slot)",
            "Any-age ethereal Unicorn statuette taking 1 follower slot.",
            300,
            0x25CE,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.Unicorn, 1)
        ),
        new(
            "bd_eth_cusidhe_1",
            "1-Slot Mounts",
            "Ethereal Cu Sidhe (1-Slot)",
            "Any-age ethereal Cu Sidhe statuette taking 1 follower slot.",
            300,
            0x2D96,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.CuSidhe, 1)
        ),
        new(
            "bd_eth_ridgeback_1",
            "1-Slot Mounts",
            "Ethereal Ridgeback (1-Slot)",
            "Any-age ethereal Ridgeback statuette taking 1 follower slot.",
            200,
            0x2615,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.Ridgeback, 1)
        ),
        new(
            "bd_eth_swamp_dragon_1",
            "1-Slot Mounts",
            "Ethereal Swamp Dragon (1-Slot)",
            "Any-age ethereal Swamp Dragon statuette taking 1 follower slot.",
            200,
            0x2619,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.SwampDragon, 1)
        ),
        new(
            "bd_eth_forest_ostard_1",
            "1-Slot Mounts",
            "Ethereal Forest Ostard (1-Slot)",
            "Any-age ethereal Forest Ostard statuette taking 1 follower slot.",
            200,
            0x2137,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.ForestOstard, 1)
        ),
        new(
            "bd_eth_desert_ostard_1",
            "1-Slot Mounts",
            "Ethereal Desert Ostard (1-Slot)",
            "Any-age ethereal Desert Ostard statuette taking 1 follower slot.",
            200,
            0x2135,
            0x482,
            _ => new BritanniaEtherealMount(BritanniaEtherealKind.DesertOstard, 1)
        )
    ];

    private static VendorStoneEntry[] BuildHousingCatalog() =>
    [
        new(
            "bd_personal_trainer",
            "Personal NPCs",
            "Personal House Trainer Deed",
            "Places a Personal Trainer inside your home allowing you, pets, and guests (expandable up to +10 guest slots) to train up to skill caps.",
            500,
            0x14F0,
            0x481,
            _ => new PersonalTrainerDeed()
        ),
        new(
            "bd_bonus_house_slot",
            "Housing",
            "Bonus House Slot Deed (+1 Account Slot)",
            "Permanently adds +1 maximum house slot to your account.",
            500,
            0x14F0,
            0x481,
            _ => new BonusHouseSlotDeed()
        ),
        new(
            "bd_house_bank_stone",
            "Housing",
            "House Bank Stone Deed",
            "Places a permanent Bank Stone inside your home granting instant Bank Box access.",
            300,
            0x0ED4,
            0x481,
            _ => new HouseBankStoneDeed()
        ),
        new(
            "bd_personal_banker",
            "Personal NPCs",
            "Personal Banker Deed",
            "Places a Personal Banker NPC inside your home for banking and check management.",
            300,
            0x14F0,
            0x481,
            _ => new PersonalBankerDeed()
        ),
        new(
            "bd_personal_breeder",
            "Personal NPCs",
            "Personal Animal Breeder Deed",
            "Places a Personal Animal Breeder NPC inside your home for convenient pet breeding.",
            300,
            0x14F0,
            0x481,
            _ => new PersonalBreederDeed()
        ),
        new(
            "bd_personal_vendor",
            "Personal NPCs",
            "Personal House Vendor Deed",
            "Places a selectable profession NPC vendor (Blacksmith, Tailor, Mage, Carpenter, Animal Trainer, etc.) in your home.",
            100,
            0x14F0,
            0x481,
            _ => new PersonalVendorDeed()
        ),
        new(
            "bd_sink_full_floor",
            "Housing",
            "Sink House a Full Floor Deed (Z -20)",
            "Lowers your house elevation by a full floor (-20 Z, up to 3 floors) for subterranean builds.",
            100,
            0x14F0,
            0x481,
            _ => new HouseSinkServiceDeed(HouseSinkMode.FullFloor)
        ),
        new(
            "bd_rescue_crystal",
            "Services",
            "Solo Corpse & Pet Rescue Crystal (3 Charges)",
            "Solo equivalent of backup recovery: instantly recovers your corpse and recalls/resurrects bonded pets cleanly.",
            100,
            0x1F19,
            0x481,
            _ => new RecoveryRecallCrystal(3)
        ),
        new(
            "bd_sink_foundation",
            "Housing",
            "House Foundation Sink Deed (Z -7)",
            "Sinks your house foundation flush to ground level (-7 Z).",
            50,
            0x14F0,
            0x481,
            _ => new HouseSinkServiceDeed(HouseSinkMode.Foundation)
        ),
        new(
            "bd_house_ankh",
            "Housing",
            "House Ankh Deed (East / South)",
            "Places a functional resurrection and tithing Ankh inside your home (choose East or South orientation).",
            50,
            0x14F0,
            0x481,
            _ => new HouseAnkhDeed()
        ),
        new(
            "bd_merge_house_foundations",
            "Housing",
            "Merge / Expand House Plot Deed",
            "Merges adjacent owned house foundations or grants a +50% lockdown and secure storage expansion for solo estates.",
            50,
            0x14F0,
            0x481,
            _ => new HouseFoundationMergeDeed()
        ),
        new(
            "bd_house_teleporter_pair",
            "Housing",
            "Linked House Teleporter Pair Deed",
            "Creates a paired set of linked house teleporters for quick travel across your estate.",
            50,
            0x14F0,
            0x482,
            _ => new HouseTeleporterPairDeed()
        )
    ];

    private static VendorStoneEntry[] BuildOriginalsCatalog() =>
    [
        new(
            "bd_free_starter_ledger",
            "Starter",
            "Starter Britannia Dollar Ledger (Free)",
            "Free starter blessed Britannia Dollar Ledger. Keep in your top-level backpack to auto-collect all earned BD.",
            0,
            0x2254,
            BritanniaDollar.DollarHue,
            null,
            DeliverFreeStarterLedger
        ),
        new(
            "bd_orig_aetheric_repair",
            "Originals",
            "Aetheric Repair Stone (20 Charges)",
            "Blessed 20-charge stone: instantly repairs all equipped gear to 100% durability with zero max-durability loss; rechargeable.",
            50,
            0x1F19,
            0x59,
            _ => new AethericRepairStone(20)
        ),
        new(
            "bd_orig_waypoint_compass",
            "Originals",
            "Dungeon Waypoint Compass",
            "Blessed 6-slot dungeon recall compass (15-min cooldown; respects travel restrictions and active rescue escorts).",
            75,
            0x1055,
            0x489,
            _ => new DungeonWaypointCompass()
        ),
        new(
            "bd_orig_forge_anvil_satchel",
            "Originals",
            "Mobile Forge & Anvil Satchel",
            "Blessed portable forge and anvil satchel for smithing and smelting anywhere in Britannia.",
            75,
            0x0E76,
            0x973,
            _ => new MobileForgeAnvilSatchel()
        ),
        new(
            "bd_orig_master_crafter_charm",
            "Originals",
            "Master Crafter's Charm",
            "Blessed pocket charm granting +10% exceptional craft chance and +15% Craft BD Points while in your backpack.",
            100,
            0x2F58,
            0x8A5,
            _ => new MasterCraftersCharm()
        ),
        new(
            "bd_orig_stash_tab_deed",
            "Originals",
            "Account Stash Tab Deed",
            "Unlocks and spawns an upgraded Bank Tab Bag (+50 max items) integrated with account stash tabs.",
            100,
            0x14F0,
            0x481,
            _ => new AccountStashTabDeed()
        ),
        new(
            "bd_orig_slayer_imbue",
            "Originals",
            "Slayer Imbue Deed",
            "Opens a selector to imbue any Super-Slayer (Undead, Repond, Daemon, Dragon, Elemental, Fey, Arachnid, Reptile) onto a weapon or spellbook.",
            150,
            0x14F0,
            0x21,
            _ => new SlayerImbueDeed()
        ),
        new(
            "bd_orig_loot_collector",
            "Originals",
            "Loot Collector Charm",
            "Blessed toggleable auto-sweep charm that gathers Gold, Gems, Reagents, Tokens, BD, and Recycling Tokens from nearby lootable corpses.",
            150,
            0x2F5B,
            0x59,
            _ => new LootCollectorCharm()
        ),
        new(
            "bd_orig_pet_trait_elixir",
            "Originals",
            "Pet Trait & Evolution Elixir",
            "Resets breeding delay, grants +500 pet XP, and offers a pet trait reroll/upgrade on a bonded pet.",
            150,
            0x0F0B,
            0x489,
            _ => new PetTraitElixir()
        ),
        new(
            "bd_orig_champion_seal",
            "Originals",
            "Champion Summoning Seal",
            "Summons a solo-scaled Champion encounter at any Champion Altar for target-farming Power Scrolls and BD.",
            200,
            0x1F14,
            0x21,
            _ => new ChampionSummoningSeal()
        ),
        new(
            "bd_orig_runic_atlas",
            "Originals",
            "Runic Atlas (48-Slot)",
            "Blessed 48-rune searchable travel atlas with auto-recharging recall charges (3x standard Runebook capacity).",
            250,
            0x2252,
            0x481,
            _ => new RunicAtlas()
        ),
        new(
            "bd_orig_artifact_reforge",
            "Originals",
            "Artifact Reforge & Unbind Deed",
            "Enables weapon leveling on legacy artifacts and grants one targeted property boost within Excelsior caps.",
            300,
            0x14F0,
            0x489,
            _ => new ArtifactReforgeDeed()
        ),
        new(
            "bd_orig_sanctuary_hearthstone",
            "Originals",
            "Sovereign's Sanctuary Hearthstone",
            "Blessed home/Trinsic return stone (5-min cooldown) teleporting you and bonded pets with full heal & cure (respects travel blocks).",
            450,
            0x1F19,
            0x481,
            _ => new SanctuaryHearthstone()
        ),
        new(
            "bd_yard_decorator_tool",
            "Originals",
            "Yard Decorator Tool",
            "Decorates exterior house yards and gardens.",
            50,
            0x0FC1,
            0x58,
            _ => new YardDecoratorTool()
        )
    ];

    private static (bool Success, string Message) DeliverFreeStarterLedger(PlayerMobile player)
    {
        if (player.Backpack?.FindItemByType<BritanniaDollarLedger>(true) != null ||
            player.FindBankNoCreate()?.FindItemByType<BritanniaDollarLedger>(true) != null)
        {
            return (false, "You already own a Britannia Dollar Ledger.");
        }

        var ledger = new BritanniaDollarLedger();
        if (player.Backpack == null || !player.Backpack.TryDropItem(player, ledger, false))
        {
            ledger.Delete();
            return (false, "Make room in your backpack to claim your starter Britannia Dollar Ledger.");
        }

        return (true, "Claimed your free starter Britannia Dollar Ledger! Keep it in your top-level backpack to auto-collect BD.");
    }
}
