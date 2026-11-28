using System;
using ModernUO.Serialization;

namespace Server.Items;

[SerializationGenerator(0)]
public sealed partial class BritanniaDollar : Item
{
    public const int MaxStack = 60000;
    public const int DollarHue = 0x481;

    [Constructible]
    public BritanniaDollar(int amount = 1) : base(0x0EED)
    {
        Hue = DollarHue;
        Stackable = true;
        Amount = Math.Clamp(amount, 1, MaxStack);
    }

    public override string DefaultName => "Britannia dollar";
    public override double DefaultWeight => 0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Currency"}\t{"Reward Room (White Moongate, Trinsic)"}");
    }
}
