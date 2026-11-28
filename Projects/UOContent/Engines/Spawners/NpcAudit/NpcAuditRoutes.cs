using System;
using System.Collections.Generic;
using Server.Items;
using Server.Movement;
using PlayerMovement = Server.Movement.Movement;
using Server.Regions;

namespace Server.Engines.Spawners;

internal readonly record struct NpcPlacementCandidate(Point3D Location, bool Sheltered, int WalkSteps, int AnchorDistance);

internal sealed class NpcAuditRoutes
{
    private const int SearchRadius = 14;
    private const int MaxNodes = 640;
    private const int InteractionRange = 2;

    private static readonly Direction[] _directions = [Direction.North, Direction.East, Direction.South, Direction.West];

    private readonly NpcService _service;
    private readonly List<Point3D> _reachable = [];
    private readonly Dictionary<Point3D, Step> _steps = [];

    private NpcAuditRoutes(NpcService service) => _service = service;

    internal static NpcAuditRoutes Build(NpcService service)
    {
        var routes = new NpcAuditRoutes(service);
        var start = service.Approach ?? FindApproach(service);
        if (start is { } point && CanWalkHere(service, point) && service.Map.CanFit(point, 16, checkMobiles: false))
        {
            routes.Search(point);
        }

        return routes;
    }

    private static Point3D? FindApproach(NpcService service)
    {
        Point3D? covered = null;
        foreach (var point in NpcAudit.NearbyFloors(service, 3))
        {
            if (point == service.Anchor || !CanWalkHere(service, point))
            {
                continue;
            }

            if (!NpcAudit.IsSheltered(service.Map, point))
            {
                return point;
            }

            covered ??= point;
        }

        return covered;
    }

    private void Search(Point3D start)
    {
        // MovementImpl uses the probe's Z when choosing between stacked surfaces.
        var probe = new Mobile { Player = true, Body = 0x190, AccessLevel = AccessLevel.Player };
        try
        {
            _reachable.Add(start);
            _steps.Add(start, default);
            for (var i = 0; i < _reachable.Count && _reachable.Count < MaxNodes; i++)
            {
                var point = _reachable[i];
                probe.Z = point.Z;
                foreach (var direction in _directions)
                {
                    var x = point.X;
                    var y = point.Y;
                    PlayerMovement.Offset(direction, ref x, ref y);
                    var next = new Point3D(x, y, point.Z);

                    if (!Utility.InRange(_service.Anchor, next, SearchRadius) ||
                        !CanTakeStep(probe, _service.Map, point, next, direction, out var z))
                    {
                        continue;
                    }

                    next.Z = z;
                    if (!_steps.ContainsKey(next) && CanWalkHere(_service, next))
                    {
                        _reachable.Add(next);
                        _steps.Add(next, new Step(point, direction, _steps[point].Distance + 1));
                    }
                }
            }
        }
        finally
        {
            probe.Delete();
        }
    }

    private static bool CanTakeStep(
        Mobile probe, Map map, Point3D from, Point3D destination, Direction direction, out int z
    )
    {
        if (PlayerMovement.Impl.CheckMovement(probe, map, from, direction, out z))
        {
            return true;
        }

        var hasPublicDoor = false;
        foreach (var item in map.GetItemsAt<Item>(destination))
        {
            var art = item.ItemID & TileData.MaxItemValue;
            var info = item.ItemData;
            if (!info.ImpassableSurface || item.Z >= from.Z + 16 || item.Z + info.CalcHeight <= from.Z ||
                !(info.Door || art is 0x692 or 0x846 or 0x873 or 0x6F5 or 0x6F6))
            {
                continue;
            }

            if (item is not BaseDoor { Open: false } door || door.Locked && door.UseLocks())
            {
                return false;
            }

            hasPublicDoor = true;
        }

        if (!hasPublicDoor)
        {
            return false;
        }

        // Only bypass a door known to open without a key, and only for this cardinal step.
        var previous = MovementImpl.AlwaysIgnoreDoors;
        try
        {
            MovementImpl.AlwaysIgnoreDoors = true;
            return PlayerMovement.Impl.CheckMovement(probe, map, from, direction, out z);
        }
        finally
        {
            MovementImpl.AlwaysIgnoreDoors = previous;
        }
    }

    private static bool CanWalkHere(NpcService service, Point3D point)
    {
        if (Math.Abs(point.Z - service.Anchor.Z) > NpcAudit.FloorTolerance ||
            !NpcAudit.InRegion(service, point) || Region.Find(point, service.Map).IsPartOf<HouseRegion>())
        {
            return false;
        }

        foreach (var teleporter in service.Map.GetItemsAt<Teleporter>(point))
        {
            if (Math.Abs(point.Z - teleporter.Z) <= NpcAudit.FloorTolerance)
            {
                return false;
            }
        }

        return true;
    }

    internal int? WalkStepsToService(Point3D npc)
    {
        return FindInteractionTile(npc) is { } interaction ? _steps[interaction].Distance : null;
    }

    internal bool TryGetWalk(Point3D npc, out Point3D start, out Direction[] directions)
    {
        start = default;
        directions = [];
        if (FindInteractionTile(npc) is not { } point)
        {
            return false;
        }

        var step = _steps[point];
        directions = new Direction[step.Distance];
        for (var i = directions.Length - 1; i >= 0; i--)
        {
            directions[i] = step.Direction;
            point = step.Previous;
            step = _steps[point];
        }

        start = point;
        return true;
    }

    private Point3D? FindInteractionTile(Point3D npc)
    {
        if (!_steps.TryGetValue(npc, out var npcStep))
        {
            return null;
        }

        var npcEye = new Point3D(npc.X, npc.Y, npc.Z + 14);
        foreach (var point in _reachable)
        {
            if (_steps[point].Distance > npcStep.Distance)
            {
                break;
            }

            if (Utility.InRange(point, npc, InteractionRange) && !point.Equals(npc) &&
                Math.Abs(point.Z - npc.Z) <= NpcAudit.FloorTolerance &&
                _service.Map.LineOfSight(new Point3D(point.X, point.Y, point.Z + 14), npcEye))
            {
                return point;
            }
        }

        return null;
    }

    private readonly record struct Step(Point3D Previous, Direction Direction, int Distance);
}
