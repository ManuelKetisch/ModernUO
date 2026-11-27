using System;
using ModernUO.Serialization;
using Server.Engines.Craft;
using Server.Items;

namespace Server.Engines.DataDriven;

[SerializationGenerator(0)]
public partial class DataDrivenWeapon : BaseWeapon, IDataDrivenItem
{
    private const int FallbackItemId = 0xF61;
    private const string FallbackName = "an ancient relic weapon";

    [SerializableField(0, fieldChanged: nameof(OnDefinitionIdChanged))]
    [InternString]
    [InvalidateProperties]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _definitionId;

    [SerializableField(1, setter: "private")]
    [InternString]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _craftedRecipeId;

    [EncodedInt]
    [SerializableField(2, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _craftedPrimaryResourceAmount;

    private ArchetypeDef _cachedDef;
    private long _cachedGeneration = -1;

    [Constructible]
    public DataDrivenWeapon() : this("britannia_iron_dirk")
    {
    }

    [Constructible]
    public DataDrivenWeapon(string definitionId) : base(ResolveItemId(definitionId))
    {
        _definitionId = string.IsNullOrEmpty(definitionId) ? null : string.Intern(definitionId);
        _cachedGeneration = -1;
        ApplyArchetypeOnCreate();
    }

    private void OnDefinitionIdChanged(string oldValue, string newValue)
    {
        _cachedGeneration = -1;
    }

    public override string DefaultName => ResolveDefinition()?.Name ?? FallbackName;

    public override double DefaultWeight
    {
        get
        {
            var weight = ResolveDefinition()?.Weight ?? 0;
            return weight > 0 ? weight : 5.0;
        }
    }

    public override int AosStrengthReq => ResolveDefinition()?.BaseStats?.StrReq is > 0 and var v ? v : 25;
    public override int OldStrengthReq => AosStrengthReq;
    public override int AosDexterityReq => ResolveDefinition()?.BaseStats?.DexReq ?? 0;
    public override int OldDexterityReq => AosDexterityReq;
    public override int AosIntelligenceReq => ResolveDefinition()?.BaseStats?.IntReq ?? 0;
    public override int OldIntelligenceReq => AosIntelligenceReq;

    public override int AosMinDamage => ResolveDefinition()?.BaseStats?.MinDamage is > 0 and var v ? v : 10;
    public override int AosMaxDamage => ResolveDefinition()?.BaseStats?.MaxDamage is > 0 and var v ? v : 14;
    public override int OldMinDamage => AosMinDamage;
    public override int OldMaxDamage => AosMaxDamage;

    public override int AosSpeed => ResolveDefinition()?.BaseStats?.Speed is > 0 and var v ? v : 30;
    public override int OldSpeed => AosSpeed;
    public override float MlSpeed => ResolveDefinition()?.BaseStats?.MlSpeed is > 0f and var v ? v : 3.25f;

    public override int DefHitSound => ResolveDefinition()?.BaseStats?.HitSound is > 0 and var v ? v : 0x237;
    public override int DefMissSound => ResolveDefinition()?.BaseStats?.MissSound is > 0 and var v ? v : 0x23A;
    public override int DefMaxRange => ResolveDefinition()?.BaseStats?.MaxRange is > 0 and var v ? v : 1;

    public override int InitMinHits => ResolveDefinition()?.BaseStats?.MinHits is > 0 and var v ? v : 31;
    public override int InitMaxHits => ResolveDefinition()?.BaseStats?.MaxHits is > 0 and var v ? v : 70;

    public override SkillName DefSkill =>
        Enum.TryParse<SkillName>(ResolveDefinition()?.BaseStats?.Skill, true, out var skill)
            ? skill
            : SkillName.Swords;

    public override WeaponType DefType =>
        Enum.TryParse<WeaponType>(ResolveDefinition()?.BaseStats?.WeaponType, true, out var weaponType)
            ? weaponType
            : WeaponType.Slashing;

    public override WeaponAnimation DefAnimation =>
        Enum.TryParse<WeaponAnimation>(ResolveDefinition()?.BaseStats?.WeaponAnimation, true, out var anim)
            ? anim
            : WeaponAnimation.Slash1H;

    public void SetCraftingProvenance(string recipeId, int primaryResourceAmount)
    {
        CraftedRecipeId = string.IsNullOrEmpty(recipeId) ? null : string.Intern(recipeId);
        CraftedPrimaryResourceAmount = Math.Max(0, primaryResourceAmount);
    }

    public override int OnCraft(
        int quality, bool makersMark, Mobile from, CraftSystem craftSystem, Type typeRes, BaseTool tool,
        CraftItem craftItem, int resHue
    )
    {
        var result = base.OnCraft(quality, makersMark, from, craftSystem, typeRes, tool, craftItem, resHue);

        var def = ResolveDefinition();
        if (def != null && def.Hue > 0 && CraftResources.IsStandard(Resource) && Hue == 0)
        {
            Hue = def.Hue;
        }

        return result;
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        _cachedGeneration = -1;
        var def = ResolveDefinition();

        if (def == null)
        {
            BritanniaDataCatalog.LogUnknownDefinitionOnce(nameof(DataDrivenWeapon), _definitionId);

            if (ItemID <= 0)
            {
                ItemID = FallbackItemId;
            }
        }
    }

    private void ApplyArchetypeOnCreate()
    {
        var def = ResolveDefinition();
        if (def == null)
        {
            BritanniaDataCatalog.LogUnknownDefinitionOnce(nameof(DataDrivenWeapon), _definitionId);
            return;
        }

        if (def.ItemId > 0)
        {
            ItemID = def.ItemId;
        }

        if (def.Hue > 0)
        {
            Hue = def.Hue;
        }

        if (Enum.TryParse<Layer>(def.BaseStats?.Layer, true, out var layer) && layer != Layer.Invalid)
        {
            Layer = layer;
        }

        HitPoints = MaxHitPoints = Utility.RandomMinMax(InitMinHits, InitMaxHits);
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
            case "WeaponDamage":
                Attributes.WeaponDamage += value;
                break;
            case "AttackChance":
                Attributes.AttackChance += value;
                break;
            case "WeaponSpeed":
                Attributes.WeaponSpeed += value;
                break;
            case "SpellChanneling":
                Attributes.SpellChanneling = value > 0 ? 1 : 0;
                break;
            case "Luck":
                Attributes.Luck += value;
                break;
            case "BonusHits":
                Attributes.BonusHits += value;
                break;
            case "HitLeechHits":
                WeaponAttributes.HitLeechHits += value;
                break;
            case "HitLeechMana":
                WeaponAttributes.HitLeechMana += value;
                break;
            case "HitLeechStam":
                WeaponAttributes.HitLeechStam += value;
                break;
            case "HitLightning":
                WeaponAttributes.HitLightning += value;
                break;
            case "HitFireball":
                WeaponAttributes.HitFireball += value;
                break;
            case "HitHarm":
                WeaponAttributes.HitHarm += value;
                break;
            case "LowerStatReq":
                WeaponAttributes.LowerStatReq += value;
                break;
            case "ResistPhysical":
                WeaponAttributes.ResistPhysicalBonus += value;
                break;
            case "ResistFire":
                WeaponAttributes.ResistFireBonus += value;
                break;
            case "ResistCold":
                WeaponAttributes.ResistColdBonus += value;
                break;
            case "ResistPoison":
                WeaponAttributes.ResistPoisonBonus += value;
                break;
            case "ResistEnergy":
                WeaponAttributes.ResistEnergyBonus += value;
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
        _cachedDef = BritanniaDataCatalog.TryGetArchetype(_definitionId, ArchetypeKind.Weapon, out var def) ? def : null;
        return _cachedDef;
    }

    private static int ResolveItemId(string definitionId) =>
        BritanniaDataCatalog.TryGetArchetype(definitionId, ArchetypeKind.Weapon, out var def) && def.ItemId > 0
            ? def.ItemId
            : FallbackItemId;
}
