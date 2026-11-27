using System;
using ModernUO.Serialization;
using Server.Mobiles;

namespace Server.Engines.DataDriven;

[SerializationGenerator(0)]
public partial class DataDrivenCreature : BaseCreature
{
    private const int FallbackBodyId = 0x190;
    private const string FallbackName = "an ancient creature";
    private const double DefaultActiveSpeed = 0.25;
    private const double DefaultPassiveSpeed = 0.5;

    [SerializableField(0, fieldChanged: nameof(OnDefinitionIdChanged))]
    [InternString]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _definitionId;

    [EncodedInt]
    [SerializableField(1)]
    [SaveFlag(nameof(ShouldSerializeScalingTier))]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _scalingTier;

    [SerializableField(2)]
    [SaveFlag(nameof(ShouldSerializeHpScale), nameof(DefaultScale))]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private double _hpScale = 1.0;

    [SerializableField(3)]
    [SaveFlag(nameof(ShouldSerializeDamageScale), nameof(DefaultScale))]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private double _damageScale = 1.0;

    private ArchetypeDef _cachedDef;
    private long _cachedGeneration = -1;

    [Constructible]
    public DataDrivenCreature() : this("britannia_ash_raider")
    {
    }

    [Constructible]
    public DataDrivenCreature(string definitionId)
        : base(ResolveAI(definitionId), ResolveFightMode(definitionId))
    {
        _definitionId = string.IsNullOrEmpty(definitionId) ? null : string.Intern(definitionId);
        _cachedGeneration = -1;
        ApplyArchetypeOnCreate();
        GenerateLoot(true);
    }

    private void OnDefinitionIdChanged(string oldValue, string newValue)
    {
        _cachedGeneration = -1;
    }

    public override string DefaultName => ResolveDefinition()?.Name ?? FallbackName;

    public string LootTableId => ResolveDefinition()?.BaseStats?.LootTableId;

    private bool ShouldSerializeScalingTier() => _scalingTier != 0;

    private bool ShouldSerializeHpScale() => Math.Abs(_hpScale - 1.0) > 0.0001;

    private bool ShouldSerializeDamageScale() => Math.Abs(_damageScale - 1.0) > 0.0001;

    private double DefaultScale() => 1.0;

    public override void GetSpeeds(out double activeSpeed, out double passiveSpeed)
    {
        var stats = ResolveDefinition()?.BaseStats;
        activeSpeed = stats?.ActiveSpeed > 0 ? stats.ActiveSpeed : DefaultActiveSpeed;
        passiveSpeed = stats?.PassiveSpeed > 0 ? stats.PassiveSpeed : DefaultPassiveSpeed;
    }

    public override void GetMoveSpeeds(out double activeMoveSpeed, out double passiveMoveSpeed)
    {
        activeMoveSpeed = 0;
        passiveMoveSpeed = 0;
    }

    public virtual void ApplyScaling(double hpMultiplier, double damageMultiplier, int lootTier)
    {
        var clampedHp = Math.Max(0.1, hpMultiplier);
        var clampedDamage = Math.Max(0.1, damageMultiplier);
        var clampedTier = Math.Max(0, lootTier);

        var prevHpScale = _hpScale > 0 ? _hpScale : 1.0;
        var prevDamageScale = _damageScale > 0 ? _damageScale : 1.0;

        var baseHitsMax = Math.Max(1, (int)Math.Round(HitsMax / prevHpScale));
        var scaledHitsMax = Math.Max(1, (int)Math.Round(baseHitsMax * clampedHp));
        var hpRatio = HitsMax > 0 ? Math.Clamp((double)Hits / HitsMax, 0.0, 1.0) : 1.0;

        SetHits(scaledHitsMax);
        Hits = Math.Max(1, (int)Math.Round(scaledHitsMax * hpRatio));

        var baseDamageMin = Math.Max(1, (int)Math.Round(DamageMin / prevDamageScale));
        var baseDamageMax = Math.Max(baseDamageMin, (int)Math.Round(DamageMax / prevDamageScale));
        var scaledDamageMin = Math.Max(1, (int)Math.Round(baseDamageMin * clampedDamage));
        var scaledDamageMax = Math.Max(scaledDamageMin, (int)Math.Round(baseDamageMax * clampedDamage));
        SetDamage(scaledDamageMin, scaledDamageMax);

        HpScale = clampedHp;
        DamageScale = clampedDamage;
        ScalingTier = clampedTier;
    }

    public override void GenerateLoot()
    {
        // Data-driven loot tables are rolled additively in BaseCreature.GenerateLoot(bool spawning)
        // once _definitionId is initialized.
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        _cachedGeneration = -1;
        var def = ResolveDefinition();

        if (def == null)
        {
            BritanniaDataCatalog.LogUnknownDefinitionOnce(nameof(DataDrivenCreature), _definitionId);

            if (Body.BodyID <= 0)
            {
                Body = FallbackBodyId;
            }
        }
    }

    private void ApplyArchetypeOnCreate()
    {
        var def = ResolveDefinition();
        if (def == null)
        {
            BritanniaDataCatalog.LogUnknownDefinitionOnce(nameof(DataDrivenCreature), _definitionId);
            Body = FallbackBodyId;
            SetStr(50);
            SetDex(50);
            SetInt(25);
            SetHits(80);
            SetDamage(5, 10);
            return;
        }

        Name = def.Name;
        Body = def.BodyId > 0 ? def.BodyId : FallbackBodyId;
        Hue = def.Hue;

        var stats = def.BaseStats ?? new ArchetypeBaseStats();

        var strMin = stats.StrMin > 0 ? stats.StrMin : 60;
        var strMax = Math.Max(strMin, stats.StrMax);
        SetStr(strMin, strMax);

        var dexMin = stats.DexMin > 0 ? stats.DexMin : 50;
        var dexMax = Math.Max(dexMin, stats.DexMax);
        SetDex(dexMin, dexMax);

        var intMin = stats.IntMin > 0 ? stats.IntMin : 30;
        var intMax = Math.Max(intMin, stats.IntMax);
        SetInt(intMin, intMax);

        var hitsMin = stats.HitsMin > 0 ? stats.HitsMin : 100;
        var hitsMax = Math.Max(hitsMin, stats.HitsMax);
        SetHits(hitsMin, hitsMax);

        var dmgMin = stats.DamageMin > 0 ? stats.DamageMin : 6;
        var dmgMax = Math.Max(dmgMin, stats.DamageMax);
        SetDamage(dmgMin, dmgMax);

        SetResistance(ResistanceType.Physical, Math.Max(0, stats.PhysicalResist));
        SetResistance(ResistanceType.Fire, Math.Max(0, stats.FireResist));
        SetResistance(ResistanceType.Cold, Math.Max(0, stats.ColdResist));
        SetResistance(ResistanceType.Poison, Math.Max(0, stats.PoisonResist));
        SetResistance(ResistanceType.Energy, Math.Max(0, stats.EnergyResist));

        VirtualArmor = Math.Max(0, stats.VirtualArmor);
        Fame = stats.Fame;
        Karma = stats.Karma;

        if (stats.ActiveSpeed > 0)
        {
            ActiveSpeed = stats.ActiveSpeed;
        }

        if (stats.PassiveSpeed > 0)
        {
            PassiveSpeed = stats.PassiveSpeed;
            CurrentSpeed = stats.PassiveSpeed;
        }

        if (stats.Skills != null)
        {
            foreach (var (skillName, value) in stats.Skills)
            {
                if (Enum.TryParse<SkillName>(skillName, true, out var parsedSkill) && value >= 0)
                {
                    SetSkill(parsedSkill, value);
                }
            }
        }

        RollAffixPools(def);
    }

    private void RollAffixPools(ArchetypeDef def)
    {
        if (def.AffixPools == null || def.AffixPools.Count == 0)
        {
            return;
        }

        for (var i = 0; i < def.AffixPools.Count; i++)
        {
            var pool = def.AffixPools[i];
            if (pool == null || pool.Rolls <= 0 || pool.Entries == null || pool.Entries.Count == 0)
            {
                continue;
            }

            for (var r = 0; r < pool.Rolls; r++)
            {
                var entry = BritanniaDataCatalog.RollWeightedAffix(pool.Entries);
                if (entry == null)
                {
                    continue;
                }

                var value = Utility.RandomMinMax(entry.MinValue, entry.MaxValue);
                ApplyAffix(entry.Stat, value);
            }
        }
    }

    private void ApplyAffix(string stat, int value)
    {
        switch (stat)
        {
            case "BonusHits":
                var newMax = Math.Max(1, HitsMax + value);
                SetHits(newMax);
                Hits = newMax;
                break;
            case "BonusDamage":
                SetDamage(Math.Max(1, DamageMin + value), Math.Max(1, DamageMax + value));
                break;
            case "PhysicalResist":
                SetResistance(ResistanceType.Physical, Math.Clamp(PhysicalResistanceSeed + value, 0, 100));
                break;
            case "FireResist":
                SetResistance(ResistanceType.Fire, Math.Clamp(FireResistSeed + value, 0, 100));
                break;
            case "ColdResist":
                SetResistance(ResistanceType.Cold, Math.Clamp(ColdResistSeed + value, 0, 100));
                break;
            case "PoisonResist":
                SetResistance(ResistanceType.Poison, Math.Clamp(PoisonResistSeed + value, 0, 100));
                break;
            case "EnergyResist":
                SetResistance(ResistanceType.Energy, Math.Clamp(EnergyResistSeed + value, 0, 100));
                break;
            case "VirtualArmor":
                VirtualArmor = Math.Max(0, VirtualArmor + value);
                break;
        }
    }

    private ArchetypeDef ResolveDefinition()
    {
        var generation = BritanniaDataCatalog.CatalogGeneration;
        if (_cachedGeneration == generation)
        {
            return _cachedDef;
        }

        _cachedGeneration = generation;
        _cachedDef = BritanniaDataCatalog.TryGetArchetype(_definitionId, ArchetypeKind.Creature, out var def) ? def : null;
        return _cachedDef;
    }

    private static AIType ResolveAI(string definitionId) =>
        BritanniaDataCatalog.TryGetArchetype(definitionId, ArchetypeKind.Creature, out var def) &&
        Enum.TryParse<AIType>(def.BaseStats?.AI, true, out var ai)
            ? ai
            : AIType.AI_Melee;

    private static FightMode ResolveFightMode(string definitionId) =>
        BritanniaDataCatalog.TryGetArchetype(definitionId, ArchetypeKind.Creature, out var def) &&
        Enum.TryParse<FightMode>(def.BaseStats?.FightMode, true, out var mode)
            ? mode
            : FightMode.Closest;
}
