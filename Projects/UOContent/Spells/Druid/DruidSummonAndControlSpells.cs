using System;
using ModernUO.Serialization;
using Server.Collections;
using Server.Items;
using Server.Mobiles;

namespace Server.Spells.Druid;

public sealed class PackOfBeastsSpell : DruidSpell
{
    private static readonly SpellInfo _info = new(
        "Pack of Beasts",
        "En Sec Ohm Ess Ohm",
        266,
        9040,
        false,
        Reagent.Bloodmoss,
        Reagent.BlackPearl,
        typeof(PetrifiedWood)
    );

    private static readonly Type[] BeastTypes =
    [
        typeof(TimberWolf),
        typeof(DireWolf),
        typeof(GrizzlyBear),
        typeof(Panther)
    ];

    public PackOfBeastsSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 40.0;
    public override int RequiredMana => 25;

    public override bool CheckCast()
    {
        if (!base.CheckCast())
        {
            return false;
        }

        if (Caster.Followers + 1 > Caster.FollowersMax)
        {
            Caster.SendLocalizedMessage(1049645); // You have too many followers to summon that creature.
            return false;
        }

        return true;
    }

    public override void OnCast()
    {
        if (CheckSequence())
        {
            var power = GetCombinedDruidPower();
            var desiredCount = power >= 100.0 ? 3 : power >= 70.0 ? 2 : 1;
            var duration = TimeSpan.FromSeconds(Math.Clamp(60.0 + power * 2.0, 60.0, 300.0));

            for (var i = 0; i < desiredCount; ++i)
            {
                if (Caster.Followers + 1 > Caster.FollowersMax)
                {
                    break;
                }

                var creature = BeastTypes.RandomElement().CreateInstance<BaseCreature>();
                if (creature != null)
                {
                    creature.ControlSlots = 1;
                    SpellHelper.Summon(creature, Caster, 0x215, duration, false, false);
                }
            }
        }

        FinishSequence();
    }
}

public sealed class SummonFamiliarSpell : DruidSpell
{
    private static readonly SpellInfo _info = new(
        "Summon Familiar",
        "Lore Sec",
        203,
        9031,
        false,
        Reagent.MandrakeRoot,
        typeof(SpringWater),
        typeof(PetrifiedWood)
    );

    public SummonFamiliarSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 60.0;
    public override int RequiredMana => 30;

    public override bool CheckCast()
    {
        if (!base.CheckCast())
        {
            return false;
        }

        if (Caster.Followers + 1 > Caster.FollowersMax)
        {
            Caster.SendLocalizedMessage(1049645);
            return false;
        }

        return true;
    }

    public override void OnCast()
    {
        if (CheckSequence())
        {
            var power = GetCombinedDruidPower();
            BaseCreature familiar = power >= 95.0
                ? new Treefellow()
                : power >= 75.0
                    ? new Wisp()
                    : new DireWolf();

            familiar.ControlSlots = 1;
            var duration = TimeSpan.FromSeconds(Math.Clamp(120.0 + power * 3.0, 120.0, 480.0));
            SpellHelper.Summon(familiar, Caster, 0x217, duration, false, false);
        }

        FinishSequence();
    }
}

public sealed class LureStoneSpell : DruidSpell, ITargetingSpell<IPoint3D>
{
    private static readonly SpellInfo _info = new(
        "Lure Stone",
        "En Aura Por",
        269,
        9020,
        false,
        Reagent.BlackPearl,
        typeof(SpringWater)
    );

    public LureStoneSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 30.0;
    public override int RequiredMana => 18;

    public override void OnCast()
    {
        Caster.Target = new SpellTarget<IPoint3D>(this, allowGround: true);
    }

    public void Target(IPoint3D p)
    {
        if (!Caster.CanSee(p))
        {
            Caster.SendLocalizedMessage(500237);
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
                var duration = TimeSpan.FromSeconds(Math.Clamp(15.0 + GetCombinedDruidPower() * 0.12, 15.0, 30.0));
                var stone = new DruidLureStone(Caster, loc, map, duration);
                Effects.PlaySound(loc, map, 0x243);
                Effects.SendLocationParticles(stone, 0x373A, 9, 15, 0x48C, 0, 5027, 0);
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class DruidLureStone : Item
{
    private Mobile _caster;
    private TimerExecutionToken _pulseTimer;
    private TimerExecutionToken _expireTimer;

    public DruidLureStone(Mobile caster, Point3D loc, Map map, TimeSpan duration) : base(0x1355)
    {
        _caster = caster;
        Movable = false;
        Hue = 0x48C;
        MoveToWorld(loc, map);

        Timer.StartTimer(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(2.0), OnPulse, out _pulseTimer);
        Timer.StartTimer(duration, Delete, out _expireTimer);
    }

    public override bool SkipSerialization => true;
    public override string DefaultName => "a lure stone";

    private void OnPulse()
    {
        if (Deleted || Map == null || Map == Map.Internal)
        {
            return;
        }

        using var lured = PooledRefList<BaseCreature>.Create();
        foreach (var bc in Map.GetMobilesInRange<BaseCreature>(Location, 8))
        {
            if (bc.Alive && !bc.Controlled && !bc.Summoned && bc is not BaseVendor && bc.Karma < 0)
            {
                lured.Add(bc);
            }
        }

        for (var i = 0; i < lured.Count; ++i)
        {
            var bc = lured[i];
            if (bc.Combatant == _caster)
            {
                bc.Combatant = null;
            }

            bc.TargetLocation = new Point2D(X, Y);
        }
    }

    public override void OnAfterDelete()
    {
        _pulseTimer.Cancel();
        _expireTimer.Cancel();
        _caster = null;
        base.OnAfterDelete();
    }
}
