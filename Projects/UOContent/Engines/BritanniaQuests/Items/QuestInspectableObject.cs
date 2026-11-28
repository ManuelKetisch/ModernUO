using ModernUO.Serialization;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

[SerializationGenerator(0)]
public sealed partial class QuestInspectableObject : Item
{
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private string _interactObjectKey;

    [SerializableField(1)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _inspectMessage;

    [Constructible]
    public QuestInspectableObject() : this(
        "generic_inspectable",
        "Mysterious Landmark",
        0x1184,
        0,
        "You inspect the landmark closely."
    )
    {
    }

    public QuestInspectableObject(QuestInspectablePlacement placement) : this(
        placement?.InteractObjectKey ?? "generic_inspectable",
        placement?.Name ?? "Mysterious Landmark",
        placement?.ItemId ?? 0x1184,
        placement?.Hue ?? 0,
        placement?.InspectMessage
    )
    {
    }

    [Constructible]
    public QuestInspectableObject(
        string interactObjectKey,
        string name,
        int itemId,
        int hue = 0,
        string inspectMessage = null
    ) : base(itemId > 0 ? itemId : 0x1184)
    {
        Movable = false;
        _interactObjectKey = interactObjectKey ?? string.Empty;
        Name = string.IsNullOrWhiteSpace(name) ? "Mysterious Landmark" : name;
        Hue = hue;
        _inspectMessage = string.IsNullOrWhiteSpace(inspectMessage)
            ? "You examine the relic closely."
            : inspectMessage;
    }

    public override bool ForceShowProperties => true;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1070722, "Double-click to inspect");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile pm)
        {
            return;
        }

        if (!pm.InRange(GetWorldLocation(), 3))
        {
            pm.SendLocalizedMessage(500446); // That is too far away.
            return;
        }

        if (!string.IsNullOrWhiteSpace(_inspectMessage))
        {
            pm.SendMessage(0x59, _inspectMessage);
        }

        BritanniaQuestManager.HandleItemInspected(pm, this);
    }
}
