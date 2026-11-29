using System;
using Server;
using Server.Items;
using Server.Mobiles;
using Server.Tests;
using Xunit;

namespace UOContent.Tests.Items;

[Collection("Sequential UOContent Tests")]
public class SmeltBackpackTests
{
    [Fact]
    public void SmeltsNestedOreOnePieceAtATimeAndPairsSmallPieces()
    {
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var forge = CreateForge(world, player);
        var large = world.TrackItem(new IronOre(3) { ItemID = 0x19B9 });
        var medium = world.TrackItem(new IronOre(2) { ItemID = 0x19B8 });
        var firstSmall = world.TrackItem(new IronOre { ItemID = 0x19B7 });
        var secondSmall = world.TrackItem(new IronOre { ItemID = 0x19B7 });
        var unpaired = world.TrackItem(new DullCopperOre { ItemID = 0x19B7 });
        var bag = world.TrackItem(new Bag());
        player.Backpack.DropItem(large);
        player.Backpack.DropItem(firstSmall);
        player.Backpack.DropItem(unpaired);
        player.Backpack.DropItem(bag);
        bag.DropItem(medium);
        bag.DropItem(secondSmall);

        var originalSkillCheck = Mobile.SkillCheckTargetHandler;
        var attempts = 0;
        Mobile.SkillCheckTargetHandler = (_, _, _, _, _) =>
        {
            ++attempts;
            return true;
        };

        try
        {
            Start(player, forge);

            AdvanceBatch();
            Assert.Equal(2, large.Amount);
            Assert.Equal(2, player.Backpack.GetAmount(typeof(IronIngot)));

            for (var i = 0; i < 8; ++i)
            {
                AdvanceBatch();
            }

            Assert.Equal(6, attempts);
            Assert.True(large.Deleted);
            Assert.True(medium.Deleted);
            Assert.True(firstSmall.Deleted);
            Assert.True(secondSmall.Deleted);
            Assert.Equal(1, unpaired.Amount);
            Assert.Equal(9, player.Backpack.GetAmount(typeof(IronIngot)));
        }
        finally
        {
            CommandSystem.Handle(player, "[StopSmelting");
            Mobile.SkillCheckTargetHandler = originalSkillCheck;
        }
    }

    [Fact]
    public void SelectingABackpackOrePileFirstOpensTheForgeCursor()
    {
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var ore = world.TrackItem(new IronOre(2) { ItemID = 0x19B9 });
        var forge = CreateForge(world, player);
        player.Backpack.DropItem(ore);

        var originalSkillCheck = Mobile.SkillCheckTargetHandler;
        Mobile.SkillCheckTargetHandler = (_, _, _, _, _) => true;
        try
        {
            BaseOre.Configure();
            Assert.True(CommandSystem.Handle(player, "[SmeltBackpack"));
            Assert.NotNull(player.Target);

            player.Target.Invoke(player, ore);
            Assert.NotNull(player.Target);
            Assert.Equal(2, ore.Amount);

            player.Target.Invoke(player, forge);
            Assert.Null(player.Target);
            AdvanceBatch();
            Assert.Equal(1, ore.Amount);
            AdvanceBatch();
            AdvanceBatch();
            Assert.True(ore.Deleted);
            Assert.Equal(4, player.Backpack.GetAmount(typeof(IronIngot)));
        }
        finally
        {
            CommandSystem.Handle(player, "[StopSmelting");
            Mobile.SkillCheckTargetHandler = originalSkillCheck;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SmeltsOnlyTheSelectedPackAnimalOreAndKeepsIngotsInItsPack(bool selectOre)
    {
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var horse = CreateHorse(world, player);
        var forge = CreateForge(world, player);
        var playerOre = world.TrackItem(new IronOre(3) { ItemID = 0x19B9 });
        var horseOre = world.TrackItem(new IronOre(2) { ItemID = 0x19B9 });
        var small1 = world.TrackItem(new IronOre { ItemID = 0x19B7 });
        var small2 = world.TrackItem(new IronOre { ItemID = 0x19B7 });
        var bag = world.TrackItem(new Bag());
        player.Backpack.DropItem(playerOre);
        horse.Backpack.DropItem(bag);
        horse.Backpack.DropItem(small1);
        bag.DropItem(small2);
        bag.DropItem(horseOre);

        var originalSkillCheck = Mobile.SkillCheckTargetHandler;
        Mobile.SkillCheckTargetHandler = (_, _, _, _, _) => true;
        try
        {
            Start(player, forge, selectOre ? horseOre : horse);
            AdvanceBatch();
            AdvanceBatch();
            AdvanceBatch();
            AdvanceBatch();
            AdvanceBatch();

            Assert.True(horseOre.Deleted);
            Assert.True(small1.Deleted);
            Assert.True(small2.Deleted);
            Assert.Equal(5, horse.Backpack.GetAmount(typeof(IronIngot)));
            Assert.Equal(0, player.Backpack.GetAmount(typeof(IronIngot)));
            Assert.Equal(3, playerOre.Amount);
        }
        finally
        {
            CommandSystem.Handle(player, "[StopSmelting");
            Mobile.SkillCheckTargetHandler = originalSkillCheck;
        }
    }

    [Fact]
    public void PackAnimalSmeltingRequiresOwnershipAndStopsWhenTheAnimalLeavesReach()
    {
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var other = CreatePlayer(world);
        var horse = CreateHorse(world, other);
        var forge = CreateForge(world, player);
        var ore = world.TrackItem(new IronOre(3) { ItemID = 0x19B9 });
        horse.Backpack.DropItem(ore);

        var originalSkillCheck = Mobile.SkillCheckTargetHandler;
        Mobile.SkillCheckTargetHandler = (_, _, _, _, _) => true;
        try
        {
            Start(player, forge, horse);
            AdvanceBatch();
            Assert.Equal(3, ore.Amount);
            Assert.Equal(0, horse.Backpack.GetAmount(typeof(IronIngot)));

            Assert.True(horse.SetControlMaster(player));
            Start(player, forge, horse);
            AdvanceBatch();
            Assert.Equal(2, ore.Amount);

            horse.MoveToWorld(new Point3D(1110, 1100, 0), player.Map);
            AdvanceBatch();
            AdvanceBatch();
            Assert.Equal(2, ore.Amount);
            Assert.Equal(2, horse.Backpack.GetAmount(typeof(IronIngot)));
        }
        finally
        {
            CommandSystem.Handle(player, "[StopSmelting");
            Mobile.SkillCheckTargetHandler = originalSkillCheck;
        }
    }

    [Fact]
    public void PackAnimalSmeltingAccountsForTheSlotFreedByTheLastOrePiece()
    {
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var horse = CreateHorse(world, player);
        var forge = CreateForge(world, player);
        var ore = world.TrackItem(new IronOre(2) { ItemID = 0x19B9 });
        horse.Backpack.MaxItems = 1;
        horse.Backpack.DropItem(ore);

        var originalSkillCheck = Mobile.SkillCheckTargetHandler;
        Mobile.SkillCheckTargetHandler = (_, _, _, _, _) => true;
        try
        {
            Start(player, forge, horse);
            AdvanceBatch();
            Assert.Equal(2, ore.Amount);
            Assert.Equal(0, horse.Backpack.GetAmount(typeof(IronIngot)));

            ore.Amount = 1;
            Start(player, forge, horse);
            AdvanceBatch();
            Assert.True(ore.Deleted);
            Assert.Equal(2, horse.Backpack.GetAmount(typeof(IronIngot)));
            Assert.Equal(1, horse.Backpack.TotalItems);
        }
        finally
        {
            CommandSystem.Handle(player, "[StopSmelting");
            Mobile.SkillCheckTargetHandler = originalSkillCheck;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StopsWhenAskedOrWhenTheForgeIsOutOfRange(bool stopByCommand)
    {
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);
        var forge = CreateForge(world, player);
        var ore = world.TrackItem(new IronOre(4) { ItemID = 0x19B9 });
        player.Backpack.DropItem(ore);

        var originalSkillCheck = Mobile.SkillCheckTargetHandler;
        Mobile.SkillCheckTargetHandler = (_, _, _, _, _) => false;
        try
        {
            Start(player, forge);
            AdvanceBatch();
            Assert.Equal(3, ore.Amount);

            if (stopByCommand)
            {
                Assert.True(CommandSystem.Handle(player, "[StopSmelting"));
            }
            else
            {
                player.MoveToWorld(new Point3D(1110, 1100, 0), Map.Felucca);
            }

            AdvanceBatch();
            AdvanceBatch();
            Assert.Equal(3, ore.Amount);
        }
        finally
        {
            CommandSystem.Handle(player, "[StopSmelting");
            Mobile.SkillCheckTargetHandler = originalSkillCheck;
        }
    }

    [Fact]
    public void StopCancelsThePendingForgeSelection()
    {
        using var clock = new TimerWheelScope();
        using var world = new MobileTestHarness();
        var player = CreatePlayer(world);

        BaseOre.Configure();
        Assert.True(CommandSystem.Handle(player, "[SmeltBackpack"));
        Assert.NotNull(player.Target);
        Assert.True(CommandSystem.Handle(player, "[StopSmelting"));
        Assert.Null(player.Target);
    }

    private static PlayerMobile CreatePlayer(MobileTestHarness world)
    {
        var player = world.NewPlayer();
        player.MoveToWorld(new Point3D(1100, 1100, 0), Map.Felucca);
        player.AddItem(world.TrackItem(new Backpack()));
        return player;
    }

    private static Forge CreateForge(MobileTestHarness world, PlayerMobile player)
    {
        var forge = world.TrackItem(new Forge());
        forge.MoveToWorld(player.Location, player.Map);
        return forge;
    }

    private static PackHorse CreateHorse(MobileTestHarness world, PlayerMobile owner)
    {
        var horse = world.Track(new PackHorse());
        Assert.True(horse.SetControlMaster(owner));
        horse.MoveToWorld(owner.Location, owner.Map);
        return horse;
    }

    private static void Start(PlayerMobile player, Forge forge, object source = null)
    {
        BaseOre.Configure();
        Assert.True(CommandSystem.Handle(player, "[SmeltBackpack"));
        Assert.NotNull(player.Target);
        if (source != null)
        {
            player.Target.Invoke(player, source);
            Assert.NotNull(player.Target);
        }
        player.Target.Invoke(player, forge);
    }

    private static void AdvanceBatch() => TimerWheelScope.Advance(TimeSpan.FromSeconds(1.2));
}
