using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Engines.BulkOrders;
using Server.Engines.PetProgression;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaEconomy;

[SerializationGenerator(0)]
public sealed partial class TokenVendorStone : BritanniaVendorStone
{
    public const int StoneHue = BritanniaToken.TokenHue;
    public const int TokenToBdExchangeCost = 25_000;
    public const int TokenToBdExchangeAmount = 10;

    private static readonly VendorStoneEntry[] _catalog = BuildCatalog();

    [Constructible]
    public TokenVendorStone() : base(0x0ED4, StoneHue)
    {
    }

    public override string DefaultName => "token vendor stone";
    public override VendorCurrencyType Currency => VendorCurrencyType.BritanniaTokens;
    public override string StoneTitle => "Britannia Token Stone";
    public override string StoneSubtitle => "Ledgers, Bless Deeds, Gear Maintenance, Scrolls, Druid Scrolls & BD Exchange";
    public override IReadOnlyList<VendorStoneEntry> Catalog => _catalog;
    public override string FooterNote => "Spends automatically from Token Ledger -> Backpack -> Bank Box.";

    private static VendorStoneEntry[] BuildCatalog() =>
    [
        // Utilities & Ledgers
        new(
            "tok_token_ledger",
            "Utilities",
            "Token Ledger (Blessed)",
            "Keep in your top-level backpack to auto-collect all earned Britannia Tokens.",
            500,
            0x2253,
            BritanniaToken.TokenHue,
            _ => new TokenLedger()
        ),
        new(
            "tok_trash_bag",
            "Utilities",
            "Trash for Tokens Bag (Blessed)",
            "Salvages looted magic and plain gear into Britannia Tokens.",
            1_000,
            0x0E76,
            BritanniaToken.TokenHue,
            _ => new TrashForTokensBag()
        ),
        new(
            "tok_powerscroll_bag",
            "Utilities",
            "Power Scroll Bag (Blessed)",
            "Blessed weightless bag for storing Power Scrolls and Stat Cap Scrolls.",
            5_000,
            0x0E76,
            0x481,
            _ => new PowerScrollBag()
        ),
        new(
            "tok_item_bless_deed",
            "Utilities",
            "Item Bless Deed",
            "Permanently blesses any eligible equipment item so it remains with you on death.",
            25_000,
            0x14F0,
            0x481,
            _ => new ItemBlessDeed()
        ),
        new(
            "tok_clothing_bless_deed",
            "Utilities",
            "Clothing Bless Deed",
            "Permanently blesses a piece of clothing.",
            10_000,
            0x14F0,
            0x481,
            _ => new ClothingBlessDeed()
        ),
        new(
            "tok_pet_leash",
            "Utilities",
            "Pet Leash",
            "Shrinks a pet into a portable statuette.",
            12_000,
            0x1372,
            0,
            _ => new PetLeash()
        ),
        new(
            "tok_pet_bonding_deed",
            "Utilities",
            "Pet Bonding Deed",
            "Instantly bonds a tamed pet.",
            15_000,
            0x14F0,
            0x59,
            _ => new PetBondingDeed()
        ),
        new(
            "tok_pet_resurrection_brush",
            "Utilities",
            "Pet Resurrection Brush",
            "Resurrects a fallen bonded pet on the spot.",
            8_000,
            0x0FC1,
            0x59,
            _ => new PetResurrectionBrush()
        ),

        // Gear, Maintenance & Crafting
        new(
            "tok_repair_bundle",
            "Gear & Craft",
            "5x Legendary Repair Contract Bundle",
            "A satchel containing one 120.0 Legendary Repair Deed for each craft: Smithing, Tailoring, Tinkering, Carpentry, and Fletching.",
            2_500,
            0x0E76,
            0x1BC,
            _ => CreateLegendaryRepairBundle()
        ),
        new(
            "tok_powder_temperament",
            "Gear & Craft",
            "Powder of Fortifying (10 Uses)",
            "Restores and boosts maximum durability on weapons and armor (10 charges).",
            4_000,
            0x1006,
            0x973,
            _ => new PowderOfTemperament(10)
        ),
        new(
            "tok_stain_of_durability",
            "Gear & Craft",
            "Stain of Durability",
            "Excelsior finish that permanently improves equipment durability.",
            4_500,
            0x0E24,
            0x59A,
            _ => new StainOfDurability()
        ),
        new(
            "tok_sharpening_blade",
            "Gear & Craft",
            "Sharpening Blade",
            "Excelsior weapon finish that hones blade damage.",
            6_000,
            0x0F52,
            0x48E,
            _ => new SharpeningBlade()
        ),
        new(
            "tok_weapon_level_deed",
            "Gear & Craft",
            "Weapon Level Deed",
            "Enables weapon leveling progression on a chosen weapon.",
            15_000,
            0x14F0,
            0x482,
            _ => new WeaponLevelDeed()
        ),
        new(
            "tok_universal_dye_tub",
            "Gear & Craft",
            "Universal Dye Tub (Unlimited)",
            "Unlimited-use blessed dye tub usable on armor, weapons, clothing, containers, and furniture.",
            20_000,
            0x0FAB,
            0x489,
            _ => new UniversalDyeTub(-1)
        ),

        // Scrolls, Magic & BD Exchange
        new(
            "tok_ps_110",
            "Scrolls & Exchange",
            "Random 110 Power Scroll",
            "Grants a random Exalted 110 Power Scroll.",
            8_000,
            0x14F0,
            0x481,
            _ => PowerScroll.CreateRandom(10, 10)
        ),
        new(
            "tok_ps_115",
            "Scrolls & Exchange",
            "Random 115 Power Scroll",
            "Grants a random Mythical 115 Power Scroll.",
            20_000,
            0x14F0,
            0x481,
            _ => PowerScroll.CreateRandom(15, 15)
        ),
        new(
            "tok_stat_scroll_15",
            "Scrolls & Exchange",
            "Stat Cap Scroll (+15)",
            "Mythical Stat Cap Scroll raising your stat limit by +15.",
            12_000,
            0x14F0,
            0x481,
            _ => new StatCapScroll(240)
        ),
        new(
            "tok_stat_scroll_25",
            "Scrolls & Exchange",
            "Stat Cap Scroll (+25)",
            "Ultimate Stat Cap Scroll raising your stat limit by +25.",
            25_000,
            0x14F0,
            0x481,
            _ => new StatCapScroll(250)
        ),
        new(
            "tok_skill_ball_10",
            "Scrolls & Exchange",
            "Skill Ball (+10)",
            "Raises one chosen skill by up to +10.0 points (respecting your skill cap).",
            8_000,
            0x0E73,
            0x489,
            _ => new SkillBall(10)
        ),
        new(
            "tok_druid_scroll_satchel",
            "Scrolls & Exchange",
            "Druid Spell Scroll Satchel (x2 each)",
            "Contains 2 copies of all 16 Druid spell scrolls ready to scribe into a Tome of Nature.",
            4_000,
            0x0E76,
            0x48C,
            _ => new DruidScrollSatchel(2)
        ),
        new(
            "tok_exchange_10_bd",
            "Scrolls & Exchange",
            "Exchange for 10 Britannia Dollars",
            "Converts 25,000 Britannia Tokens directly into 10 Britannia Dollars (auto-routes to your BD Ledger, pack, or bank).",
            TokenToBdExchangeCost,
            0x0EED,
            BritanniaDollar.DollarHue,
            null,
            DeliverTokenExchangeBd
        )
    ];

    private static Item CreateLegendaryRepairBundle()
    {
        var bag = new Bag
        {
            Name = "legendary repair contract bundle",
            Hue = 0x1BC
        };

        bag.DropItem(new RepairDeed(RepairDeed.RepairSkillType.Smithing, 120.0, false));
        bag.DropItem(new RepairDeed(RepairDeed.RepairSkillType.Tailoring, 120.0, false));
        bag.DropItem(new RepairDeed(RepairDeed.RepairSkillType.Tinkering, 120.0, false));
        bag.DropItem(new RepairDeed(RepairDeed.RepairSkillType.Carpentry, 120.0, false));
        bag.DropItem(new RepairDeed(RepairDeed.RepairSkillType.Fletching, 120.0, false));
        return bag;
    }

    private static (bool Success, string Message) DeliverTokenExchangeBd(PlayerMobile player)
    {
        var result = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(
            player,
            TokenToBdExchangeAmount,
            "Token Stone exchange",
            CurrencySource.TokenExchange
        );

        if (result.DeliveredAmount <= 0)
        {
            return (false, "Unable to deliver Britannia Dollars.");
        }

        return (
            true,
            $"Exchanged {TokenToBdExchangeCost:N0} Britannia Tokens for {result.DeliveredAmount:N0} Britannia Dollars!"
        );
    }
}
