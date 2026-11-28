using System;
using ModernUO.Serialization;

namespace Server.Items;

[SerializationGenerator(0)]
public sealed partial class BritanniaToken : Item
{
    public const int MaxStack = 60000;
    public const int TokenHue = 0x59;

    [Constructible]
    public BritanniaToken(int amount = 1) : base(0x0EED)
    {
        Hue = TokenHue;
        Stackable = true;
        Amount = Math.Clamp(amount, 1, MaxStack);
    }

    public override string DefaultName => "Britannia token";
    public override double DefaultWeight => 0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Currency"}\t{"Token Stone (Trinsic Bank)"}");
    }
}
