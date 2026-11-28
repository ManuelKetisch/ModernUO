using System;
using ModernUO.Serialization;
using Server.Collections;
using Server.Items;
using Server.Misc;
using Server.Mobiles;
using Server.Targeting;

namespace Server.Spells.Druid;

public sealed class SpringOfLifeSpell : DruidSpell, ITargetingSpell<IPoint3D>
{
    private static readonly SpellInfo _info = new(
        "Spring of Life",
        "En Crur Aeta Vita",
        204,
        9061,
        typeof(SpringWater),
        Reagent.Ginseng
    );

    public SpringOfLifeSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 40.0;
    public override int RequiredMana => 22;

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

        if (CheckSequence())
        {
            SpellHelper.Turn(Caster, p);
            SpellHelper.GetSurfaceTop(ref p);

            var loc = new Point3D(p);
            var map = Caster.Map;
            if (map == null || map == Map.Internal)
            {
                return;
            }

            var power = GetCombinedDruidPower();
            var healAmount = Math.Clamp((int)Math.Round(18.0 + power * 0.35), 18, 65);

            Effects.PlaySound(loc, map, 0x011);
            Effects.SendLocationParticles(
                EffectItem.Create(loc, map, EffectItem.DefaultDuration),
                0x376A, 9, 24, 0x47F, 0, 5029, 0
            );

            using var targets = PooledRefList<Mobile>.Create();
            foreach (var m in map.GetMobilesInRange(loc, 3))
            {
                if (!m.Alive || !Caster.CanBeBeneficial(m, false))
                {
                    continue;
                }

                if (m == Caster || m.Player || m is BaseCreature { Controlled: true } bc && bc.ControlMaster == Caster)
                {
                    targets.Add(m);
                }
            }

            for (var i = 0; i < targets.Count; ++i)
            {
                var target = targets[i];
                Caster.DoBeneficial(target);
                SpellHelper.Heal(healAmount, target, Caster);
                target.FixedParticles(0x376A, 9, 20, 5030, 0x47F, 0, EffectLayer.Waist);
            }
        }
    }
}

public sealed class GraspingRootsSpell : DruidSpell, ITargetingSpell<Mobile>
{
    private static readonly SpellInfo _info = new(
        "Grasping Roots",
        "En Ohm Sap",
        218,
        9012,
        Reagent.Bloodmoss,
        typeof(SpringWater),
        Reagent.SpidersSilk
    );

    public GraspingRootsSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 45.0;
    public override int RequiredMana => 20;

    public override void OnCast()
    {
        Caster.Target = new SpellTarget<Mobile>(this, TargetFlags.Harmful);
    }

    public void Target(Mobile m)
    {
        if (!Caster.CanSee(m))
        {
            Caster.SendLocalizedMessage(500237);
            return;
        }

        if (CheckHSequence(m))
        {
            SpellHelper.Turn(Caster, m);

            var power = GetCombinedDruidPower();
            var seconds = Math.Clamp(3.0 + power * 0.04, 3.0, 8.0);
            var damage = Math.Clamp((int)Math.Round(12.0 + power * 0.25), 12, 48);

            m.Paralyze(TimeSpan.FromSeconds(seconds));
            m.PlaySound(0x2A1);
            m.FixedParticles(0x374A, 10, 15, 5021, 0x48C, 0, EffectLayer.Waist);
            SpellHelper.Damage(this, m, damage, 50, 0, 0, 50, 0);
        }
    }
}

public sealed class SwarmOfInsectsSpell : DruidSpell, ITargetingSpell<Mobile>
{
    private static readonly SpellInfo _info = new(
        "Swarm of Insects",
        "Ess Ohm En Sec Tia",
        263,
        9032,
        Reagent.Garlic,
        Reagent.Nightshade,
        typeof(DestroyingAngel)
    );

    public SwarmOfInsectsSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 55.0;
    public override int RequiredMana => 24;

    public override void OnCast()
    {
        Caster.Target = new SpellTarget<Mobile>(this, TargetFlags.Harmful);
    }

    public void Target(Mobile m)
    {
        if (!Caster.CanSee(m))
        {
            Caster.SendLocalizedMessage(500237);
            return;
        }

        if (CheckHSequence(m))
        {
            SpellHelper.Turn(Caster, m);

            var power = GetCombinedDruidPower();
            var perTick = Math.Clamp((int)Math.Round(8.0 + power * 0.16), 8, 30);
            var ticks = Math.Clamp((int)Math.Round(4.0 + power / 40.0), 4, 7);

            m.PlaySound(0x00E);
            m.FixedParticles(0x091B, 10, 20, 5042, 0x290, 0, EffectLayer.Waist);
            new InsectSwarmTimer(Caster, m, perTick, ticks).Start();
        }
    }

    private sealed class InsectSwarmTimer : Timer
    {
        private readonly Mobile _caster;
        private readonly Mobile _target;
        private readonly int _damage;
        private int _remaining;

        public InsectSwarmTimer(Mobile caster, Mobile target, int damage, int ticks)
            : base(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(1.5))
        {
            _caster = caster;
            _target = target;
            _damage = damage;
            _remaining = ticks;
        }

        protected override void OnTick()
        {
            if (_remaining <= 0 || _target == null || _target.Deleted || !_target.Alive ||
                _caster == null || _caster.Deleted || _caster.Map != _target.Map)
            {
                Stop();
                return;
            }

            _remaining--;
            _target.FixedParticles(0x091B, 10, 15, 5042, 0x290, 0, EffectLayer.Waist);
            AOS.Damage(_target, _caster, _damage, 20, 0, 0, 80, 0);

            if (_remaining <= 0)
            {
                Stop();
            }
        }
    }
}

public sealed class VolcanicEruptionSpell : DruidSpell, ITargetingSpell<IPoint3D>
{
    private static readonly SpellInfo _info = new(
        "Volcanic Eruption",
        "Vauk Sepa An Flam",
        245,
        9042,
        false,
        Reagent.SulfurousAsh,
        typeof(DestroyingAngel)
    );

    public VolcanicEruptionSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 80.0;
    public override int RequiredMana => 45;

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
            if (map == null || map == Map.Internal)
            {
                return;
            }

            var power = GetCombinedDruidPower();
            var baseDamage = Math.Clamp(32.0 + power * 0.45, 32.0, 95.0);
            var sdiBonus = AosAttributes.GetValue(Caster, AosAttribute.SpellDamage);
            var totalDamage = (int)Math.Round(baseDamage * (100 + Math.Min(sdiBonus, 100)) / 100.0);

            Effects.PlaySound(loc, map, 0x208);
            Effects.SendLocationParticles(
                EffectItem.Create(loc, map, EffectItem.DefaultDuration),
                0x3709, 10, 30, 5052
            );

            using var targets = PooledRefList<Mobile>.Create();
            foreach (var m in map.GetMobilesInRange(loc, 4))
            {
                if (m != Caster && SpellHelper.ValidIndirectTarget(Caster, m) && Caster.CanBeHarmful(m, false))
                {
                    targets.Add(m);
                }
            }

            for (var i = 0; i < targets.Count; ++i)
            {
                var target = targets[i];
                Caster.DoHarmful(target);
                target.FixedParticles(0x3709, 10, 30, 5052, EffectLayer.LeftFoot);
                SpellHelper.Damage(this, target, totalDamage, 20, 80, 0, 0, 0);
            }
        }
    }
}

public sealed class StoneCircleSpell : DruidSpell, ITargetingSpell<IPoint3D>
{
    private static readonly SpellInfo _info = new(
        "Stone Circle",
        "En Ess Ohm",
        266,
        9040,
        false,
        Reagent.BlackPearl,
        Reagent.Ginseng,
        typeof(SpringWater)
    );

    private static readonly (int Dx, int Dy)[] RingOffsets =
    [
        (-2, -1), (-2, 0), (-2, 1),
        (2, -1), (2, 0), (2, 1),
        (-1, -2), (0, -2), (1, -2),
        (-1, 2), (0, 2), (1, 2)
    ];

    public StoneCircleSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 65.0;
    public override int RequiredMana => 35;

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

            var center = new Point3D(p);
            var map = Caster.Map;
            if (map == null || map == Map.Internal)
            {
                return;
            }

            var duration = TimeSpan.FromSeconds(Math.Clamp(10.0 + GetCombinedDruidPower() * 0.08, 10.0, 20.0));
            Effects.PlaySound(center, map, 0x222);

            for (var i = 0; i < RingOffsets.Length; ++i)
            {
                var (dx, dy) = RingOffsets[i];
                var stoneLoc = new Point3D(center.X + dx, center.Y + dy, center.Z);
                if (!SpellHelper.AdjustField(ref stoneLoc, map, 22, true))
                {
                    continue;
                }

                var stone = new DruidStoneWall(stoneLoc, map, duration);
                Effects.SendLocationParticles(stone, 0x376A, 9, 10, 5025);
            }
        }
    }
}

[DispellableField]
[SerializationGenerator(0)]
public sealed partial class DruidStoneWall : Item
{
    private TimerExecutionToken _timer;

    public DruidStoneWall(Point3D loc, Map map, TimeSpan duration) : base(0x008E)
    {
        Movable = false;
        MoveToWorld(loc, map);
        Timer.StartTimer(duration, Delete, out _timer);
    }

    public override bool SkipSerialization => true;
    public override bool BlocksFit => true;
    public override string DefaultName => "a standing stone";

    public override void OnAfterDelete()
    {
        _timer.Cancel();
        base.OnAfterDelete();
    }
}

public sealed class EnchantedGroveSpell : DruidSpell, ITargetingSpell<IPoint3D>
{
    private static readonly SpellInfo _info = new(
        "Enchanted Grove",
        "En Ante Ohm Zek",
        266,
        9040,
        Reagent.MandrakeRoot,
        typeof(PetrifiedWood),
        typeof(SpringWater)
    );

    private static readonly (int Dx, int Dy)[] TreeOffsets =
    [
        (-2, -2), (0, -2), (2, -2),
        (-2, 0), (2, 0),
        (-2, 2), (0, 2), (2, 2)
    ];

    public EnchantedGroveSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 75.0;
    public override int RequiredMana => 40;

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

            var center = new Point3D(p);
            var map = Caster.Map;
            if (map == null || map == Map.Internal)
            {
                return;
            }

            var power = GetCombinedDruidPower();
            var duration = TimeSpan.FromSeconds(Math.Clamp(12.0 + power * 0.1, 12.0, 24.0));
            var pulseHeal = Math.Clamp((int)Math.Round(6.0 + power * 0.08), 6, 16);
            var pulseMana = Math.Clamp((int)Math.Round(4.0 + power * 0.06), 4, 12);

            Effects.PlaySound(center, map, 0x002);
            _ = new EnchantedGroveCenter(Caster, center, map, duration, pulseHeal, pulseMana);

            for (var i = 0; i < TreeOffsets.Length; ++i)
            {
                var (dx, dy) = TreeOffsets[i];
                var treeLoc = new Point3D(center.X + dx, center.Y + dy, center.Z);
                if (!SpellHelper.AdjustField(ref treeLoc, map, 16, false))
                {
                    continue;
                }

                _ = new ForestTreeItem(treeLoc, map, duration);
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class EnchantedGroveCenter : Item
{
    private Mobile _caster;
    private readonly int _pulseHeal;
    private readonly int _pulseMana;
    private TimerExecutionToken _pulseTimer;
    private TimerExecutionToken _expireTimer;

    public EnchantedGroveCenter(Mobile caster, Point3D loc, Map map, TimeSpan duration, int pulseHeal, int pulseMana)
        : base(0x0D07)
    {
        _caster = caster;
        _pulseHeal = pulseHeal;
        _pulseMana = pulseMana;
        Movable = false;
        Hue = 0x48C;
        MoveToWorld(loc, map);

        Timer.StartTimer(TimeSpan.FromSeconds(2.0), TimeSpan.FromSeconds(2.0), OnPulse, out _pulseTimer);
        Timer.StartTimer(duration, Delete, out _expireTimer);
    }

    public override bool SkipSerialization => true;
    public override string DefaultName => "an enchanted grove";

    private void OnPulse()
    {
        if (Deleted || Map == null || Map == Map.Internal)
        {
            return;
        }

        // UOEX authentic: heals and restores mana to caster & friendly players, NOT pets.
        using var beneficiaries = PooledRefList<PlayerMobile>.Create();
        foreach (var pm in Map.GetMobilesInRange<PlayerMobile>(Location, 3))
        {
            if (pm.Alive && (_caster == null || _caster == pm || _caster.CanBeBeneficial(pm, false)))
            {
                beneficiaries.Add(pm);
            }
        }

        for (var i = 0; i < beneficiaries.Count; ++i)
        {
            var pm = beneficiaries[i];
            pm.Heal(_pulseHeal);
            pm.Mana = Math.Min(pm.ManaMax, pm.Mana + _pulseMana);
            pm.FixedParticles(0x376A, 6, 12, 5029, 0x48C, 0, EffectLayer.Waist);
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

public sealed class ShieldOfEarthSpell : DruidSpell, ITargetingSpell<IPoint3D>
{
    private static readonly SpellInfo _info = new(
        "Shield of Earth",
        "Kes En",
        227,
        9011,
        false,
        Reagent.Ginseng,
        typeof(SpringWater)
    );

    public ShieldOfEarthSpell(Mobile caster, Item scroll = null) : base(caster, scroll, _info)
    {
    }

    public override double RequiredSkill => 35.0;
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
            if (map == null || map == Map.Internal)
            {
                return;
            }

            var eastToWest = SpellHelper.GetEastToWest(Caster.Location, loc);
            var duration = TimeSpan.FromSeconds(Math.Clamp(12.0 + GetCombinedDruidPower() * 0.1, 12.0, 24.0));
            Effects.PlaySound(loc, map, 0x1F6);

            for (var i = -1; i <= 1; ++i)
            {
                var wallLoc = new Point3D(eastToWest ? loc.X + i : loc.X, eastToWest ? loc.Y : loc.Y + i, loc.Z);
                if (!SpellHelper.AdjustField(ref wallLoc, map, 22, true))
                {
                    continue;
                }

                var hedge = new DruidHedgeWall(wallLoc, map, duration);
                Effects.SendLocationParticles(hedge, 0x376A, 9, 10, 5025);
            }
        }
    }
}

[DispellableField]
[SerializationGenerator(0)]
public sealed partial class DruidHedgeWall : Item
{
    private TimerExecutionToken _timer;

    public DruidHedgeWall(Point3D loc, Map map, TimeSpan duration) : base(0x0C8F)
    {
        Movable = false;
        MoveToWorld(loc, map);
        Timer.StartTimer(duration, Delete, out _timer);
    }

    public override bool SkipSerialization => true;
    public override bool BlocksFit => true;
    public override string DefaultName => "a hedge wall";

    public override void OnAfterDelete()
    {
        _timer.Cancel();
        base.OnAfterDelete();
    }
}
