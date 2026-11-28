using Server.Gumps;
using Server.Items;
using Server.Network;

namespace Server.Spells.Druid;

public sealed class DruidSpellbookGump : DynamicGump
{
    private const int CastButtonBase = 100;
    private const int TextHue = 0x481;
    private const int MutedHue = 0x3B2;
    private const int GreenHue = 0x44;

    private readonly Mobile _owner;
    private readonly DruidSpellbook _book;

    private DruidSpellbookGump(Mobile owner, DruidSpellbook book) : base(80, 60)
    {
        _owner = owner;
        _book = book;
    }

    public override bool Singleton => true;

    public static void DisplayTo(Mobile from, DruidSpellbook book)
    {
        if (from == null || from.Deleted || from.NetState == null || book == null || book.Deleted)
        {
            return;
        }

        from.SendGump(new DruidSpellbookGump(from, book));
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        builder.AddPage();
        builder.AddBackground(0, 0, 560, 445, 0x13BE);
        builder.AddImageTiled(12, 12, 536, 36, 0xA40);
        builder.AddLabel(24, 20, GreenHue, $"Tome of Nature  ({_book.SpellCount}/{DruidSpellCatalog.SpellCount} spells)");
        builder.AddLabel(345, 20, TextHue, "Cast via [cs <spell>");

        for (var i = 0; i < DruidSpellCatalog.Entries.Length; ++i)
        {
            var entry = DruidSpellCatalog.Entries[i];
            var col = i / 8;
            var row = i % 8;
            var x = 18 + col * 268;
            var y = 60 + row * 44;
            var hasSpell = _book.HasSpell(entry.SpellId);

            if (hasSpell)
            {
                builder.AddButton(x, y + 2, 0xFA5, 0xFA7, CastButtonBase + i);
                builder.AddLabel(x + 34, y, TextHue, entry.Name);
                builder.AddLabel(x + 34, y + 18, MutedHue, $"{entry.RequiredSkill:F0} Lore · {entry.RequiredMana} Mana");
            }
            else
            {
                builder.AddLabel(x + 34, y, MutedHue, $"{entry.Name} (unscribed)");
                builder.AddLabel(x + 34, y + 18, MutedHue, entry.ReagentsSummary);
            }
        }

        builder.AddLabel(20, 415, MutedHue, "Drop Druid scrolls onto the Tome of Nature to scribe them.");
    }

    public override void OnResponse(NetState sender, in RelayInfo info)
    {
        if (sender.Mobile != _owner || _owner.Deleted || _book.Deleted || info.ButtonID == 0)
        {
            return;
        }

        var index = info.ButtonID - CastButtonBase;
        if ((uint)index >= (uint)DruidSpellCatalog.Entries.Length)
        {
            return;
        }

        var entry = DruidSpellCatalog.Entries[index];
        if (!_book.HasSpell(entry.SpellId))
        {
            _owner.SendLocalizedMessage(500015); // You do not have that spell!
            return;
        }

        Spellbook.CastSpellRequest(_owner, entry.SpellId, _book);
    }
}
