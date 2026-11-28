using ModernUO.Serialization;
using Server.Spells.Druid;

namespace Server.Items;

[SerializationGenerator(0)]
public partial class DruidSpellbook : Spellbook
{
    [Constructible]
    public DruidSpellbook() : this(0)
    {
    }

    [Constructible]
    public DruidSpellbook(ulong content) : base(content, 0x0EFA)
    {
        Hue = 0x48C;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "Tome of Nature";
    public override SpellbookType SpellbookType => SpellbookType.Druid;
    public override int BookOffset => DruidSpellCatalog.BaseSpellId;
    public override int BookCount => DruidSpellCatalog.SpellCount;

    public override void DisplayTo(Mobile to)
    {
        DruidSpellbookGump.DisplayTo(to, this);
    }
}
