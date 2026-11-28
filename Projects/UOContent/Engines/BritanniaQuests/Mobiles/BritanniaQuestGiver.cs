using ModernUO.Serialization;
using Server.Collections;
using Server.ContextMenus;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

[SerializationGenerator(0)]
public sealed partial class BritanniaQuestGiver : BaseCreature
{
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private string _giverId;

    [SerializableField(1)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private QuestFactionId _faction;

    [SerializableField(2)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _outfitPreset;

    [Constructible]
    public BritanniaQuestGiver() : this(
        "generic_giver",
        "Quest Herald",
        "the quest herald",
        QuestFactionId.OrderOfTrinsic,
        false,
        0x83EA,
        0
    )
    {
    }

    public BritanniaQuestGiver(QuestGiverPlacement placement) : this(
        placement?.GiverId ?? "generic_giver",
        placement?.Name ?? "Quest Herald",
        placement?.Title ?? "the quest herald",
        placement?.Faction ?? QuestFactionId.OrderOfTrinsic,
        placement?.Female ?? false,
        placement?.Hue ?? 0x83EA,
        placement?.OutfitPreset ?? 0
    )
    {
    }

    [Constructible]
    public BritanniaQuestGiver(
        string giverId,
        string name,
        string title,
        QuestFactionId faction = QuestFactionId.OrderOfTrinsic,
        bool female = false,
        int hue = 0x83EA,
        int outfitPreset = 0
    ) : base(AIType.AI_Vendor, FightMode.None, 2)
    {
        _giverId = giverId ?? string.Empty;
        _faction = faction;
        _outfitPreset = outfitPreset;

        Name = string.IsNullOrWhiteSpace(name) ? "Quest Herald" : name;
        Title = title;
        Female = female;
        Body = female ? 0x191 : 0x190;
        Hue = hue > 0 ? hue : Race.Human.RandomSkinHue();

        CantWalk = true;
        Blessed = true;
        Direction = Direction.South;

        InitStats(100, 100, 100);
        ApplyOutfit(outfitPreset);
    }

    public override bool IsInvulnerable => true;
    public override bool CanTeach => false;
    public override bool BardImmune => true;
    public override bool ShowFameTitle => false;
    public override bool ClickTitle => true;

    public override void AddNameProperties(IPropertyList list)
    {
        base.AddNameProperties(list);
        BritanniaQuestHooks.AppendNpcQuestProperties(this, list);
    }

    public override void GetContextMenuEntries(Mobile from, ref PooledRefList<ContextMenuEntry> list)
    {
        base.GetContextMenuEntries(from, ref list);
        BritanniaQuestHooks.AddNpcContextMenuEntries(this, from, ref list);
    }

    public override void OnMovement(Mobile m, Point3D oldLocation)
    {
        base.OnMovement(m, oldLocation);
        BritanniaQuestHooks.OnNpcPlayerApproach(this, m, oldLocation);
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile pm)
        {
            return;
        }

        if (!pm.InRange(Location, 4))
        {
            pm.SendLocalizedMessage(500446); // That is too far away.
            return;
        }

        Direction = GetDirectionTo(pm);
        BritanniaQuestManager.OpenNpcConversation(pm, this);
    }

    private void ApplyOutfit(int preset)
    {
        Utility.AssignRandomHair(this);
        if (!Female)
        {
            Utility.AssignRandomFacialHair(this, HairHue);
        }

        switch (preset % 8)
        {
            case 0: // Order Paladin / Marshal
                {
                    AddBlessedWearable(new PlateChest { Hue = 0x8A5 });
                    AddBlessedWearable(new Surcoat(0x481));
                    AddBlessedWearable(new Cloak(0x481));
                    AddBlessedWearable(new LongPants(0x455));
                    AddBlessedWearable(new Boots(0x455));
                    break;
                }
            case 1: // Delver / Scout
                {
                    AddBlessedWearable(new LeatherChest { Hue = 0x455 });
                    AddBlessedWearable(new Cloak(0x59));
                    AddBlessedWearable(new LongPants(0x44E));
                    AddBlessedWearable(new Boots(0x44E));
                    break;
                }
            case 2: // Master Smith / Artisan
                {
                    AddBlessedWearable(new FancyShirt(0x482));
                    AddBlessedWearable(new FullApron(0x455));
                    AddBlessedWearable(new LongPants(0x44E));
                    AddBlessedWearable(new Boots(0x44E));
                    break;
                }
            case 3: // Alchemist / Bio-Researcher
                {
                    AddBlessedWearable(new Robe(0x58D));
                    AddBlessedWearable(new Sandals(0x455));
                    break;
                }
            case 4: // Druid / Warden
                {
                    AddBlessedWearable(new Robe(0x59B));
                    AddBlessedWearable(new Cloak(0x59B));
                    AddBlessedWearable(new Sandals(0x44E));
                    break;
                }
            case 5: // Arcane Scholar / Light Wizard
                {
                    AddBlessedWearable(new Robe(0x481));
                    AddBlessedWearable(new WizardsHat(0x481));
                    AddBlessedWearable(new Sandals(0x481));
                    break;
                }
            case 6: // Corsair / Shadow Syndicate
                {
                    AddBlessedWearable(new FancyShirt(0x21));
                    AddBlessedWearable(new TricorneHat(0x455));
                    AddBlessedWearable(new LongPants(0x455));
                    AddBlessedWearable(new Boots(0x455));
                    break;
                }
            default: // Merchant / Townsfolk
                {
                    AddBlessedWearable(new FancyShirt(0x481));
                    AddBlessedWearable(new LongPants(0x59));
                    AddBlessedWearable(new Boots(0x44E));
                    break;
                }
        }
    }

    private void AddBlessedWearable(Item item)
    {
        item.Movable = false;
        item.LootType = LootType.Blessed;
        AddItem(item);
    }
}
