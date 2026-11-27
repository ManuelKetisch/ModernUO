using System;
using System.Collections.Generic;
using Server.Collections;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.Telegraphs;

/// <summary>
/// Declarative specification for a cooldown-paced ground telegraph ability executed by a
/// <see cref="BossEncounterController"/> during a boss phase.
/// </summary>
public sealed class BossTelegraphAbility
{
    public BossTelegraphAbility(
        string id,
        TelegraphShape shape,
        TelegraphDangerType dangerType,
        ushort primaryRadiusFx16,
        ushort secondaryParamFx16,
        ushort arcDeg,
        uint windupMs,
        uint cooldownMs,
        TelegraphDetonateCallback onDetonate,
        int minRange = 0,
        int maxRange = 18,
        bool targetCombatantLocation = false,
        bool includeOwnerInDetonation = false
    )
    {
        Id = id ?? string.Empty;
        Shape = shape;
        DangerType = dangerType;
        PrimaryRadiusFx16 = primaryRadiusFx16;
        SecondaryParamFx16 = shape is TelegraphShape.Ring or TelegraphShape.Line ? secondaryParamFx16 : (ushort)0;
        ArcDeg = shape == TelegraphShape.Cone ? TelegraphPackets.ClampArcDeg(arcDeg) : (ushort)0;
        WindupMs = windupMs;
        CooldownMs = cooldownMs;
        OnDetonate = onDetonate;
        MinRange = Math.Max(0, minRange);
        MaxRange = Math.Max(MinRange, maxRange);
        TargetCombatantLocation = targetCombatantLocation;
        IncludeOwnerInDetonation = includeOwnerInDetonation;
    }

    public string Id { get; }

    public TelegraphShape Shape { get; }

    public TelegraphDangerType DangerType { get; }

    public ushort PrimaryRadiusFx16 { get; }

    public ushort SecondaryParamFx16 { get; }

    public ushort ArcDeg { get; }

    public uint WindupMs { get; }

    public uint CooldownMs { get; }

    public int MinRange { get; }

    public int MaxRange { get; }

    public bool TargetCombatantLocation { get; }

    public bool IncludeOwnerInDetonation { get; }

    public TelegraphDetonateCallback OnDetonate { get; }
}

/// <summary>
/// Immutable definition for one ordered HP-threshold boss phase.
/// </summary>
public sealed class BossPhaseDefinition
{
    public BossPhaseDefinition(
        int phaseIndex,
        double healthThresholdRatio,
        IReadOnlyList<BossTelegraphAbility> abilities = null,
        double outgoingDamageScalar = 1.0,
        double incomingDamageScalar = 1.0,
        Action<BossEncounterController, BossPhaseDefinition> onEnterPhase = null,
        string name = null
    )
    {
        if (phaseIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(phaseIndex), phaseIndex, "Phase index must be >= 1.");
        }

        PhaseIndex = phaseIndex;
        HealthThresholdRatio = Math.Clamp(healthThresholdRatio, 0.0, 1.0);
        Abilities = abilities ?? Array.Empty<BossTelegraphAbility>();
        OutgoingDamageScalar = Math.Max(0.0, outgoingDamageScalar);
        IncomingDamageScalar = Math.Max(0.0, incomingDamageScalar);
        OnEnterPhase = onEnterPhase;
        Name = name ?? string.Empty;
    }

    public int PhaseIndex { get; }

    public string Name { get; }

    /// <summary>
    /// Normalized HP fraction (<c>0.0..1.0</c>) at or below which this phase activates.
    /// </summary>
    public double HealthThresholdRatio { get; }

    public double OutgoingDamageScalar { get; }

    public double IncomingDamageScalar { get; }

    public IReadOnlyList<BossTelegraphAbility> Abilities { get; }

    public Action<BossEncounterController, BossPhaseDefinition> OnEnterPhase { get; }
}

/// <summary>
/// Reusable composition-friendly multi-phase boss encounter controller. A boss <see cref="BaseCreature"/>
/// holds an instance and forwards <c>OnThink</c>, <c>OnDamage</c>, <c>OnDeath</c>, and <c>OnDelete</c>
/// without modifying <c>BaseCreature.cs</c>.
/// </summary>
public sealed class BossEncounterController
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(BossEncounterController));

    private readonly BossPhaseDefinition[] _phases;
    private readonly List<TelegraphZone> _trackedZones = [];
    private long[][] _abilityReadyTicks;

    private BaseCreature _boss;
    private Action<BossEncounterController, int, int> _onPhaseChanged;
    private int _currentPhaseSlot = -1;

    public BossEncounterController(
        BaseCreature boss,
        IReadOnlyList<BossPhaseDefinition> phases,
        Action<BossEncounterController, int, int> onPhaseChanged = null
    )
    {
        ArgumentNullException.ThrowIfNull(boss);
        ArgumentNullException.ThrowIfNull(phases);

        if (phases.Count == 0)
        {
            throw new ArgumentException("At least one boss phase must be provided.", nameof(phases));
        }

        _boss = boss;
        _onPhaseChanged = onPhaseChanged;

        _phases = new BossPhaseDefinition[phases.Count];
        for (var i = 0; i < phases.Count; i++)
        {
            _phases[i] = phases[i] ?? throw new ArgumentException("Phase definitions cannot be null.", nameof(phases));
        }

        // Order descending by HealthThresholdRatio so phase activation progresses monotonically as HP drops.
        Array.Sort(
            _phases,
            static (a, b) =>
            {
                var cmp = b.HealthThresholdRatio.CompareTo(a.HealthThresholdRatio);
                return cmp != 0 ? cmp : a.PhaseIndex.CompareTo(b.PhaseIndex);
            }
        );

        var nowTick = TelegraphZone.TickProvider();
        _abilityReadyTicks = new long[_phases.Length][];
        for (var p = 0; p < _phases.Length; p++)
        {
            var abilityCount = _phases[p].Abilities.Count;
            var ticks = new long[abilityCount];
            for (var a = 0; a < abilityCount; a++)
            {
                // Seed every deadline from a real tick (CLAUDE.md #20: never rely on 0 default).
                ticks[a] = nowTick;
            }

            _abilityReadyTicks[p] = ticks;
        }
    }

    public BaseCreature Boss => _boss;

    public bool IsEnded { get; private set; }

    public int CurrentPhaseIndex => _currentPhaseSlot >= 0 ? _phases[_currentPhaseSlot].PhaseIndex : 0;

    public BossPhaseDefinition CurrentPhase => _currentPhaseSlot >= 0 ? _phases[_currentPhaseSlot] : null;

    public int ActiveTrackedZoneCount
    {
        get
        {
            PruneInactiveTrackedZones();
            return _trackedZones.Count;
        }
    }

    /// <summary>
    /// Evaluates current boss HP against ordered phase thresholds and executes any crossed phase transitions.
    /// </summary>
    public bool EvaluatePhaseTransitions()
    {
        if (IsEnded || _boss == null || _boss.Deleted || !_boss.Alive)
        {
            return false;
        }

        return EvaluatePhaseTransitions(_boss.Hits);
    }

    private bool EvaluatePhaseTransitions(int effectiveHits)
    {
        if (IsEnded || _boss == null || _boss.Deleted || !_boss.Alive)
        {
            return false;
        }

        var hitsMax = Math.Max(1, _boss.HitsMax);
        var ratio = Math.Clamp((double)Math.Max(0, effectiveHits) / hitsMax, 0.0, 1.0);
        var transitioned = false;

        while (_currentPhaseSlot + 1 < _phases.Length)
        {
            if (IsEnded || _boss == null || _boss.Deleted || !_boss.Alive)
            {
                break;
            }

            var nextSlot = _currentPhaseSlot + 1;
            var nextPhase = _phases[nextSlot];
            if (ratio > nextPhase.HealthThresholdRatio)
            {
                break;
            }

            var previousPhaseIndex = CurrentPhaseIndex;
            _currentPhaseSlot = nextSlot;
            transitioned = true;

            // Seed newly entered phase ability timers from current tick so cooldown math stays wraparound-safe.
            var nowTick = TelegraphZone.TickProvider();
            var ticks = _abilityReadyTicks[nextSlot];
            for (var i = 0; i < ticks.Length; i++)
            {
                ticks[i] = nowTick;
            }

            nextPhase.OnEnterPhase?.Invoke(this, nextPhase);
            if (IsEnded || _boss == null || _boss.Deleted || !_boss.Alive)
            {
                break;
            }

            _onPhaseChanged?.Invoke(this, previousPhaseIndex, nextPhase.PhaseIndex);
            if (IsEnded || _boss == null || _boss.Deleted || !_boss.Alive)
            {
                break;
            }
        }

        return transitioned;
    }

    /// <summary>
    /// Scales raw incoming damage by the active phase's <see cref="BossPhaseDefinition.IncomingDamageScalar"/>.
    /// </summary>
    public int ScaleIncomingDamage(int rawDamage)
    {
        if (rawDamage <= 0 || CurrentPhase == null)
        {
            return rawDamage;
        }

        return Math.Max(0, (int)Math.Round(rawDamage * CurrentPhase.IncomingDamageScalar, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Scales raw outgoing damage by the active phase's <see cref="BossPhaseDefinition.OutgoingDamageScalar"/>.
    /// </summary>
    public int ScaleOutgoingDamage(int rawDamage)
    {
        if (rawDamage <= 0 || CurrentPhase == null)
        {
            return rawDamage;
        }

        return Math.Max(0, (int)Math.Round(rawDamage * CurrentPhase.OutgoingDamageScalar, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Forward from the boss's <c>OnThink</c> override. Evaluates phase transitions and triggers ready
    /// phase telegraph abilities when the boss has a valid live combatant in range.
    /// </summary>
    public void OnThink()
    {
        if (IsEnded)
        {
            return;
        }

        if (_boss == null || _boss.Deleted || !_boss.Alive)
        {
            CleanupEncounter();
            return;
        }

        PruneInactiveTrackedZones();
        EvaluatePhaseTransitions();

        if (IsEnded || _boss == null || _boss.Deleted || !_boss.Alive)
        {
            CleanupEncounter();
            return;
        }

        if (_currentPhaseSlot < 0)
        {
            return;
        }

        var combatant = _boss.Combatant as Mobile;
        if (combatant == null || combatant.Deleted || !combatant.Alive || combatant.Map != _boss.Map)
        {
            return;
        }

        var phase = _phases[_currentPhaseSlot];
        var abilities = phase.Abilities;
        if (abilities.Count == 0)
        {
            return;
        }

        var nowTick = TelegraphZone.TickProvider();
        var readyTicks = _abilityReadyTicks[_currentPhaseSlot];
        var dist = (int)Math.Round(_boss.GetDistanceToSqrt(combatant), MidpointRounding.AwayFromZero);

        for (var i = 0; i < abilities.Count; i++)
        {
            // Wraparound-safe Core.TickCount comparison (CLAUDE.md #20).
            if (nowTick - readyTicks[i] < 0)
            {
                continue;
            }

            var ability = abilities[i];
            if (dist < ability.MinRange || dist > ability.MaxRange)
            {
                continue;
            }

            var origin = ability.TargetCombatantLocation ? combatant.Location : _boss.Location;
            var angleDeg = TelegraphZone.ComputeAngleDeg(_boss.Location, combatant.Location);

            var spawned = SpawnTelegraph(
                origin,
                ability.Shape,
                ability.DangerType,
                ability.PrimaryRadiusFx16,
                ability.SecondaryParamFx16,
                angleDeg,
                ability.ArcDeg,
                ability.WindupMs,
                ability.OnDetonate,
                ability.IncludeOwnerInDetonation
            );

            if (spawned != null)
            {
                readyTicks[i] = unchecked(nowTick + ability.CooldownMs);
                break;
            }
        }
    }

    /// <summary>
    /// Forward from the boss's <c>OnDamage</c> override. Updates phase thresholds immediately and cancels
    /// active telegraphs if the damage will kill the boss.
    /// </summary>
    public void OnDamage(int amount, Mobile from, bool willKill)
    {
        if (IsEnded || _boss == null || _boss.Deleted || !_boss.Alive)
        {
            return;
        }

        _ = from;

        if (willKill)
        {
            CancelAllTelegraphs();
            return;
        }

        // Mobile.Damage() invokes OnDamage before subtracting amount from Hits.
        EvaluatePhaseTransitions(Math.Max(0, _boss.Hits - Math.Max(0, amount)));
    }

    /// <summary>
    /// Forward from the boss's <c>OnDeath</c> override. Cancels all active telegraphs and releases entity references.
    /// </summary>
    public void OnDeath()
    {
        CleanupEncounter();
    }

    /// <summary>
    /// Forward from the boss's <c>OnDelete</c> override. Cancels all active telegraphs and releases entity references.
    /// </summary>
    public void OnDelete()
    {
        CleanupEncounter();
    }

    /// <summary>
    /// Spawns a <see cref="TelegraphZone"/> owned by the controlled boss and tracks it for deterministic cleanup.
    /// </summary>
    public TelegraphZone SpawnTelegraph(
        Point3D center,
        TelegraphShape shape,
        TelegraphDangerType dangerType,
        ushort primaryRadiusFx16,
        ushort secondaryParamFx16,
        int angleDeg,
        int arcDeg,
        uint windupMs,
        TelegraphDetonateCallback onDetonate,
        bool includeOwnerInDetonation = false
    )
    {
        if (IsEnded || _boss == null || _boss.Deleted || !_boss.Alive)
        {
            return null;
        }

        var zone = TelegraphZone.Spawn(
            _boss.Map,
            center,
            shape,
            dangerType,
            primaryRadiusFx16,
            secondaryParamFx16,
            angleDeg,
            arcDeg,
            windupMs,
            _boss,
            onDetonate,
            includeOwnerInDetonation
        );

        if (zone != null)
        {
            _trackedZones.Add(zone);
        }

        return zone;
    }

    /// <summary>
    /// Cancels all telegraphs spawned by this encounter or owned by the boss.
    /// </summary>
    public int CancelAllTelegraphs()
    {
        var cancelled = 0;

        if (_trackedZones.Count > 0)
        {
            using var snapshot = PooledRefList<TelegraphZone>.Create();
            for (var i = 0; i < _trackedZones.Count; i++)
            {
                snapshot.Add(_trackedZones[i]);
            }

            _trackedZones.Clear();

            for (var i = 0; i < snapshot.Count; i++)
            {
                if (snapshot[i].Cancel())
                {
                    cancelled++;
                }
            }
        }

        if (_boss != null)
        {
            cancelled += TelegraphZone.CancelZonesForOwner(_boss);
        }

        return cancelled;
    }

    private void CleanupEncounter()
    {
        if (IsEnded)
        {
            return;
        }

        IsEnded = true;
        var cancelled = CancelAllTelegraphs();
        if (cancelled > 0)
        {
            _logger.Debug("BossEncounterController cleaned up {Count} active telegraph(s) on encounter end.", cancelled);
        }

        _boss = null;
        _onPhaseChanged = null;
        _abilityReadyTicks = Array.Empty<long[]>();
    }

    private void PruneInactiveTrackedZones()
    {
        for (var i = _trackedZones.Count - 1; i >= 0; i--)
        {
            if (!_trackedZones[i].IsActive)
            {
                var last = _trackedZones.Count - 1;
                _trackedZones[i] = _trackedZones[last];
                _trackedZones.RemoveAt(last);
            }
        }
    }
}
