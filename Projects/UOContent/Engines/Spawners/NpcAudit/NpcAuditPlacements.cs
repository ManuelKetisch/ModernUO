using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Server.Json;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.Spawners;

internal static class NpcAuditPlacements
{
    private const int MaxPlacements = 1024;

    private static readonly Guid _namespace = new("35de451c-e543-4ca3-bff2-b09baee9aff5");
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(NpcAuditPlacements));

    internal static bool TryAdd(string path, NpcFinding reviewed, out BaseSpawner spawner, out string error)
    {
        spawner = null;
        if (World.WorldState != WorldState.Running)
        {
            error = "The world is saving. Try again after the save.";
            return false;
        }

        if (reviewed.Status != NpcAuditStatus.Missing || reviewed.Placement is not { } point)
        {
            error = "This service has no placement to add.";
            return false;
        }

        var service = reviewed.Service;
        var current = NpcAudit.Check(service);
        if (current.Status != NpcAuditStatus.Missing || !current.Candidates.Any(candidate => candidate.Location == point))
        {
            error = "The service or placement changed. Run the audit again.";
            return false;
        }

        var type = NpcAudit.ResolveServiceType(service.TypeName);
        var id = GetId(service, type);
        var entry = new Placement(id, service.Map, service.Region.Name, service.Anchor, point, service.Source,
            type.Name, service.Skill, service.Approach, service.ServiceArea);

        try
        {
            var placements = Read(path);
            if (placements.Count >= MaxPlacements || placements.Any(saved => saved.Id == id))
            {
                error = "This placement is already recorded or the NPC placement file is full.";
                return false;
            }

            spawner = Spawn(entry, service);
            if (spawner == null)
            {
                error = "ModernUO could not spawn the requested NPC at the reviewed tile.";
                return false;
            }

            placements.Add(entry);
            Write(path, placements);
            error = null;
            return true;
        }
        catch (Exception exception)
        {
            spawner?.Delete();
            spawner = null;
            _logger.Error(exception, "Could not add NPC audit placement {Id}.", id);
            error = "The placement could not be saved. Any NPC created by this attempt was removed.";
            return false;
        }
    }

    internal static int Restore(string path, IReadOnlyList<NpcService> contracts = null)
    {
        List<Placement> placements;
        try
        {
            placements = Read(path);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.Error(exception, "Could not read NPC placements from {Path}.", path);
            return 0;
        }

        var added = 0;
        foreach (var entry in placements)
        {
            try
            {
                var region = entry.Map == null || entry.Map == Map.Internal
                    ? null
                    : Region.Find(entry.Region, entry.Map);
                var type = NpcAudit.ResolveServiceType(entry.TypeName);
                if (region == null || type == null)
                {
                    _logger.Warning("NPC audit placement {Id} has an unavailable region or service type.", entry.Id);
                    continue;
                }

                var contract = contracts?.FirstOrDefault(item =>
                    item.Region == region && item.Anchor == entry.Anchor &&
                    NpcAudit.ResolveServiceType(item.TypeName) == type
                );
                var service = new NpcService(entry.Map, region, entry.Anchor, entry.Source, entry.TypeName, entry.Skill,
                    contract?.Approach ?? entry.Approach, contract?.ServiceArea ?? entry.ServiceArea);
                if (entry.Id != GetId(service, type) || !NpcAudit.InRegion(service, entry.Anchor))
                {
                    _logger.Warning("NPC audit placement {Id} has an invalid identity or location.", entry.Id);
                    continue;
                }

                if (NpcAudit.Check(service).Status is NpcAuditStatus.Present or NpcAuditStatus.Unreachable or NpcAuditStatus.SpawnerPresent)
                {
                    continue;
                }

                if (NpcAudit.CanPlace(service, entry.Location) &&
                    NpcAuditRoutes.Build(service).WalkStepsToService(entry.Location) != null && Spawn(entry, service) != null)
                {
                    added++;
                }
                else
                {
                    _logger.Warning("NPC audit placement {Id} could not be restored at {Location}.", entry.Id, entry.Location);
                }
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Could not restore NPC audit placement {Id}.", entry.Id);
            }
        }

        return added;
    }

    internal static Guid GetId(NpcService service, Type type)
    {
        // A service keeps its identity when its chosen tile changes.
        var name = FormattableString.Invariant(
            $"Data/NpcAudit/placements.json|{service.Map.Name}|{service.Region.Name}|{service.Anchor.X},{service.Anchor.Y},{service.Anchor.Z}|{type.FullName}"
        );
        var namespaceBytes = _namespace.ToByteArray(bigEndian: true);
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var hash = SHA1.HashData([.. namespaceBytes, .. nameBytes]);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    private static BaseSpawner Spawn(Placement entry, NpcService service)
    {
        var definition = new SpawnerDataDto
        {
            Guid = entry.Id,
            Name = $"NPC service: {entry.Source}",
            Location = entry.Location,
            Map = entry.Map,
            Count = 1,
            MinDelay = TimeSpan.FromMinutes(5),
            MaxDelay = TimeSpan.FromMinutes(10),
            HomeRange = 0,
            WalkingRange = 2
        };

        var spawner = definition.ToSpawner();
        var spawned = false;
        try
        {
            spawner.AddEntry(entry.TypeName, dotimer: false);
            spawner.MoveToWorld(entry.Location, entry.Map);
            spawner.Respawn();
            foreach (var entity in spawner.Spawned.Keys)
            {
                if (entity is BaseCreature creature && creature.Location == entry.Location &&
                    NpcAudit.MatchesService(service, creature.GetType(), creature))
                {
                    spawned = true;
                    return spawner;
                }
            }

            return null;
        }
        finally
        {
            if (!spawned)
            {
                spawner.Delete();
            }
        }
    }

    private static List<Placement> Read(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        var file = new FileInfo(path);
        if (file.Length > MaxPlacements * 1024)
        {
            throw new InvalidDataException("NPC placement file exceeds its size limit.");
        }

        var placements = JsonConfig.Deserialize<List<Placement>>(path);
        return placements is { Count: <= MaxPlacements } && placements.All(entry => entry != null) &&
               placements.DistinctBy(entry => entry.Id).Count() == placements.Count
            ? placements
            : throw new InvalidDataException("NPC placement file contains invalid records or duplicate IDs.");
    }

    private static void Write(string path, List<Placement> placements)
    {
        var folder = Path.GetDirectoryName(path);
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, $".placements-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, placements, JsonConfig.DefaultOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private sealed record Placement(
        Guid Id, Map Map, string Region, Point3D Anchor, Point3D Location, string Source, string TypeName, SkillName? Skill,
        Point3D? Approach, Rectangle3D? ServiceArea
    );
}
