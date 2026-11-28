using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Server.Engines.Spawners;
using Server.Items;
using Server.Json;
using Server.Mobiles;
using Server.Regions;
using Server.Tests.Terrain;
using Xunit;
using Xunit.Abstractions;

namespace Server.Tests;

[Collection("Sequential UOContent Tests")]
public class NpcAuditTests(ITestOutputHelper output)
{
    [Fact]
    public void NamedAuditFindsTheTownAfterAnUnnamedRegionOnTheSameFacet()
    {
        var map = Map.Felucca;
        var unnamed = new Region(null, map, 100, new Rectangle2D(330, 330, 20, 20));
        var town = new TownRegion("Audit Test Town", map, 100, new Rectangle3D(360, 360, -16, 20, 20, 40));
        unnamed.Register();
        town.Register();

        try
        {
            Assert.Same(town, NpcAuditCommands.FindNamedTown(map, "audit test town"));
            Assert.Null(NpcAuditCommands.FindNamedTown(Map.Trammel, "audit test town"));
        }
        finally
        {
            town.Unregister();
            unnamed.Unregister();
        }
    }

    [Fact]
    public void ApplyingFindingSpawnsTeacherAndReconciliationDoesNotDuplicateIt()
    {
        var map = Map.Felucca;
        var anchor = new Point3D(337, 337, 0);
        var region = new Region("NPC audit test", map, 100, new Rectangle2D(330, 330, 20, 20));
        region.Register();
        var path = Path.Combine(Path.GetTempPath(), $"npc-audit-{Guid.NewGuid()}.json");
        BaseSpawner spawner = null;

        try
        {
            var service = new NpcService(map, region, anchor, "Test stable", "AnimalTrainer", SkillName.AnimalTaming);
            var finding = NpcAudit.Check(service);
            Assert.Equal(NpcAuditStatus.Missing, finding.Status);
            Assert.NotNull(finding.Placement);

            Assert.True(NpcAuditPlacements.TryAdd(path, finding, out spawner, out var error), error);
            var trainer = Assert.IsType<AnimalTrainer>(Assert.Single(spawner.Spawned.Keys));
            Assert.True(trainer.CanTeach);
            Assert.True(trainer.Skills[SkillName.AnimalTaming].Base >= 60);
            Assert.Equal(finding.Placement, trainer.Location);
            Assert.Equal(NpcAuditStatus.Present, NpcAudit.Check(service).Status);
            Assert.False(NpcAuditPlacements.TryAdd(path, finding, out _, out _));

            Assert.Equal(0, NpcAuditPlacements.Restore(path));
            spawner.Delete();

            Assert.Equal(1, NpcAuditPlacements.Restore(path));
            foreach (var restored in map.GetItemsAt<BaseSpawner>(finding.Placement.Value))
            {
                spawner = restored;
                break;
            }

            Assert.NotNull(spawner);
            Assert.False(spawner.Deleted);
            Assert.Equal(0, NpcAuditPlacements.Restore(path));
            Assert.IsType<AnimalTrainer>(Assert.Single(spawner.Spawned.Keys));
        }
        finally
        {
            spawner?.Delete();
            region.Unregister();
            File.Delete(path);
        }
    }

    [Fact]
    public void RecognizesTwoSignFacingsAndDoesNotRecommendADuplicateSpawner()
    {
        var map = Map.Felucca;
        var anchor = new Point3D(337, 337, 0);
        var region = new Region("NPC sign test", map, 100, new Rectangle2D(330, 330, 20, 20));
        region.Register();
        var spawner = new Spawner(1, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), spawnedNames: ["AnimalTrainer"]);
        var sign = new Sign(SignType.Stables, SignFacing.North);

        try
        {
            spawner.MoveToWorld(anchor, map);
            sign.MoveToWorld(anchor, map);
            var services = new List<NpcService>();
            NpcAuditCommands.ScanBlock(region, services, anchor.X / 8, anchor.Y / 8);
            NpcAudit.AddSign(services, region, new Point3D(338, 337, 0), 3000);
            var service = Assert.Single(services);
            Assert.Equal(nameof(AnimalTrainer), service.TypeName);
            Assert.Equal(SkillName.AnimalTaming, service.Skill);
            Assert.Equal(NpcAuditStatus.SpawnerPresent, NpcAudit.Check(service).Status);
        }
        finally
        {
            sign.Delete();
            spawner.Delete();
            region.Unregister();
        }
    }

    [Fact]
    public void StoppedTrainerSpawnerCanBeRepairedOnce()
    {
        var map = Map.Felucca;
        var anchor = new Point3D(337, 337, 0);
        var region = new Region("NPC repair test", map, 100, new Rectangle2D(330, 330, 20, 20));
        region.Register();
        var spawner = new Spawner(1, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), spawnedNames: ["AnimalTrainer"]);

        try
        {
            spawner.MoveToWorld(anchor, map);
            spawner.SpawnBounds = new Rectangle3D(anchor.X, anchor.Y, anchor.Z, 1, 1, 0);
            spawner.Running = false;
            var service = new NpcService(map, region, anchor, "Test stable", nameof(AnimalTrainer), SkillName.AnimalTaming);
            var entry = Assert.Single(spawner.Entries);
            entry.Disabled = true;
            var disabled = NpcAudit.Check(service);
            Assert.Equal(NpcSpawnerIssue.Disabled, disabled.SpawnerIssue);
            Assert.False(NpcAudit.TryRefill(disabled, out _));
            entry.Disabled = false;
            var finding = NpcAudit.Check(service);

            Assert.Equal(NpcSpawnerIssue.Stopped, finding.SpawnerIssue);
            Assert.True(NpcAudit.TryRefill(finding, out var error), error);
            Assert.True(spawner.Running);
            var trainer = Assert.IsType<AnimalTrainer>(Assert.Single(spawner.Spawned.Keys));
            Assert.False(NpcAudit.TryRefill(finding, out _));
            Assert.Same(trainer, Assert.Single(spawner.Spawned.Keys));
            Assert.Equal(NpcAuditStatus.Present, NpcAudit.Check(service).Status);
        }
        finally
        {
            spawner.Delete();
            region.Unregister();
        }
    }

    [Fact]
    public void RefillingRunningSpawnerPreservesItsOtherVendor()
    {
        var map = Map.Felucca;
        var anchor = new Point3D(337, 337, 0);
        var region = new Region("NPC mixed spawner test", map, 100, new Rectangle2D(330, 330, 20, 20));
        region.Register();
        var spawner = new Spawner(2, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10),
            spawnedNames: [nameof(AnimalTrainer), nameof(Provisioner)]);

        try
        {
            spawner.MoveToWorld(anchor, map);
            spawner.SpawnBounds = new Rectangle3D(anchor.X, anchor.Y, anchor.Z, 1, 1, 0);
            Assert.True(spawner.Spawn(1, out _));
            var original = Assert.IsType<Provisioner>(Assert.Single(spawner.Spawned.Keys));
            original.MoveToWorld(new Point3D(340, 337, 0), map);
            spawner.DoTimer(TimeSpan.FromMinutes(2));

            var service = new NpcService(map, region, anchor, "Test stable", nameof(AnimalTrainer), SkillName.AnimalTaming);
            var waiting = NpcAudit.Check(service);
            Assert.Equal(NpcSpawnerIssue.Waiting, waiting.SpawnerIssue);
            Assert.True(NpcAudit.TryRefill(waiting, out var error), error);
            Assert.Equal(2, spawner.Spawned.Count);
            Assert.Contains(original, spawner.Spawned.Keys);
            Assert.Single(spawner.Spawned.Keys.OfType<AnimalTrainer>());
            Assert.False(NpcAudit.TryRefill(waiting, out _));
        }
        finally
        {
            spawner.Delete();
            region.Unregister();
        }
    }

    [Fact]
    public void WalkingRouteRejectsAClearTileBehindWalls()
    {
        var map = Map.Felucca;
        var anchor = new Point3D(337, 337, 0);
        var region = new Region("NPC route test", map, 100, new Rectangle2D(330, 330, 20, 20));
        var walls = new List<Item>();
        region.Register();
        try
        {
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != 2)
                    {
                        continue;
                    }

                    var wall = new Item(TestTiles.Wall) { Movable = false };
                    walls.Add(wall);
                    wall.MoveToWorld(new Point3D(anchor.X + x, anchor.Y + y, 0), map);
                }
            }

            var service = new NpcService(map, region, anchor, "Test stable", nameof(AnimalTrainer),
                Approach: new Point3D(333, 337, 0));
            Assert.True(NpcAudit.CanPlace(service, anchor));
            Assert.Null(NpcAuditRoutes.Build(service).WalkStepsToService(anchor));
            var finding = NpcAudit.Check(service);
            Assert.Equal(NpcAuditStatus.Missing, finding.Status);
            Assert.DoesNotContain(finding.Candidates, candidate => global::Server.Utility.InRange(candidate.Location, anchor, 2));
            var spawner = new Spawner(1, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), spawnedNames: [nameof(AnimalTrainer)]);
            try
            {
                spawner.MoveToWorld(anchor, map);
                spawner.SpawnBounds = new Rectangle3D(anchor.X, anchor.Y, anchor.Z, 1, 1, 0);
                Assert.Equal(NpcSpawnerIssue.Blocked, NpcAudit.Check(service).SpawnerIssue);
                Assert.False(NpcAudit.TryRefill(NpcAudit.Check(service), out _));
                Assert.Empty(spawner.Spawned);
            }
            finally
            {
                spawner.Delete();
            }

            var threshold = new Point3D(anchor.X - 2, anchor.Y, anchor.Z);
            walls.Single(wall => wall.Location == threshold).Delete();
            var door = new DarkWoodDoor(DoorFacing.WestCW) { ItemID = TestTiles.Door, Locked = true };
            var visitor = new PlayerMobile { Player = true, Race = Race.Human };
            try
            {
                door.MoveToWorld(threshold, map);
                visitor.MoveToWorld(service.Approach!.Value, map);
                Assert.Null(NpcAuditRoutes.Build(service).WalkStepsToService(anchor));
                door.Locked = false;
                Assert.NotNull(NpcAuditRoutes.Build(service).WalkStepsToService(anchor));
                Assert.False(door.Open);
            }
            finally
            {
                visitor.Delete();
                door.Delete();
            }
        }
        finally
        {
            foreach (var wall in walls)
            {
                wall.Delete();
            }

            region.Unregister();
        }
    }

    [Fact]
    public void FailedPlacementWriteRollsBackTheSpawnerAndMobile()
    {
        var map = Map.Felucca;
        var anchor = new Point3D(337, 337, 0);
        var region = new Region("NPC audit rollback test", map, 100, new Rectangle2D(330, 330, 20, 20));
        region.Register();
        var invalidDestination = Directory.CreateTempSubdirectory("npc-audit-directory-");

        try
        {
            var service = new NpcService(map, region, anchor, "Test stable", nameof(AnimalTrainer));
            var reviewed = NpcAudit.Check(service);
            Assert.Equal(NpcAuditStatus.Missing, reviewed.Status);
            Assert.False(NpcAuditPlacements.TryAdd(invalidDestination.FullName, reviewed, out var spawner, out _));
            Assert.Null(spawner);
            Assert.Equal(NpcAuditStatus.Missing, NpcAudit.Check(service).Status);
        }
        finally
        {
            region.Unregister();
            invalidDestination.Delete();
        }
    }

    [SkippableFact]
    public void JhelomContractsPlaceWorkingAnimalTrainersOnBothRealFacets()
    {
        Skip.If(Environment.GetEnvironmentVariable("MODERNUO_NPC_AUDIT_ASSETS") == null);
        var services = NpcAudit.LoadContracts(Path.Combine(Core.BaseDirectory, "Data", "NpcAudit", "services.json"));
        Assert.Equal(2, services.Count(service => service.Region.Name == "Jhelom"));
        var path = Path.Combine(Path.GetTempPath(), $"npc-audit-real-{Guid.NewGuid()}.json");

        try
        {
            foreach (var service in services.Where(service => service.Region.Name == "Jhelom"))
            {
                var finding = NpcAudit.Check(service);
                Assert.Equal(NpcAuditStatus.Missing, finding.Status);
                Assert.True(service.Map.CanSpawnMobile(finding.Placement!.Value));
                Assert.NotNull(service.Approach);
                Assert.InRange(finding.Candidates.Length, 1, 3);
                Assert.All(finding.Candidates, candidate => Assert.True(service.ServiceArea!.Value.Contains(candidate.Location)));
                var existing = new Spawner(1, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10),
                    spawnedNames: [nameof(AnimalTrainer)]);
                try
                {
                    var tile = finding.Placement.Value;
                    existing.MoveToWorld(tile, service.Map);
                    existing.SpawnBounds = new Rectangle3D(tile.X, tile.Y, tile.Z, 1, 1, 0);
                    existing.Running = false;
                    var stopped = NpcAudit.Check(service);
                    Assert.Equal(NpcSpawnerIssue.Stopped, stopped.SpawnerIssue);
                    Assert.True(NpcAudit.TryRefill(stopped, out var refillError), refillError);
                    WalkAndTrain(service, Assert.IsType<AnimalTrainer>(Assert.Single(existing.Spawned.Keys)));
                    Assert.False(NpcAudit.TryRefill(stopped, out _));
                    Assert.Single(existing.Spawned.Keys);
                }
                finally
                {
                    existing.Delete();
                }

                output.WriteLine($"{service.Map} Jhelom AnimalTrainer placement {finding.Placement.Value}");
                Assert.True(NpcAuditPlacements.TryAdd(path, finding, out var spawner, out var error), error);
                try
                {
                    var trainer = Assert.IsType<AnimalTrainer>(Assert.Single(spawner.Spawned.Keys));
                    Assert.Same(service.Map, trainer.Map);
                    WalkAndTrain(service, trainer);
                    Assert.False(NpcAuditPlacements.TryAdd(path, finding, out _, out _));
                    Assert.Equal(NpcAuditStatus.Present, NpcAudit.Check(service).Status);
                }
                finally
                {
                    spawner.Delete();
                }
            }

            Assert.Equal(2, NpcAuditPlacements.Restore(path));
            Assert.Equal(0, NpcAuditPlacements.Restore(path));
        }
        finally
        {
            foreach (var service in services)
            {
                foreach (var spawner in service.Map.GetItemsInRange<BaseSpawner>(service.Anchor, 6))
                {
                    if (spawner.Guid == NpcAuditPlacements.GetId(service, typeof(AnimalTrainer)))
                    {
                        spawner.Delete();
                        break;
                    }
                }
            }

            File.Delete(path);
        }
    }

    [SkippableFact]
    public void JhelomVendorPackRelocatesTheExistingTrainerWithoutReplacingIt()
    {
        Skip.If(Environment.GetEnvironmentVariable("MODERNUO_NPC_AUDIT_ASSETS") == null);
        var services = NpcAudit.LoadContracts(Path.Combine(Core.BaseDirectory, "Data", "NpcAudit", "services.json"));
        Assert.Equal(2, services.Length);

        foreach (var service in services)
        {
            var facet = service.Map.Name.ToLowerInvariant();
            var path = Path.Combine(Core.BaseDirectory, "Data", "Spawns", "post-uoml", facet, "Vendors.json");
            var definitions = JsonConfig.Deserialize<List<SpawnerDto>>(path, SpawnerJsonSerializer.Options);
            var definition = Assert.Single(definitions, item => item.Name == "AnimalTrainer (Jhelom)");
            var previous = (definition with { Location = service.Anchor }).ToSpawner();
            try
            {
                previous.MoveToWorld(service.Anchor, service.Map);
                previous.Respawn();
                var trainer = Assert.IsType<AnimalTrainer>(Assert.Single(previous.Spawned.Keys));
                Assert.Equal(NpcAuditStatus.Unreachable, NpcAudit.Check(service).Status);
                if (service.Map == Map.Felucca)
                {
                    trainer.MoveToWorld(definition.Location, service.Map);
                    Assert.False(service.Map.CanSpawnMobile(definition.Location));
                }

                var added = 0;
                var updated = 0;
                TownNpcSpawns.ReconcileDefinition(definition, ref added, ref updated);
                Assert.Equal(0, added);
                Assert.Equal(1, updated);
                Assert.Equal(definition.Location, previous.Location);
                Assert.Equal(definition.Location, trainer.Home);
                Assert.Same(trainer, Assert.Single(previous.Spawned.Keys));
                Assert.Equal(NpcAuditStatus.Present, NpcAudit.Check(service).Status);
                WalkAndTrain(service, trainer);

                TownNpcSpawns.ReconcileDefinition(definition, ref added, ref updated);
                Assert.Equal(0, added);
                Assert.Equal(1, updated);
                Assert.Same(trainer, Assert.Single(previous.Spawned.Keys));
            }
            finally
            {
                previous.Delete();
            }
        }
    }

    private static void WalkAndTrain(NpcService service, AnimalTrainer trainer)
    {
        var player = new PlayerMobile { Player = true, Race = Race.Human };
        var gold = new Gold(50);
        try
        {
            Assert.True(NpcAuditRoutes.Build(service).TryGetWalk(trainer.Location, out var start, out var directions));
            Assert.Equal(service.Approach, start);
            Assert.NotEmpty(directions);
            player.MoveToWorld(start, service.Map);
            Assert.False(player.InRange(trainer.Location, 2));

            foreach (var direction in directions)
            {
                player.Direction = direction;
                Assert.True(player.Move(direction), $"Could not take {direction} from {player.Location}.");
            }

            Assert.True(player.InRange(trainer.Location, 2));
            Assert.True(player.InLOS(trainer));
            var before = player.Skills[SkillName.AnimalTaming].BaseFixedPoint;
            Assert.True(trainer.Teach(SkillName.AnimalTaming, player, 0, false));
            Assert.True(gold.DropToMobile(player, trainer, Point3D.Zero));
            Assert.True(gold.Deleted);
            Assert.Equal(before + 50, player.Skills[SkillName.AnimalTaming].BaseFixedPoint);
        }
        finally
        {
            gold.Delete();
            player.Delete();
        }
    }
}
