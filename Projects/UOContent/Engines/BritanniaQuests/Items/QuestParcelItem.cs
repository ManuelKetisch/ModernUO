using ModernUO.Serialization;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

[SerializationGenerator(0)]
public sealed partial class QuestParcelItem : Item
{
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private Serial _ownerSerial;

    [SerializableField(1)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _questId;

    [SerializableField(2)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _objectiveId;

    [SerializableField(3)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private string _parcelName;

    [Constructible]
    public QuestParcelItem() : this(Serial.Zero, string.Empty, string.Empty, "Sealed Quest Parcel", 0x0E76, 0x35)
    {
    }

    public QuestParcelItem(
        Serial ownerSerial,
        string questId,
        string objectiveId,
        string parcelName,
        int itemId = 0x0E76,
        int hue = 0x35
    ) : base(itemId > 0 ? itemId : 0x0E76)
    {
        _ownerSerial = ownerSerial;
        _questId = questId ?? string.Empty;
        _objectiveId = objectiveId ?? string.Empty;
        _parcelName = string.IsNullOrWhiteSpace(parcelName) ? "Sealed Quest Parcel" : parcelName;
        Name = _parcelName;
        Hue = hue;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => string.IsNullOrWhiteSpace(_parcelName) ? "Sealed Quest Parcel" : _parcelName;
    public override double DefaultWeight => 0.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1072351); // Quest Item
        list.Add(1070722, "Double-click near the recipient to deliver");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile pm)
        {
            return;
        }

        if (!IsChildOf(pm.Backpack))
        {
            pm.SendLocalizedMessage(1042001); // That must be in your pack for you to use it.
            return;
        }

        if (_ownerSerial != Serial.Zero && pm.Serial != _ownerSerial)
        {
            pm.SendMessage(0x22, "This parcel is sealed for another courier.");
            return;
        }

        BritanniaQuestManager.HandleItemInspected(pm, this);
    }

    public override bool DropToMobile(Mobile from, Mobile target, Point3D p)
    {
        if (from is PlayerMobile pm && target != null &&
            (_ownerSerial == Serial.Zero || pm.Serial == _ownerSerial))
        {
            if (BritanniaQuestManager.HandleNpcInteraction(pm, target, isVendorSell: false, soldItem: this))
            {
                return false;
            }
        }

        if (from.AccessLevel == AccessLevel.Player && _ownerSerial != Serial.Zero && target.Serial != _ownerSerial)
        {
            from.SendMessage(0x22, "Deliver this parcel directly to the intended recipient.");
            return false;
        }

        return base.DropToMobile(from, target, p);
    }
}
