using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModernUO.Serialization;
using Server;
using Server.Engines.Craft;
using Server.Engines.DataDriven;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Tests;
using Xunit;

namespace UOContent.Tests;

[Collection("Sequential UOContent Tests")]
public partial class DataDrivenCatalogTests : IDisposable
{
    private readonly MobileTestHarness _harness = new();

    public DataDrivenCatalogTests()
    {
        EnsureDefaultCatalogLoaded();
    }

    public void Dispose()
    {
        _harness.Dispose();
        EnsureDefaultCatalogLoaded();
    }

    private static void EnsureDefaultCatalogLoaded()
    {
        var result = BritanniaDataCatalog.TryReload(BritanniaDataCatalog.DefaultDataRoot);
        Assert.True(result.Success, string.Join("; ", result.Errors));

        if (Server.Engines.Craft.DefBlacksmithy.CraftSystem == null)
        {
            Server.Engines.Craft.DefBlacksmithy.Initialize();
        }

        if (DefTinkering.CraftSystem == null)
        {
            DefTinkering.Initialize();
        }
    }

    private static List<T> FindAllItems<T>(Container container) where T : Item
    {
        var results = new List<T>();
        if (container == null)
        {
            return results;
        }

        foreach (var item in container.FindItemsByType<T>())
        {
            results.Add(item);
        }

        return results;
    }

    private PlayerMobile CreateCrafterNearForge(out SmithHammer hammer)
    {
        var location = new Point3D(1420, 1690, 0);
        var player = _harness.NewPlayer();
        player.MoveToWorld(location, Map.Felucca);

        if (player.Backpack == null)
        {
            player.AddItem(new Backpack());
        }

        var anvil = _harness.TrackItem(new AnvilEastAddon());
        var forge = _harness.TrackItem(new SmallForgeAddon());
        anvil.MoveToWorld(location, Map.Felucca);
        forge.MoveToWorld(location, Map.Felucca);

        player.Skills.Blacksmith.Base = 100.0;
        player.Skills.Mining.Base = 100.0;
        player.Skills.ArmsLore.Base = 100.0;

        hammer = _harness.TrackItem(new SmithHammer { UsesRemaining = 50 });
        player.Backpack.AddItem(hammer);

        return player;
    }

    private static void WriteCatalog(string root, string archetypesJson, string recipesJson, string lootJson)
    {
        var archDir = Path.Combine(root, "archetypes");
        var recDir = Path.Combine(root, "recipes");
        var lootDir = Path.Combine(root, "loot");

        Directory.CreateDirectory(archDir);
        Directory.CreateDirectory(recDir);
        Directory.CreateDirectory(lootDir);

        File.WriteAllText(Path.Combine(archDir, "sample_archetypes.json"), archetypesJson);
        File.WriteAllText(Path.Combine(recDir, "sample_recipes.json"), recipesJson);
        File.WriteAllText(Path.Combine(lootDir, "sample_loot.json"), lootJson);
    }

    private static string ReadDefaultFile(string relativePath) =>
        File.ReadAllText(Path.Combine(BritanniaDataCatalog.DefaultDataRoot, relativePath));

    private static T RoundTripSerialize<T>(T original, Func<Serial, T> factory) where T : ISerializable
    {
        var writer = new BufferWriter(true);
        original.Serialize(writer);
        var bytes = writer.Buffer.AsSpan(0, (int)writer.Position).ToArray();
        var reader = new BufferReader(bytes);
        var restored = factory(original.Serial);
        restored.Deserialize(reader);
        Assert.Equal(writer.Position, reader.Position);
        return restored;
    }

    [Fact]
    public void Stage1ConfigureAndStage2CraftSystemConstructor_AutoInjectsRecipesWithoutManualReload()
    {
        BritanniaDataCatalog.Configure();

        Assert.True(BritanniaDataCatalog.ArchetypeCount >= 5);
        Assert.True(BritanniaDataCatalog.RecipeCount >= 5);
        Assert.True(BritanniaDataCatalog.LootTableCount >= 1);

        // Fresh CraftSystem subclass named DefBlacksmithy exercises Stage 2 constructor injection directly.
        var freshBlacksmithy = new DefBlacksmithy();

        var greatsword = freshBlacksmithy.CraftItems.FirstOrDefault(
            static ci => ci.DataDrivenRecipeId == "recipe_britannia_runic_greatsword"
        );
        var dirk = freshBlacksmithy.CraftItems.FirstOrDefault(
            static ci => ci.DataDrivenRecipeId == "recipe_britannia_iron_dirk"
        );
        var cuirass = freshBlacksmithy.CraftItems.FirstOrDefault(
            static ci => ci.DataDrivenRecipeId == "recipe_britannia_obsidian_cuirass"
        );

        Assert.NotNull(greatsword);
        Assert.NotNull(dirk);
        Assert.NotNull(cuirass);

        Assert.Equal("britannia_runic_greatsword", greatsword.DataDrivenDefinitionId);
        Assert.Equal("britannia_iron_dirk", dirk.DataDrivenDefinitionId);
        Assert.Equal("britannia_obsidian_cuirass", cuirass.DataDrivenDefinitionId);

        // Distinct ItemIds reused via 4-arg ctor without dummy instantiation of shared host type.
        Assert.Equal(typeof(DataDrivenWeapon), greatsword.ItemType);
        Assert.Equal(typeof(DataDrivenWeapon), dirk.ItemType);
        Assert.Equal(5049, greatsword.ItemId);
        Assert.Equal(3922, dirk.ItemId);
        Assert.Equal(5141, cuirass.ItemId);

        Assert.NotNull(dirk.CustomFactory);
        var minted = _harness.TrackItem(dirk.CustomFactory());
        var weapon = Assert.IsType<DataDrivenWeapon>(minted);
        Assert.Equal("britannia_iron_dirk", weapon.DefinitionId);
        Assert.Equal(3922, weapon.ItemID);
    }

    [Fact]
    public void MultiRecipeSharedHost_EnhanceAndResmeltMatchByDefinitionIdAndCapByMintProvenance()
    {
        var system = Server.Engines.Craft.DefBlacksmithy.CraftSystem;
        var player = CreateCrafterNearForge(out var hammer);

        // Confirm legacy type-keyed SearchFor(Type) fails closed for shared DataDriven* hosts,
        // even though the 20-ingot greatsword precedes the 4-ingot dirk in CraftItems.
        Assert.Null(system.CraftItems.SearchFor(typeof(DataDrivenWeapon)));
        Assert.Null(system.CraftItems.SearchFor(typeof(DataDrivenArmor)));

        var greatswordIndex = system.CraftItems.FindIndex(
            static ci => ci.DataDrivenRecipeId == "recipe_britannia_runic_greatsword"
        );
        var dirkIndex = system.CraftItems.FindIndex(
            static ci => ci.DataDrivenRecipeId == "recipe_britannia_iron_dirk"
        );
        Assert.True(greatswordIndex >= 0 && dirkIndex > greatswordIndex);
        Assert.Equal(20, system.CraftItems[greatswordIndex].Resources[0].Amount);

        var dirkRecipe = system.CraftItems[dirkIndex];
        Assert.Equal(4, dirkRecipe.Resources[0].Amount);

        // Craft the 4-ingot dirk.
        player.Backpack.AddItem(new IronIngot(4));
        dirkRecipe.CompleteCraft(1, false, player, system, typeof(IronIngot), hammer, null);

        var dirk = player.Backpack.FindItemByType<DataDrivenWeapon>();
        Assert.NotNull(dirk);
        Assert.True(dirk.PlayerConstructed);
        Assert.Equal("britannia_iron_dirk", dirk.DefinitionId);
        Assert.Equal("recipe_britannia_iron_dirk", dirk.CraftedRecipeId);
        Assert.Equal(4, dirk.CraftedPrimaryResourceAmount);
        Assert.Equal(0, player.Backpack.GetAmount(typeof(IronIngot)));

        // SearchForItem resolves strictly to the 4-ingot dirk, never the 20-ingot greatsword.
        var matched = system.SearchForItem(dirk);
        Assert.Same(dirkRecipe, matched);

        // Enhance with 4 DullCopper ingots (insufficient for 20-ingot greatsword) must not fail with NoResources.
        player.Backpack.AddItem(new DullCopperIngot(4));
        TextDefinition enhanceMsg = null;
        var enhanceResult = Enhance.Invoke(
            player,
            system,
            hammer,
            dirk,
            CraftResource.DullCopper,
            typeof(DullCopperIngot),
            ref enhanceMsg
        );
        Assert.NotEqual(EnhanceResult.NoResources, enhanceResult);
        Assert.NotEqual(EnhanceResult.BadItem, enhanceResult);

        // Craft a fresh 4-ingot dirk and resmelt it: refund must be 2 ingots (4 / 2), NEVER 10 (20 / 2).
        player.Backpack.AddItem(new IronIngot(4));
        dirkRecipe.CompleteCraft(1, false, player, system, typeof(IronIngot), hammer, null);
        var dirkToSmelt = FindAllItems<DataDrivenWeapon>(player.Backpack)
            .First(static w => w.Resource == CraftResource.Iron);

        var smeltResult = Resmelt.TryResmelt(system, player, dirkToSmelt, dirkToSmelt.Resource);
        Assert.Equal(SmeltResult.Success, smeltResult);
        Assert.True(dirkToSmelt.Deleted);
        Assert.Equal(2, player.Backpack.GetAmount(typeof(IronIngot)));

        // Now test post-craft JSON recipe cost inflation (4 -> 20 ingots) + reload:
        // Mint-time provenance (CraftedPrimaryResourceAmount == 4) must STILL cap refund at 2 ingots!
        player.Backpack.ConsumeTotal(typeof(IronIngot), player.Backpack.GetAmount(typeof(IronIngot)));
        player.Backpack.AddItem(new IronIngot(4));
        dirkRecipe.CompleteCraft(1, false, player, system, typeof(IronIngot), hammer, null);
        var mintedBeforeReload = FindAllItems<DataDrivenWeapon>(player.Backpack)
            .First(static w => !w.Deleted && w.Resource == CraftResource.Iron);
        Assert.Equal(4, mintedBeforeReload.CraftedPrimaryResourceAmount);

        using var tempDir = new TempDirectory("britannia-provenance");
        var inflatedRecipes = ReadDefaultFile(Path.Combine("recipes", "sample_recipes.json"))
            .Replace("\"amount\": 4", "\"amount\": 20", StringComparison.Ordinal);
        WriteCatalog(
            tempDir.Path,
            ReadDefaultFile(Path.Combine("archetypes", "sample_archetypes.json")),
            inflatedRecipes,
            ReadDefaultFile(Path.Combine("loot", "sample_loot.json"))
        );

        var reloadResult = BritanniaDataCatalog.TryReload(tempDir.Path);
        Assert.True(reloadResult.Success);

        var reloadedDirkRecipe = system.CraftItems.First(static ci => ci.DataDrivenRecipeId == "recipe_britannia_iron_dirk");
        Assert.Equal(20, reloadedDirkRecipe.Resources[0].Amount);

        var postReloadSmelt = Resmelt.TryResmelt(system, player, mintedBeforeReload, mintedBeforeReload.Resource);
        Assert.Equal(SmeltResult.Success, postReloadSmelt);
        Assert.Equal(2, player.Backpack.GetAmount(typeof(IronIngot)));
    }

    [Fact]
    public void UncraftedOrDisallowedFlags_FailClosedOnResmeltEnhanceAndScissor()
    {
        var system = Server.Engines.Craft.DefBlacksmithy.CraftSystem;
        var player = CreateCrafterNearForge(out var hammer);

        // 1. Uncrafted looted weapon with zero provenance fails closed on resmelt.
        var lootedDirk = _harness.TrackItem(new DataDrivenWeapon("britannia_iron_dirk"));
        player.Backpack.AddItem(lootedDirk);
        Assert.False(lootedDirk.PlayerConstructed);
        Assert.Equal(0, lootedDirk.CraftedPrimaryResourceAmount);
        Assert.Equal(SmeltResult.Invalid, Resmelt.TryResmelt(system, player, lootedDirk, lootedDirk.Resource));
        Assert.False(lootedDirk.Deleted);

        // 2. Crafted weapon with canEnhance=false and canResmelt=false fails closed on both.
        var ceremonialRecipe = system.CraftItems.First(
            static ci => ci.DataDrivenRecipeId == "recipe_britannia_ceremonial_blade"
        );
        Assert.False(ceremonialRecipe.CanEnhance);
        Assert.False(ceremonialRecipe.CanResmelt);

        player.Backpack.AddItem(new IronIngot(8));
        ceremonialRecipe.CompleteCraft(1, false, player, system, typeof(IronIngot), hammer, null);
        var ceremonial = FindAllItems<DataDrivenWeapon>(player.Backpack)
            .First(static w => w.DefinitionId == "britannia_ceremonial_blade");

        Assert.Equal(SmeltResult.Invalid, Resmelt.TryResmelt(system, player, ceremonial, ceremonial.Resource));

        player.Backpack.AddItem(new DullCopperIngot(20));
        TextDefinition enhanceMsg = null;
        var enhanceRes = Enhance.Invoke(
            player,
            system,
            hammer,
            ceremonial,
            CraftResource.DullCopper,
            typeof(DullCopperIngot),
            ref enhanceMsg
        );
        Assert.Equal(EnhanceResult.BadItem, enhanceRes);

        // 3. Unlisted DataDrivenWeapon fails closed (never falls back to SearchFor(typeof(DataDrivenWeapon))).
        var unlisted = _harness.TrackItem(new DataDrivenWeapon("unlisted_boss_blade"));
        player.Backpack.AddItem(unlisted);
        Assert.Null(system.SearchForItem(unlisted));
        Assert.Equal(EnhanceResult.BadItem, Enhance.Invoke(player, system, hammer, unlisted, CraftResource.DullCopper, typeof(DullCopperIngot), ref enhanceMsg));
        Assert.Equal(SmeltResult.Invalid, Resmelt.TryResmelt(system, player, unlisted, unlisted.Resource));

        // 4. DataDrivenArmor explicit IScissorable.Scissor fails closed against BaseArmor.Scissor CLR lookup.
        var armor = _harness.TrackItem(new DataDrivenArmor("britannia_obsidian_cuirass"));
        var scissors = _harness.TrackItem(new Scissors());
        player.Backpack.AddItem(armor);
        player.Backpack.AddItem(scissors);
        Assert.False(((IScissorable)armor).Scissor(player, scissors));
        Assert.False(armor.Deleted);
    }

    [Fact]
    public void SalvageBag_RespectsDataDrivenDefinitionIdMintProvenanceAndFailClosedRules()
    {
        var system = Server.Engines.Craft.DefBlacksmithy.CraftSystem;
        var player = CreateCrafterNearForge(out var hammer);
        var bag = _harness.TrackItem(new SalvageBag());
        player.Backpack.AddItem(bag);

        // Legacy CraftItems.SearchFor(Type) must fail closed for shared DataDriven* host types.
        Assert.Null(system.CraftItems.SearchFor(typeof(DataDrivenWeapon)));
        Assert.Null(system.CraftItems.SearchFor(typeof(DataDrivenArmor)));

        // 1. Uncrafted DataDrivenWeapon fails closed (never mints free ingots or reports resmeltable).
        var uncraftedDirk = _harness.TrackItem(new DataDrivenWeapon("britannia_iron_dirk"));
        bag.DropItem(uncraftedDirk);
        Assert.False(bag.HasResmeltables());
        Assert.False(bag.TryResmeltItem(player, uncraftedDirk, uncraftedDirk.Resource));
        Assert.False(uncraftedDirk.Deleted);
        Assert.Equal(0, player.Backpack.GetAmount(typeof(IronIngot)));

        // 2. Crafted non-resmeltable recipe (canResmelt=false) fails closed.
        var ceremonialRecipe = system.CraftItems.First(
            static ci => ci.DataDrivenRecipeId == "recipe_britannia_ceremonial_blade"
        );
        player.Backpack.AddItem(new IronIngot(8));
        ceremonialRecipe.CompleteCraft(1, false, player, system, typeof(IronIngot), hammer, null);
        var ceremonial = FindAllItems<DataDrivenWeapon>(player.Backpack)
            .First(static w => w.DefinitionId == "britannia_ceremonial_blade");
        bag.DropItem(ceremonial);
        Assert.False(bag.HasResmeltables());
        Assert.False(bag.TryResmeltItem(player, ceremonial, ceremonial.Resource));
        Assert.False(ceremonial.Deleted);

        // 3. Crafted 4-ingot dirk salvages for <= 2 ingots (NEVER 10/14 from the 20-ingot greatsword recipe).
        var dirkRecipe = system.CraftItems.First(static ci => ci.DataDrivenRecipeId == "recipe_britannia_iron_dirk");
        player.Backpack.AddItem(new IronIngot(4));
        dirkRecipe.CompleteCraft(1, false, player, system, typeof(IronIngot), hammer, null);
        var craftedDirk = FindAllItems<DataDrivenWeapon>(player.Backpack)
            .First(static w => w.DefinitionId == "britannia_iron_dirk");
        bag.DropItem(craftedDirk);
        Assert.True(bag.HasResmeltables());
        Assert.True(bag.TryResmeltItem(player, craftedDirk, craftedDirk.Resource));
        Assert.True(craftedDirk.Deleted);
        Assert.Equal(2, player.Backpack.GetAmount(typeof(IronIngot)));

        // 4. Post-craft recipe cost inflation (4 -> 20 ingots) + reload STILL caps SalvageBag refund at 2 ingots.
        player.Backpack.ConsumeTotal(typeof(IronIngot), player.Backpack.GetAmount(typeof(IronIngot)));
        player.Backpack.AddItem(new IronIngot(4));
        dirkRecipe.CompleteCraft(1, false, player, system, typeof(IronIngot), hammer, null);
        var preReloadDirk = FindAllItems<DataDrivenWeapon>(player.Backpack)
            .First(static w => !w.Deleted && w.DefinitionId == "britannia_iron_dirk");
        bag.DropItem(preReloadDirk);

        using var tempDir = new TempDirectory("britannia-salvage-provenance");
        var inflatedRecipes = ReadDefaultFile(Path.Combine("recipes", "sample_recipes.json"))
            .Replace("\"amount\": 4", "\"amount\": 20", StringComparison.Ordinal);
        WriteCatalog(
            tempDir.Path,
            ReadDefaultFile(Path.Combine("archetypes", "sample_archetypes.json")),
            inflatedRecipes,
            ReadDefaultFile(Path.Combine("loot", "sample_loot.json"))
        );

        Assert.True(BritanniaDataCatalog.TryReload(tempDir.Path).Success);
        Assert.True(bag.TryResmeltItem(player, preReloadDirk, preReloadDirk.Resource));
        Assert.True(preReloadDirk.Deleted);
        Assert.Equal(2, player.Backpack.GetAmount(typeof(IronIngot)));
    }

    [Fact]
    public void InFlightCraftTimer_InvalidatedAcrossReload_DoesNotCompleteOrConsumeResources()
    {
        using var wheel = new TimerWheelScope();
        var system = Server.Engines.Craft.DefBlacksmithy.CraftSystem;
        var player = CreateCrafterNearForge(out var hammer);

        var dirkRecipe = system.CraftItems.First(static ci => ci.DataDrivenRecipeId == "recipe_britannia_iron_dirk");
        player.Backpack.AddItem(new IronIngot(4));

        // Start delayed craft timer.
        dirkRecipe.Craft(player, system, typeof(IronIngot), hammer);
        Assert.False(player.CanBeginAction<CraftSystem>());

        // Reload catalog while craft timer is still in flight.
        var reload = BritanniaDataCatalog.TryReload();
        Assert.True(reload.Success);
        Assert.True(dirkRecipe.IsStaleDataDriven());

        // Advance timer wheel past craft duration.
        TimerWheelScope.RunFor(10_000);

        // Old-generation timer must have cancelled cleanly without consuming ingots or spawning an item.
        Assert.Equal(4, player.Backpack.GetAmount(typeof(IronIngot)));
        Assert.Null(player.Backpack.FindItemByType<DataDrivenWeapon>());
        Assert.True(player.CanBeginAction<CraftSystem>());

        // Direct CompleteCraft on stale CraftItem (e.g. from delayed gump) must also fail closed.
        dirkRecipe.CompleteCraft(1, false, player, system, typeof(IronIngot), hammer, null);
        Assert.Equal(4, player.Backpack.GetAmount(typeof(IronIngot)));
        Assert.Null(player.Backpack.FindItemByType<DataDrivenWeapon>());
    }

    [Fact]
    public void DoubleReload_IsIdempotentClosesOpenGumpsResetsContextAndRejectsMalformedJsonAtomically()
    {
        var system = Server.Engines.Craft.DefBlacksmithy.CraftSystem;
        var builtInCount = system.CraftItems.Count(static ci => !ci.IsDataDriven);
        var dataDrivenCount = system.CraftItems.Count(static ci => ci.IsDataDriven);
        Assert.True(builtInCount > 0);
        Assert.Equal(4, dataDrivenCount);

        using var session = new ModernProtocolTestSession();
        var player = session.Player;
        if (player.Backpack == null)
        {
            player.AddItem(new Backpack());
        }

        var hammer = session.TrackItem(new SmithHammer { UsesRemaining = 20 });
        player.Backpack.AddItem(hammer);

        var dirkRecipe = system.CraftItems.First(static ci => ci.DataDrivenRecipeId == "recipe_britannia_iron_dirk");
        var context = system.GetContext(player);
        context.OnMade(dirkRecipe);
        context.LastGroupIndex = system.CraftGroups.Count - 1;
        Assert.Same(dirkRecipe, context.LastMade);

        player.SendGump(new CraftGump(player, system, hammer, null));
        player.SendGump(new CraftGumpItem(player, system, dirkRecipe, hammer));
        Assert.True(player.HasGump<CraftGump>());
        Assert.True(player.HasGump<CraftGumpItem>());

        var genBefore = BritanniaDataCatalog.CatalogGeneration;
        var reload1 = BritanniaDataCatalog.TryReload();
        Assert.True(reload1.Success);
        Assert.Equal(genBefore + 1, BritanniaDataCatalog.CatalogGeneration);

        // Open CraftGump/CraftGumpItem closed and CraftContext reset.
        Assert.False(player.HasGump<CraftGump>());
        Assert.False(player.HasGump<CraftGumpItem>());
        Assert.Equal(-1, context.LastGroupIndex);
        Assert.Null(context.LastMade);

        // Second reload is completely idempotent: built-in count unchanged, no duplicate data-driven entries.
        var reload2 = BritanniaDataCatalog.TryReload();
        Assert.True(reload2.Success);
        Assert.Equal(genBefore + 2, BritanniaDataCatalog.CatalogGeneration);
        Assert.Equal(builtInCount, system.CraftItems.Count(static ci => !ci.IsDataDriven));
        Assert.Equal(dataDrivenCount, system.CraftItems.Count(static ci => ci.IsDataDriven));

        var genStable = BritanniaDataCatalog.CatalogGeneration;

        // Atomic rejection 1: malformed JSON syntax.
        using (var badSyntaxDir = new TempDirectory("britannia-bad-syntax"))
        {
            WriteCatalog(badSyntaxDir.Path, "{ not valid json", "{}", "{}");
            var failed = BritanniaDataCatalog.TryReload(badSyntaxDir.Path);
            Assert.False(failed.Success);
            Assert.NotEmpty(failed.Errors);
            Assert.Equal(genStable, BritanniaDataCatalog.CatalogGeneration);
            Assert.Equal(dataDrivenCount, system.CraftItems.Count(static ci => ci.IsDataDriven));
        }

        // Atomic rejection 2: dangling recipe -> archetype reference.
        using (var danglingDir = new TempDirectory("britannia-dangling"))
        {
            var badRecipes = ReadDefaultFile(Path.Combine("recipes", "sample_recipes.json"))
                .Replace("britannia_iron_dirk", "nonexistent_archetype_id", StringComparison.Ordinal);
            WriteCatalog(
                danglingDir.Path,
                ReadDefaultFile(Path.Combine("archetypes", "sample_archetypes.json")),
                badRecipes,
                ReadDefaultFile(Path.Combine("loot", "sample_loot.json"))
            );
            var failed = BritanniaDataCatalog.TryReload(danglingDir.Path);
            Assert.False(failed.Success);
            Assert.Contains(failed.Errors, static e => e.Contains("nonexistent_archetype_id", StringComparison.Ordinal));
            Assert.Equal(genStable, BritanniaDataCatalog.CatalogGeneration);
            Assert.True(BritanniaDataCatalog.TryGetArchetype("britannia_iron_dirk", out _));
        }

        // Atomic rejection 3: unsupported schemaVersion.
        using (var badVersionDir = new TempDirectory("britannia-bad-version"))
        {
            var badArch = ReadDefaultFile(Path.Combine("archetypes", "sample_archetypes.json"))
                .Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99", StringComparison.Ordinal);
            WriteCatalog(
                badVersionDir.Path,
                badArch,
                ReadDefaultFile(Path.Combine("recipes", "sample_recipes.json")),
                ReadDefaultFile(Path.Combine("loot", "sample_loot.json"))
            );
            var failed = BritanniaDataCatalog.TryReload(badVersionDir.Path);
            Assert.False(failed.Success);
            Assert.Contains(failed.Errors, static e => e.Contains("schemaVersion", StringComparison.Ordinal));
            Assert.Equal(genStable, BritanniaDataCatalog.CatalogGeneration);
        }
    }

    [Fact]
    public void SerializationGeneratorRoundTrip_PreservesWeaponArmorCreatureAndTransientSubclass()
    {
        var weapon = _harness.TrackItem(new DataDrivenWeapon("britannia_runic_greatsword"));
        weapon.SetCraftingProvenance("recipe_britannia_runic_greatsword", 20);
        weapon.Attributes.WeaponDamage = 42;

        var restoredWeapon = _harness.TrackItem(RoundTripSerialize(weapon, static s => new DataDrivenWeapon(s)));
        Assert.Equal("britannia_runic_greatsword", restoredWeapon.DefinitionId);
        Assert.Equal("recipe_britannia_runic_greatsword", restoredWeapon.CraftedRecipeId);
        Assert.Equal(20, restoredWeapon.CraftedPrimaryResourceAmount);
        Assert.Equal(42, restoredWeapon.Attributes.WeaponDamage);
        Assert.Equal("Britannia Runic Greatsword", restoredWeapon.DefaultName);

        var armor = _harness.TrackItem(new DataDrivenArmor("britannia_obsidian_cuirass"));
        armor.SetCraftingProvenance("recipe_britannia_obsidian_cuirass", 24);
        armor.FireBonus = 9;

        var restoredArmor = _harness.TrackItem(RoundTripSerialize(armor, static s => new DataDrivenArmor(s)));
        Assert.Equal("britannia_obsidian_cuirass", restoredArmor.DefinitionId);
        Assert.Equal("recipe_britannia_obsidian_cuirass", restoredArmor.CraftedRecipeId);
        Assert.Equal(24, restoredArmor.CraftedPrimaryResourceAmount);
        Assert.Equal(9, restoredArmor.FireBonus);
        Assert.Equal(ArmorMaterialType.Plate, restoredArmor.MaterialType);

        var creature = _harness.Track(new DataDrivenCreature("britannia_ash_raider"));
        var baseHitsMax = creature.HitsMax;
        var baseDamageMax = creature.DamageMax;
        creature.ApplyScaling(2.0, 1.5, 3);

        Assert.Equal(3, creature.ScalingTier);
        Assert.True(creature.HitsMax > baseHitsMax);
        Assert.True(creature.DamageMax > baseDamageMax);

        var restoredCreature = _harness.Track(RoundTripSerialize(creature, static s => new DataDrivenCreature(s)));
        Assert.Equal("britannia_ash_raider", restoredCreature.DefinitionId);
        Assert.Equal(3, restoredCreature.ScalingTier);
        Assert.Equal(2.0, restoredCreature.HpScale, 3);
        Assert.Equal(1.5, restoredCreature.DamageScale, 3);
        Assert.Equal("britannia_ash_raider_loot", restoredCreature.LootTableId);

        // Verify non-sealed DataDrivenCreature subclassing for MOD-036 TransientInstanceCreature pattern.
        var transient = _harness.Track(new TestTransientInstanceCreature("britannia_ash_raider"));
        Assert.True(transient.SkipSerialization);
        Assert.Equal("britannia_ash_raider", transient.DefinitionId);
        transient.ApplyScaling(1.5, 1.25, 2);
        Assert.Equal(2, transient.ScalingTier);
    }

    [Fact]
    public void UnknownDefinitionIdOnDeserialization_DegradesGracefullyWithoutThrowingOrDeleting()
    {
        var unknownWeapon = _harness.TrackItem(new DataDrivenWeapon("removed_legacy_weapon_999"));
        var restoredWeapon = _harness.TrackItem(RoundTripSerialize(unknownWeapon, static s => new DataDrivenWeapon(s)));
        Assert.False(restoredWeapon.Deleted);
        Assert.Equal("removed_legacy_weapon_999", restoredWeapon.DefinitionId);
        Assert.True(restoredWeapon.ItemID > 0);
        Assert.True(restoredWeapon.AosMaxDamage >= restoredWeapon.AosMinDamage);
        Assert.False(string.IsNullOrWhiteSpace(restoredWeapon.DefaultName));

        var unknownArmor = _harness.TrackItem(new DataDrivenArmor("removed_legacy_armor_999"));
        var restoredArmor = _harness.TrackItem(RoundTripSerialize(unknownArmor, static s => new DataDrivenArmor(s)));
        Assert.False(restoredArmor.Deleted);
        Assert.Equal("removed_legacy_armor_999", restoredArmor.DefinitionId);
        Assert.True(restoredArmor.ItemID > 0);
        Assert.True(restoredArmor.ArmorBase > 0);

        var unknownCreature = _harness.Track(new DataDrivenCreature("removed_legacy_creature_999"));
        var restoredCreature = _harness.Track(RoundTripSerialize(unknownCreature, static s => new DataDrivenCreature(s)));
        Assert.False(restoredCreature.Deleted);
        Assert.Equal("removed_legacy_creature_999", restoredCreature.DefinitionId);
        Assert.True(restoredCreature.Body.BodyID > 0);
        Assert.False(string.IsNullOrWhiteSpace(restoredCreature.DefaultName));
    }

    [Fact]
    public void LootTables_WeightedRollsScalingTierMinAndAttachToCreaturesAdditiveGeneration()
    {
        using var tempDir = new TempDirectory("britannia-loot");

        const string deterministicLoot = """
        {
          "schemaVersion": 1,
          "lootTables": [
            {
              "id": "britannia_ash_raider_loot",
              "rollsMin": 2,
              "rollsMax": 2,
              "entries": [
                {
                  "weight": 100,
                  "dropChance": 1.0,
                  "kind": "Archetype",
                  "definitionId": "britannia_iron_dirk",
                  "minAmount": 1,
                  "maxAmount": 1,
                  "scalingTierMin": 0
                }
              ],
              "attachToCreatures": [
                "OrcCaptain"
              ]
            },
            {
              "id": "tier_gated_table",
              "rollsMin": 1,
              "rollsMax": 1,
              "entries": [
                {
                  "weight": 100,
                  "dropChance": 1.0,
                  "kind": "Archetype",
                  "definitionId": "britannia_obsidian_cuirass",
                  "minAmount": 1,
                  "maxAmount": 1,
                  "scalingTierMin": 2
                }
              ],
              "attachToCreatures": []
            }
          ]
        }
        """;

        WriteCatalog(
            tempDir.Path,
            ReadDefaultFile(Path.Combine("archetypes", "sample_archetypes.json")),
            ReadDefaultFile(Path.Combine("recipes", "sample_recipes.json")),
            deterministicLoot
        );

        var reload = BritanniaDataCatalog.TryReload(tempDir.Path);
        Assert.True(reload.Success);

        // 1. scalingTierMin gating.
        Assert.True(BritanniaDataCatalog.TryGetLootTable("tier_gated_table", out var tierTable));
        var lowTierPack = _harness.TrackItem(new Backpack());
        var highTierPack = _harness.TrackItem(new Backpack());
        Assert.Equal(0, LootPack.GenerateDataDrivenTable(tierTable, null, lowTierPack, scalingTier: 0));
        Assert.Empty(lowTierPack.Items);

        Assert.Equal(1, LootPack.GenerateDataDrivenTable(tierTable, null, highTierPack, scalingTier: 2));
        var droppedCuirass = highTierPack.FindItemByType<DataDrivenArmor>();
        Assert.NotNull(droppedCuirass);
        Assert.Equal("britannia_obsidian_cuirass", droppedCuirass.DefinitionId);

        // 2. DataDrivenCreature explicit lootTableId on death loot (spawning: false).
        var raider = _harness.Track(new DataDrivenCreature("britannia_ash_raider"));
        raider.GenerateLoot(false);
        Assert.NotNull(raider.Backpack);
        var raiderDirks = FindAllItems<DataDrivenWeapon>(raider.Backpack);
        Assert.Equal(2, raiderDirks.Count);
        Assert.All(raiderDirks, static d => Assert.Equal("britannia_iron_dirk", d.DefinitionId));

        // 3. Existing BaseCreature (OrcCaptain) receives attachToCreatures additive loot.
        var captain = _harness.Track(new OrcCaptain());
        captain.GenerateLoot(false);
        Assert.NotNull(captain.Backpack);
        var captainDirks = FindAllItems<DataDrivenWeapon>(captain.Backpack);
        Assert.Equal(2, captainDirks.Count);

        // 4. Unattached vanilla creature receives zero data-driven drops.
        var sheep = _harness.Track(new Sheep());
        sheep.GenerateLoot(false);
        var sheepDirk = sheep.Backpack?.FindItemByType<DataDrivenWeapon>();
        Assert.Null(sheepDirk);
    }

    private sealed class DefBlacksmithy : CraftSystem
    {
        public DefBlacksmithy() : base(1, 1, 1.25)
        {
        }

        public override SkillName MainSkill => SkillName.Blacksmith;

        public override double GetChanceAtMin(CraftItem item) => 0.0;

        public override void InitCraftList()
        {
            AddCraft(typeof(Dagger), "Bladed", "dagger", 0.0, 50.0, typeof(IronIngot), "iron ingot", 3);
        }

        public override void PlayCraftEffect(Mobile from)
        {
        }

        public override int PlayEndingEffect(
            Mobile from, bool failed, bool lostMaterial, bool toolBroken, int quality,
            bool makersMark, CraftItem item
        ) => 0;

        public override int CanCraft(Mobile from, BaseTool tool, Type itemType) => 0;
    }

    [SerializationGenerator(0)]
    private sealed partial class TestTransientInstanceCreature : DataDrivenCreature
    {
        public TestTransientInstanceCreature(string definitionId) : base(definitionId)
        {
        }

        public override bool SkipSerialization => true;
    }
}
