using System;
using System.Linq;
using Server.Items;
using Server.Mobiles;
using Xunit;

namespace Server.Tests.Mobiles;

[Collection("Sequential UOContent Tests")]
public sealed class VendorStockTests : IDisposable
{
    private readonly MobileTestHarness _world = new();
    private readonly bool _previous = ServerConfiguration.GetSetting("progression.soloEnabled", false);

    public VendorStockTests()
    {
        ServerConfiguration.SetSetting("progression.soloEnabled", true);
        SoloProgression.Configure();
    }

    [Fact]
    public void SoldOutItemsGainOneStepAndUnsoldItemsLoseOneStepPerCycle()
    {
        var smith = _world.Track(new Blacksmith());
        var otherSmith = _world.Track(new Blacksmith());
        var iron = FindIron(smith);
        var otherStock = FindIron(otherSmith);
        var buyer = _world.NewPlayer();
        buyer.AddItem(new Backpack());
        buyer.Backpack.DropItem(new Gold(50000));

        Assert.Equal(100, iron.Amount);
        for (var capacity = 100; capacity <= 1000; capacity += 100)
        {
            Assert.Equal(capacity, iron.Amount);
            Assert.True(smith.OnBuyItems(buyer, [new BuyItemResponse(iron.GetDisplayEntity().Serial, capacity)]));
            Assert.Equal(0, iron.Amount);
            smith.Restock();
        }

        Assert.Equal(1000, iron.Amount);
        Assert.Equal(100, otherStock.Amount);
        Assert.True(smith.OnBuyItems(buyer, [new BuyItemResponse(iron.GetDisplayEntity().Serial, 1)]));
        smith.Restock();
        Assert.Equal(900, iron.Amount);

        smith.LastRestock = Core.Now - 3 * smith.RestockDelay;
        smith.Restock();
        Assert.Equal(600, iron.Amount);

        smith.LastRestock = Core.Now - 12 * smith.RestockDelay;
        smith.Restock();
        Assert.Equal(100, iron.Amount);
    }

    [Fact]
    public void StockCapacityRemainingQuantityAndRestockTimeSurviveSerialization()
    {
        var smith = _world.Track(new Blacksmith());
        var buyer = _world.NewPlayer();
        buyer.AddItem(new Backpack());
        buyer.Backpack.DropItem(new Gold(5000));
        var iron = FindIron(smith);
        var serial = iron.GetDisplayEntity().Serial;
        Assert.True(smith.OnBuyItems(buyer, [new BuyItemResponse(serial, 100)]));
        smith.Restock();
        Assert.True(smith.OnBuyItems(buyer, [new BuyItemResponse(serial, 20)]));

        var writer = new BufferWriter(true);
        smith.Serialize(writer);
        var reader = new BufferReader(writer.Buffer.AsSpan(0, (int)writer.Position).ToArray());
        var reloaded = _world.Track(new Blacksmith(World.NewMobile));
        reloaded.Deserialize(reader);

        var newIron = FindIron(reloaded);
        Assert.Equal(200, newIron.MaxAmount);
        Assert.Equal(180, newIron.Amount);
        Assert.Equal(smith.LastRestock, reloaded.LastRestock);
        reloaded.Restock();
        Assert.Equal(100, newIron.Amount);
    }

    private static GenericBuyInfo FindIron(Blacksmith smith) =>
        Assert.Single(smith.GetBuyInfo().OfType<GenericBuyInfo>(), stock => stock.Type == typeof(IronIngot));

    public void Dispose()
    {
        _world.Dispose();
        ServerConfiguration.SetSetting("progression.soloEnabled", _previous);
        SoloProgression.Configure();
    }
}
