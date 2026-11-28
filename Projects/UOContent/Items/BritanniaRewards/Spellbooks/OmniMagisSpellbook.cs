using ModernUO.Serialization;
using Server.Gumps;
using Server.Network;
using Server.Spells;
using Server.Spells.Druid;

namespace Server.Items;

[SerializationGenerator(0)]
public partial class OmniMagisSpellbook : Spellbook
{
    [Constructible]
    public OmniMagisSpellbook() : base(ulong.MaxValue, 0x0EFA)
    {
        Hue = 0x481;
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

    public override string DefaultName => "Omni Magis Spellbook";

    public override bool SupportsSpellbookType(SpellbookType type) => type is
        SpellbookType.Regular or
        SpellbookType.Necromancer or
        SpellbookType.Paladin or
        SpellbookType.Samurai or
        SpellbookType.Ninja or
        SpellbookType.Druid;

    public override bool HasSpell(int spellID)
    {
        var type = GetTypeForSpell(spellID);
        return SupportsSpellbookType(type) && SpellRegistry.Types.Length > spellID && SpellRegistry.Types[spellID] != null;
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("All 6 Schools (Magery, Necro, Chivalry, Bushido, Ninjitsu, Druid)");
    }

    public override void DisplayTo(Mobile to)
    {
        OmniMagisSpellbookGump.DisplayTo(to, this);
    }

    internal void DisplayClassicMageryBook(Mobile to)
    {
        base.DisplayTo(to);
    }
}

public sealed class OmniMagisSpellbookGump : DynamicGump
{
    private const int ClassicMageryButton = 1;
    private const int SchoolTabBase = 10;
    private const int CastSpellButtonBase = 1000;
    private const int TextHue = 0x481;
    private const int MutedHue = 0x3B2;
    private const int ActiveTabHue = 0x44;

    private static readonly (string Label, SpellbookType Type, int StartId, int EndId)[] Schools =
    [
        ("Druid", SpellbookType.Druid, 300, 315),
        ("Necromancy", SpellbookType.Necromancer, 100, 116),
        ("Chivalry", SpellbookType.Paladin, 200, 209),
        ("Bushido", SpellbookType.Samurai, 400, 405),
        ("Ninjitsu", SpellbookType.Ninja, 500, 507),
        ("Magery (1-4)", SpellbookType.Regular, 0, 31),
        ("Magery (5-8)", SpellbookType.Regular, 32, 63)
    ];

    private readonly Mobile _owner;
    private readonly OmniMagisSpellbook _book;
    private readonly int _schoolIndex;

    private OmniMagisSpellbookGump(Mobile owner, OmniMagisSpellbook book, int schoolIndex) : base(60, 50)
    {
        _owner = owner;
        _book = book;
        _schoolIndex = (uint)schoolIndex < (uint)Schools.Length ? schoolIndex : 0;
    }

    public override bool Singleton => true;

    public static void DisplayTo(Mobile from, OmniMagisSpellbook book, int schoolIndex = 0)
    {
        if (from == null || from.Deleted || from.NetState == null || book == null || book.Deleted)
        {
            return;
        }

        from.SendGump(new OmniMagisSpellbookGump(from, book, schoolIndex));
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        builder.AddPage();
        builder.AddBackground(0, 0, 620, 480, 0x13BE);
        builder.AddImageTiled(12, 12, 596, 36, 0xA40);
        builder.AddLabel(24, 20, ActiveTabHue, "Omni Magis Spellbook  ·  Six Schools of Magic");

        builder.AddButton(450, 20, 0xFA5, 0xFA7, ClassicMageryButton);
        builder.AddLabel(484, 20, TextHue, "Classic Magery");

        for (var i = 0; i < Schools.Length; ++i)
        {
            var y = 62 + i * 36;
            builder.AddButton(18, y, 0xFA5, 0xFA7, SchoolTabBase + i);
            builder.AddLabel(52, y, i == _schoolIndex ? ActiveTabHue : TextHue, Schools[i].Label);
        }

        var selected = Schools[_schoolIndex];
        var slot = 0;
        var types = SpellRegistry.Types;

        for (var spellId = selected.StartId; spellId <= selected.EndId && spellId < types.Length; ++spellId)
        {
            var spellType = types[spellId];
            if (spellType == null)
            {
                continue;
            }

            var col = slot / 16;
            var row = slot % 16;
            var x = 178 + col * 215;
            var y = 60 + row * 24;
            var displayName = GetSpellDisplayName(spellId, spellType);

            builder.AddButton(x, y, 0xFA5, 0xFA7, CastSpellButtonBase + spellId);
            builder.AddLabelCropped(x + 32, y, 178, 20, TextHue, displayName);
            slot++;
        }

        builder.AddLabel(18, 448, MutedHue, "Also supports [cs <spellname> from backpack or any blessed bag.");
    }

    private static string GetSpellDisplayName(int spellId, System.Type spellType)
    {
        if (spellId >= DruidSpellCatalog.BaseSpellId &&
            spellId < DruidSpellCatalog.BaseSpellId + DruidSpellCatalog.SpellCount)
        {
            return DruidSpellCatalog.Entries[spellId - DruidSpellCatalog.BaseSpellId].Name;
        }

        var name = spellType.Name;
        if (name.EndsWith("Spell", System.StringComparison.Ordinal) && name.Length > 5)
        {
            name = name[..^5];
        }

        return name;
    }

    public override void OnResponse(NetState sender, in RelayInfo info)
    {
        if (sender.Mobile != _owner || _owner.Deleted || _book.Deleted || info.ButtonID == 0)
        {
            return;
        }

        if (info.ButtonID == ClassicMageryButton)
        {
            _book.DisplayClassicMageryBook(_owner);
            return;
        }

        if (info.ButtonID >= SchoolTabBase && info.ButtonID < SchoolTabBase + Schools.Length)
        {
            DisplayTo(_owner, _book, info.ButtonID - SchoolTabBase);
            return;
        }

        if (info.ButtonID >= CastSpellButtonBase)
        {
            var spellId = info.ButtonID - CastSpellButtonBase;
            if (_book.HasSpell(spellId))
            {
                Spellbook.CastSpellRequest(_owner, spellId, _book);
            }
        }
    }
}
