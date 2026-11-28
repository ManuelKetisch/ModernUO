using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Server.Items;
using Server.Json;
using Server.Mobiles;
using Server.Regions;

namespace Server.Engines.Spawners;

internal readonly record struct NpcService(
    Map Map, Region Region, Point3D Anchor, string Source, string TypeName, SkillName? Skill = null, Point3D? Approach = null, Rectangle3D? ServiceArea = null
);

internal enum NpcAuditStatus
{
    Present,
    Missing,
    SpawnerPresent,
    NoPlacement,
    UnavailableType,
    Unreachable
}

internal enum NpcSpawnerIssue
{
    None,
    Stopped,
    Waiting,
    Idle,
    Disabled,
    InvalidEntry,
    Blocked,
    Capacity,
    ReviewConfiguration,
    Multiple
}

internal readonly record struct NpcFinding(
    NpcService Service, NpcAuditStatus Status, Point3D? Placement = null,
    NpcPlacementCandidate[] Candidates = null, NpcSpawnerIssue SpawnerIssue = NpcSpawnerIssue.None,
    BaseSpawner Spawner = null, SpawnerEntry Entry = null
)
{
    internal bool CanRefill => SpawnerIssue is NpcSpawnerIssue.Stopped or NpcSpawnerIssue.Waiting or NpcSpawnerIssue.Idle;
}

internal static class NpcAudit
{
    internal const int ServiceRadius = 12;
    internal const int FloorTolerance = 8;
    internal const int PlacementRadius = 6;

    private static readonly (int X, int Y)[] _cardinalSteps = [(0, -1), (-1, 0), (1, 0), (0, 1)];

    private static readonly Dictionary<SignType, string> _shopRoles = new()
    {
        [SignType.Bakery] = nameof(Baker),
        [SignType.Tailor] = nameof(Tailor),
        [SignType.Tinker] = nameof(Tinker),
        [SignType.Butcher] = nameof(Butcher),
        [SignType.Healer] = nameof(Healer),
        [SignType.Mage] = nameof(Mage),
        [SignType.Woodworker] = nameof(Carpenter),
        [SignType.Inn] = nameof(InnKeeper),
        [SignType.Shipwright] = nameof(Shipwright),
        [SignType.Stables] = nameof(AnimalTrainer),
        [SignType.Armourer] = nameof(Armorer),
        [SignType.Jeweler] = nameof(Jeweler),
        [SignType.Tavern] = nameof(TavernKeeper),
        [SignType.Blacksmith] = nameof(Blacksmith),
        [SignType.Provisioner] = nameof(Provisioner),
        [SignType.Bowyer] = nameof(Bowyer),
        [SignType.Bank] = nameof(Banker)
    };

    internal static Type ResolveServiceType(string name)
    {
        var type = string.IsNullOrWhiteSpace(name) ? null : AssemblyHandler.FindTypeByName(name);
        var constructor = type?.GetConstructor(Type.EmptyTypes);
        return type is { IsAbstract: false } && typeof(BaseVendor).IsAssignableFrom(type) &&
               constructor != null && Attributes.IsConstructible(constructor, AccessLevel.Developer) ? type : null;
    }

    internal static Region TownAt(Point3D location, Map map) =>
        Region.Find(location, map).GetRegion<TownRegion>();

    internal static bool InRegion(NpcService service, Point3D location) =>
        service.Region.Contains(location) && Region.Find(location, service.Map).IsPartOf(service.Region);

    internal static bool MatchesService(NpcService service, Type type, BaseCreature creature) =>
        creature.Alive && !creature.Controlled && !creature.Summoned && !creature.IsStabled &&
        type.IsInstanceOfType(creature) && InRegion(service, creature.Location) &&
        Math.Abs(creature.Z - service.Anchor.Z) <= FloorTolerance &&
        (service.Skill is not { } skill || creature.CanTeach && creature.Skills[skill].Base >= 60.0);

    internal static NpcFinding Check(NpcService service)
    {
        var type = ResolveServiceType(service.TypeName);
        if (type == null)
        {
            return new NpcFinding(service, NpcAuditStatus.UnavailableType);
        }

        NpcAuditRoutes routes = null;
        var inaccessible = false;
        foreach (var creature in service.Map.GetMobilesInRange<BaseCreature>(service.Anchor, ServiceRadius))
        {
            if (!MatchesService(service, type, creature))
            {
                continue;
            }

            routes ??= NpcAuditRoutes.Build(service);
            if (routes.WalkStepsToService(creature.Location) != null)
            {
                return new NpcFinding(service, NpcAuditStatus.Present);
            }

            inaccessible = true;
        }

        if (inaccessible)
        {
            return new NpcFinding(service, NpcAuditStatus.Unreachable);
        }

        BaseSpawner matchedSpawner = null;
        SpawnerEntry matchedEntry = null;
        foreach (var spawner in service.Map.GetItemsInRange<BaseSpawner>(service.Anchor, ServiceRadius))
        {
            if (Math.Abs(spawner.Z - service.Anchor.Z) > FloorTolerance || !InRegion(service, spawner.Location))
            {
                continue;
            }

            foreach (var entry in spawner.Entries)
            {
                var entryType = AssemblyHandler.FindTypeByName(entry.SpawnedName);
                if (entryType != null ? !type.IsAssignableFrom(entryType) : spawner.Guid != NpcAuditPlacements.GetId(service, type))
                {
                    continue;
                }

                if (matchedSpawner != null)
                {
                    return new NpcFinding(service, NpcAuditStatus.SpawnerPresent, SpawnerIssue: NpcSpawnerIssue.Multiple);
                }

                matchedSpawner = spawner;
                matchedEntry = entry;
            }
        }

        if (matchedSpawner != null)
        {
            var issue = DiagnoseSpawner(service, matchedSpawner, matchedEntry);
            return new NpcFinding(
                service, NpcAuditStatus.SpawnerPresent, SpawnerIssue: issue, Spawner: matchedSpawner, Entry: matchedEntry
            );
        }

        var candidates = FindPlacements(service, NpcAuditRoutes.Build(service));
        return candidates.Length > 0
            ? new NpcFinding(service, NpcAuditStatus.Missing, candidates[0].Location, candidates)
            : new NpcFinding(service, NpcAuditStatus.NoPlacement);
    }

    private static NpcSpawnerIssue DiagnoseSpawner(
        NpcService service, BaseSpawner spawner, SpawnerEntry entry
    )
    {
        if (entry.Valid != EntryFlags.None || ResolveServiceType(entry.SpawnedName) == null)
        {
            return NpcSpawnerIssue.InvalidEntry;
        }

        if (entry.Disabled || entry.SpawnedProbability <= 0 || entry.SpawnedMaxCount <= 0)
        {
            return NpcSpawnerIssue.Disabled;
        }

        if (spawner.IsFull || entry.IsFull || entry.Spawned.Count > 0)
        {
            return NpcSpawnerIssue.Capacity;
        }

        // A fixed, ordinary spawner can be filled without resetting other entries or moving their NPCs.
        var bounds = spawner.SpawnBounds;
        var fixedLocation = bounds == default ||
            bounds.Start == spawner.Location && bounds.Width == 1 && bounds.Height == 1 && bounds.Depth <= 1;
        if (spawner.GetType() != typeof(Spawner) || !fixedLocation || spawner.Group ||
            spawner.Parent != null || !string.IsNullOrEmpty(entry.Parameters) || !string.IsNullOrEmpty(entry.Properties) ||
            !spawner.Running && spawner.Entries.Count != 1)
        {
            return NpcSpawnerIssue.ReviewConfiguration;
        }

        if (!CanPlace(service, spawner.Location, spawner) ||
            NpcAuditRoutes.Build(service).WalkStepsToService(spawner.Location) == null)
        {
            return NpcSpawnerIssue.Blocked;
        }

        return !spawner.Running ? NpcSpawnerIssue.Stopped :
            spawner.NextSpawn > TimeSpan.Zero ? NpcSpawnerIssue.Waiting : NpcSpawnerIssue.Idle;
    }

    internal static bool TryRefill(NpcFinding reviewed, out string error)
    {
        if (World.WorldState != WorldState.Running)
        {
            error = "The world is saving. Try again after the save.";
            return false;
        }

        var current = Check(reviewed.Service);
        if (!reviewed.CanRefill || !current.CanRefill || current.Spawner != reviewed.Spawner || current.Entry != reviewed.Entry)
        {
            error = "The spawner or service changed. Run the audit again.";
            return false;
        }

        var spawner = current.Spawner;
        var entry = current.Entry;
        var before = new HashSet<ISpawnable>(spawner.Spawned.Keys);
        var success = spawner.Spawn(entry, out var flags);
        entry.Valid = flags;
        var matching = spawner.Spawned.Keys.OfType<BaseCreature>().SingleOrDefault(creature =>
            !before.Contains(creature) && creature.Location == spawner.Location &&
            MatchesService(reviewed.Service, ResolveServiceType(reviewed.Service.TypeName), creature)
        );

        if (!success || matching == null)
        {
            foreach (var spawned in spawner.Spawned.Keys.Where(spawned => !before.Contains(spawned)).ToArray())
            {
                spawned.Delete();
            }

            error = "The existing spawner could not create a usable NPC. Review its configuration.";
            return false;
        }

        if (!spawner.Running)
        {
            spawner.Running = true;
        }

        error = null;
        return true;
    }

    private static NpcPlacementCandidate[] FindPlacements(NpcService service, NpcAuditRoutes routes)
    {
        var candidates = new List<NpcPlacementCandidate>();
        foreach (var point in NearbyFloors(service, PlacementRadius))
        {
            if (CanPlace(service, point) && routes.WalkStepsToService(point) is { } steps)
            {
                var distance = Math.Max(Math.Abs(point.X - service.Anchor.X), Math.Abs(point.Y - service.Anchor.Y));
                candidates.Add(new NpcPlacementCandidate(point, IsSheltered(service.Map, point), steps, distance));
            }
        }

        return candidates.OrderByDescending(candidate => candidate.Sheltered)
            .ThenBy(candidate => Math.Abs(candidate.Location.Z - service.Anchor.Z))
            .ThenBy(candidate => candidate.AnchorDistance)
            .ThenBy(candidate => candidate.WalkSteps)
            .Take(3).ToArray();
    }

    internal static IEnumerable<Point3D> NearbyFloors(NpcService service, int range)
    {
        var map = service.Map;
        var z = service.Anchor.Z;
        for (var radius = 0; radius <= range; radius++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius)
                    {
                        continue;
                    }

                    var x = service.Anchor.X + dx;
                    var y = service.Anchor.Y + dy;
                    if (x > 0 && y > 0 && x < map.Width - 1 && y < map.Height - 1 &&
                        map.CanSpawnMobile(x, y, z - FloorTolerance, z + FloorTolerance, z, false, false, out var floor))
                    {
                        yield return new Point3D(x, y, floor);
                    }
                }
            }
        }
    }

    internal static bool IsSheltered(Map map, Point3D point)
    {
        foreach (var tile in map.Tiles.GetStaticTiles(point.X, point.Y))
        {
            if (tile.Z - point.Z is >= 16 and <= 40 &&
                (TileData.ItemTable[tile.ID].Flags & (TileFlag.Roof | TileFlag.Surface)) != 0)
            {
                return true;
            }
        }

        return false;
    }

    internal static bool CanPlace(NpcService service, Point3D point, BaseSpawner allowedSpawner = null)
    {
        var map = service.Map;
        if (point.X <= 0 || point.Y <= 0 || point.X >= map.Width - 1 || point.Y >= map.Height - 1 ||
            !Utility.InRange(service.Anchor, point, PlacementRadius) || Math.Abs(point.Z - service.Anchor.Z) > FloorTolerance ||
            service.ServiceArea is { } area && !area.Contains(point) ||
            !InRegion(service, point) || Region.Find(point, map).IsPartOf<HouseRegion>() || !map.CanSpawnMobile(point))
        {
            return false;
        }

        foreach (var tile in map.Tiles.GetStaticTiles(point.X, point.Y))
        {
            if (Math.Abs(tile.Z - point.Z) <= FloorTolerance && (TileData.ItemTable[tile.ID].Flags & TileFlag.Door) != 0)
            {
                return false;
            }
        }

        foreach (var item in map.GetItemsAt<Item>(point))
        {
            if (item != allowedSpawner && Math.Abs(item.Z - point.Z) <= FloorTolerance && item is BaseSpawner or BaseDoor or Teleporter)
            {
                return false;
            }
        }

        foreach (var mobile in map.GetMobilesInRange<Mobile>(point, 0))
        {
            if (Math.Abs(mobile.Z - point.Z) < 16)
            {
                return false;
            }
        }

        var exits = 0;
        foreach (var (dx, dy) in _cardinalSteps)
        {
            var step = new Point3D(point.X + dx, point.Y + dy, point.Z);
            if (map.CanSpawnMobile(step) && InRegion(service, step) && ++exits == 2)
            {
                return true;
            }
        }

        return false;
    }

    internal static NpcService[] LoadContracts(string path)
    {
        var contracts = JsonConfig.Deserialize<NpcContract[]>(path) ?? [];
        var services = new List<NpcService>(contracts.Length);
        foreach (var contract in contracts)
        {
            var region = contract.Map is { } map && map != Map.Internal && !string.IsNullOrWhiteSpace(contract.Region)
                ? Region.Find(contract.Region, map)
                : null;
            if (region == null || string.IsNullOrWhiteSpace(contract.Source) || string.IsNullOrWhiteSpace(contract.TypeName))
            {
                throw new InvalidDataException($"Invalid NPC service contract in {path}.");
            }

            var service = new NpcService(
                contract.Map, region, contract.Anchor, contract.Source, contract.TypeName, contract.Skill,
                contract.Approach, contract.ServiceArea
            );
            if (!InRegion(service, service.Anchor) || service.Approach is { } approach && !InRegion(service, approach) ||
                service.ServiceArea is { } area && !area.Contains(service.Anchor))
            {
                throw new InvalidDataException($"NPC service {contract.Source} is outside {contract.Region}.");
            }

            services.Add(service);
        }

        return services.ToArray();
    }

    internal static (int Facet, int Art, Point3D Anchor)[] LoadSignIndex(string path)
    {
        var signs = new List<(int, int, Point3D)>();
        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ', 6, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 6 && int.TryParse(parts[0], out var facet) && int.TryParse(parts[1], out var art) &&
                int.TryParse(parts[2], out var x) && int.TryParse(parts[3], out var y) && int.TryParse(parts[4], out var z))
            {
                signs.Add((facet, art, new Point3D(x, y, z)));
            }
        }

        return signs.ToArray();
    }

    internal static bool SignAppliesToMap(int facet, Map map) => facet switch
    {
        0 => map == Map.Felucca || map == Map.Trammel,
        1 => map == Map.Felucca,
        2 => map == Map.Trammel,
        3 => map == Map.Ilshenar,
        4 => map == Map.Malas,
        5 => map == Map.Tokuno,
        _ => false
    };

    internal static void AddSign(List<NpcService> services, Region region, Point3D point, int art)
    {
        if (art < 0xB95)
        {
            return;
        }

        var sign = (SignType)((art - 0xB95) / 2);
        if (!_shopRoles.TryGetValue(sign, out var role))
        {
            return;
        }

        var service = new NpcService(region.Map, region, point, $"{sign} sign", role,
            sign == SignType.Stables ? SkillName.AnimalTaming : null);

        if (InRegion(service, point) && !services.Any(existing => existing.TypeName == service.TypeName &&
            Math.Abs(existing.Anchor.Z - point.Z) <= FloorTolerance && Utility.InRange(existing.Anchor, point, 4)))
        {
            services.Add(service);
        }
    }

    private sealed record NpcContract(
        Map Map, string Region, Point3D Anchor, string Source, string TypeName, SkillName? Skill,
        Point3D? Approach, Rectangle3D? ServiceArea
    );
}
