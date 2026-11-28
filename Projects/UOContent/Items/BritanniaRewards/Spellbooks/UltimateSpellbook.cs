using ModernUO.Serialization;

namespace Server.Items;

[SerializationGenerator(0)]
public partial class UltimateSpellbook : Spellbook
{
    [Constructible]
    public UltimateSpellbook() : base(ulong.MaxValue, 0x0EFA)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;

        Attributes.CastRecovery = 3;
        Attributes.CastSpeed = 2;
        Attributes.BonusInt = 15;
        Attributes.LowerManaCost = 20;
        Attributes.LowerRegCost = 100;
        Attributes.Luck = 200;
        Attributes.BonusMana = 15;
        Attributes.RegenMana = 6;
        Attributes.SpellDamage = 20;
    }

    public override string DefaultName => "Ultimate Spellbook";
}
