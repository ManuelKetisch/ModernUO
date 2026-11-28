using System;
using ModernUO.Serialization;
using Server.Mobiles;

namespace Server.Items;

public enum BritanniaEtherealKind
{
    PolarBear,
    Charger,
    Kirin,
    Unicorn,
    CuSidhe,
    Ridgeback,
    SwampDragon,
    ForestOstard,
    DesertOstard
}

[SerializationGenerator(0)]
public partial class BritanniaEtherealMount : EtherealMount
{
    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private BritanniaEtherealKind _kind;

    [InvalidateProperties]
    [SerializableField(1, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _configuredFollowerSlots;

    [Constructible]
    public BritanniaEtherealMount(
        BritanniaEtherealKind kind = BritanniaEtherealKind.PolarBear,
        int followerSlots = 0
    ) : base(GetGraphics(kind).StatuetteId, GetGraphics(kind).MountId)
    {
        _kind = kind;
        _configuredFollowerSlots = Math.Clamp(followerSlots, 0, 1);
        IsRewardItem = false;
        IsDonationItem = false;
        LootType = LootType.Blessed;
    }

    public override int FollowerSlots => _configuredFollowerSlots;

    public override int EtherealHue => _kind is BritanniaEtherealKind.PolarBear or BritanniaEtherealKind.Charger
        ? 0
        : 0x4001;

    public override string DefaultName => GetDisplayName(_kind, _configuredFollowerSlots);

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Follower Slots"}\t{_configuredFollowerSlots}");
        list.Add("Any-Age Britannia Ethereal Mount");
    }

    public override void OnSingleClick(Mobile from)
    {
        LabelTo(from, DefaultName);
    }

    public static (int StatuetteId, int MountId) GetGraphics(BritanniaEtherealKind kind) => kind switch
    {
        BritanniaEtherealKind.PolarBear    => (0x20E1, 0x3EC5),
        BritanniaEtherealKind.Charger      => (0x2D9C, 0x3E92),
        BritanniaEtherealKind.Kirin        => (0x25A0, 0x3E9C),
        BritanniaEtherealKind.Unicorn      => (0x25CE, 0x3E9B),
        BritanniaEtherealKind.CuSidhe      => (0x2D96, 0x3E91),
        BritanniaEtherealKind.Ridgeback    => (0x2615, 0x3E9A),
        BritanniaEtherealKind.SwampDragon  => (0x2619, 0x3E98),
        BritanniaEtherealKind.ForestOstard => (0x2137, 0x3EA5),
        BritanniaEtherealKind.DesertOstard => (0x2135, 0x3EA3),
        _                                  => (0x20E1, 0x3EC5)
    };

    public static string GetDisplayName(BritanniaEtherealKind kind, int followerSlots)
    {
        var model = kind switch
        {
            BritanniaEtherealKind.PolarBear    => "Ethereal Polar Bear",
            BritanniaEtherealKind.Charger      => "Ethereal Charger",
            BritanniaEtherealKind.Kirin        => "Ethereal Ki-Rin",
            BritanniaEtherealKind.Unicorn      => "Ethereal Unicorn",
            BritanniaEtherealKind.CuSidhe      => "Ethereal Cu Sidhe",
            BritanniaEtherealKind.Ridgeback    => "Ethereal Ridgeback",
            BritanniaEtherealKind.SwampDragon  => "Ethereal Swamp Dragon",
            BritanniaEtherealKind.ForestOstard => "Ethereal Forest Ostard",
            BritanniaEtherealKind.DesertOstard => "Ethereal Desert Ostard",
            _                                  => "Ethereal Mount"
        };

        return $"{model} ({followerSlots}-Slot)";
    }
}
