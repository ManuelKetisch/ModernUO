using System;
using System.Diagnostics;
using System.Text.Json.Serialization;
using Server.Collections;
using Server.Engines.DataDriven;
using Server.Engines.Instances;
using Server.Network;

namespace Server.Engines.WebDashboard;

public sealed record DashboardPlayerDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("map")] string Map,
    [property: JsonPropertyName("region")] string Region,
    [property: JsonPropertyName("connectedSeconds")] int ConnectedSeconds,
    [property: JsonPropertyName("clientVersion")] string ClientVersion
);

public sealed record DashboardDropDto(
    [property: JsonPropertyName("sequence")] long Sequence,
    [property: JsonPropertyName("timestampUtc")] DateTime TimestampUtc,
    [property: JsonPropertyName("playerName")] string PlayerName,
    [property: JsonPropertyName("itemName")] string ItemName,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("source")] string Source
);

public sealed record DashboardWorldStatusDto(
    [property: JsonPropertyName("worldState")] string WorldState,
    [property: JsonPropertyName("uptimeSeconds")] long UptimeSeconds,
    [property: JsonPropertyName("onlinePlayers")] int OnlinePlayers,
    [property: JsonPropertyName("activeInstances")] int ActiveInstances,
    [property: JsonPropertyName("instanceSlotCapacity")] int InstanceSlotCapacity,
    [property: JsonPropertyName("activeTransientTiles")] int ActiveTransientTiles,
    [property: JsonPropertyName("codexProfileCount")] int CodexProfileCount,
    [property: JsonPropertyName("catalogGeneration")] long CatalogGeneration,
    [property: JsonPropertyName("archetypeCount")] int ArchetypeCount,
    [property: JsonPropertyName("recipeCount")] int RecipeCount,
    [property: JsonPropertyName("lootTableCount")] int LootTableCount,
    [property: JsonPropertyName("managedMemoryBytes")] long ManagedMemoryBytes,
    [property: JsonPropertyName("snapshotBuildMs")] double SnapshotBuildMs,
    [property: JsonPropertyName("capturedAtUtc")] DateTime CapturedAtUtc
);

/// <summary>
/// Immutable telemetry snapshot captured on the main game loop and published via
/// <see cref="System.Threading.Volatile.Write{T}(ref T, T)"/> for lock-free HTTP reads.
/// Contains only primitive values, strings, and immutable DTO arrays — zero Mobile, Item, or NetState references.
/// </summary>
public sealed class DashboardSnapshot
{
    public const int MaxRecentDrops = 64;

    private static readonly DashboardDropDto[] _dropRing = new DashboardDropDto[MaxRecentDrops];
    private static int _dropHead;
    private static int _dropCount;
    private static long _dropSequence;

    public static DashboardSnapshot Empty { get; } = new(
        DateTime.UnixEpoch,
        0,
        Server.WorldState.Initial.ToString(),
        0.0,
        new DashboardWorldStatusDto(
            Server.WorldState.Initial.ToString(),
            0,
            0,
            0,
            InstanceManager.SlotCount,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0.0,
            DateTime.UnixEpoch
        ),
        [],
        []
    );

    public DashboardSnapshot(
        DateTime capturedAtUtc,
        long uptimeSeconds,
        string worldState,
        double snapshotBuildMs,
        DashboardWorldStatusDto worldStatus,
        DashboardPlayerDto[] players,
        DashboardDropDto[] recentDrops
    )
    {
        CapturedAtUtc = capturedAtUtc;
        UptimeSeconds = uptimeSeconds;
        WorldState = worldState;
        SnapshotBuildMs = snapshotBuildMs;
        WorldStatus = worldStatus;
        Players = players;
        RecentDrops = recentDrops;
    }

    public DateTime CapturedAtUtc { get; }

    public long UptimeSeconds { get; }

    public string WorldState { get; }

    public double SnapshotBuildMs { get; }

    public DashboardWorldStatusDto WorldStatus { get; }

    public DashboardPlayerDto[] Players { get; }

    public DashboardDropDto[] RecentDrops { get; }

    /// <summary>
    /// Records a notable drop or codex discovery into the bounded main-loop ring buffer.
    /// Must only be called on the main game loop.
    /// </summary>
    public static void RecordNotableDrop(
        string playerName,
        string itemName,
        string category = "Loot",
        string source = ""
    )
    {
        if (string.IsNullOrWhiteSpace(itemName))
        {
            return;
        }

        var entry = new DashboardDropDto(
            ++_dropSequence,
            DateTime.UtcNow,
            string.IsNullOrWhiteSpace(playerName) ? "Unknown" : playerName.Trim(),
            itemName.Trim(),
            string.IsNullOrWhiteSpace(category) ? "Loot" : category.Trim(),
            string.IsNullOrWhiteSpace(source) ? string.Empty : source.Trim()
        );

        _dropRing[_dropHead] = entry;
        _dropHead = (_dropHead + 1) % MaxRecentDrops;
        if (_dropCount < MaxRecentDrops)
        {
            _dropCount++;
        }
    }

    internal static void ClearNotableDropsForTesting()
    {
        Array.Clear(_dropRing);
        _dropHead = 0;
        _dropCount = 0;
        _dropSequence = 0;
    }

    /// <summary>
    /// Captures a new immutable snapshot on the main game loop.
    /// Reads online players strictly from <see cref="NetState.Instances"/> (zero <see cref="World.Mobiles"/> iteration).
    /// </summary>
    public static DashboardSnapshot Capture()
    {
        var startTs = Stopwatch.GetTimestamp();
        var capturedAtUtc = DateTime.UtcNow;

        var players = CapturePlayers();
        var drops = CaptureRecentDrops();

        var activeInstances = 0;
        for (var i = 0; i < InstanceManager.SlotCount; i++)
        {
            if (InstanceManager.GetActiveSlot(i) != null)
            {
                activeInstances++;
            }
        }

        var uptimeSeconds = Math.Max(0L, Core.Uptime / 1000L);
        var worldStateName = World.WorldState.ToString();
        var managedMemoryBytes = GC.GetTotalMemory(false);
        var activeTransientTiles = InstanceManager.TotalActiveTransientTileCount;
        var codexProfiles = CodexRegistry.ProfileCount;
        var catalogGen = BritanniaDataCatalog.CatalogGeneration;
        var archetypeCount = BritanniaDataCatalog.ArchetypeCount;
        var recipeCount = BritanniaDataCatalog.RecipeCount;
        var lootTableCount = BritanniaDataCatalog.LootTableCount;

        var buildMs = Stopwatch.GetElapsedTime(startTs).TotalMilliseconds;

        var worldStatus = new DashboardWorldStatusDto(
            worldStateName,
            uptimeSeconds,
            players.Length,
            activeInstances,
            InstanceManager.SlotCount,
            activeTransientTiles,
            codexProfiles,
            catalogGen,
            archetypeCount,
            recipeCount,
            lootTableCount,
            managedMemoryBytes,
            buildMs,
            capturedAtUtc
        );

        return new DashboardSnapshot(
            capturedAtUtc,
            uptimeSeconds,
            worldStateName,
            buildMs,
            worldStatus,
            players,
            drops
        );
    }

    private static DashboardPlayerDto[] CapturePlayers()
    {
        var instances = NetState.Instances;
        if (instances.Count == 0)
        {
            return [];
        }

        using var list = PooledRefList<DashboardPlayerDto>.Create(Math.Max(8, instances.Count));
        foreach (var ns in instances)
        {
            if (ns?.Running != true)
            {
                continue;
            }

            var mobile = ns.Mobile;
            if (mobile == null || mobile.Deleted)
            {
                continue;
            }

            var name = string.IsNullOrWhiteSpace(mobile.Name) ? "Unknown" : mobile.Name;
            var mapName = mobile.Map?.Name ?? "Internal";
            var regionName = string.IsNullOrWhiteSpace(mobile.Region?.Name) ? "Wilderness" : mobile.Region.Name;
            var connectedSeconds = (int)Math.Max(0, ns.ConnectedFor.TotalSeconds);
            var clientVersion = ns.Version?.ToString() ?? "Unknown";

            list.Add(new DashboardPlayerDto(name, mapName, regionName, connectedSeconds, clientVersion));
        }

        return list.Count == 0 ? [] : list.AsSpan().ToArray();
    }

    private static DashboardDropDto[] CaptureRecentDrops()
    {
        if (_dropCount == 0)
        {
            return [];
        }

        var result = new DashboardDropDto[_dropCount];
        for (var i = 0; i < _dropCount; i++)
        {
            var idx = (_dropHead - 1 - i + MaxRecentDrops) % MaxRecentDrops;
            result[i] = _dropRing[idx];
        }

        return result;
    }
}
