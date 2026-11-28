using System;
using ModernUO.Serialization;
using Server.Engines.BuffIcons;
using Server.Engines.ConPVP;
using Server.Factions;
using Server.Gumps;
using Server.Items;
using Server.Misc;
using Server.Mobiles;
using Server.Network;
using Server.Targeting;

namespace Server.Spells.Druid;

public sealed class LeafWhirlwindSpell : DruidSpell, ITargetingSpell<Item>
{
    private static readonly SpellInfo _info = new(
        "Leaf Whirlwind",
        "Ess Lore",
        218,
        9002,
        typeof(SpringWater),
        typeof(PetrifiedWood)
    );

    public LeafWhirlwindSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 20.0;
    public override int RequiredMana => 14;

    public override bool CheckCast()
    {
        if (!base.CheckCast())
        {
            return false;
        }

        if (!SpellHelper.CheckTravel(Caster, TravelCheckType.Mark, out var failureMessage))
        {
            failureMessage.SendMessageTo(Caster);
            return false;
        }

        return true;
    }

    public override void OnCast()
    {
        Caster.Target = new SpellTarget<Item>(this);
    }

    public void Target(Item item)
    {
        if (item is not RecallRune rune)
        {
            Caster.SendLocalizedMessage(501797); // I cannot mark that object.
        }
        else if (!SpellHelper.CheckTravel(Caster, TravelCheckType.Mark, out var failureMessage))
        {
            failureMessage.SendMessageTo(Caster);
        }
        else if (SpellHelper.CheckMulti(Caster.Location, Caster.Map, !Core.AOS))
        {
            Caster.SendLocalizedMessage(501942); // That location is blocked.
        }
        else if (!rune.IsChildOf(Caster.Backpack))
        {
            Caster.LocalOverheadMessage(MessageType.Regular, 0x3B2, 1062422);
        }
        else if (CheckSequence())
        {
            rune.Mark(Caster);
            Caster.PlaySound(0x1FA);
            Effects.SendLocationParticles(
                EffectItem.Create(Caster.Location, Caster.Map, EffectItem.DefaultDuration),
                0x373A, 10, 15, 0x48C, 0, 5026, 0
            );
        }
    }
}

public sealed class HollowReedSpell : DruidSpell, ITargetingSpell<Mobile>
{
    private static readonly SpellInfo _info = new(
        "Hollow Reed",
        "En Crur Aeta Sec En Ess",
        203,
        9061,
        Reagent.Bloodmoss,
        Reagent.MandrakeRoot,
        Reagent.Nightshade
    );

    public HollowReedSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 25.0;
    public override int RequiredMana => 15;

    public override bool CheckCast()
    {
        if (DuelContext.CheckSuddenDeath(Caster))
        {
            Caster.SendMessage(0x22, "You cannot cast this spell when in sudden death.");
            return false;
        }

        return base.CheckCast();
    }

    public override void OnCast()
    {
        Caster.Target = new SpellTarget<Mobile>(this, TargetFlags.Beneficial);
    }

    public void Target(Mobile m)
    {
        if (CheckBSequence(m))
        {
            SpellHelper.Turn(Caster, m);

            var power = GetCombinedDruidPower();
            var bonus = Math.Clamp((int)Math.Round(6.0 + power * 0.12), 6, 22);
            var duration = TimeSpan.FromSeconds(Math.Clamp(60.0 + power * 1.5, 60.0, 240.0));

            m.AddStatMod(new StatMod(StatType.Str, "[Druid] HollowReed Str", bonus, duration));
            m.AddStatMod(new StatMod(StatType.Dex, "[Druid] HollowReed Dex", bonus, duration));
            m.AddStatMod(new StatMod(StatType.Int, "[Druid] HollowReed Int", bonus, duration));

            m.FixedParticles(0x373A, 10, 15, 5018, 0x48C, 0, EffectLayer.Waist);
            m.PlaySound(0x1EA);

            if (m is PlayerMobile pm)
            {
                pm.AddBuff(
                    new BuffInfo(
                        BuffIcon.Bless,
                        1075847,
                        1075848,
                        duration,
                        $"{bonus}\t{bonus}\t{bonus}",
                        pauseWhileOffline: true,
                        persistAcrossRestart: true
                    )
                );
            }
        }
    }
}

public sealed class BlendWithForestSpell : DruidSpell
{
    private static readonly SpellInfo _info = new(
        "Blend with Forest",
        "Kes Ohm",
        206,
        9002,
        Reagent.Bloodmoss,
        Reagent.Nightshade
    );

    public BlendWithForestSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 50.0;
    public override int RequiredMana => 25;

    public override void OnCast()
    {
        if (CheckSequence())
        {
            var loc = Caster.Location;
            var map = Caster.Map;

            if (map != null && map != Map.Internal)
            {
                var duration = TimeSpan.FromSeconds(Math.Clamp(12.0 + GetCombinedDruidPower() * 0.15, 12.0, 35.0));
                _ = new ForestTreeItem(loc, map, duration);
                Caster.PlaySound(0x019);
                Effects.SendLocationParticles(
                    EffectItem.Create(loc, map, EffectItem.DefaultDuration),
                    0x375A, 9, 20, 0x48C, 0, 5027, 0
                );
                Caster.Hidden = true;
                Caster.Combatant = null;
            }
        }

        FinishSequence();
    }
}

[SerializationGenerator(0)]
public sealed partial class ForestTreeItem : Item
{
    private TimerExecutionToken _timer;

    public ForestTreeItem(Point3D loc, Map map, TimeSpan duration) : base(0x0CCA)
    {
        Movable = false;
        MoveToWorld(loc, map);
        Timer.StartTimer(duration, Delete, out _timer);
    }

    public override bool SkipSerialization => true;
    public override string DefaultName => "a forest tree";

    public override void OnAfterDelete()
    {
        _timer.Cancel();
        base.OnAfterDelete();
    }
}

public sealed class NaturesPassageSpell : DruidSpell, IRecallSpell
{
    private static readonly SpellInfo _info = new(
        "Nature's Passage",
        "Kes Sec Vauk",
        239,
        9031,
        Reagent.BlackPearl,
        Reagent.Bloodmoss,
        Reagent.MandrakeRoot
    );

    public NaturesPassageSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 45.0;
    public override int RequiredMana => 20;

    public override bool CheckCast()
    {
        if (!base.CheckCast())
        {
            return false;
        }

        if (Sigil.ExistsOn(Caster))
        {
            Caster.SendLocalizedMessage(1061632);
            return false;
        }

        if (Caster.Criminal)
        {
            Caster.SendLocalizedMessage(1005561, "", 0x22);
            return false;
        }

        if (SpellHelper.CheckCombat(Caster))
        {
            Caster.SendLocalizedMessage(1005564, "", 0x22);
            return false;
        }

        if (StaminaSystem.IsOverloaded(Caster))
        {
            Caster.SendLocalizedMessage(502359, "", 0x22);
            return false;
        }

        if (!SpellHelper.CheckTravel(Caster, TravelCheckType.RecallFrom, out var failureMessage))
        {
            failureMessage.SendMessageTo(Caster);
            return false;
        }

        return true;
    }

    public override void OnCast()
    {
        Caster.Target = new RecallSpellTarget(this);
    }

    public void Effect(Point3D loc, Map map, bool checkMulti)
    {
        if (Sigil.ExistsOn(Caster))
        {
            Caster.SendLocalizedMessage(1061632);
        }
        else if (map == null || !Core.AOS && Caster.Map != map)
        {
            Caster.SendLocalizedMessage(1005569);
        }
        else if (!SpellHelper.CheckTravel(Caster, TravelCheckType.RecallFrom, out var failureMessage))
        {
            failureMessage.SendMessageTo(Caster);
        }
        else if (!SpellHelper.CheckTravel(Caster, map, loc, TravelCheckType.RecallTo, out failureMessage))
        {
            failureMessage.SendMessageTo(Caster);
        }
        else if (map == Map.Felucca && Caster is PlayerMobile mobile && mobile.Young)
        {
            mobile.SendLocalizedMessage(1049543);
        }
        else if (Caster.Murderer && map != Map.Felucca)
        {
            Caster.SendLocalizedMessage(1019004);
        }
        else if (Caster.Criminal)
        {
            Caster.SendLocalizedMessage(1005561, "", 0x22);
        }
        else if (SpellHelper.CheckCombat(Caster))
        {
            Caster.SendLocalizedMessage(1005564, "", 0x22);
        }
        else if (StaminaSystem.IsOverloaded(Caster))
        {
            Caster.SendLocalizedMessage(502359, "", 0x22);
        }
        else if (!map.CanSpawnMobile(loc.X, loc.Y, loc.Z))
        {
            Caster.SendLocalizedMessage(501942);
        }
        else if (checkMulti && SpellHelper.CheckMulti(loc, map))
        {
            Caster.SendLocalizedMessage(501942);
        }
        else if (CheckSequence())
        {
            BaseCreature.TeleportPets(Caster, loc, map, true);
            Caster.PlaySound(0x1FC);
            Effects.SendLocationParticles(
                EffectItem.Create(Caster.Location, Caster.Map, EffectItem.DefaultDuration),
                0x373A, 10, 15, 0x48C, 0, 5026, 0
            );
            Caster.MoveToWorld(loc, map);
            Caster.PlaySound(0x1FC);
            Effects.SendLocationParticles(
                EffectItem.Create(loc, map, EffectItem.DefaultDuration),
                0x373A, 10, 15, 0x48C, 0, 5026, 0
            );
        }
    }
}

public sealed class MushroomGatewaySpell : DruidSpell, IRecallSpell
{
    private static readonly SpellInfo _info = new(
        "Mushroom Gateway",
        "Vauk Sepa Ohm",
        263,
        9032,
        Reagent.BlackPearl,
        typeof(SpringWater),
        Reagent.MandrakeRoot
    );

    public MushroomGatewaySpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 70.0;
    public override int RequiredMana => 40;

    public override bool CheckCast()
    {
        if (!base.CheckCast())
        {
            return false;
        }

        if (Sigil.ExistsOn(Caster))
        {
            Caster.SendLocalizedMessage(1061632);
            return false;
        }

        if (Caster.Criminal)
        {
            Caster.SendLocalizedMessage(1005561, "", 0x22);
            return false;
        }

        if (SpellHelper.CheckCombat(Caster))
        {
            Caster.SendLocalizedMessage(1005564, "", 0x22);
            return false;
        }

        if (!SpellHelper.CheckTravel(Caster, TravelCheckType.GateFrom, out var failureMessage))
        {
            failureMessage.SendMessageTo(Caster);
            return false;
        }

        return true;
    }

    public override void OnCast()
    {
        Caster.Target = new RecallSpellTarget(this, false);
    }

    public void Effect(Point3D loc, Map map, bool checkMulti)
    {
        if (Sigil.ExistsOn(Caster))
        {
            Caster.SendLocalizedMessage(1061632);
        }
        else if (map == null || !Core.AOS && Caster.Map != map)
        {
            Caster.SendLocalizedMessage(1005570);
        }
        else if (!SpellHelper.CheckTravel(Caster, TravelCheckType.GateFrom, out var failureMessage))
        {
            failureMessage.SendMessageTo(Caster);
        }
        else if (!SpellHelper.CheckTravel(Caster, map, loc, TravelCheckType.GateTo, out failureMessage))
        {
            failureMessage.SendMessageTo(Caster);
        }
        else if (map == Map.Felucca && Caster is PlayerMobile mobile && mobile.Young)
        {
            mobile.SendLocalizedMessage(1049543);
        }
        else if (Caster.Murderer && map != Map.Felucca)
        {
            Caster.SendLocalizedMessage(1019004);
        }
        else if (Caster.Criminal)
        {
            Caster.SendLocalizedMessage(1005561, "", 0x22);
        }
        else if (SpellHelper.CheckCombat(Caster))
        {
            Caster.SendLocalizedMessage(1005564, "", 0x22);
        }
        else if (!map.CanSpawnMobile(loc.X, loc.Y, loc.Z))
        {
            Caster.SendLocalizedMessage(501942);
        }
        else if (checkMulti && SpellHelper.CheckMulti(loc, map))
        {
            Caster.SendLocalizedMessage(501942);
        }
        else if (GateExistsAt(map, loc) || GateExistsAt(Caster.Map, Caster.Location))
        {
            Caster.SendLocalizedMessage(1071242);
        }
        else if (CheckSequence())
        {
            Caster.SendMessage("You open a mushroom gateway to another location.");
            Effects.PlaySound(Caster.Location, Caster.Map, 0x20E);

            var firstGate = new MushroomMoongate(loc, map);
            firstGate.MoveToWorld(Caster.Location, Caster.Map);

            Effects.PlaySound(loc, map, 0x20E);

            var secondGate = new MushroomMoongate(Caster.Location, Caster.Map);
            secondGate.MoveToWorld(loc, map);

            firstGate.LinkedGate = secondGate;
            secondGate.LinkedGate = firstGate;
        }
    }

    private static bool GateExistsAt(Map map, Point3D loc)
    {
        foreach (var item in map.GetItemsAt(loc))
        {
            if (item is Moongate or PublicMoongate)
            {
                return true;
            }
        }

        return false;
    }
}

[DispellableField]
[SerializationGenerator(0)]
public sealed partial class MushroomMoongate : Moongate
{
    private TimerExecutionToken _timer;

    public MushroomMoongate(Point3D target, Map map) : base(target, map)
    {
        ItemID = 0x0D16;
        Hue = 0x489;
        Dispellable = true;
        Timer.StartTimer(TimeSpan.FromSeconds(30.0), Delete, out _timer);
    }

    public override bool SkipSerialization => true;
    public override string DefaultName => "a mushroom gateway";
    public override bool ShowFeluccaWarning => Core.AOS;

    [CommandProperty(AccessLevel.GameMaster)]
    public Moongate LinkedGate { get; set; }

    public override void UseGate(Mobile m)
    {
        if (LinkedGate?.Deleted != false)
        {
            m.SendMessage("The other gateway no longer exists.");
            return;
        }

        Target = LinkedGate.Location;
        TargetMap = LinkedGate.Map;
        base.UseGate(m);
    }

    public override void OnAfterDelete()
    {
        _timer.Cancel();
        LinkedGate = null;
        base.OnAfterDelete();
    }
}

public sealed class RestorativeSoilSpell : DruidSpell, ITargetingSpell<IPoint3D>
{
    private static readonly SpellInfo _info = new(
        "Restorative Soil",
        "Nk Kor",
        245,
        9062,
        Reagent.Garlic,
        Reagent.Ginseng,
        typeof(SpringWater)
    );

    public RestorativeSoilSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 70.0;
    public override int RequiredMana => 35;

    public override void OnCast()
    {
        Caster.Target = new SpellTarget<IPoint3D>(this, allowGround: true);
    }

    public void Target(IPoint3D p)
    {
        if (!Caster.CanSee(p))
        {
            Caster.SendLocalizedMessage(500237); // Target can not be seen.
            return;
        }

        if (SpellHelper.CheckTown(p, Caster) && CheckSequence())
        {
            SpellHelper.Turn(Caster, p);
            SpellHelper.GetSurfaceTop(ref p);

            var loc = new Point3D(p);
            var map = Caster.Map;
            if (map != null && map != Map.Internal)
            {
                var soil = new RestorativeSoilTile(Caster, loc, map, TimeSpan.FromSeconds(30.0));
                Effects.PlaySound(loc, map, 0x214);
                Effects.SendLocationParticles(soil, 0x376A, 9, 20, 0x48C, 0, 5029, 0);
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class RestorativeSoilTile : Item
{
    private Mobile _caster;
    private TimerExecutionToken _timer;

    public RestorativeSoilTile(Mobile caster, Point3D loc, Map map, TimeSpan duration) : base(0x0913)
    {
        _caster = caster;
        Movable = false;
        Hue = 0x48C;
        MoveToWorld(loc, map);
        Timer.StartTimer(duration, Delete, out _timer);
    }

    public override bool SkipSerialization => true;
    public override string DefaultName => "restorative soil";

    public override bool OnMoveOver(Mobile m)
    {
        if (m is PlayerMobile { Alive: false } ghost && ghost.Region?.IsPartOf("Khaldun") != true)
        {
            if (ghost.Map?.CanFit(ghost.Location, 16, false, false) == true && !ghost.HasGump<ResurrectGump>())
            {
                ghost.PlaySound(0x214);
                ghost.FixedEffect(0x376A, 10, 16);
                ghost.SendGump(new ResurrectGump(_caster ?? ghost));
            }
        }

        return base.OnMoveOver(m);
    }

    public override void OnAfterDelete()
    {
        _timer.Cancel();
        _caster = null;
        base.OnAfterDelete();
    }
}
