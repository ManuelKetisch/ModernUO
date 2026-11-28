using System;
using ModernUO.Serialization;
using Server.Spells.Druid;

namespace Server.Items;

[SerializationGenerator(0)]
public abstract partial class DruidSpellScroll : SpellScroll
{
    protected DruidSpellScroll(int spellId, int amount = 1) : base(spellId, 0x0E39, amount) => Hue = 0x58B;
}

[SerializationGenerator(0)]
public sealed partial class LeafWhirlwindScroll : DruidSpellScroll
{
    [Constructible]
    public LeafWhirlwindScroll(int amount = 1) : base(300, amount)
    {
    }

    public override string DefaultName => "leaf whirlwind scroll";
}

[SerializationGenerator(0)]
public sealed partial class HollowReedScroll : DruidSpellScroll
{
    [Constructible]
    public HollowReedScroll(int amount = 1) : base(301, amount)
    {
    }

    public override string DefaultName => "hollow reed scroll";
}

[SerializationGenerator(0)]
public sealed partial class PackOfBeastsScroll : DruidSpellScroll
{
    [Constructible]
    public PackOfBeastsScroll(int amount = 1) : base(302, amount)
    {
    }

    public override string DefaultName => "pack of beasts scroll";
}

[SerializationGenerator(0)]
public sealed partial class SpringOfLifeScroll : DruidSpellScroll
{
    [Constructible]
    public SpringOfLifeScroll(int amount = 1) : base(303, amount)
    {
    }

    public override string DefaultName => "spring of life scroll";
}

[SerializationGenerator(0)]
public sealed partial class GraspingRootsScroll : DruidSpellScroll
{
    [Constructible]
    public GraspingRootsScroll(int amount = 1) : base(304, amount)
    {
    }

    public override string DefaultName => "grasping roots scroll";
}

[SerializationGenerator(0)]
public sealed partial class BlendWithForestScroll : DruidSpellScroll
{
    [Constructible]
    public BlendWithForestScroll(int amount = 1) : base(305, amount)
    {
    }

    public override string DefaultName => "blend with forest scroll";
}

[SerializationGenerator(0)]
public sealed partial class SwarmOfInsectsScroll : DruidSpellScroll
{
    [Constructible]
    public SwarmOfInsectsScroll(int amount = 1) : base(306, amount)
    {
    }

    public override string DefaultName => "swarm of insects scroll";
}

[SerializationGenerator(0)]
public sealed partial class VolcanicEruptionScroll : DruidSpellScroll
{
    [Constructible]
    public VolcanicEruptionScroll(int amount = 1) : base(307, amount)
    {
    }

    public override string DefaultName => "volcanic eruption scroll";
}

[SerializationGenerator(0)]
public sealed partial class DruidSummonFamiliarScroll : DruidSpellScroll
{
    [Constructible]
    public DruidSummonFamiliarScroll(int amount = 1) : base(308, amount)
    {
    }

    public override string DefaultName => "druid summon familiar scroll";
}

[SerializationGenerator(0)]
public sealed partial class StoneCircleScroll : DruidSpellScroll
{
    [Constructible]
    public StoneCircleScroll(int amount = 1) : base(309, amount)
    {
    }

    public override string DefaultName => "stone circle scroll";
}

[SerializationGenerator(0)]
public sealed partial class EnchantedGroveScroll : DruidSpellScroll
{
    [Constructible]
    public EnchantedGroveScroll(int amount = 1) : base(310, amount)
    {
    }

    public override string DefaultName => "enchanted grove scroll";
}

[SerializationGenerator(0)]
public sealed partial class LureStoneScroll : DruidSpellScroll
{
    [Constructible]
    public LureStoneScroll(int amount = 1) : base(311, amount)
    {
    }

    public override string DefaultName => "lure stone scroll";
}

[SerializationGenerator(0)]
public sealed partial class NaturesPassageScroll : DruidSpellScroll
{
    [Constructible]
    public NaturesPassageScroll(int amount = 1) : base(312, amount)
    {
    }

    public override string DefaultName => "nature's passage scroll";
}

[SerializationGenerator(0)]
public sealed partial class MushroomGatewayScroll : DruidSpellScroll
{
    [Constructible]
    public MushroomGatewayScroll(int amount = 1) : base(313, amount)
    {
    }

    public override string DefaultName => "mushroom gateway scroll";
}

[SerializationGenerator(0)]
public sealed partial class RestorativeSoilScroll : DruidSpellScroll
{
    [Constructible]
    public RestorativeSoilScroll(int amount = 1) : base(314, amount)
    {
    }

    public override string DefaultName => "restorative soil scroll";
}

[SerializationGenerator(0)]
public sealed partial class ShieldOfEarthScroll : DruidSpellScroll
{
    [Constructible]
    public ShieldOfEarthScroll(int amount = 1) : base(315, amount)
    {
    }

    public override string DefaultName => "shield of earth scroll";
}

[SerializationGenerator(0)]
public sealed partial class DruidScrollSatchel : Bag
{
    [Constructible]
    public DruidScrollSatchel(int copiesPerSpell = 1)
    {
        Hue = 0x48C;
        var count = Math.Clamp(copiesPerSpell, 1, 10);
        for (var spellId = DruidSpellCatalog.BaseSpellId;
             spellId < DruidSpellCatalog.BaseSpellId + DruidSpellCatalog.SpellCount;
             ++spellId)
        {
            DropItem(CreateDruidScroll(spellId, count));
        }
    }

    public override string DefaultName => "druid scroll satchel";

    public static DruidSpellScroll CreateDruidScroll(int spellId, int amount = 1) => spellId switch
    {
        300 => new LeafWhirlwindScroll(amount),
        301 => new HollowReedScroll(amount),
        302 => new PackOfBeastsScroll(amount),
        303 => new SpringOfLifeScroll(amount),
        304 => new GraspingRootsScroll(amount),
        305 => new BlendWithForestScroll(amount),
        306 => new SwarmOfInsectsScroll(amount),
        307 => new VolcanicEruptionScroll(amount),
        308 => new DruidSummonFamiliarScroll(amount),
        309 => new StoneCircleScroll(amount),
        310 => new EnchantedGroveScroll(amount),
        311 => new LureStoneScroll(amount),
        312 => new NaturesPassageScroll(amount),
        313 => new MushroomGatewayScroll(amount),
        314 => new RestorativeSoilScroll(amount),
        _   => new ShieldOfEarthScroll(amount)
    };
}

[SerializationGenerator(0)]
public sealed partial class DruidScrollPack : Bag
{
    [Constructible]
    public DruidScrollPack(int copiesPerSpell = 1)
    {
        Hue = 0x58B;
        var count = Math.Clamp(copiesPerSpell, 1, 10);
        for (var spellId = DruidSpellCatalog.BaseSpellId;
             spellId < DruidSpellCatalog.BaseSpellId + DruidSpellCatalog.SpellCount;
             ++spellId)
        {
            DropItem(DruidScrollSatchel.CreateDruidScroll(spellId, count));
        }
    }

    public override string DefaultName => "druid scroll pack";
}
