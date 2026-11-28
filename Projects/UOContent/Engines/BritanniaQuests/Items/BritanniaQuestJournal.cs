using ModernUO.Serialization;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

[SerializationGenerator(0)]
public sealed partial class BritanniaQuestJournal : Item
{
    [Constructible]
    public BritanniaQuestJournal() : base(0x2252)
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "Britannia Quest Journal";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1070722, "Double-click to open the Britannia Quest Log");

        if (RootParent is PlayerMobile pm)
        {
            var profile = BritanniaQuestPersistence.FindProfile(pm);
            var active = profile?.ActiveQuests.Count ?? 0;
            var completed = profile?.CompletedQuests.Count ?? 0;
            var cap = BritanniaQuestManager.GetPlayerQuestCap(pm);
            list.Add(1060658, $"{"Active Quests"}\t{active}/{cap}");
            list.Add(1060659, $"{"Completed"}\t{completed}");
        }
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile pm)
        {
            return;
        }

        if (!IsChildOf(pm.Backpack) && !pm.InRange(GetWorldLocation(), 2))
        {
            pm.SendLocalizedMessage(1042001); // That must be in your pack for you to use it.
            return;
        }

        BritanniaQuestManager.OpenQuestLog(pm);
    }
}
