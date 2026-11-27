using System;
using ModernUO.Serialization;
using Server.Engines.Craft;
using Server.Items;

namespace Server.Engines.DataDriven;

[SerializationGenerator(0)]
public partial class DataDrivenArmor : BaseArmor, IDataDrivenItem, IScissorable
{
    private const int FallbackItemId = 0x1415;
    private const string FallbackName = "an ancient relic armor";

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
    public DataDrivenArmor() : this("britannia_obsidian_cuirass")
    {
    }

    [Constructible]
    public DataDrivenArmor(string definitionId) : base(ResolveItemId(definitionId))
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
            return weight > 0 ? weight : 6.0;
        }
    }

    public override ArmorMaterialType MaterialType =>
        Enum.TryParse<ArmorMaterialType>(ResolveDefinition()?.BaseStats?.MaterialType, true, out var material)
            ? material
            : ArmorMaterialType.Plate;

    public override ArmorMeditationAllowance DefMedAllowance =>
        Enum.TryParse<ArmorMeditationAllowance>(ResolveDefinition()?.BaseStats?.MeditationAllowance, true, out var allowance)
            ? allowance
            : ArmorMeditationAllowance.None;

    public override int ArmorBase => ResolveDefinition()?.BaseStats?.ArmorBase is > 0 and var v ? v : 25;

    public override int BasePhysicalResistance => ResolveDefinition()?.BaseStats?.PhysicalResist is >= 0 and var v ? v : 3;
    public override int BaseFireResistance => ResolveDefinition()?.BaseStats?.FireResist is >= 0 and var v ? v : 2;
    public override int BaseColdResistance => ResolveDefinition()?.BaseStats?.ColdResist is >= 0 and var v ? v : 2;
    public override int BasePoisonResistance => ResolveDefinition()?.BaseStats?.PoisonResist is >= 0 and var v ? v : 2;
    public override int BaseEnergyResistance => ResolveDefinition()?.BaseStats?.EnergyResist is >= 0 and var v ? v : 2;

    public override int AosStrReq => ResolveDefinition()?.BaseStats?.StrReq is > 0 and var v ? v : 40;
    public override int OldStrReq => AosStrReq;
    public override int OldDexBonus => ResolveDefinition()?.BaseStats?.DexBonus ?? 0;

    public override int InitMinHits => ResolveDefinition()?.BaseStats?.MinHits is > 0 and var v ? v : 40;
    public override int InitMaxHits => ResolveDefinition()?.BaseStats?.MaxHits is > 0 and var v ? v : 70;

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

    // Explicit IScissorable override prevents BaseArmor.Scissor from matching all DataDrivenArmor
    // instances against the first tailoring recipe by shared CLR type.
    bool IScissorable.Scissor(Mobile from, Scissors scissors)
    {
        if (!IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(502437); // Items you wish to cut must be in your backpack.
            return false;
        }

        var craftItem = DefTailoring.CraftSystem?.SearchForItem(this);
        if (craftItem == null || !craftItem.CanResmelt || craftItem.Resources.Count != 1 ||
            !PlayerConstructed || CraftedPrimaryResourceAmount < 2)
        {
            from.SendLocalizedMessage(502440); // Scissors can not be used on that to produce anything.
            return false;
        }

        var effectiveAmount = Math.Min(craftItem.Resources[0].Amount, CraftedPrimaryResourceAmount);
        if (effectiveAmount < 2)
        {
            from.SendLocalizedMessage(502440);
            return false;
        }

        var info = CraftResources.GetInfo(Resource);
        if (info == null || info.ResourceTypes.Length == 0)
        {
            from.SendLocalizedMessage(502440);
            return false;
        }

        try
        {
            var res = info.ResourceTypes[0].CreateInstance<Item>();
            ScissorHelper(from, res, effectiveAmount / 2);
            return true;
        }
        catch
        {
            from.SendLocalizedMessage(502440);
            return false;
        }
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        _cachedGeneration = -1;
        var def = ResolveDefinition();

        if (def == null)
        {
            BritanniaDataCatalog.LogUnknownDefinitionOnce(nameof(DataDrivenArmor), _definitionId);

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
            BritanniaDataCatalog.LogUnknownDefinitionOnce(nameof(DataDrivenArmor), _definitionId);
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
            case "PhysicalBonus":
                PhysicalBonus += value;
                break;
            case "FireBonus":
                FireBonus += value;
                break;
            case "ColdBonus":
                ColdBonus += value;
                break;
            case "PoisonBonus":
                PoisonBonus += value;
                break;
            case "EnergyBonus":
                EnergyBonus += value;
                break;
            case "DefendChance":
                Attributes.DefendChance += value;
                break;
            case "Luck":
                Attributes.Luck += value;
                break;
            case "RegenHits":
                Attributes.RegenHits += value;
                break;
            case "RegenMana":
                Attributes.RegenMana += value;
                break;
            case "RegenStam":
                Attributes.RegenStam += value;
                break;
            case "BonusHits":
                Attributes.BonusHits += value;
                break;
            case "BonusMana":
                Attributes.BonusMana += value;
                break;
            case "BonusStam":
                Attributes.BonusStam += value;
                break;
            case "LowerManaCost":
                Attributes.LowerManaCost += value;
                break;
            case "LowerRegCost":
                Attributes.LowerRegCost += value;
                break;
            case "NightSight":
                Attributes.NightSight = value > 0 ? 1 : 0;
                break;
            case "LowerStatReq":
                ArmorAttributes.LowerStatReq += value;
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
        _cachedDef = BritanniaDataCatalog.TryGetArchetype(_definitionId, ArchetypeKind.Armor, out var def) ? def : null;
        return _cachedDef;
    }

    private static int ResolveItemId(string definitionId) =>
        BritanniaDataCatalog.TryGetArchetype(definitionId, ArchetypeKind.Armor, out var def) && def.ItemId > 0
            ? def.ItemId
            : FallbackItemId;
}
