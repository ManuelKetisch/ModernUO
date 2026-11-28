using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Server.Gumps;
using Server.Items;
using Server.Logging;
using Server.Network;
using Server.Regions;

namespace Server.Engines.Spawners;

public static class NpcAuditCommands
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(NpcAuditCommands));
    private static NpcService[] _contracts = [];
    private static (int Facet, int Art, Point3D Anchor)[] _signIndex = [];
    private static readonly HashSet<Mobile> _runningAudits = [];

    private static string DataPath(string file) => Path.Combine(Core.BaseDirectory, "Data", "NpcAudit", file);

    public static void Configure()
    {
        CommandSystem.Register("AuditRegion", AccessLevel.GameMaster, AuditRegion);
        CommandSystem.Register("AddPackSpawn", AccessLevel.GameMaster, AddPackSpawn);
    }

    public static void Initialize()
    {
        EventSink.ServerStarted += () =>
        {
            try
            {
                _contracts = NpcAudit.LoadContracts(DataPath("services.json"));
            }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
            {
                _logger.Error(error, "Could not load NPC audit service contracts.");
            }

            try
            {
                var path = Path.Combine(Core.BaseDirectory, "Data", "signs.cfg");
                _signIndex = File.Exists(path) ? NpcAudit.LoadSignIndex(path) : [];
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                _logger.Error(error, "Could not load the NPC audit sign index.");
            }

            var restored = NpcAuditPlacements.Restore(DataPath("placements.json"), _contracts);
            if (restored > 0)
            {
                _logger.Information("Restored {Count} NPC audit placements.", restored);
            }
        };
    }

    [Usage("AuditRegion [town name]")]
    [Description("Review missing shop and service NPCs in a town on your current facet.")]
    private static void AuditRegion(CommandEventArgs e)
    {
        var owner = e.Mobile;
        var map = owner.Map;
        var region = e.Arguments.Length == 0
            ? NpcAudit.TownAt(owner.Location, map)
            : FindNamedTown(map, string.Join(' ', e.Arguments));
        if (region == null)
        {
            owner.SendMessage("Stand in a town or enter its name. Example [AuditRegion Jhelom");
            return;
        }

        if (!_runningAudits.Add(owner))
        {
            owner.SendMessage("Your current town audit is still running.");
            return;
        }

        owner.CloseGump<NpcAuditGump>();
        owner.SendMessage($"Checking NPC services in {region.Name}, {map.Name}.");
        var services = _contracts.Where(service => service.Region == region).ToList();
        foreach (var (facet, art, anchor) in _signIndex)
        {
            if (NpcAudit.SignAppliesToMap(facet, map) && region.Contains(anchor))
            {
                NpcAudit.AddSign(services, region, anchor, art);
            }
        }

        var blocks = new HashSet<(int X, int Y)>();
        foreach (var area in region.Area)
        {
            for (var x = Math.Max(0, area.Start.X) / 8; x <= (Math.Min(map.Width, area.End.X) - 1) / 8; x++)
            {
                for (var y = Math.Max(0, area.Start.Y) / 8; y <= (Math.Min(map.Height, area.End.Y) - 1) / 8; y++)
                {
                    blocks.Add((x, y));
                }
            }
        }

        // Tile matrices and spatial enumerators are confined to the game loop.
        var queue = new Queue<(int X, int Y)>(blocks.OrderBy(block => block.X).ThenBy(block => block.Y));
        var findings = new List<NpcFinding>();
        var checkedServices = 0;
        var interval = TimeSpan.FromMilliseconds(20);
        Timer.DelayCall(interval, ContinueAudit);

        void ContinueAudit()
        {
            try
            {
                ScanNext();
            }
            catch (Exception error)
            {
                _runningAudits.Remove(owner);
                _logger.Error(error, "NPC audit failed for {Region} on {Map}.", region.Name, map);
                owner.SendMessage("The town audit could not finish. See the server log for details.");
            }
        }

        void ScanNext()
        {
            if (owner.NetState == null || owner.AccessLevel < AccessLevel.GameMaster)
            {
                _runningAudits.Remove(owner);
                return;
            }

            if (World.WorldState is WorldState.Saving or WorldState.PendingSave)
            {
                Timer.DelayCall(interval, ContinueAudit);
                return;
            }

            if (queue.Count > 0)
            {
                var scanned = 0;
                while (scanned++ < 8 && queue.TryDequeue(out var block))
                {
                    ScanBlock(region, services, block.X, block.Y);
                }

                Timer.DelayCall(interval, ContinueAudit);
                return;
            }

            var end = Math.Min(checkedServices + 1, services.Count);
            for (; checkedServices < end; checkedServices++)
            {
                var finding = NpcAudit.Check(services[checkedServices]);
                if (finding.Status != NpcAuditStatus.Present)
                {
                    findings.Add(finding);
                }
            }

            if (checkedServices < services.Count)
            {
                Timer.DelayCall(interval, ContinueAudit);
                return;
            }

            _runningAudits.Remove(owner);
            if (findings.Count == 0)
            {
                if (services.Count == 0)
                {
                    owner.SendMessage($"No shop signs or service contracts were found in {region.Name}.");
                }
                else
                {
                    owner.SendMessage($"All {services.Count} detected services in {region.Name} have a nearby NPC.");
                }
            }
            else
            {
                Show(owner, findings.ToArray(), 0);
            }
        }
    }

    internal static TownRegion FindNamedTown(Map map, string name)
    {
        foreach (var region in Region.Regions)
        {
            if (region is TownRegion town && town.Map == map && string.Equals(town.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return town;
            }
        }

        return null;
    }

    internal static void ScanBlock(Region region, List<NpcService> services, int blockX, int blockY)
    {
        var map = region.Map;
        var startX = blockX * 8;
        var startY = blockY * 8;
        var width = Math.Min(8, map.Width - startX);
        var height = Math.Min(8, map.Height - startY);
        foreach (var sign in map.GetItemsInBounds<Sign>(new Rectangle2D(startX, startY, width, height)))
        {
            NpcAudit.AddSign(services, region, sign.Location, sign.ItemID);
        }

        for (var dx = 0; dx < width; dx++)
        {
            for (var dy = 0; dy < height; dy++)
            {
                var x = startX + dx;
                var y = startY + dy;
                foreach (var tile in map.Tiles.GetStaticTiles(x, y))
                {
                    NpcAudit.AddSign(services, region, new Point3D(x, y, tile.Z), tile.ID);
                }
            }
        }
    }

    [Usage("AddPackSpawn <NPC type>")]
    [Description("Review an automatically chosen nearby tile for a known town service NPC.")]
    private static void AddPackSpawn(CommandEventArgs e)
    {
        var owner = e.Mobile;
        if (e.Arguments.Length != 1 || NpcAudit.ResolveServiceType(e.Arguments[0]) is not { } type)
        {
            owner.SendMessage("Enter a town service NPC type. Example [AddPackSpawn AnimalTrainer");
            return;
        }

        var region = NpcAudit.TownAt(owner.Location, owner.Map);
        if (region == null)
        {
            owner.SendMessage("Stand in the town where the NPC belongs.");
            return;
        }

        var service = _contracts.FirstOrDefault(contract => contract.Region == region &&
            NpcAudit.ResolveServiceType(contract.TypeName) == type &&
            Utility.InRange(owner.Location, contract.Anchor, NpcAudit.ServiceRadius));
        if (service.Region == null)
        {
            service = new NpcService(owner.Map, region, owner.Location, "Town service request", type.Name, Approach: owner.Location);
        }
        var finding = NpcAudit.Check(service);
        Show(owner, [finding], 0);
    }

    private static void Show(Mobile owner, NpcFinding[] findings, int index)
    {
        owner.CloseGump<NpcAuditGump>();
        owner.SendGump(new NpcAuditGump(owner, findings, index));
    }

    private sealed class NpcAuditGump(Mobile owner, NpcFinding[] findings, int index) : DynamicGump(90, 80)
    {
        private const int LabelHue = 0x481;

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var finding = findings[index];
            var service = finding.Service;
            builder.AddBackground(0, 0, 460, 262, 9270);
            builder.AddLabel(22, 18, LabelHue, $"{service.Region.Name}, {service.Map.Name}");
            builder.AddLabel(22, 45, LabelHue, $"{service.TypeName}    ({index + 1} / {findings.Length})");
            builder.AddLabel(22, 69, LabelHue, $"{service.Source} at {service.Anchor}");
            var status = finding.Status switch
            {
                NpcAuditStatus.Present => "This service already has a nearby NPC.",
                NpcAuditStatus.SpawnerPresent => DescribeSpawner(finding.SpawnerIssue),
                NpcAuditStatus.Unreachable => "The NPC is present. No public route to it was found.",
                NpcAuditStatus.NoPlacement => "No usable placement with a public route was found.",
                NpcAuditStatus.UnavailableType => "The NPC type is unavailable.",
                _ => $"Suggested placement {finding.Placement.Value}"
            };
            builder.AddLabel(22, 104, LabelHue, status);
            if (finding.Status == NpcAuditStatus.Missing)
            {
                builder.AddButton(22, 137, 4005, 4007, 3);
                builder.AddLabel(59, 137, LabelHue, "Add NPC and save placement");
                var candidate = Array.Find(finding.Candidates, candidate => candidate.Location == finding.Placement.Value);
                var shelter = candidate.Sheltered ? "Sheltered" : "Open air";
                builder.AddLabel(22, 166, LabelHue, $"{shelter}. {candidate.WalkSteps} steps to speaking range.");
                if (finding.Candidates.Length > 1)
                {
                    builder.AddButton(263, 137, 4005, 4007, 5);
                    builder.AddLabel(300, 137, LabelHue, "Next tile");
                }
            }
            else if (finding.CanRefill)
            {
                builder.AddButton(22, 137, 4005, 4007, 4);
                var action = finding.SpawnerIssue == NpcSpawnerIssue.Stopped ? "Start and refill existing" : "Refill existing";
                builder.AddLabel(59, 137, LabelHue, action);
            }

            if (finding.Spawner is { } spawner)
            {
                builder.AddLabel(22, 166, LabelHue, $"Existing spawner at {spawner.Location}");
            }

            if (index > 0)
            {
                builder.AddButton(22, 215, 4014, 4016, 1);
                builder.AddLabel(59, 215, LabelHue, "Previous");
            }

            if (index + 1 < findings.Length)
            {
                builder.AddButton(163, 215, 4005, 4007, 2);
                builder.AddLabel(200, 215, LabelHue, "Next");
            }

            builder.AddButton(306, 215, 4017, 4019, 0);
            builder.AddLabel(343, 215, LabelHue, "Close");
        }

        private static string DescribeSpawner(NpcSpawnerIssue issue) => issue switch
        {
            NpcSpawnerIssue.Stopped => "The matching spawner is stopped.",
            NpcSpawnerIssue.Waiting => "The spawner is waiting on its respawn timer.",
            NpcSpawnerIssue.Idle => "The running spawner has an empty slot.",
            NpcSpawnerIssue.Disabled => "The matching spawner entry is disabled.",
            NpcSpawnerIssue.InvalidEntry => "The spawner has an invalid NPC entry.",
            NpcSpawnerIssue.Blocked => "The spawner is blocked or has no public route.",
            NpcSpawnerIssue.Capacity => "The spawner has no free slot for this NPC.",
            NpcSpawnerIssue.Multiple => "Multiple spawner entries match this service.",
            _ => "The existing spawner configuration needs review."
        };

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != owner || owner.AccessLevel < AccessLevel.GameMaster)
            {
                return;
            }

            switch (info.ButtonID)
            {
                case 1 when index > 0:
                case 2 when index + 1 < findings.Length:
                {
                    Show(owner, findings, index + (info.ButtonID == 1 ? -1 : 1));
                    break;
                }
                case 3 when findings[index].Status == NpcAuditStatus.Missing:
                {
                    var finding = findings[index];
                    var service = finding.Service;
                    if (NpcAuditPlacements.TryAdd(DataPath("placements.json"), finding, out var spawner, out var error))
                    {
                        owner.SendMessage($"Added {service.TypeName} at {spawner.Location} and saved the placement.");
                        _logger.Information("{User} added NPC placement {Id} at {Location} on {Map}.",
                            owner, spawner.Guid, spawner.Location, spawner.Map);
                    }
                    else
                    {
                        owner.SendMessage(error);
                    }

                    findings[index] = NpcAudit.Check(service);
                    Show(owner, findings, index);
                    break;
                }
                case 4 when findings[index].CanRefill:
                {
                    var finding = findings[index];
                    if (NpcAudit.TryRefill(finding, out var error))
                    {
                        owner.SendMessage($"Refilled {finding.Service.TypeName} at {finding.Spawner.Location}.");
                        _logger.Information("{User} refilled NPC spawner {Id} on {Map}.",
                            owner, finding.Spawner.Guid, finding.Service.Map);
                    }
                    else
                    {
                        owner.SendMessage(error);
                    }

                    findings[index] = NpcAudit.Check(finding.Service);
                    Show(owner, findings, index);
                    break;
                }
                case 5 when findings[index].Candidates is { Length: > 1 } candidates:
                {
                    var finding = findings[index];
                    var current = Array.FindIndex(candidates, candidate => candidate.Location == finding.Placement.Value);
                    findings[index] = finding with { Placement = candidates[(current + 1) % candidates.Length].Location };
                    Show(owner, findings, index);
                    break;
                }
            }
        }
    }
}
