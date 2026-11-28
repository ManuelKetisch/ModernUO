using System;
using Server.Items;

namespace Server.Spells.Druid;

public readonly record struct DruidSpellEntry(
    int SpellId,
    string Name,
    string Mantra,
    double RequiredSkill,
    int RequiredMana,
    string ReagentsSummary,
    string Summary,
    Type SpellType,
    Type ScrollType
);

public static class DruidSpellCatalog
{
    public const int BaseSpellId = 300;
    public const int SpellCount = 16;

    public static readonly DruidSpellEntry[] Entries =
    [
        new(300, "Leaf Whirlwind", "Ess Lore", 20.0, 14, "Spring Water, Petrified Wood", "Marks a recall rune with nature magic.", typeof(LeafWhirlwindSpell), typeof(LeafWhirlwindScroll)),
        new(301, "Hollow Reed", "En Crur Aeta Sec En Ess", 25.0, 15, "Bloodmoss, Mandrake Root, Nightshade", "Blesses a target's Strength, Dexterity, and Intelligence.", typeof(HollowReedSpell), typeof(HollowReedScroll)),
        new(302, "Pack of Beasts", "En Sec Ohm Ess Ohm", 40.0, 25, "Bloodmoss, Black Pearl, Petrified Wood", "Summons a woodland pack scaled to Animal Taming.", typeof(PackOfBeastsSpell), typeof(PackOfBeastsScroll)),
        new(303, "Spring of Life", "En Crur Aeta Vita", 40.0, 22, "Spring Water, Ginseng", "Heals you and nearby allies with restorative water.", typeof(SpringOfLifeSpell), typeof(SpringOfLifeScroll)),
        new(304, "Grasping Roots", "En Ohm Sap", 45.0, 20, "Bloodmoss, Spring Water, Spiders' Silk", "Entangles an enemy in damaging roots.", typeof(GraspingRootsSpell), typeof(GraspingRootsScroll)),
        new(305, "Blend with Forest", "Kes Ohm", 50.0, 25, "Bloodmoss, Nightshade", "Hides you behind a conjured forest tree.", typeof(BlendWithForestSpell), typeof(BlendWithForestScroll)),
        new(306, "Swarm of Insects", "Ess Ohm En Sec Tia", 55.0, 24, "Garlic, Nightshade, Destroying Angel", "Unleashes a stinging insect swarm that deals periodic damage.", typeof(SwarmOfInsectsSpell), typeof(SwarmOfInsectsScroll)),
        new(307, "Volcanic Eruption", "Vauk Sepa An Flam", 80.0, 45, "Sulfurous Ash, Destroying Angel", "Erupts molten fire under nearby enemies.", typeof(VolcanicEruptionSpell), typeof(VolcanicEruptionScroll)),
        new(308, "Summon Familiar", "Lore Sec", 60.0, 30, "Mandrake Root, Spring Water, Petrified Wood", "Calls a nature familiar (Dire Wolf, Wisp, or Treefellow).", typeof(SummonFamiliarSpell), typeof(DruidSummonFamiliarScroll)),
        new(309, "Stone Circle", "En Ess Ohm", 65.0, 35, "Black Pearl, Ginseng, Spring Water", "Encircles a target area in impassable standing stones.", typeof(StoneCircleSpell), typeof(StoneCircleScroll)),
        new(310, "Enchanted Grove", "En Ante Ohm Zek", 75.0, 40, "Mandrake Root, Petrified Wood, Spring Water", "Grows a sacred grove that heals and restores mana to players.", typeof(EnchantedGroveSpell), typeof(EnchantedGroveScroll)),
        new(311, "Lure Stone", "En Aura Por", 30.0, 18, "Black Pearl, Spring Water", "Conjures a resonant stone that lures nearby creatures.", typeof(LureStoneSpell), typeof(LureStoneScroll)),
        new(312, "Nature's Passage", "Kes Sec Vauk", 45.0, 20, "Black Pearl, Bloodmoss, Mandrake Root", "Travels to a marked rune (respects travel restrictions).", typeof(NaturesPassageSpell), typeof(NaturesPassageScroll)),
        new(313, "Mushroom Gateway", "Vauk Sepa Ohm", 70.0, 40, "Black Pearl, Spring Water, Mandrake Root", "Opens a linked mushroom gateway (respects travel restrictions).", typeof(MushroomGatewaySpell), typeof(MushroomGatewayScroll)),
        new(314, "Restorative Soil", "Nk Kor", 70.0, 35, "Garlic, Ginseng, Spring Water", "Sanctifies soil that resurrects fallen adventurers.", typeof(RestorativeSoilSpell), typeof(RestorativeSoilScroll)),
        new(315, "Shield of Earth", "Kes En", 35.0, 18, "Ginseng, Spring Water", "Raises a thick hedge wall to block pursuers.", typeof(ShieldOfEarthSpell), typeof(ShieldOfEarthScroll))
    ];
}

public abstract class DruidSpell : Spell, IRangedSpell
{
    protected DruidSpell(Mobile caster, Item scroll, SpellInfo info) : base(caster, scroll, info)
    {
    }

    public abstract double RequiredSkill { get; }
    public abstract int RequiredMana { get; }

    public override SkillName CastSkill => SkillName.AnimalLore;
    public override SkillName DamageSkill => SkillName.AnimalTaming;

    public override bool ClearHandsOnCast => false;

    public override TimeSpan CastDelayBase => TimeSpan.FromSeconds(1.25);

    public override bool CheckCast()
    {
        if (!base.CheckCast())
        {
            return false;
        }

        var caster = Caster;
        var mana = ScaleMana(RequiredMana);

        if (caster.Mana < mana)
        {
            caster.SendLocalizedMessage(1060174, mana.ToString());
            return false;
        }

        if (caster.Skills[CastSkill].Value < RequiredSkill)
        {
            caster.SendMessage($"You need at least {RequiredSkill:F1} Animal Lore to cast {Name}.");
            return false;
        }

        return true;
    }

    public override void GetCastSkills(out double min, out double max)
    {
        min = Math.Max(0.0, RequiredSkill - 15.0);
        max = RequiredSkill + 35.0;
    }

    public override int GetMana() => RequiredMana;

    public override void DoFizzle()
    {
        Caster.PlaySound(0x1D6);
        Caster.NextSpellTime = Core.TickCount;
    }

    public override void DoHurtFizzle()
    {
        Caster.PlaySound(0x1D6);
    }

    public override void OnDisturb(DisturbType type, bool message)
    {
        base.OnDisturb(type, message);

        if (message)
        {
            Caster.PlaySound(0x1D6);
        }
    }

    protected double GetCombinedDruidPower() =>
        (Caster.Skills[SkillName.AnimalLore].Value + Caster.Skills[SkillName.AnimalTaming].Value) * 0.5;
}
