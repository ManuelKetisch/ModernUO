using System;
using System.Buffers;
using System.Linq;
using Server;
using Server.Engines.Atlas;
using Server.Engines.Harvest;
using Server.Items;
using Server.Mobiles;
using Server.Targeting;
using Server.Tests;
using Xunit;

namespace UOContent.Tests;

[Collection("Sequential UOContent Tests")]
public sealed class AtlasDiscoveryTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void AtlasRecordsConfirmedOreAndWoodPerCharacterAndFacet()
    {
        var player = _world.NewPlayer();
        var other = _world.NewPlayer();
        var ore = Mining.System.OreAndStone;
        var lumber = Lumberjacking.System.GetDefinition();
        var target = new Point3D(800, 900, 0);

        AtlasDiscoveries.Record(player, ore, Map.Trammel, target, typeof(GoldOre));
        AtlasDiscoveries.Record(player, ore, Map.Trammel, new Point3D(801, 901, 0), typeof(GoldOre));
        AtlasDiscoveries.Record(player, ore, Map.Felucca, target, typeof(CopperOre));
        AtlasDiscoveries.Record(player, lumber, Map.Trammel, target, typeof(OakLog));
        AtlasDiscoveries.Record(player, ore, Map.Internal, target, typeof(IronOre));
        AtlasDiscoveries.Record(player, Mining.System.Sand, Map.Trammel, target, typeof(Sand));

        var markers = AtlasDiscoveries.GetMarkers(player);
        Assert.Collection(
            markers,
            marker => Assert.Equal(new AtlasMarker(new AtlasPoint(AtlasLayer.Ore, 1, 800, 900), "Gold ore"), marker),
            marker => Assert.Equal(new AtlasMarker(new AtlasPoint(AtlasLayer.Ore, 0, 800, 900), "Copper ore"), marker),
            marker => Assert.Equal(new AtlasMarker(new AtlasPoint(AtlasLayer.Wood, 1, 800, 900), "Oak logs"), marker)
        );
        Assert.Empty(AtlasDiscoveries.GetMarkers(other));

        var persistence = new AtlasDiscoveries();
        try
        {
            var writer = new BufferWriter(true);
            persistence.Serialize(writer);
            AtlasDiscoveries.OnPlayerDeleted(player);
            Assert.Empty(AtlasDiscoveries.GetMarkers(player));

            var reader = new BufferReader(writer.Buffer.AsSpan(0, (int)writer.Position).ToArray());
            persistence.Deserialize(reader);
            Assert.Equal(writer.Position, reader.Position);
            Assert.Equal(3, AtlasDiscoveries.GetMarkers(player).Count());
            Assert.Empty(AtlasDiscoveries.GetMarkers(other));
        }
        finally
        {
            persistence.Unregister();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResourceBankKeepsItsBaseVeinAfterRespawnAndRecreation(bool wood)
    {
        using var clock = new TimerWheelScope();
        var definition = wood ? Lumberjacking.System.GetDefinition() : Mining.System.OreAndStone;
        var map = Map.Ilshenar;
        var expected = definition.GetVeinAt(map, 20, 22);
        var player = _world.NewPlayer();
        var bank = new HarvestBank(definition, expected, map);

        Assert.False(definition.RandomizeVeins);
        // Prospecting may replace the current vein until the depleted bank respawns.
        bank.Vein = definition.GetVeins(map)[^1];
        bank.Consume(bank.Current, player);
        TimerWheelScope.Advance(definition.MaxRespawn + TimeSpan.FromSeconds(1));
        Assert.Same(expected, bank.Vein);
        Assert.Same(expected, definition.GetVeinAt(map, 20, 22));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BelowSkillHarvestHintsAtUnknownResourceAndFindingThePrimaryRevealsIt(bool lumber)
    {
        var player = _world.NewPlayer();
        var skill = lumber ? SkillName.Lumberjacking : SkillName.Mining;
        player.Skills[skill].Base = 60;
        player.MoveToWorld(new Point3D(800, 900, 0), Map.Trammel);
        player.AddItem(_world.TrackItem(new Backpack()));
        var tool = _world.TrackItem(new Pickaxe());
        player.Backpack.DropItem(tool);

        const int tile = 1214;
        var definition = new HarvestDefinition
        {
            Skill = skill,
            StaticTiles = [tile],
            BankWidth = lumber ? 4 : 8,
            BankHeight = lumber ? 3 : 8,
            MinTotal = 10,
            MaxTotal = 10,
            MaxRange = 2,
            MinRespawn = TimeSpan.FromMinutes(1),
            MaxRespawn = TimeSpan.FromMinutes(1),
            ConsumedPerHarvest = 1,
            ConsumedPerFeluccaHarvest = 1
        };
        var primaryType = lumber ? typeof(AshLog) : typeof(GoldOre);
        var fallbackType = lumber ? typeof(Log) : typeof(IronOre);
        var primaryLabel = lumber ? "Ash logs" : "Gold ore";
        var primary = new HarvestResource(70, 70, 100, 0, primaryType);
        var fallback = new HarvestResource(0, 0, 50, 0, fallbackType);
        var target = new StaticTarget(player.Location, tile);
        var harvest = new HarvestSystemForTest();

        definition.Veins = [new HarvestVein(1000, 0, primary, fallback)];
        var originalCheck = Mobile.SkillCheckLocationHandler;
        try
        {
            Mobile.SkillCheckLocationHandler = (_, _, _, _) => true;
            harvest.FinishHarvesting(player, tool, definition, target, tool);
            Assert.Contains(player.Backpack.Items, item => item.GetType() == fallbackType);
            var fallbackMarker = Assert.Single(AtlasDiscoveries.GetMarkers(player));
            Assert.Equal(lumber ? "Wood (unidentified wood)" : "Iron ore (unidentified metal)", fallbackMarker.Label);

            player.Skills[skill].Base = 100;
            harvest.FinishHarvesting(player, tool, definition, target, tool);
            Assert.Contains(player.Backpack.Items, item => item.GetType() == primaryType);
            Assert.Equal(new AtlasMarker(fallbackMarker.Point, primaryLabel), Assert.Single(AtlasDiscoveries.GetMarkers(player)));

            player.Skills[skill].Base = 60;
            harvest.FinishHarvesting(player, tool, definition, target, tool);
            Assert.Equal(primaryLabel, Assert.Single(AtlasDiscoveries.GetMarkers(player)).Label);
        }
        finally
        {
            Mobile.SkillCheckLocationHandler = originalCheck;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void HarvestedUnknownAndLegacyConfirmedMarkersRoundTrip(int legacyVersion)
    {
        var player = _world.NewPlayer();
        var definition = Mining.System.OreAndStone;
        var bank = new AtlasPoint(AtlasLayer.Ore, 1, 800, 896);
        var point = bank with { Y = 900 };
        var persistence = new AtlasDiscoveries();
        try
        {
            var legacy = new BufferWriter(true);
            legacy.WriteEncodedInt(legacyVersion);
            legacy.WriteEncodedInt(1);
            legacy.Write(player.Serial);
            legacy.WriteEncodedInt(1);
            bank.Write(legacy);
            legacy.Write(point.X);
            legacy.Write(point.Y);
            legacy.Write((ushort)CraftResource.Gold);
            if (legacyVersion == 1)
            {
                legacy.Write(true);
            }
            persistence.Deserialize(new BufferReader(legacy.Buffer.AsSpan(0, (int)legacy.Position).ToArray()));

            AtlasDiscoveries.Record(player, definition, Map.Trammel, new Point3D(801, 901, 0), typeof(IronOre), false);
            var expectedConfirmed = new AtlasMarker(point, "Gold ore");
            Assert.Equal(expectedConfirmed, Assert.Single(AtlasDiscoveries.GetMarkers(player)));

            AtlasDiscoveries.Record(player, definition, Map.Trammel, new Point3D(820, 901, 0), typeof(DullCopperOre), false);
            AtlasDiscoveries.Record(player, definition, Map.Trammel, new Point3D(836, 901, 0), typeof(IronOre), false, true);
            AtlasDiscoveries.Record(player, definition, Map.Trammel, new Point3D(837, 901, 0), typeof(IronOre), false);
            var saved = new BufferWriter(true);
            persistence.Serialize(saved);
            AtlasDiscoveries.OnPlayerDeleted(player);
            persistence.Deserialize(new BufferReader(saved.Buffer.AsSpan(0, (int)saved.Position).ToArray()));

            var expectedHarvested = new AtlasMarker(new AtlasPoint(AtlasLayer.Ore, 1, 820, 901), "Dull Copper ore (harvested)");
            var markers = AtlasDiscoveries.GetMarkers(player).ToArray();
            Assert.Equal(3, markers.Length);
            Assert.Contains(expectedConfirmed, markers);
            Assert.Contains(expectedHarvested, markers);
            Assert.Contains(new AtlasMarker(new AtlasPoint(AtlasLayer.Ore, 1, 836, 901),
                "Iron ore (unidentified metal)"), markers);
        }
        finally
        {
            persistence.Unregister();
        }
    }

    [Fact]
    public void MarkerWireRecordHasFacetCoordinatesAndLabel()
    {
        var writer = new SpanWriter(stackalloc byte[30]);
        AtlasMarkers.WriteMarker(ref writer, new AtlasMarker(new AtlasPoint(AtlasLayer.Ore, 1, 0x0501, 0x0602), "Gold ore"));
        Assert.Equal(
            new byte[] { 7, 1, 5, 1, 6, 2, 8, 71, 111, 108, 100, 32, 111, 114, 101 },
            writer.Span.ToArray()
        );
    }

    private sealed class HarvestSystemForTest : HarvestSystem;
}
