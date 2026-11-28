using ModernUO.Serialization;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

[SerializationGenerator(0)]
public sealed partial class QuestDropItem : Item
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
    private string _dropName;

    [Constructible]
    public QuestDropItem() : this(Serial.Zero, string.Empty, string.Empty, "Quest Item", 0x0E76, 0)
    {
    }

    public QuestDropItem(
        Serial ownerSerial,
        string questId,
        string objectiveId,
        string dropName,
        int itemId = 0x0E76,
        int hue = 0
    ) : base(itemId > 0 ? itemId : 0x0E76)
    {
        _ownerSerial = ownerSerial;
        _questId = questId ?? string.Empty;
        _objectiveId = objectiveId ?? string.Empty;
        _dropName = string.IsNullOrWhiteSpace(dropName) ? "Quest Item" : dropName;
        Name = _dropName;
        Hue = hue;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => string.IsNullOrWhiteSpace(_dropName) ? "Quest Item" : _dropName;
    public override double DefaultWeight => 0.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1072351); // Quest Item
    }

    public override bool OnDragLift(Mobile from)
    {
        if (from.AccessLevel == AccessLevel.Player && _ownerSerial != Serial.Zero && from.Serial != _ownerSerial)
        {
            from.SendMessage(0x22, "That quest item belongs to another adventurer.");
            return false;
        }

        return base.OnDragLift(from);
    }

    public override bool DropToMobile(Mobile from, Mobile target, Point3D p)
    {
        if (from.AccessLevel == AccessLevel.Player && _ownerSerial != Serial.Zero && target.Serial != _ownerSerial)
        {
            from.SendMessage(0x22, "Bound quest items cannot be traded to other players.");
            return false;
        }

        return base.DropToMobile(from, target, p);
    }
}
