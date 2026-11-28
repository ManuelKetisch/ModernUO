using System;
using ModernUO.Serialization;
using Server.Mobiles;
using Server.Targeting;

namespace Server.Items;

public enum ReagentSeedKind
{
    // Magery (8)
    BlackPearl = 0,
    Bloodmoss = 1,
    Garlic = 2,
    Ginseng = 3,
    MandrakeRoot = 4,
    Nightshade = 5,
    SpidersSilk = 6,
    SulfurousAsh = 7,

    // Necromancy (5)
    BatWing = 8,
    DaemonBlood = 9,
    GraveDust = 10,
    NoxCrystal = 11,
    PigIron = 12
}

public readonly record struct ReagentSeedSpec(
    ReagentSeedKind Kind,
    string DisplayName,
    int Hue,
    bool IsNecromancy,
    int SingleSeedPrice,
    Type ReagentType
);

public static class ReagentSeedCatalog
{
    public static readonly ReagentSeedSpec[] All =
    [
        new(ReagentSeedKind.BlackPearl, "Black Pearl", 0x455, false, 250, typeof(BlackPearl)),
        new(ReagentSeedKind.Bloodmoss, "Bloodmoss", 0x26, false, 250, typeof(Bloodmoss)),
        new(ReagentSeedKind.Garlic, "Garlic", 0x481, false, 250, typeof(Garlic)),
        new(ReagentSeedKind.Ginseng, "Ginseng", 0x224, false, 250, typeof(Ginseng)),
        new(ReagentSeedKind.MandrakeRoot, "Mandrake Root", 0x46C, false, 250, typeof(MandrakeRoot)),
        new(ReagentSeedKind.Nightshade, "Nightshade", 0x44, false, 250, typeof(Nightshade)),
        new(ReagentSeedKind.SpidersSilk, "Spider's Silk", 0x47E, false, 250, typeof(SpidersSilk)),
        new(ReagentSeedKind.SulfurousAsh, "Sulfurous Ash", 0x35, false, 250, typeof(SulfurousAsh)),
        new(ReagentSeedKind.BatWing, "Batwing", 0x497, true, 400, typeof(BatWing)),
        new(ReagentSeedKind.DaemonBlood, "Daemon Blood", 0x21, true, 400, typeof(DaemonBlood)),
        new(ReagentSeedKind.GraveDust, "Grave Dust", 0x3B2, true, 400, typeof(GraveDust)),
        new(ReagentSeedKind.NoxCrystal, "Nox Crystal", 0x59, true, 400, typeof(NoxCrystal)),
        new(ReagentSeedKind.PigIron, "Pig Iron", 0x482, true, 400, typeof(PigIron))
    ];

    public static ReagentSeedSpec GetSpec(ReagentSeedKind kind)
    {
        var index = (int)kind;
        return (uint)index < (uint)All.Length ? All[index] : All[0];
    }

    public static Item CreateReagent(ReagentSeedKind kind, int amount)
    {
        var clamped = Math.Clamp(amount, 1, 60000);
        return kind switch
        {
            ReagentSeedKind.BlackPearl   => new BlackPearl(clamped),
            ReagentSeedKind.Bloodmoss    => new Bloodmoss(clamped),
            ReagentSeedKind.Garlic       => new Garlic(clamped),
            ReagentSeedKind.Ginseng      => new Ginseng(clamped),
            ReagentSeedKind.MandrakeRoot => new MandrakeRoot(clamped),
            ReagentSeedKind.Nightshade   => new Nightshade(clamped),
            ReagentSeedKind.SpidersSilk  => new SpidersSilk(clamped),
            ReagentSeedKind.SulfurousAsh => new SulfurousAsh(clamped),
            ReagentSeedKind.BatWing      => new BatWing(clamped),
            ReagentSeedKind.DaemonBlood  => new DaemonBlood(clamped),
            ReagentSeedKind.GraveDust    => new GraveDust(clamped),
            ReagentSeedKind.NoxCrystal   => new NoxCrystal(clamped),
            ReagentSeedKind.PigIron      => new PigIron(clamped),
            _                            => new BlackPearl(clamped)
        };
    }
}

[SerializationGenerator(0)]
public sealed partial class ReagentSeed : Item
{
    [SerializableField(0, fieldChanged: nameof(OnKindChanged))]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private ReagentSeedKind _kind;

    [Constructible]
    public ReagentSeed(ReagentSeedKind kind = ReagentSeedKind.BlackPearl, int amount = 1) : base(0x0DCF)
    {
        Stackable = true;
        Amount = Math.Clamp(amount, 1, 60000);
        _kind = kind;
        Hue = ReagentSeedCatalog.GetSpec(kind).Hue;
    }

    public override string DefaultName => $"{ReagentSeedCatalog.GetSpec(_kind).DisplayName} reagent seed";
    public override double DefaultWeight => 0.1;

    private void OnKindChanged(ReagentSeedKind oldValue, ReagentSeedKind newValue)
    {
        Hue = ReagentSeedCatalog.GetSpec(newValue).Hue;
    }

    public override bool CanStackWith(Item dropped) =>
        dropped is ReagentSeed other && other.Kind == _kind && base.CanStackWith(dropped);

    public override void OnAfterDuped(Item newItem)
    {
        base.OnAfterDuped(newItem);
        if (newItem is ReagentSeed seed)
        {
            seed.Kind = _kind;
            seed.Hue = Hue;
        }
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        var spec = ReagentSeedCatalog.GetSpec(_kind);
        var school = spec.IsNecromancy ? "Necromancy" : "Magery";
        list.Add($"Grows {spec.DisplayName} ({school}) in a Reagent Planter Pot.");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile player || !player.CheckAlive())
        {
            return;
        }

        if (!IsChildOf(player.Backpack))
        {
            player.SendLocalizedMessage(1042664); // You must have the object in your backpack to use it.
            return;
        }

        player.SendMessage("Choose an empty Reagent Planter Pot to plant this seed in.");
        player.BeginTarget(3, false, TargetFlags.None, (user, targeted) =>
        {
            if (Deleted || user is not PlayerMobile pm || !IsChildOf(pm.Backpack))
            {
                return;
            }

            if (targeted is ReagentPlanterPot pot)
            {
                pot.TryPlant(pm, this);
            }
            else
            {
                pm.SendMessage("Target an empty Reagent Planter Pot.");
            }
        });
    }
}
