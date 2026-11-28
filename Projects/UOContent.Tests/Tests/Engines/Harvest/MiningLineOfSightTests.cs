using Server;
using Server.Engines.Harvest;
using Server.Items;
using Server.Targeting;
using Server.Tests;
using Server.Tests.Terrain;
using Xunit;

namespace UOContent.Tests;

[Collection("Sequential UOContent Tests")]
public class MiningLineOfSightTests
{
    public enum Blocker
    {
        None,
        StaticAtTarget,
        ItemAtTarget,
        StaticBetween
    }

    [Theory]
    [InlineData(1, Blocker.None, true)]
    [InlineData(1, Blocker.StaticAtTarget, false)]
    [InlineData(1, Blocker.ItemAtTarget, false)]
    [InlineData(2, Blocker.StaticBetween, false)]
    [InlineData(3, Blocker.None, false)]
    public void MiningTargetsAnExposedSlopeWithinReach(int distance, Blocker blocker, bool canMine)
    {
        using var terrain = TestTerrain.Scope();
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var map = Map.Trammel;
        var location = new Point3D(1400, 1400, 0);
        TestTerrain.FillLand(new Rectangle2D(location.X, location.Y, 5, 2), TestTiles.Grass, 0);
        TestTerrain.SetLand(location.X, location.Y, 239, 0);
        TestTerrain.SetLand(location.X, location.Y + 1, TestTiles.Grass, 36);

        var player = world.NewPlayer();
        player.MoveToWorld(new Point3D(location.X + distance, location.Y, location.Z), map);
        player.AddItem(world.TrackItem(new Backpack()));
        var tool = world.TrackItem(new Pickaxe());
        player.Backpack.DropItem(tool);
        var target = new LandTarget(location, map);

        switch (blocker)
        {
            case Blocker.StaticAtTarget:
                TestTerrain.AddStatic(location.X, location.Y, TestTiles.Wall, 0);
                break;
            case Blocker.ItemAtTarget:
                world.TrackItem(new Static(TestTiles.Wall)).MoveToWorld(location, map);
                break;
            case Blocker.StaticBetween:
                TestTerrain.AddStatic(location.X + 1, location.Y, TestTiles.Wall, 0);
                break;
        }

        Assert.False(player.InLOS(target));
        Assert.Equal(blocker != Blocker.StaticBetween, player.InLOS(target.Location));
        Assert.True(Mining.System.BeginHarvesting(player, tool));
        player.Target.Invoke(player, target);

        Assert.Equal(!canMine, player.CanBeginAction(Mining.System));
    }

    [Fact]
    public void MiningUsesVisibleHeightWhenAverageAndSummitAreBlocked()
    {
        using var terrain = TestTerrain.Scope();
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var map = Map.Trammel;
        var location = new Point3D(1400, 1401, 0);
        TestTerrain.FillLand(new Rectangle2D(1400, 1400, 5, 4), TestTiles.Grass, 0);
        TestTerrain.SetLand(1400, 1400, TestTiles.Grass, 29);
        TestTerrain.SetLand(1401, 1400, TestTiles.Grass, 20);
        TestTerrain.SetLand(1402, 1400, TestTiles.Grass, 6);
        TestTerrain.SetLand(1400, 1401, 244, 20);
        TestTerrain.SetLand(1401, 1401, TestTiles.Grass, 8);
        TestTerrain.SetLand(1400, 1402, TestTiles.Grass, 10);

        var player = world.NewPlayer();
        player.MoveToWorld(new Point3D(1402, 1400, 0), map);
        player.AddItem(world.TrackItem(new Backpack()));
        var tool = world.TrackItem(new Pickaxe());
        player.Backpack.DropItem(tool);
        var target = new LandTarget(location, map);

        Assert.False(player.InLOS(target));
        Assert.False(player.InLOS(target.Location));
        Assert.True(player.InLOS(new Point3D(location.X, location.Y, 13)));
        Assert.True(Mining.System.BeginHarvesting(player, tool));
        player.Target.Invoke(player, target);

        Assert.False(player.CanBeginAction(Mining.System));
    }
}
