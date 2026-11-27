using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Serialization;
using Server.Engines.Craft;
using Server.Gumps;
using Server.Json;
using Server.Logging;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.DataDriven;

public interface IDataDrivenItem
{
    string DefinitionId { get; }
    string CraftedRecipeId { get; }
    int CraftedPrimaryResourceAmount { get; }
    void SetCraftingProvenance(string recipeId, int primaryResourceAmount);
}

public enum ArchetypeKind
{
    Weapon,
    Armor,
    Creature
}

public enum RecipeHostKind
{
    Weapon,
    Armor,
    ClrType
}

public enum LootEntryKind
{
    Archetype,
    ClrType,
    Gold
}

public sealed class ArchetypeCatalogFile
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("archetypes")]
    public List<ArchetypeDef> Archetypes { get; set; } = [];
}

public sealed class ArchetypeDef
{
    [JsonPropertyName("id")]
    public string Id { get; set; }

    [JsonPropertyName("kind")]
    public ArchetypeKind Kind { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("itemId")]
    public int ItemId { get; set; }

    [JsonPropertyName("bodyId")]
    public int BodyId { get; set; }

    [JsonPropertyName("hue")]
    public int Hue { get; set; }

    [JsonPropertyName("weight")]
    public double Weight { get; set; }

    [JsonPropertyName("baseStats")]
    public ArchetypeBaseStats BaseStats { get; set; } = new();

    [JsonPropertyName("affixPools")]
    public List<AffixPoolDef> AffixPools { get; set; } = [];
}

public sealed class ArchetypeBaseStats
{
    [JsonPropertyName("minDamage")]
    public int MinDamage { get; set; }

    [JsonPropertyName("maxDamage")]
    public int MaxDamage { get; set; }

    [JsonPropertyName("speed")]
    public int Speed { get; set; }

    [JsonPropertyName("mlSpeed")]
    public float MlSpeed { get; set; }

    [JsonPropertyName("strReq")]
    public int StrReq { get; set; }

    [JsonPropertyName("dexReq")]
    public int DexReq { get; set; }

    [JsonPropertyName("intReq")]
    public int IntReq { get; set; }

    [JsonPropertyName("minHits")]
    public int MinHits { get; set; }

    [JsonPropertyName("maxHits")]
    public int MaxHits { get; set; }

    [JsonPropertyName("skill")]
    public string Skill { get; set; }

    [JsonPropertyName("weaponType")]
    public string WeaponType { get; set; }

    [JsonPropertyName("weaponAnimation")]
    public string WeaponAnimation { get; set; }

    [JsonPropertyName("hitSound")]
    public int HitSound { get; set; }

    [JsonPropertyName("missSound")]
    public int MissSound { get; set; }

    [JsonPropertyName("maxRange")]
    public int MaxRange { get; set; }

    [JsonPropertyName("layer")]
    public string Layer { get; set; }

    [JsonPropertyName("armorBase")]
    public int ArmorBase { get; set; }

    [JsonPropertyName("materialType")]
    public string MaterialType { get; set; }

    [JsonPropertyName("physicalResist")]
    public int PhysicalResist { get; set; }

    [JsonPropertyName("fireResist")]
    public int FireResist { get; set; }

    [JsonPropertyName("coldResist")]
    public int ColdResist { get; set; }

    [JsonPropertyName("poisonResist")]
    public int PoisonResist { get; set; }

    [JsonPropertyName("energyResist")]
    public int EnergyResist { get; set; }

    [JsonPropertyName("dexBonus")]
    public int DexBonus { get; set; }

    [JsonPropertyName("meditationAllowance")]
    public string MeditationAllowance { get; set; }

    [JsonPropertyName("hitsMin")]
    public int HitsMin { get; set; }

    [JsonPropertyName("hitsMax")]
    public int HitsMax { get; set; }

    [JsonPropertyName("strMin")]
    public int StrMin { get; set; }

    [JsonPropertyName("strMax")]
    public int StrMax { get; set; }

    [JsonPropertyName("dexMin")]
    public int DexMin { get; set; }

    [JsonPropertyName("dexMax")]
    public int DexMax { get; set; }

    [JsonPropertyName("intMin")]
    public int IntMin { get; set; }

    [JsonPropertyName("intMax")]
    public int IntMax { get; set; }

    [JsonPropertyName("damageMin")]
    public int DamageMin { get; set; }

    [JsonPropertyName("damageMax")]
    public int DamageMax { get; set; }

    [JsonPropertyName("ai")]
    public string AI { get; set; }

    [JsonPropertyName("fightMode")]
    public string FightMode { get; set; }

    [JsonPropertyName("virtualArmor")]
    public int VirtualArmor { get; set; }

    [JsonPropertyName("fame")]
    public int Fame { get; set; }

    [JsonPropertyName("karma")]
    public int Karma { get; set; }

    [JsonPropertyName("activeSpeed")]
    public double ActiveSpeed { get; set; }

    [JsonPropertyName("passiveSpeed")]
    public double PassiveSpeed { get; set; }

    [JsonPropertyName("lootTableId")]
    public string LootTableId { get; set; }

    [JsonPropertyName("skills")]
    public Dictionary<string, double> Skills { get; set; } = new();
}

public sealed class AffixPoolDef
{
    [JsonPropertyName("id")]
    public string Id { get; set; }

    [JsonPropertyName("rolls")]
    public int Rolls { get; set; }

    [JsonPropertyName("entries")]
    public List<AffixEntryDef> Entries { get; set; } = [];
}

public sealed class AffixEntryDef
{
    [JsonPropertyName("stat")]
    public string Stat { get; set; }

    [JsonPropertyName("weight")]
    public int Weight { get; set; }

    [JsonPropertyName("minValue")]
    public int MinValue { get; set; }

    [JsonPropertyName("maxValue")]
    public int MaxValue { get; set; }
}

public sealed class RecipeCatalogFile
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("recipes")]
    public List<RecipeDef> Recipes { get; set; } = [];
}

public sealed class RecipeDef
{
    [JsonPropertyName("id")]
    public string Id { get; set; }

    [JsonPropertyName("craftSystem")]
    public string CraftSystem { get; set; }

    [JsonPropertyName("group")]
    public string Group { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("itemId")]
    public int ItemId { get; set; }

    [JsonPropertyName("hostKind")]
    public RecipeHostKind HostKind { get; set; }

    [JsonPropertyName("definitionId")]
    public string DefinitionId { get; set; }

    [JsonPropertyName("clrType")]
    public string ClrType { get; set; }

    [JsonPropertyName("minSkill")]
    public double MinSkill { get; set; }

    [JsonPropertyName("maxSkill")]
    public double MaxSkill { get; set; }

    [JsonPropertyName("resources")]
    public List<RecipeResourceDef> Resources { get; set; } = [];

    [JsonPropertyName("optionalFlags")]
    public RecipeOptionalFlags OptionalFlags { get; set; } = new();

    [JsonIgnore]
    internal Type ResolvedClrType { get; set; }
}

public sealed class RecipeResourceDef
{
    [JsonPropertyName("type")]
    public string Type { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("amount")]
    public int Amount { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; }

    [JsonIgnore]
    internal Type ResolvedType { get; set; }
}

public sealed class RecipeOptionalFlags
{
    [JsonPropertyName("useAllRes")]
    public bool UseAllRes { get; set; }

    [JsonPropertyName("needHeat")]
    public bool NeedHeat { get; set; }

    [JsonPropertyName("needOven")]
    public bool NeedOven { get; set; }

    [JsonPropertyName("forceNonExceptional")]
    public bool ForceNonExceptional { get; set; }

    [JsonPropertyName("canEnhance")]
    public bool CanEnhance { get; set; }

    [JsonPropertyName("canResmelt")]
    public bool CanResmelt { get; set; }
}

public sealed class LootCatalogFile
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("lootTables")]
    public List<LootTableDef> LootTables { get; set; } = [];
}

public sealed class LootTableDef
{
    [JsonPropertyName("id")]
    public string Id { get; set; }

    [JsonPropertyName("rollsMin")]
    public int RollsMin { get; set; }

    [JsonPropertyName("rollsMax")]
    public int RollsMax { get; set; }

    [JsonPropertyName("entries")]
    public List<LootEntryDef> Entries { get; set; } = [];

    [JsonPropertyName("attachToCreatures")]
    public List<string> AttachToCreatures { get; set; } = [];
}

public sealed class LootEntryDef
{
    [JsonPropertyName("weight")]
    public int Weight { get; set; }

    [JsonPropertyName("dropChance")]
    public double DropChance { get; set; } = 1.0;

    [JsonPropertyName("kind")]
    public LootEntryKind Kind { get; set; }

    [JsonPropertyName("definitionId")]
    public string DefinitionId { get; set; }

    [JsonPropertyName("typeName")]
    public string TypeName { get; set; }

    [JsonPropertyName("minAmount")]
    public int MinAmount { get; set; } = 1;

    [JsonPropertyName("maxAmount")]
    public int MaxAmount { get; set; } = 1;

    [JsonPropertyName("scalingTierMin")]
    public int ScalingTierMin { get; set; }

    [JsonIgnore]
    internal Type ResolvedClrType { get; set; }
}

public sealed class CatalogLoadResult
{
    public bool Success { get; init; }
    public long Generation { get; init; }
    public int ArchetypeCount { get; init; }
    public int RecipeCount { get; init; }
    public int LootTableCount { get; init; }
    public int ClosedGumps { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];
}

public static class BritanniaDataCatalog
{
    public const int SupportedSchemaVersion = 1;
    private const int MaxThrottledUnknownWarnings = 1024;

    private static readonly ILogger logger = LogFactory.GetLogger(typeof(BritanniaDataCatalog));

    private static readonly FrozenSet<string> SupportedCraftSystems = new[]
    {
        "Blacksmithy",
        "Tailoring",
        "Carpentry",
        "Tinkering",
        "Alchemy",
        "Inscription",
        "BowFletching",
        "Cooking"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> _warnedUnknownDefinitions = new(StringComparer.Ordinal);
    private static CatalogSnapshot _active = CatalogSnapshot.Empty;

    public static string DefaultDataRoot => Path.Combine(Core.BaseDirectory, "Data", "Britannia");

    public static string CurrentDataRoot { get; private set; }

    public static long CatalogGeneration { get; private set; }

    public static int ArchetypeCount => _active.Archetypes.Count;

    public static int RecipeCount => _active.Recipes.Count;

    public static int LootTableCount => _active.LootTables.Count;

    public static void Configure()
    {
        var root = DefaultDataRoot;
        CurrentDataRoot = root;

        if (!Directory.Exists(root))
        {
            logger.Information("Britannia data-driven catalog directory not found at {DataRoot}; starting with empty catalog.", root);
            return;
        }

        var result = TryLoadInternal(root, isReload: false);
        if (!result.Success)
        {
            logger.Error(
                "Britannia data-driven catalog failed startup validation with {ErrorCount} error(s). Starting with empty catalog.",
                result.Errors.Count
            );
        }
    }

    public static CatalogLoadResult TryReload(string rootDirectory = null)
    {
        var root = string.IsNullOrWhiteSpace(rootDirectory)
            ? (string.IsNullOrWhiteSpace(CurrentDataRoot) ? DefaultDataRoot : CurrentDataRoot)
            : rootDirectory;

        return TryLoadInternal(root, isReload: true);
    }

    public static bool TryGetArchetype(string definitionId, out ArchetypeDef archetype)
    {
        if (string.IsNullOrEmpty(definitionId))
        {
            archetype = null;
            return false;
        }

        return _active.Archetypes.TryGetValue(definitionId, out archetype);
    }

    public static bool TryGetArchetype(string definitionId, ArchetypeKind expectedKind, out ArchetypeDef archetype)
    {
        if (TryGetArchetype(definitionId, out var found) && found.Kind == expectedKind)
        {
            archetype = found;
            return true;
        }

        archetype = null;
        return false;
    }

    public static bool TryGetRecipe(string recipeId, out RecipeDef recipe)
    {
        if (string.IsNullOrEmpty(recipeId))
        {
            recipe = null;
            return false;
        }

        return _active.Recipes.TryGetValue(recipeId, out recipe);
    }

    public static bool TryGetLootTable(string lootTableId, out LootTableDef lootTable)
    {
        if (string.IsNullOrEmpty(lootTableId))
        {
            lootTable = null;
            return false;
        }

        return _active.LootTables.TryGetValue(lootTableId, out lootTable);
    }

    public static IReadOnlyList<RecipeDef> GetRecipesForCraftSystem(string craftSystemName)
    {
        if (string.IsNullOrEmpty(craftSystemName))
        {
            return [];
        }

        return _active.RecipesByCraftSystem.TryGetValue(craftSystemName, out var list) ? list : [];
    }

    public static IReadOnlyList<RecipeDef> GetRecipesForCraftSystem(CraftSystem system)
    {
        var key = GetCraftSystemKey(system);
        return string.IsNullOrEmpty(key) ? [] : GetRecipesForCraftSystem(key);
    }

    public static string GetCraftSystemKey(CraftSystem system)
    {
        if (system == null)
        {
            return null;
        }

        var name = system.GetType().Name;
        if (name.StartsWith("Def", StringComparison.Ordinal) && name.Length > 3)
        {
            name = name[3..];
        }

        return SupportedCraftSystems.Contains(name) ? name : null;
    }

    public static bool HasDataDrivenLootFor(BaseCreature creature, string explicitLootTableId = null)
    {
        if (creature == null)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(explicitLootTableId) && _active.LootTables.ContainsKey(explicitLootTableId))
        {
            return true;
        }

        var type = creature.GetType();
        if (_active.LootTablesByCreatureType.ContainsKey(type.Name))
        {
            return true;
        }

        return type.FullName != null && _active.LootTablesByCreatureType.ContainsKey(type.FullName);
    }

    public static IReadOnlyList<LootTableDef> GetAttachedLootTablesForCreature(Type creatureType)
    {
        if (creatureType == null)
        {
            return [];
        }

        var hasShort = _active.LootTablesByCreatureType.TryGetValue(creatureType.Name, out var shortList);
        IReadOnlyList<LootTableDef> fullList = null;
        var hasFull = creatureType.FullName != null &&
                      _active.LootTablesByCreatureType.TryGetValue(creatureType.FullName, out fullList);

        if (hasShort && !hasFull)
        {
            return shortList;
        }

        if (!hasShort && hasFull)
        {
            return fullList;
        }

        if (!hasShort && !hasFull)
        {
            return [];
        }

        var merged = new List<LootTableDef>(shortList.Count + fullList.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < shortList.Count; i++)
        {
            if (seen.Add(shortList[i].Id))
            {
                merged.Add(shortList[i]);
            }
        }

        for (var i = 0; i < fullList.Count; i++)
        {
            if (seen.Add(fullList[i].Id))
            {
                merged.Add(fullList[i]);
            }
        }

        return merged;
    }

    public static Item CreateItemForArchetype(string definitionId)
    {
        if (!TryGetArchetype(definitionId, out var archetype))
        {
            return null;
        }

        return archetype.Kind switch
        {
            ArchetypeKind.Weapon => new DataDrivenWeapon(archetype.Id),
            ArchetypeKind.Armor  => new DataDrivenArmor(archetype.Id),
            _                    => null
        };
    }

    public static DataDrivenCreature CreateCreatureForArchetype(string definitionId)
    {
        if (!TryGetArchetype(definitionId, ArchetypeKind.Creature, out var archetype))
        {
            return null;
        }

        return new DataDrivenCreature(archetype.Id);
    }

    public static Type ResolveItemType(string typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            return null;
        }

        var type = AssemblyHandler.FindTypeByName(typeName) ?? AssemblyHandler.FindTypeByFullName(typeName);
        if (type == null || type.IsAbstract || !typeof(Item).IsAssignableFrom(type))
        {
            return null;
        }

        return type;
    }

    public static void LogUnknownDefinitionOnce(string hostType, string definitionId)
    {
        var key = $"{hostType}:{definitionId ?? "<null>"}";
        if (_warnedUnknownDefinitions.Count < MaxThrottledUnknownWarnings && _warnedUnknownDefinitions.Add(key))
        {
            logger.Warning(
                "Unknown data-driven definition '{DefinitionId}' on {HostType}; retaining fallback stats.",
                definitionId ?? "<null>",
                hostType
            );
        }
    }

    public static int CloseOpenCraftGumps()
    {
        var closedGumps = 0;

        foreach (var ns in NetState.Instances)
        {
            var mobile = ns?.Mobile;
            if (mobile == null || mobile.Deleted)
            {
                continue;
            }

            if (ns.CloseGump<CraftGump>())
            {
                closedGumps++;
            }

            if (ns.CloseGump<CraftGumpItem>())
            {
                closedGumps++;
            }

            if (ns.CloseGump<QueryMakersMarkGump>())
            {
                closedGumps++;
            }
        }

        return closedGumps;
    }

    internal static AffixEntryDef RollWeightedAffix(List<AffixEntryDef> entries)
    {
        if (entries == null || entries.Count == 0)
        {
            return null;
        }

        var totalWeight = 0;
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Weight > 0)
            {
                totalWeight += entries[i].Weight;
            }
        }

        if (totalWeight <= 0)
        {
            return null;
        }

        var roll = Utility.Random(totalWeight);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.Weight <= 0)
            {
                continue;
            }

            if (roll < entry.Weight)
            {
                return entry;
            }

            roll -= entry.Weight;
        }

        return null;
    }

    private static CatalogLoadResult TryLoadInternal(string rootDirectory, bool isReload)
    {
        var errors = new List<string>();

        if (!Directory.Exists(rootDirectory))
        {
            errors.Add($"Catalog root directory does not exist: '{rootDirectory}'.");
            LogValidationErrors(errors);
            return FailureResult(errors);
        }

        var stagedArchetypes = new Dictionary<string, ArchetypeDef>(StringComparer.Ordinal);
        var stagedRecipes = new Dictionary<string, RecipeDef>(StringComparer.Ordinal);
        var stagedRecipesBySystem = new Dictionary<string, List<RecipeDef>>(StringComparer.OrdinalIgnoreCase);
        var stagedLootTables = new Dictionary<string, LootTableDef>(StringComparer.Ordinal);
        var stagedLootByCreature = new Dictionary<string, List<LootTableDef>>(StringComparer.OrdinalIgnoreCase);

        LoadArchetypeFiles(Path.Combine(rootDirectory, "archetypes"), stagedArchetypes, errors);
        LoadLootFiles(Path.Combine(rootDirectory, "loot"), stagedLootTables, stagedLootByCreature, errors);
        LoadRecipeFiles(Path.Combine(rootDirectory, "recipes"), stagedRecipes, stagedRecipesBySystem, errors);

        CrossValidate(stagedArchetypes, stagedRecipes, stagedLootTables, errors);

        if (errors.Count > 0)
        {
            LogValidationErrors(errors);
            return FailureResult(errors);
        }

        var frozenRecipesBySystem = new Dictionary<string, IReadOnlyList<RecipeDef>>(
            stagedRecipesBySystem.Count,
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var (key, list) in stagedRecipesBySystem)
        {
            frozenRecipesBySystem[key] = list.ToArray();
        }

        var frozenLootByCreature = new Dictionary<string, IReadOnlyList<LootTableDef>>(
            stagedLootByCreature.Count,
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var (key, list) in stagedLootByCreature)
        {
            frozenLootByCreature[key] = list.ToArray();
        }

        var snapshot = new CatalogSnapshot(
            stagedArchetypes.ToFrozenDictionary(StringComparer.Ordinal),
            stagedRecipes.ToFrozenDictionary(StringComparer.Ordinal),
            frozenRecipesBySystem.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            stagedLootTables.ToFrozenDictionary(StringComparer.Ordinal),
            frozenLootByCreature.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase)
        );

        _active = snapshot;
        CurrentDataRoot = rootDirectory;
        CatalogGeneration++;
        _warnedUnknownDefinitions.Clear();

        var closedGumps = 0;
        if (isReload)
        {
            closedGumps = CloseOpenCraftGumps();
            CraftSystem.ReloadAllDataDrivenRecipes();
        }

        logger.Information(
            "Loaded Britannia data catalog generation {Generation} from {DataRoot}: {Archetypes} archetypes, {Recipes} recipes, {LootTables} loot tables (closed {ClosedGumps} craft gump(s)).",
            CatalogGeneration,
            rootDirectory,
            snapshot.Archetypes.Count,
            snapshot.Recipes.Count,
            snapshot.LootTables.Count,
            closedGumps
        );

        return new CatalogLoadResult
        {
            Success = true,
            Generation = CatalogGeneration,
            ArchetypeCount = snapshot.Archetypes.Count,
            RecipeCount = snapshot.Recipes.Count,
            LootTableCount = snapshot.LootTables.Count,
            ClosedGumps = closedGumps,
            Errors = []
        };
    }

    private static void LoadArchetypeFiles(
        string directory,
        Dictionary<string, ArchetypeDef> stagedArchetypes,
        List<string> errors
    )
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        var files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < files.Length; i++)
        {
            var file = files[i];
            ArchetypeCatalogFile parsed;
            try
            {
                parsed = JsonConfig.Deserialize<ArchetypeCatalogFile>(file);
            }
            catch (Exception ex)
            {
                errors.Add($"Archetype file '{file}' failed JSON parsing: {ex.Message}");
                continue;
            }

            if (parsed == null)
            {
                errors.Add($"Archetype file '{file}' deserialized to null.");
                continue;
            }

            if (parsed.SchemaVersion != SupportedSchemaVersion)
            {
                errors.Add(
                    $"Archetype file '{file}' has unsupported schemaVersion {parsed.SchemaVersion} (expected {SupportedSchemaVersion})."
                );
                continue;
            }

            if (parsed.Archetypes == null)
            {
                continue;
            }

            for (var j = 0; j < parsed.Archetypes.Count; j++)
            {
                var def = parsed.Archetypes[j];
                if (def == null || string.IsNullOrWhiteSpace(def.Id))
                {
                    errors.Add($"Archetype file '{file}' entry #{j} is missing a valid 'id'.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(def.Name))
                {
                    errors.Add($"Archetype '{def.Id}' in '{file}' is missing 'name'.");
                }

                if (def.Hue < 0)
                {
                    errors.Add($"Archetype '{def.Id}' in '{file}' has negative hue {def.Hue}.");
                }

                if (def.Weight < 0)
                {
                    errors.Add($"Archetype '{def.Id}' in '{file}' has negative weight {def.Weight}.");
                }

                if (def.Kind is ArchetypeKind.Weapon or ArchetypeKind.Armor && def.ItemId <= 0)
                {
                    errors.Add($"Archetype '{def.Id}' ({def.Kind}) in '{file}' must specify positive itemId.");
                }

                if (def.Kind == ArchetypeKind.Creature && def.BodyId <= 0)
                {
                    errors.Add($"Archetype '{def.Id}' (Creature) in '{file}' must specify positive bodyId.");
                }

                def.BaseStats ??= new ArchetypeBaseStats();
                def.AffixPools ??= [];

                ValidateAffixPools(def.Id, file, def.AffixPools, errors);

                if (!stagedArchetypes.TryAdd(def.Id, def))
                {
                    errors.Add($"Duplicate archetype id '{def.Id}' in '{file}'.");
                }
            }
        }
    }

    private static void ValidateAffixPools(
        string archetypeId,
        string file,
        List<AffixPoolDef> pools,
        List<string> errors
    )
    {
        for (var i = 0; i < pools.Count; i++)
        {
            var pool = pools[i];
            if (pool == null)
            {
                errors.Add($"Archetype '{archetypeId}' in '{file}' has null affix pool #{i}.");
                continue;
            }

            if (pool.Rolls < 0)
            {
                errors.Add($"Archetype '{archetypeId}' affix pool '{pool.Id}' has negative rolls {pool.Rolls}.");
            }

            if (pool.Entries == null)
            {
                continue;
            }

            for (var j = 0; j < pool.Entries.Count; j++)
            {
                var entry = pool.Entries[j];
                if (entry == null || string.IsNullOrWhiteSpace(entry.Stat))
                {
                    errors.Add($"Archetype '{archetypeId}' affix pool '{pool.Id}' entry #{j} is missing 'stat'.");
                    continue;
                }

                if (entry.Weight <= 0)
                {
                    errors.Add($"Archetype '{archetypeId}' affix '{entry.Stat}' must have positive weight.");
                }

                if (entry.MinValue > entry.MaxValue)
                {
                    errors.Add(
                        $"Archetype '{archetypeId}' affix '{entry.Stat}' has minValue {entry.MinValue} > maxValue {entry.MaxValue}."
                    );
                }
            }
        }
    }

    private static void LoadLootFiles(
        string directory,
        Dictionary<string, LootTableDef> stagedLootTables,
        Dictionary<string, List<LootTableDef>> stagedLootByCreature,
        List<string> errors
    )
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        var files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < files.Length; i++)
        {
            var file = files[i];
            LootCatalogFile parsed;
            try
            {
                parsed = JsonConfig.Deserialize<LootCatalogFile>(file);
            }
            catch (Exception ex)
            {
                errors.Add($"Loot file '{file}' failed JSON parsing: {ex.Message}");
                continue;
            }

            if (parsed == null)
            {
                errors.Add($"Loot file '{file}' deserialized to null.");
                continue;
            }

            if (parsed.SchemaVersion != SupportedSchemaVersion)
            {
                errors.Add(
                    $"Loot file '{file}' has unsupported schemaVersion {parsed.SchemaVersion} (expected {SupportedSchemaVersion})."
                );
                continue;
            }

            if (parsed.LootTables == null)
            {
                continue;
            }

            for (var j = 0; j < parsed.LootTables.Count; j++)
            {
                var table = parsed.LootTables[j];
                if (table == null || string.IsNullOrWhiteSpace(table.Id))
                {
                    errors.Add($"Loot file '{file}' table #{j} is missing a valid 'id'.");
                    continue;
                }

                if (table.RollsMin < 0 || table.RollsMax < table.RollsMin)
                {
                    errors.Add(
                        $"Loot table '{table.Id}' in '{file}' has invalid roll bounds [{table.RollsMin}, {table.RollsMax}]."
                    );
                }

                table.Entries ??= [];
                table.AttachToCreatures ??= [];

                for (var k = 0; k < table.Entries.Count; k++)
                {
                    var entry = table.Entries[k];
                    if (entry == null)
                    {
                        errors.Add($"Loot table '{table.Id}' entry #{k} is null.");
                        continue;
                    }

                    if (entry.Weight <= 0)
                    {
                        errors.Add($"Loot table '{table.Id}' entry #{k} must have positive weight.");
                    }

                    if (entry.DropChance is < 0.0 or > 1.0)
                    {
                        errors.Add($"Loot table '{table.Id}' entry #{k} dropChance {entry.DropChance} must be within [0, 1].");
                    }

                    if (entry.MinAmount < 1 || entry.MaxAmount < entry.MinAmount)
                    {
                        errors.Add(
                            $"Loot table '{table.Id}' entry #{k} has invalid amount bounds [{entry.MinAmount}, {entry.MaxAmount}]."
                        );
                    }

                    if (entry.ScalingTierMin < 0)
                    {
                        errors.Add($"Loot table '{table.Id}' entry #{k} has negative scalingTierMin {entry.ScalingTierMin}.");
                    }

                    if (entry.Kind == LootEntryKind.ClrType)
                    {
                        entry.ResolvedClrType = ResolveItemType(entry.TypeName);
                        if (entry.ResolvedClrType == null)
                        {
                            errors.Add($"Loot table '{table.Id}' entry #{k} references unknown item type '{entry.TypeName}'.");
                        }
                    }
                    else if (entry.Kind == LootEntryKind.Archetype && string.IsNullOrWhiteSpace(entry.DefinitionId))
                    {
                        errors.Add($"Loot table '{table.Id}' entry #{k} (Archetype) is missing 'definitionId'.");
                    }
                }

                if (!stagedLootTables.TryAdd(table.Id, table))
                {
                    errors.Add($"Duplicate loot table id '{table.Id}' in '{file}'.");
                    continue;
                }

                for (var k = 0; k < table.AttachToCreatures.Count; k++)
                {
                    var creatureName = table.AttachToCreatures[k];
                    if (string.IsNullOrWhiteSpace(creatureName))
                    {
                        errors.Add($"Loot table '{table.Id}' has empty creature name in attachToCreatures.");
                        continue;
                    }

                    if (!stagedLootByCreature.TryGetValue(creatureName, out var list))
                    {
                        stagedLootByCreature[creatureName] = list = [];
                    }

                    list.Add(table);
                }
            }
        }
    }

    private static void LoadRecipeFiles(
        string directory,
        Dictionary<string, RecipeDef> stagedRecipes,
        Dictionary<string, List<RecipeDef>> stagedRecipesBySystem,
        List<string> errors
    )
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        var files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < files.Length; i++)
        {
            var file = files[i];
            RecipeCatalogFile parsed;
            try
            {
                parsed = JsonConfig.Deserialize<RecipeCatalogFile>(file);
            }
            catch (Exception ex)
            {
                errors.Add($"Recipe file '{file}' failed JSON parsing: {ex.Message}");
                continue;
            }

            if (parsed == null)
            {
                errors.Add($"Recipe file '{file}' deserialized to null.");
                continue;
            }

            if (parsed.SchemaVersion != SupportedSchemaVersion)
            {
                errors.Add(
                    $"Recipe file '{file}' has unsupported schemaVersion {parsed.SchemaVersion} (expected {SupportedSchemaVersion})."
                );
                continue;
            }

            if (parsed.Recipes == null)
            {
                continue;
            }

            for (var j = 0; j < parsed.Recipes.Count; j++)
            {
                var recipe = parsed.Recipes[j];
                if (recipe == null || string.IsNullOrWhiteSpace(recipe.Id))
                {
                    errors.Add($"Recipe file '{file}' entry #{j} is missing a valid 'id'.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(recipe.CraftSystem) || !SupportedCraftSystems.Contains(recipe.CraftSystem))
                {
                    errors.Add($"Recipe '{recipe.Id}' in '{file}' has unsupported craftSystem '{recipe.CraftSystem}'.");
                }

                if (string.IsNullOrWhiteSpace(recipe.Group))
                {
                    errors.Add($"Recipe '{recipe.Id}' in '{file}' is missing 'group'.");
                }

                if (string.IsNullOrWhiteSpace(recipe.Name))
                {
                    errors.Add($"Recipe '{recipe.Id}' in '{file}' is missing 'name'.");
                }

                if (recipe.MinSkill < 0 || recipe.MaxSkill < recipe.MinSkill)
                {
                    errors.Add(
                        $"Recipe '{recipe.Id}' in '{file}' has invalid skill range [{recipe.MinSkill}, {recipe.MaxSkill}]."
                    );
                }

                if (recipe.HostKind is RecipeHostKind.Weapon or RecipeHostKind.Armor)
                {
                    if (string.IsNullOrWhiteSpace(recipe.DefinitionId))
                    {
                        errors.Add($"Recipe '{recipe.Id}' ({recipe.HostKind}) in '{file}' is missing 'definitionId'.");
                    }

                    if (recipe.ItemId <= 0)
                    {
                        errors.Add($"Recipe '{recipe.Id}' ({recipe.HostKind}) in '{file}' must specify positive itemId.");
                    }
                }
                else if (recipe.HostKind == RecipeHostKind.ClrType)
                {
                    var typeName = !string.IsNullOrWhiteSpace(recipe.ClrType) ? recipe.ClrType : recipe.DefinitionId;
                    recipe.ResolvedClrType = ResolveItemType(typeName);
                    if (recipe.ResolvedClrType == null)
                    {
                        errors.Add($"Recipe '{recipe.Id}' (ClrType) in '{file}' references unknown item type '{typeName}'.");
                    }
                }

                if (recipe.Resources == null || recipe.Resources.Count == 0)
                {
                    errors.Add($"Recipe '{recipe.Id}' in '{file}' must declare at least one resource.");
                }
                else
                {
                    for (var k = 0; k < recipe.Resources.Count; k++)
                    {
                        var res = recipe.Resources[k];
                        if (res == null)
                        {
                            errors.Add($"Recipe '{recipe.Id}' resource #{k} is null.");
                            continue;
                        }

                        if (res.Amount <= 0)
                        {
                            errors.Add($"Recipe '{recipe.Id}' resource #{k} must have positive amount (got {res.Amount}).");
                        }

                        res.ResolvedType = ResolveItemType(res.Type);
                        if (res.ResolvedType == null)
                        {
                            errors.Add($"Recipe '{recipe.Id}' resource #{k} references unknown item type '{res.Type}'.");
                        }
                    }
                }

                recipe.OptionalFlags ??= new RecipeOptionalFlags();

                if (!stagedRecipes.TryAdd(recipe.Id, recipe))
                {
                    errors.Add($"Duplicate recipe id '{recipe.Id}' in '{file}'.");
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(recipe.CraftSystem))
                {
                    if (!stagedRecipesBySystem.TryGetValue(recipe.CraftSystem, out var list))
                    {
                        stagedRecipesBySystem[recipe.CraftSystem] = list = [];
                    }

                    list.Add(recipe);
                }
            }
        }
    }

    private static void CrossValidate(
        Dictionary<string, ArchetypeDef> archetypes,
        Dictionary<string, RecipeDef> recipes,
        Dictionary<string, LootTableDef> lootTables,
        List<string> errors
    )
    {
        foreach (var (_, recipe) in recipes)
        {
            if (recipe.HostKind == RecipeHostKind.Weapon)
            {
                if (!archetypes.TryGetValue(recipe.DefinitionId ?? "", out var def) || def.Kind != ArchetypeKind.Weapon)
                {
                    errors.Add(
                        $"Recipe '{recipe.Id}' references missing or non-Weapon archetype '{recipe.DefinitionId}'."
                    );
                }
            }
            else if (recipe.HostKind == RecipeHostKind.Armor)
            {
                if (!archetypes.TryGetValue(recipe.DefinitionId ?? "", out var def) || def.Kind != ArchetypeKind.Armor)
                {
                    errors.Add(
                        $"Recipe '{recipe.Id}' references missing or non-Armor archetype '{recipe.DefinitionId}'."
                    );
                }
            }
        }

        foreach (var (_, table) in lootTables)
        {
            for (var i = 0; i < table.Entries.Count; i++)
            {
                var entry = table.Entries[i];
                if (entry?.Kind != LootEntryKind.Archetype)
                {
                    continue;
                }

                if (!archetypes.TryGetValue(entry.DefinitionId ?? "", out var def) ||
                    def.Kind is not (ArchetypeKind.Weapon or ArchetypeKind.Armor))
                {
                    errors.Add(
                        $"Loot table '{table.Id}' entry #{i} references missing or non-item archetype '{entry.DefinitionId}'."
                    );
                }
            }
        }

        foreach (var (_, archetype) in archetypes)
        {
            if (archetype.Kind == ArchetypeKind.Creature &&
                !string.IsNullOrEmpty(archetype.BaseStats?.LootTableId) &&
                !lootTables.ContainsKey(archetype.BaseStats.LootTableId))
            {
                errors.Add(
                    $"Creature archetype '{archetype.Id}' references missing lootTableId '{archetype.BaseStats.LootTableId}'."
                );
            }
        }
    }

    private static void LogValidationErrors(List<string> errors)
    {
        for (var i = 0; i < errors.Count; i++)
        {
            logger.Error("Britannia catalog validation error: {ValidationError}", errors[i]);
        }
    }

    private static CatalogLoadResult FailureResult(List<string> errors) =>
        new()
        {
            Success = false,
            Generation = CatalogGeneration,
            ArchetypeCount = _active.Archetypes.Count,
            RecipeCount = _active.Recipes.Count,
            LootTableCount = _active.LootTables.Count,
            ClosedGumps = 0,
            Errors = errors.ToArray()
        };

    private sealed class CatalogSnapshot
    {
        public static readonly CatalogSnapshot Empty = new(
            FrozenDictionary<string, ArchetypeDef>.Empty,
            FrozenDictionary<string, RecipeDef>.Empty,
            FrozenDictionary<string, IReadOnlyList<RecipeDef>>.Empty,
            FrozenDictionary<string, LootTableDef>.Empty,
            FrozenDictionary<string, IReadOnlyList<LootTableDef>>.Empty
        );

        public CatalogSnapshot(
            FrozenDictionary<string, ArchetypeDef> archetypes,
            FrozenDictionary<string, RecipeDef> recipes,
            FrozenDictionary<string, IReadOnlyList<RecipeDef>> recipesByCraftSystem,
            FrozenDictionary<string, LootTableDef> lootTables,
            FrozenDictionary<string, IReadOnlyList<LootTableDef>> lootTablesByCreatureType
        )
        {
            Archetypes = archetypes;
            Recipes = recipes;
            RecipesByCraftSystem = recipesByCraftSystem;
            LootTables = lootTables;
            LootTablesByCreatureType = lootTablesByCreatureType;
        }

        public FrozenDictionary<string, ArchetypeDef> Archetypes { get; }
        public FrozenDictionary<string, RecipeDef> Recipes { get; }
        public FrozenDictionary<string, IReadOnlyList<RecipeDef>> RecipesByCraftSystem { get; }
        public FrozenDictionary<string, LootTableDef> LootTables { get; }
        public FrozenDictionary<string, IReadOnlyList<LootTableDef>> LootTablesByCreatureType { get; }
    }
}
