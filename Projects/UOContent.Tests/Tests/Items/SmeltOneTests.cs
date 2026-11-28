using Server;
using Server.Items;
using Server.Mobiles;
using Server.Tests;
using Xunit;

namespace UOContent.Tests.Items;

[Collection("Sequential UOContent Tests")]
public class SmeltOneTests
{
    [Theory]
    [InlineData(0x19B8, true, 1)]
    [InlineData(0x19BA, true, 1)]
    [InlineData(0x19B9, true, 2)]
    [InlineData(0x19B9, false, 0)]
    public void SmeltOneUsesOnePiece(int itemId, bool success, int expectedIngots)
    {
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var ore = world.TrackItem(new IronOre(4) { ItemID = itemId });
        var forge = world.TrackItem(new MobileForge());
        player.Backpack.DropItem(ore);
        player.Backpack.DropItem(forge);

        var originalSkillCheck = Mobile.SkillCheckTargetHandler;
        Mobile.SkillCheckTargetHandler = (_, _, _, _, _) => success;
        try
        {
            SelectOre(player, ore);

            Assert.NotNull(player.Target);
            player.Target.Invoke(player, forge);

            Assert.Equal(itemId, ore.ItemID);
            Assert.Equal(3, ore.Amount);
            Assert.Equal(expectedIngots, player.Backpack.GetAmount(typeof(IronIngot)));
        }
        finally
        {
            Mobile.SkillCheckTargetHandler = originalSkillCheck;
        }
    }

    [Fact]
    public void SmeltOneRejectsSmallOreWithoutConsumingIt()
    {
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var ore = world.TrackItem(new IronOre(4) { ItemID = 0x19B7 });
        player.Backpack.DropItem(ore);

        SelectOre(player, ore);

        Assert.Null(player.Target);
        Assert.Equal(4, ore.Amount);
    }

    [Fact]
    public void SmeltOneRechecksBackpackOwnershipAtTheForge()
    {
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var ore = world.TrackItem(new IronOre(4) { ItemID = 0x19B9 });
        var forge = world.TrackItem(new MobileForge());
        player.Backpack.DropItem(ore);
        player.Backpack.DropItem(forge);

        SelectOre(player, ore);
        Assert.NotNull(player.Target);
        ore.MoveToWorld(player.Location, player.Map);
        player.Target.Invoke(player, forge);

        Assert.Equal(4, ore.Amount);
        Assert.Equal(0, player.Backpack.GetAmount(typeof(IronIngot)));
    }

    [Fact]
    public void SmeltOneDoesNotCombineOreWhenTheSecondTargetIsAnotherPile()
    {
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var source = world.TrackItem(new IronOre(4) { ItemID = 0x19B9 });
        var other = world.TrackItem(new IronOre(4) { ItemID = 0x19B9 });
        player.Backpack.DropItem(source);
        player.Backpack.DropItem(other);

        SelectOre(player, source);
        Assert.NotNull(player.Target);
        player.Target.Invoke(player, other);

        Assert.Equal(4, source.Amount);
        Assert.Equal(4, other.Amount);
    }

    private static PlayerMobile CreatePlayer(MobileTestHarness world)
    {
        var player = world.NewPlayer();
        player.MoveToWorld(new Point3D(1100, 1100, 0), Map.Felucca);
        player.AddItem(world.TrackItem(new Backpack()));
        return player;
    }

    private static void SelectOre(PlayerMobile player, BaseOre ore)
    {
        BaseOre.Configure();
        Assert.True(CommandSystem.Handle(player, "[SmeltOne"));
        Assert.NotNull(player.Target);
        player.Target.Invoke(player, ore);
    }
}
