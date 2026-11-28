using System;
using Server.Logging;

namespace Server.Engines.BritanniaQuests;

public readonly record struct QuestBoardPlacement(string TownName, Point3D Location, Map Map);

public static class QuestWorldSpawner
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(QuestWorldSpawner));

    // Trinsic board sits on reserved tile (1824, 2828, 0), clear of vendor stones (1819..1823, 2821),
    // the White Moongate (1825, 2823), and WeaponLevelExchange (1820, 2828).
    public static readonly QuestBoardPlacement[] BoardPlacements =
    [
        new("Trinsic", new Point3D(1824, 2828, 0), Map.Trammel),
        new("Trinsic", new Point3D(1824, 2828, 0), Map.Felucca),
        new("Britain", new Point3D(1436, 1696, 0), Map.Trammel),
        new("Britain", new Point3D(1436, 1696, 0), Map.Felucca),
        new("Moonglow", new Point3D(4475, 1168, 0), Map.Trammel),
        new("Moonglow", new Point3D(4475, 1168, 0), Map.Felucca),
        new("Minoc", new Point3D(2505, 558, 0), Map.Trammel),
        new("Minoc", new Point3D(2505, 558, 0), Map.Felucca),
        new("Vesper", new Point3D(2898, 676, 0), Map.Trammel),
        new("Vesper", new Point3D(2898, 676, 0), Map.Felucca),
        new("Yew", new Point3D(642, 854, 0), Map.Trammel),
        new("Yew", new Point3D(642, 854, 0), Map.Felucca),
        new("Jhelom", new Point3D(1324, 3778, 0), Map.Trammel),
        new("Jhelom", new Point3D(1324, 3778, 0), Map.Felucca),
        new("Skara Brae", new Point3D(598, 2152, 0), Map.Trammel),
        new("Skara Brae", new Point3D(598, 2152, 0), Map.Felucca),
        new("Luna", new Point3D(988, 520, -50), Map.Malas),
        new("Zento", new Point3D(734, 1258, 30), Map.Tokuno)
    ];

    public static void Initialize()
    {
        if (Core.IsRunningFromXUnit)
        {
            return;
        }

        if (!ServerConfiguration.GetSetting("britanniaQuests.autoPlaceWorld", true))
        {
            return;
        }

        EnsurePlaced(Map.Trammel);
        EnsurePlaced(Map.Felucca);
        EnsurePlaced(Map.Malas);
        EnsurePlaced(Map.Tokuno);
        EnsurePlaced(Map.Ilshenar);
    }

    public static void EnsurePlaced(Map map)
    {
        if (map == null || map == Map.Internal)
        {
            return;
        }

        QuestCatalogBootstrap.RegisterAll();

        var boardsPlaced = EnsureBoards(map);
        var giversPlaced = EnsureGivers(map);
        var inspectablesPlaced = EnsureInspectables(map);

        if (boardsPlaced > 0 || giversPlaced > 0 || inspectablesPlaced > 0)
        {
            _logger.Information(
                "Placed Britannia quest world entities on {Map}: {Boards} boards, {Givers} givers, {Inspectables} inspectables.",
                map.Name,
                boardsPlaced,
                giversPlaced,
                inspectablesPlaced
            );
        }
    }

    private static int EnsureBoards(Map map)
    {
        var placed = 0;

        for (var i = 0; i < BoardPlacements.Length; i++)
        {
            var placement = BoardPlacements[i];
            if (placement.Map != map)
            {
                continue;
            }

            var exists = false;
            foreach (var existing in map.GetItemsInRange<BritanniaQuestBoard>(placement.Location, 6))
            {
                if (!existing.Deleted)
                {
                    exists = true;
                    break;
                }
            }

            if (exists)
            {
                continue;
            }

            var board = new BritanniaQuestBoard(placement.TownName);
            board.MoveToWorld(placement.Location, map);
            placed++;
        }

        return placed;
    }

    private static int EnsureGivers(Map map)
    {
        var placed = 0;

        foreach (var placement in QuestRegistry.AllGiverPlacements)
        {
            if (placement.Map != map)
            {
                continue;
            }

            var exists = false;
            foreach (var existing in map.GetMobilesInRange<BritanniaQuestGiver>(placement.Location, 12))
            {
                if (!existing.Deleted && string.Equals(existing.GiverId, placement.GiverId, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }

            if (exists)
            {
                continue;
            }

            var giver = new BritanniaQuestGiver(placement)
            {
                Home = placement.Location,
                RangeHome = 2
            };

            giver.MoveToWorld(placement.Location, map);
            placed++;
        }

        return placed;
    }

    private static int EnsureInspectables(Map map)
    {
        var placed = 0;

        foreach (var placement in QuestRegistry.AllInspectablePlacements)
        {
            if (placement.Map != map)
            {
                continue;
            }

            var exists = false;
            foreach (var existing in map.GetItemsInRange<QuestInspectableObject>(placement.Location, 6))
            {
                if (!existing.Deleted &&
                    string.Equals(existing.InteractObjectKey, placement.InteractObjectKey, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }

            if (exists)
            {
                continue;
            }

            var inspectable = new QuestInspectableObject(placement);
            inspectable.MoveToWorld(placement.Location, map);
            placed++;
        }

        return placed;
    }
}
