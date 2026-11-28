using ModernUO.Serialization;

namespace Server.Items;

[SerializationGenerator(0)]
public sealed partial class SpringWater : BaseReagent
{
    [Constructible]
    public SpringWater(int amount = 1) : base(0x0E24, amount) => Hue = 0x47F;

    public override string DefaultName => "spring water";
}

[SerializationGenerator(0)]
public sealed partial class PetrifiedWood : BaseReagent
{
    [Constructible]
    public PetrifiedWood(int amount = 1) : base(0x097A, amount) => Hue = 0x46C;

    public override string DefaultName => "petrified wood";
}

[SerializationGenerator(0)]
public sealed partial class DestroyingAngel : BaseReagent
{
    [Constructible]
    public DestroyingAngel(int amount = 1) : base(0x0E1F, amount) => Hue = 0x290;

    public override string DefaultName => "destroying angel";
}
