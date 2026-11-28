using System;
using Server;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Spells;
using Server.Spells.Druid;
using Server.Tests;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Tests;

[Collection("Sequential UOContent Tests")]
public sealed class DruidMagicAndHorticultureTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public DruidMagicAndHorticultureTests()
    {
        if (SpellRegistry.Types[300] == null)
        {
            Server.Spells.Initializer.Configure();
        }
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void AllSixteenDruidSpellsAreRegisteredAndInstantiable()
    {
        var caster = CreatePlayer();
        Assert.Equal(16, DruidSpellCatalog.Entries.Length);

        for (var i = 0; i < DruidSpellCatalog.Entries.Length; ++i)
        {
            var entry = DruidSpellCatalog.Entries[i];
            var expectedId = 300 + i;
            Assert.Equal(expectedId, entry.SpellId);
            Assert.Equal(SpellbookType.Druid, Spellbook.GetTypeForSpell(expectedId));
            Assert.Equal(entry.SpellType, SpellRegistry.Types[expectedId]);

            var spell = SpellRegistry.NewSpell(expectedId, caster, null);
            Assert.NotNull(spell);
            Assert.IsType(entry.SpellType, spell);
        }
    }

    [Fact]
    public void DruidSpellbookScribesScrollsAndOpensNonEmptyGump()
    {
        var player = CreatePlayer();
        var book = _world.TrackItem(new DruidSpellbook());
        player.Backpack.DropItem(book);

        var satchel = _world.TrackItem(new DruidScrollSatchel(1));
        Assert.Equal(16, satchel.Items.Count);

        var scroll = _world.TrackItem(new VolcanicEruptionScroll());
        player.Backpack.DropItem(scroll);
        Assert.False(book.HasSpell(307));
        Assert.True(book.OnDragDrop(player, scroll));
        Assert.True(book.HasSpell(307));
        Assert.Equal(1, book.SpellCount);

        using var state = PacketTestUtilities.CreateTestNetState();
        state.Account = new MockAccount();
        state.Mobile = player;
        player.NetState = state;
        try
        {
            book.DisplayTo(player);
            var gump = player.FindGump<DruidSpellbookGump>();
            Assert.NotNull(gump);
        }
        finally
        {
            while (player.CloseGump<BaseGump>())
            {
            }

            player.NetState = null;
            state.Mobile = null;
        }
    }

    [Fact]
    public void OmniMagisAndUltimateSpellbooksCarryExactStatsAndMultiSchoolSupport()
    {
        var player = CreatePlayer();

        var ultimate = _world.TrackItem(new UltimateSpellbook());
        Assert.Equal(LootType.Blessed, ultimate.LootType);
        Assert.Equal(64, ultimate.SpellCount);
        Assert.Equal(3, ultimate.Attributes.CastRecovery);
        Assert.Equal(2, ultimate.Attributes.CastSpeed);
        Assert.Equal(15, ultimate.Attributes.BonusInt);
        Assert.Equal(20, ultimate.Attributes.LowerManaCost);
        Assert.Equal(100, ultimate.Attributes.LowerRegCost);
        Assert.Equal(200, ultimate.Attributes.Luck);
        Assert.Equal(15, ultimate.Attributes.BonusMana);
        Assert.Equal(6, ultimate.Attributes.RegenMana);
        Assert.Equal(20, ultimate.Attributes.SpellDamage);

        var omni = _world.TrackItem(new OmniMagisSpellbook());
        Assert.Equal(LootType.Blessed, omni.LootType);
        Assert.Equal(20, omni.Attributes.SpellDamage);
        Assert.Equal(100, omni.Attributes.LowerRegCost);

        // Place OmniMagisSpellbook inside a blessed sub-bag inside backpack to verify blessed-bag lookup.
        var blessedBag = _world.TrackItem(new Bag { LootType = LootType.Blessed });
        blessedBag.DropItem(omni);
        player.Backpack.DropItem(blessedBag);

        Assert.Same(omni, Spellbook.Find(player, 31));  // Magery Recall
        Assert.Same(omni, Spellbook.Find(player, 112)); // Necro Vampiric Embrace
        Assert.Same(omni, Spellbook.Find(player, 209)); // Chivalry Sacred Journey
        Assert.Same(omni, Spellbook.Find(player, 307)); // Druid Volcanic Eruption
        Assert.Same(omni, Spellbook.Find(player, 401)); // Bushido Confidence
        Assert.Same(omni, Spellbook.Find(player, 506)); // Ninjitsu Shadowjump
    }

    [Fact]
    public void CastSpellCommandResolvesAllSchoolsAndTypoAliases()
    {
        Assert.True(CastSpellCommand.TryResolveSpellId("volcaniceruption", out var volcanicId));
        Assert.Equal(307, volcanicId);

        Assert.True(CastSpellCommand.TryResolveSpellId("volcanicerruption", out var typoId));
        Assert.Equal(307, typoId);

        Assert.True(CastSpellCommand.TryResolveSpellId("Nature's Passage", out var passageId));
        Assert.Equal(312, passageId);

        Assert.True(CastSpellCommand.TryResolveSpellId("mushroomgateway", out var gateId));
        Assert.Equal(313, gateId);

        Assert.True(CastSpellCommand.TryResolveSpellId("mark", out var markId));
        Assert.Equal(44, markId);
    }

    [Fact]
    public void DruidReagentsAreStackableWeightlessFriendlyBaseReagents()
    {
        var water = _world.TrackItem(new SpringWater(50));
        var wood = _world.TrackItem(new PetrifiedWood(50));
        var angel = _world.TrackItem(new DestroyingAngel(50));

        Assert.IsAssignableFrom<BaseReagent>(water);
        Assert.IsAssignableFrom<BaseReagent>(wood);
        Assert.IsAssignableFrom<BaseReagent>(angel);
        Assert.Equal(50, water.Amount);
        Assert.Equal(50, wood.Amount);
        Assert.Equal(50, angel.Amount);
    }

    [Fact]
    public void ReagentPlanterPotGrowsWatersFertilizesAndHarvestsAllThirteenReagents()
    {
        var player = CreatePlayer();
        var start = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

        foreach (var spec in ReagentSeedCatalog.All)
        {
            var pot = _world.TrackItem(new ReagentPlanterPot());
            var seed = _world.TrackItem(new ReagentSeed(spec.Kind, 1));
            player.Backpack.DropItem(pot);
            player.Backpack.DropItem(seed);

            Assert.True(pot.TryPlant(player, seed, start));
            Assert.Equal(ReagentGrowthStage.Seedling, pot.GetStage(start));
            Assert.False(pot.CanHarvest(start));

            // Water + fertile dirt accelerate growth below 60 minutes.
            var water = _world.TrackItem(new Pitcher(BeverageType.Water));
            var dirt = _world.TrackItem(new FertileDirt(5));
            player.Backpack.DropItem(water);
            player.Backpack.DropItem(dirt);

            Assert.True(pot.TryWater(player, water, start));
            Assert.True(pot.TryApplyFertileDirt(player, dirt, start));
            Assert.True(pot.EffectiveGrowthDuration < ReagentPlanterPot.BaseGrowthDuration);

            var matureAt = start + pot.EffectiveGrowthDuration + TimeSpan.FromMinutes(1);
            Assert.Equal(ReagentGrowthStage.Mature, pot.GetStage(matureAt));
            Assert.True(pot.CanHarvest(matureAt));

            var yield = pot.TryHarvest(player, matureAt, out _);
            Assert.InRange(yield, ReagentPlanterPot.MinBaseYield, (int)Math.Round(ReagentPlanterPot.MaxBaseYield * 1.25));
            Assert.True(player.Backpack.GetAmount(spec.ReagentType) >= yield);
            Assert.False(pot.CanHarvest(matureAt + TimeSpan.FromMinutes(30)));
            Assert.True(pot.CanHarvest(matureAt + ReagentPlanterPot.HarvestCooldown + TimeSpan.FromMinutes(1)));
        }
    }

    [Fact]
    public void ReagentPlanterPotResetsAfterTenHarvestsAndRoundTripsSerialization()
    {
        var player = CreatePlayer();
        var pot = _world.TrackItem(new ReagentPlanterPot());
        var seed = _world.TrackItem(new ReagentSeed(ReagentSeedKind.Nightshade, 1));
        player.Backpack.DropItem(pot);
        player.Backpack.DropItem(seed);

        var t = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(pot.TryPlant(player, seed, t));

        // Round-trip serialization mid-growth
        var writer = new BufferWriter(true);
        pot.Serialize(writer);
        var buffer = new byte[writer.Position];
        writer.Buffer.AsSpan(0, (int)writer.Position).CopyTo(buffer);

        var copy = _world.TrackItem(new ReagentPlanterPot());
        var reader = new BufferReader(buffer);
        copy.Deserialize(reader);
        Assert.Equal(buffer.Length, reader.Position);

        Assert.True(copy.HasSeed);
        Assert.Equal(ReagentSeedKind.Nightshade, copy.SeedKind);
        Assert.Equal(ReagentPlanterPot.TotalHarvestsPerPlanting, copy.HarvestsRemaining);

        // Drain all 10 harvests
        t += ReagentPlanterPot.BaseGrowthDuration + TimeSpan.FromMinutes(1);
        for (var i = 0; i < ReagentPlanterPot.TotalHarvestsPerPlanting; ++i)
        {
            var amount = pot.TryHarvest(player, t, out _);
            Assert.InRange(amount, ReagentPlanterPot.MinBaseYield, ReagentPlanterPot.MaxBaseYield);
            t += ReagentPlanterPot.HarvestCooldown + TimeSpan.FromMinutes(1);
        }

        Assert.False(pot.HasSeed);
        Assert.Equal(ReagentGrowthStage.Empty, pot.GetStage(t));
    }

    private PlayerMobile CreatePlayer()
    {
        var player = _world.NewPlayer();
        player.AddItem(new Backpack());
        player.MoveToWorld(new Point3D(1820, 2825, 0), Map.Trammel);
        return player;
    }
}
