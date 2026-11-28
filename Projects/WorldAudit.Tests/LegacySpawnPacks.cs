using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Server;
using Server.Engines.Spawners;

namespace WorldAudit.Tests;

internal sealed class LegacySpawnPacks : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("worldaudit-").FullName;
    public string Source => Path.Combine(Root, "source");
    public string Output => Path.Combine(Root, "output");
    public string SourceTowns => TownsPack(Source, "trammel");
    public string OutputTowns => TownsPack(Output, "trammel");

    public LegacySpawnPacks()
    {
        foreach (var map in new[] { Map.Trammel, Map.Felucca })
        {
            SpawnerDto[] definitions =
            [
                new SpawnerDataDto
                {
                    Guid = Guid.NewGuid(),
                    Name = "Legacy town NPCs",
                    Map = map,
                    Location = new Point3D(1400, 1400, 0),
                    Count = 6,
                    Entries = new[] { "athialon", "abbein", "aneen", "mallew", "genericguard", "Garamon" }
                        .Select(name => new SpawnerEntry(name))
                        .ToList()
                }
            ];

            var path = TownsPack(Source, map.Name.ToLowerInvariant());
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(definitions, SpawnerJsonSerializer.Options));
        }
    }

    private static string TownsPack(string root, string facet) =>
        Path.Combine(root, "shared", facet, "TownsPeople.json");

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
