using ModernUO.Serialization;

namespace Server.Items;

/// <summary>
/// Weightless pouch variant of <see cref="BritanniaDollarLedger"/> so players can use either
/// a ledger or pouch in their top-level backpack to auto-collect Britannia Dollars.
/// </summary>
[SerializationGenerator(0)]
public sealed partial class BritanniaDollarPouch : BritanniaDollarLedger
{
    [Constructible]
    public BritanniaDollarPouch(long initialDollars = 0) : base(0x0E79, initialDollars)
    {
    }

    public override string DefaultName => "Britannia dollar pouch";
    public override double DefaultWeight => 0.0;
}
