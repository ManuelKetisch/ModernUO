using System;
using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Engines.DataDriven;
using Server.Engines.Telegraphs;
using Server.Items;

namespace Server.Engines.Instances;

/// <summary>
/// Transient instanced dungeon creature inheriting <see cref="DataDrivenCreature"/> with
/// <see cref="SkipSerialization"/> forced to <c>true</c> so zero instance mobs ever leak into world saves.
/// </summary>
[SerializationGenerator(0)]
public partial class TransientInstanceCreature : DataDrivenCreature
{
    private const double EntrantHpStep = 0.65;
    private const double EntrantDamageStep = 0.25;
    private const double MaxGearScoreBonus = 0.50;

    private BossEncounterController _encounterController;

    [Constructible]
    public TransientInstanceCreature() : this("britannia_ash_raider")
    {
    }

    [Constructible]
    public TransientInstanceCreature(string definitionId) : base(definitionId)
    {
    }

    public override bool SkipSerialization => true;

    public int InstanceSlotIndex { get; internal set; } = -1;

    public long InstanceGeneration { get; internal set; }

    public ushort InstanceId { get; internal set; }

    public bool IsInstanceBoss { get; set; }

    public string BossCodexId { get; set; }

    public int ObjectiveBit { get; set; } = -1;

    public int EntrantCountSnapshot { get; private set; } = 1;

    public int GearScoreSnapshot { get; private set; }

    public byte DifficultyScalarPercent { get; private set; } = 100;

    public BossEncounterController EncounterController => _encounterController;

    /// <summary>
    /// Computes deterministic scaling from snapshotted entrant count and average gear score
    /// at instance entry, scaling HP, damage, elemental resists, and loot tier.
    /// </summary>
    public static void ComputeScalingProfile(
        int entrantCount,
        int averageGearScore,
        int baseTier,
        out double hpMultiplier,
        out double damageMultiplier,
        out byte scalingTier,
        out byte difficultyScalar
    )
    {
        var clampedEntrants = Math.Max(1, entrantCount);
        var clampedGear = Math.Max(0, averageGearScore);
        var clampedBaseTier = Math.Clamp(baseTier, 1, 10);

        var gearBonus = Math.Clamp(clampedGear / 1000.0, 0.0, MaxGearScoreBonus);
        hpMultiplier = (1.0 + (clampedEntrants - 1) * EntrantHpStep) * (1.0 + gearBonus);
        damageMultiplier = (1.0 + (clampedEntrants - 1) * EntrantDamageStep) * (1.0 + gearBonus * 0.5);

        var rawTier = clampedBaseTier + (clampedEntrants - 1) + (clampedGear >= 500 ? 1 : 0);
        scalingTier = (byte)Math.Clamp(rawTier, 1, 10);
        difficultyScalar = (byte)Math.Clamp((int)Math.Round(hpMultiplier * 100.0), 100, 255);
    }

    public void ApplyInstanceScaling(int entrantCount, int averageGearScore, int baseTier = 1)
    {
        ComputeScalingProfile(
            entrantCount,
            averageGearScore,
            baseTier,
            out var hpMultiplier,
            out var damageMultiplier,
            out var tier,
            out var scalar
        );

        EntrantCountSnapshot = Math.Max(1, entrantCount);
        GearScoreSnapshot = Math.Max(0, averageGearScore);
        DifficultyScalarPercent = scalar;

        ApplyScaling(hpMultiplier, damageMultiplier, tier);

        var resistBonus = Math.Max(0, (tier - 1) * 3);
        if (resistBonus > 0)
        {
            SetResistance(ResistanceType.Physical, Math.Clamp(PhysicalResistanceSeed + resistBonus, 0, 85));
            SetResistance(ResistanceType.Fire, Math.Clamp(FireResistSeed + resistBonus, 0, 85));
            SetResistance(ResistanceType.Cold, Math.Clamp(ColdResistSeed + resistBonus, 0, 85));
            SetResistance(ResistanceType.Poison, Math.Clamp(PoisonResistSeed + resistBonus, 0, 85));
            SetResistance(ResistanceType.Energy, Math.Clamp(EnergyResistSeed + resistBonus, 0, 85));
        }
    }

    public void AttachBossController(
        IReadOnlyList<BossPhaseDefinition> phases,
        Action<BossEncounterController, int, int> onPhaseChanged = null
    )
    {
        _encounterController?.OnDelete();
        _encounterController = null;

        if (phases == null || phases.Count == 0)
        {
            return;
        }

        _encounterController = new BossEncounterController(
            this,
            phases,
            (controller, oldPhase, newPhase) =>
            {
                InstanceManager.NotifyBossPhaseChanged(InstanceSlotIndex, InstanceGeneration, newPhase);
                onPhaseChanged?.Invoke(controller, oldPhase, newPhase);
            }
        );
    }

    public override void OnThink()
    {
        base.OnThink();
        _encounterController?.OnThink();
    }

    public override void OnDamage(int amount, Mobile from, bool willKill)
    {
        base.OnDamage(amount, from, willKill);
        _encounterController?.OnDamage(amount, from, willKill);
    }

    public override void OnDeath(Container c)
    {
        _encounterController?.OnDeath();
        InstanceManager.NotifyCreatureKilled(this, c);
        base.OnDeath(c);
    }

    public override void OnAfterDelete()
    {
        _encounterController?.OnDelete();
        _encounterController = null;
        base.OnAfterDelete();
    }
}
