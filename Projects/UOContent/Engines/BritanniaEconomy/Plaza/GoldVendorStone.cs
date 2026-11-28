using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Engines.BulkOrders;
using Server.Engines.PetBreeding;
using Server.Engines.PetProgression;
using Server.Items;

namespace Server.Engines.BritanniaEconomy;

[SerializationGenerator(0)]
public sealed partial class GoldVendorStone : BritanniaVendorStone
{
    public const int StoneHue = 0x8A5;

    private static readonly VendorStoneEntry[] _catalog = BuildCatalog();

    [Constructible]
    public GoldVendorStone() : base(0x0ED4, StoneHue)
    {
    }

    public override string DefaultName => "gold vendor stone";
    public override VendorCurrencyType Currency => VendorCurrencyType.Gold;
    public override string StoneTitle => "Britannia Gold Stone";
    public override string StoneSubtitle => "Resource Storage Keys, Ledgers, Pet Supplies, Housing & Dye Tubs";
    public override IReadOnlyList<VendorStoneEntry> Catalog => _catalog;
    public override string FooterNote => "Spends automatically from backpack gold first, then your bank box.";

    private static VendorStoneEntry[] BuildCatalog() =>
    [
        // Storage Keys & Workshop Tools (all 8 TradeResourceStorage kinds + BagOfResources + MobileForge)
        new(
            "gold_keys_spellcaster",
            "Storage Keys",
            "Spell Caster's Keys",
            "Weightless resource key holding Magery, Necromancy, Druid, and special spellcasting reagents (up to 60,000 each).",
            75_000,
            0x1011,
            0x21,
            _ => new TradeResourceStorage(TradeSupplyKind.Spellcasting)
        ),
        new(
            "gold_keys_metalworker",
            "Storage Keys",
            "Metal Worker's Keys",
            "Weightless resource key storing all metal ingots (up to 60,000 each).",
            75_000,
            0x1011,
            0x23,
            _ => new TradeResourceStorage(TradeSupplyKind.Metalworking)
        ),
        new(
            "gold_keys_woodworker",
            "Storage Keys",
            "Wood Worker's Keys",
            "Weightless resource key storing logs, boards, arrows, bolts, feathers, and shafts.",
            75_000,
            0x1011,
            0x5,
            _ => new TradeResourceStorage(TradeSupplyKind.Woodworking)
        ),
        new(
            "gold_keys_tailor",
            "Storage Keys",
            "Tailor's Keys",
            "Weightless resource key storing leathers, hides, cloth, yarn, wool, cotton, and dragon scales.",
            75_000,
            0x1011,
            0x44,
            _ => new TradeResourceStorage(TradeSupplyKind.Tailoring)
        ),
        new(
            "gold_keys_stoneworker",
            "Storage Keys",
            "Stone Worker's Keys",
            "Weightless resource key storing granite blocks across all metal tiers.",
            60_000,
            0x1011,
            0x35,
            _ => new TradeResourceStorage(TradeSupplyKind.Stoneworking)
        ),
        new(
            "gold_keys_gem_pouch",
            "Storage Keys",
            "Gem Pouch",
            "Weightless gem storage pouch holding all standard and Mondain's Legacy gems.",
            50_000,
            0x0E79,
            0,
            _ => new TradeResourceStorage(TradeSupplyKind.Gems)
        ),
        new(
            "gold_keys_tool_house",
            "Storage Keys",
            "Tool House",
            "Compact storage chest holding crafting and harvesting tools.",
            100_000,
            0x0E80,
            0x3B2,
            _ => new TradeResourceStorage(TradeSupplyKind.Tools)
        ),
        new(
            "gold_keys_runic_house",
            "Storage Keys",
            "Runic House",
            "Compact storage chest holding runic hammers, sewing kits, saws, fletcher tools, and tinker tools.",
            150_000,
            0x0E80,
            0x489,
            _ => new TradeResourceStorage(TradeSupplyKind.RunicTools)
        ),
        new(
            "gold_bag_of_resources",
            "Storage Keys",
            "Bag of Resources",
            "Weight-reducing crafter's resource bag for ingots, logs, leather, and gathering runs.",
            250_000,
            0x0E76,
            0x489,
            _ => new BagOfResources()
        ),
        new(
            "gold_mobile_forge",
            "Storage Keys",
            "Mobile Forge",
            "Portable forge allowing you to smelt ore and work metal in the field.",
            50_000,
            0x0FB1,
            0,
            _ => new MobileForge()
        ),

        // Ledgers, Trash Bag & Scroll Storage
        new(
            "gold_token_ledger",
            "Ledgers & Bags",
            "Token Ledger (Blessed)",
            "Keep in your top-level backpack to auto-collect all earned Britannia Tokens safely.",
            5_000,
            0x2253,
            BritanniaToken.TokenHue,
            _ => new TokenLedger()
        ),
        new(
            "gold_bd_ledger",
            "Ledgers & Bags",
            "Britannia Dollar Ledger (Blessed)",
            "Keep in your top-level backpack to auto-collect Britannia Dollars and track lifetime BD milestones.",
            5_000,
            0x2254,
            BritanniaDollar.DollarHue,
            _ => new BritanniaDollarLedger()
        ),
        new(
            "gold_bd_pouch",
            "Ledgers & Bags",
            "Britannia Dollar Pouch (Weightless)",
            "Weightless blessed pouch variant of the Britannia Dollar Ledger.",
            5_000,
            0x0E79,
            BritanniaDollar.DollarHue,
            _ => new BritanniaDollarPouch()
        ),
        new(
            "gold_trash_for_tokens_bag",
            "Ledgers & Bags",
            "Trash for Tokens Bag (Blessed)",
            "Converts unwanted looted gear into Britannia Tokens after a 3-minute grace timer or on demand.",
            10_000,
            0x0E76,
            BritanniaToken.TokenHue,
            _ => new TrashForTokensBag()
        ),
        new(
            "gold_powerscroll_bag",
            "Ledgers & Bags",
            "Power Scroll Bag (Blessed)",
            "Blessed weightless bag for storing Power Scrolls and Stat Cap Scrolls cleanly.",
            50_000,
            0x0E76,
            0x481,
            _ => new PowerScrollBag()
        ),

        // Pet Care & Breeding Utilities
        new(
            "gold_pet_bonding_deed",
            "Pet Utilities",
            "Pet Bonding Deed",
            "Instantly bonds a tamed pet without waiting the normal bonding period.",
            150_000,
            0x14F0,
            0x59,
            _ => new PetBondingDeed()
        ),
        new(
            "gold_pet_resurrection_brush",
            "Pet Utilities",
            "Pet Resurrection Brush",
            "Revives a fallen bonded pet cleanly in the field.",
            75_000,
            0x0FC1,
            0x59,
            _ => new PetResurrectionBrush()
        ),
        new(
            "gold_pet_leash",
            "Pet Utilities",
            "Pet Leash",
            "Shrinks and stows a pet as a convenient statuette for transport.",
            125_000,
            0x1372,
            0,
            _ => new PetLeash()
        ),
        new(
            "gold_pet_breeding_reduction",
            "Pet Utilities",
            "Pet Breeding Delay Reduction Deed",
            "Reduces a pet's breeding cooldown timer.",
            100_000,
            0x14F0,
            0,
            _ => new PetBreedingDelayReductionDeed()
        ),
        new(
            "gold_personal_pet_trainer",
            "Pet Utilities",
            "Personal Pet Trainer Deed",
            "Places a sparring target inside your house to train your pets safely.",
            100_000,
            0x14F0,
            0x59,
            _ => new PersonalPetTrainerDeed()
        ),

        // Housing & Dye Tubs
        new(
            "gold_house_teleporter_pair",
            "Housing & Dyes",
            "Linked House Teleporter Pair Deed",
            "Deed creating a paired set of linked house teleporter tiles.",
            150_000,
            0x14F0,
            0x482,
            _ => new HouseTeleporterPairDeed()
        ),
        new(
            "gold_universal_dye_tub_10",
            "Housing & Dyes",
            "Universal Dye Tub (10 Uses)",
            "Dyes almost any dyeable equipment, armor, weapon, container, or furniture (10 charges).",
            250_000,
            0x0FAB,
            0x489,
            _ => new UniversalDyeTub(10)
        ),
        new(
            "gold_metal_dye_tub",
            "Housing & Dyes",
            "Metal Dye Tub",
            "Dyes metal armor and shields in custom metallic hues.",
            120_000,
            0x0FAB,
            0x973,
            _ => new MetalDyeTub()
        ),
        new(
            "gold_furniture_dye_tub",
            "Housing & Dyes",
            "Furniture Dye Tub",
            "Blessed dye tub for coloring house furniture.",
            80_000,
            0x0FAB,
            0,
            _ => new FurnitureDyeTub()
        ),
        new(
            "gold_runebook_dye_tub",
            "Housing & Dyes",
            "Runebook Dye Tub",
            "Blessed dye tub for coloring runebooks and spellbooks.",
            80_000,
            0x0FAB,
            0,
            _ => new RunebookDyeTub()
        ),
        new(
            "gold_commodity_deed_box",
            "Housing & Dyes",
            "Commodity Deed Box",
            "House container that lets you fill and redeem commodity deeds directly at home.",
            100_000,
            0x09AA,
            0x47,
            _ => new CommodityDeedBox()
        ),
        new(
            "gold_interior_decorator",
            "Housing & Dyes",
            "Interior Decorator Tool",
            "Turn, raise, and lower locked-down items inside your house.",
            25_000,
            0x0FC1,
            0,
            _ => new InteriorDecorator()
        ),
        new(
            "gold_yard_decorator",
            "Housing & Dyes",
            "Yard Decorator Tool",
            "Decorates the courtyard and perimeter around your home.",
            50_000,
            0x0FC1,
            0x58,
            _ => new YardDecoratorTool()
        )
    ];
}
