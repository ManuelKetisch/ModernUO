using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Items;

namespace Server.Engines.BritanniaEconomy;

[SerializationGenerator(0)]
public sealed partial class ReagentVendingStone : BritanniaVendorStone
{
    public const int StoneHue = 0x21;

    private static readonly VendorStoneEntry[] _catalog = BuildCatalog();

    [Constructible]
    public ReagentVendingStone() : base(0x0ED4, StoneHue)
    {
    }

    public override string DefaultName => "reagent vending machine";
    public override VendorCurrencyType Currency => VendorCurrencyType.Gold;
    public override string StoneTitle => "Reagent Vending Machine";
    public override string StoneSubtitle => "Druid & Special Reagents, Reagent Seeds, Planters & Bulk Bags";
    public override IReadOnlyList<VendorStoneEntry> Catalog => _catalog;
    public override string FooterNote => "Plant Magery & Necromancy seeds in a Reagent Planter Pot to harvest reagents.";

    private static VendorStoneEntry[] BuildCatalog()
    {
        var list = new List<VendorStoneEntry>(64);

        // Druid & Special Reagents (x50 / x250 / x1000)
        AddBulkReagent(list, "druid_spring_water", "Spring Water", "Essential Druid reagent for water & life spells.", 15, 0x0E24, 0x47F, qty => new SpringWater(qty));
        AddBulkReagent(list, "druid_petrified_wood", "Petrified Wood", "Ancient wood reagent for Druid earth & nature spells.", 15, 0x097A, 0x46C, qty => new PetrifiedWood(qty));
        AddBulkReagent(list, "druid_destroying_angel", "Destroying Angel", "Potent fungal reagent for Druid toxin & combat spells.", 15, 0x0E1F, 0x290, qty => new DestroyingAngel(qty));
        AddBulkReagent(list, "reag_fertile_dirt", "Fertile Dirt", "Used in Druid magic and to accelerate Reagent Planter growth.", 12, 0x0F81, 0, qty => new FertileDirt(qty));
        AddBulkReagent(list, "reag_dead_wood", "Dead Wood", "Special spellcasting reagent for Druid & Necromancy rites.", 15, 0x0F90, 0, qty => new DeadWood(qty));
        AddBulkReagent(list, "reag_dragons_blood", "Dragon's Blood", "Rare alchemical & spellcasting reagent.", 25, 0x4077, 0, qty => new DragonsBlood(qty));
        AddBulkReagent(list, "reag_daemon_bone", "Daemon Bone", "Dark reagent for summoning and high-circle rituals.", 20, 0x0F80, 0, qty => new DaemonBone(qty));
        AddBulkReagent(list, "reag_bone", "Bone", "Reagent and crafting material for necromantic and bone work.", 8, 0x0F7E, 0, qty => new Bone(qty));
        AddBulkReagent(list, "reag_beeswax", "Beeswax", "Pure beeswax for Druid rituals, crafting, and alchemy.", 20, 0x1422, 0, qty => new Beeswax(qty));
        AddBulkReagent(list, "reag_zoogi_fungus", "Zoogi Fungus", "Solen cavern fungus used in powder of translocation and Druid rites.", 15, 0x26B7, 0, qty => new ZoogiFungus(qty));

        // Horticulture Planter Pot + All 8 Magery & 5 Necromancy Reagent Seeds (Single & 10-Pack)
        list.Add(
            new VendorStoneEntry(
                "garden_planter_pot",
                "Gardening",
                "Reagent Planter Pot",
                "Holds one planted Magery or Necromancy Reagent Seed. Grows across 4 stages (60m base, faster when watered or fertilized with Fertile Dirt) and yields 15-30 reagents per harvest (10 harvests + 25% bonus seed chance).",
                500,
                0x1602,
                0,
                _ => new ReagentPlanterPot()
            )
        );

        var seeds = ReagentSeedCatalog.All;
        for (var i = 0; i < seeds.Length; i++)
        {
            var spec = seeds[i];
            var category = spec.IsNecromancy ? "Necro Seeds" : "Magery Seeds";
            var singlePrice = spec.SingleSeedPrice;
            var packPrice = singlePrice * 9; // 10% bulk discount (2,250 gp Magery / 3,600 gp Necro)
            var kind = spec.Kind;
            var displayName = spec.DisplayName;

            list.Add(
                new VendorStoneEntry(
                    $"seed_{kind}_1",
                    category,
                    $"{displayName} Seed (x1)",
                    $"Plant in a Reagent Planter Pot to grow and harvest {displayName} reagents.",
                    singlePrice,
                    0x0DCF,
                    spec.Hue,
                    _ => new ReagentSeed(kind, 1)
                )
            );

            list.Add(
                new VendorStoneEntry(
                    $"seed_{kind}_10",
                    category,
                    $"{displayName} Seeds (10-Pack)",
                    $"Ten {displayName} seeds at 10% bulk savings. Plant in Reagent Planter Pots to cultivate steady reagent harvests.",
                    packPrice,
                    0x0DCF,
                    spec.Hue,
                    _ => new ReagentSeed(kind, 10)
                )
            );
        }

        // Bulk Standard Reagent Bundles
        list.Add(
            new VendorStoneEntry(
                "bulk_magery_100",
                "Bulk Bags",
                "Magery Reagent Bag (x100 each)",
                "A bag stocked with 100 of each of the 8 standard Magery reagents.",
                4500,
                0x0E76,
                0x59,
                _ => new BagOfReagents(100)
            )
        );

        list.Add(
            new VendorStoneEntry(
                "bulk_magery_500",
                "Bulk Bags",
                "Magery Reagent Bag (x500 each)",
                "A bulk bag stocked with 500 of each of the 8 standard Magery reagents.",
                21000,
                0x0E76,
                0x59,
                _ => new BagOfReagents(500)
            )
        );

        list.Add(
            new VendorStoneEntry(
                "bulk_necro_100",
                "Bulk Bags",
                "Necromancy Reagent Bag (x100 each)",
                "A bag stocked with 100 of each of the 5 Necromancy reagents.",
                3500,
                0x0E76,
                0x455,
                _ => new BagOfNecroReagents(100)
            )
        );

        list.Add(
            new VendorStoneEntry(
                "bulk_necro_500",
                "Bulk Bags",
                "Necromancy Reagent Bag (x500 each)",
                "A bulk bag stocked with 500 of each of the 5 Necromancy reagents.",
                16500,
                0x0E76,
                0x455,
                _ => new BagOfNecroReagents(500)
            )
        );

        return list.ToArray();
    }

    private static void AddBulkReagent(
        List<VendorStoneEntry> list,
        string idPrefix,
        string name,
        string description,
        int unitPrice,
        int itemId,
        int hue,
        System.Func<int, Item> factory
    )
    {
        list.Add(
            new VendorStoneEntry(
                $"{idPrefix}_50",
                "Druid & Special",
                $"{name} (x50)",
                description,
                unitPrice * 50,
                itemId,
                hue,
                _ => factory(50)
            )
        );

        list.Add(
            new VendorStoneEntry(
                $"{idPrefix}_250",
                "Druid & Special",
                $"{name} (x250)",
                description,
                unitPrice * 250,
                itemId,
                hue,
                _ => factory(250)
            )
        );

        list.Add(
            new VendorStoneEntry(
                $"{idPrefix}_1000",
                "Druid & Special",
                $"{name} (x1,000)",
                description,
                unitPrice * 1000,
                itemId,
                hue,
                _ => factory(1000)
            )
        );
    }
}
