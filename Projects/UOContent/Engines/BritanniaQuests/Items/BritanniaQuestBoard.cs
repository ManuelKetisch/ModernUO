using ModernUO.Serialization;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

[SerializationGenerator(0)]
public sealed partial class BritanniaQuestBoard : Item
{
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private string _townName;

    [Constructible]
    public BritanniaQuestBoard() : this("Britannia")
    {
    }

    [Constructible]
    public BritanniaQuestBoard(string townName) : base(0x1E5E)
    {
        Movable = false;
        Hue = 0x481;
        _townName = string.IsNullOrWhiteSpace(townName) ? "Britannia" : townName;
    }

    public override string DefaultName => "Britannia Quest & Bounty Board";
    public override bool ForceShowProperties => true;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        var town = string.IsNullOrWhiteSpace(_townName) ? "Britannia" : _townName;
        list.Add(1060658, $"{"Jurisdiction"}\t{town}");
        list.Add(1070722, "Double-click to view Britannia bounties & contracts");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile pm)
        {
            return;
        }

        if (!pm.InRange(GetWorldLocation(), 4))
        {
            pm.SendLocalizedMessage(500446); // That is too far away.
            return;
        }

        BritanniaQuestManager.OpenQuestBoard(pm, string.IsNullOrWhiteSpace(_townName) ? "Britannia" : _townName);
    }
}
