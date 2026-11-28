using System;
using ModernUO.Serialization;
using Server.Items;
using Server.Mobiles;
using Server.Regions;
using Server.Targeting;

namespace Server.Engines.BritanniaQuests;

[SerializationGenerator(0)]
public sealed partial class GravediggersShovel : Item
{
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private int _usesRemaining;

    [Constructible]
    public GravediggersShovel() : this(Utility.RandomMinMax(10, 20))
    {
    }

    [Constructible]
    public GravediggersShovel(int uses) : base(0x0F39)
    {
        Hue = 0x455;
        _usesRemaining = Math.Max(1, uses);
    }

    public override string DefaultName => "gravedigger's shovel";
    public override double DefaultWeight => 5.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060584, _usesRemaining); // uses remaining: ~1_val~
        list.Add(1070722, "Unearths barrow relics in graveyards and dungeons");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile pm || !pm.CheckAlive())
        {
            return;
        }

        if (!IsChildOf(pm.Backpack))
        {
            pm.SendLocalizedMessage(1042001); // That must be in your pack for you to use it.
            return;
        }

        if (_usesRemaining <= 0)
        {
            Delete();
            return;
        }

        pm.SendMessage(0x59, "Target damp earth in a graveyard or dungeon to dig.");
        pm.Target = new DigTarget(this);
    }

    private void TryDig(PlayerMobile from, Point3D loc)
    {
        if (Deleted || !IsChildOf(from.Backpack) || !from.CheckAlive())
        {
            return;
        }

        if (!from.InRange(loc, 3))
        {
            from.SendLocalizedMessage(500446); // That is too far away.
            return;
        }

        var map = from.Map;
        if (map == null || map == Map.Internal)
        {
            return;
        }

        var region = Region.Find(loc, map);
        var regionName = region?.Name ?? string.Empty;
        var validSite = region is DungeonRegion
            || regionName.Contains("Graveyard", StringComparison.OrdinalIgnoreCase)
            || regionName.Contains("Cemetery", StringComparison.OrdinalIgnoreCase)
            || regionName.Contains("Khaldun", StringComparison.OrdinalIgnoreCase);

        if (!validSite)
        {
            from.SendMessage(0x22, "The soil here holds no graves. Try a graveyard or dungeon.");
            return;
        }

        from.Animate(11, 5, 1, true, false, 0);
        from.PlaySound(0x125);

        UsesRemaining--;

        var roll = Utility.Random(100);
        if (roll < 35)
        {
            BaseCreature guardian = Utility.Random(3) switch
            {
                0 => new Skeleton(),
                1 => new Zombie(),
                _ => new Mummy()
            };

            guardian.MoveToWorld(loc, map);
            guardian.Combatant = from;
            from.SendMessage(0x22, "Your spade disturbs the restless dead!");
        }
        else if (roll < 75)
        {
            var gold = new Gold(Utility.RandomMinMax(250, 750));
            if (!from.PlaceInBackpack(gold))
            {
                gold.MoveToWorld(from.Location, map);
            }

            var bones = new Bone(Utility.RandomMinMax(3, 8));
            if (!from.PlaceInBackpack(bones))
            {
                bones.MoveToWorld(from.Location, map);
            }

            from.SendMessage(0x59, "You unearth ancient coins and bleached bones.");
        }
        else if (roll < 93)
        {
            Item relic = Utility.Random(4) switch
            {
                0 => new BonePile(),
                1 => new RibCage(),
                2 => new BonePile(),
                _ => new SkullCandleArtifact()
            };

            if (!from.PlaceInBackpack(relic))
            {
                relic.MoveToWorld(from.Location, map);
            }

            from.SendMessage(0x44, "You unearth a macabre barrow relic!");
        }
        else
        {
            var deed = new BloodyPentagramDeed();
            if (!from.PlaceInBackpack(deed))
            {
                from.BankBox?.TryDropItem(from, deed, false);
            }

            from.PlaySound(0x5B6);
            from.SendMessage(0x35, "You unearth a rare Bloody Pentagram deed!");
        }

        if (UsesRemaining <= 0)
        {
            from.SendMessage(0x22, "Your gravedigger's shovel snaps in two.");
            Delete();
        }
    }

    private sealed class DigTarget : Target
    {
        private readonly GravediggersShovel _shovel;

        public DigTarget(GravediggersShovel shovel) : base(3, true, TargetFlags.None) => _shovel = shovel;

        protected override void OnTarget(Mobile from, object targeted)
        {
            if (from is PlayerMobile pm && targeted is IPoint3D p)
            {
                _shovel.TryDig(pm, new Point3D(p));
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class AegisOfTheTrials : BaseCloak
{
    [Constructible]
    public AegisOfTheTrials() : base(0x1515, 0x8A5)
    {
        LootType = LootType.Blessed;
        Attributes.Luck = 150;
        Attributes.RegenHits = 5;
        Attributes.RegenMana = 5;
        Attributes.RegenStam = 5;
    }

    public override string DefaultName => "Aegis of the Trials";
    public override double DefaultWeight => 1.0;

    public override int BasePhysicalResistance => 5;
    public override int BaseFireResistance => 5;
    public override int BaseColdResistance => 5;
    public override int BasePoisonResistance => 5;
    public override int BaseEnergyResistance => 5;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1070722, "Sovereign Prestige Relic of Britannia");
    }
}
