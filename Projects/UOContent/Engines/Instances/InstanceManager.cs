using System;
using System.Collections.Generic;
using ModernUO.CodeGeneratedEvents;
using ModernUO.Serialization;
using Server.Collections;
using Server.Engines.ModernProtocol;
using Server.Engines.Telegraphs;
using Server.Items;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.Instances;

/// <summary>
/// Non-persisted structural tile placed inside a pooled <see cref="Map.Malas"/> instance slot.
/// Forces <see cref="SkipSerialization"/> to <c>true</c> so zero transient geometry leaks into world saves.
/// </summary>
[SerializationGenerator(0)]
public partial class TransientDungeonTile : Static
{
    [Constructible]
    public TransientDungeonTile() : base(0x051A) => Movable = false;

    [Constructible]
    public TransientDungeonTile(int itemID) : base(itemID) => Movable = false;

    [Constructible]
    public TransientDungeonTile(int itemID, int hue) : base(itemID)
    {
        Movable = false;
        Hue = hue;
    }

    public override bool SkipSerialization => true;
}

public readonly record struct InstanceTileBlueprint(int OffsetX, int OffsetY, int Z, int ItemId, int Hue = 0);

public readonly record struct InstanceSpawnBlueprint(
    string DefinitionId,
    int OffsetX,
    int OffsetY,
    int Z,
    bool IsBoss = false,
    string BossCodexId = null,
    int ObjectiveBit = -1,
    IReadOnlyList<BossPhaseDefinition> BossPhases = null
);

public sealed class InstanceBlueprint
{
    public InstanceBlueprint(
        ushort instanceId,
        string definitionId,
        string name,
        Point3D entryOffset,
        int durationMs,
        int baseScalingTier,
        ushort requiredObjectivesMask,
        IReadOnlyList<InstanceTileBlueprint> tiles,
        IReadOnlyList<InstanceSpawnBlueprint> spawns
    )
    {
        InstanceId = instanceId;
        DefinitionId = string.IsNullOrWhiteSpace(definitionId) ? $"instance_{instanceId}" : definitionId;
        Name = string.IsNullOrWhiteSpace(name) ? DefinitionId : name;
        EntryOffset = entryOffset;
        DurationMs = Math.Max(0, durationMs);
        BaseScalingTier = Math.Clamp(baseScalingTier, 1, 10);
        RequiredObjectivesMask = requiredObjectivesMask;
        Tiles = tiles ?? [];
        Spawns = spawns ?? [];
    }

    public ushort InstanceId { get; }

    public string DefinitionId { get; }

    public string Name { get; }

    public Point3D EntryOffset { get; }

    public int DurationMs { get; }

    public int BaseScalingTier { get; }

    public ushort RequiredObjectivesMask { get; }

    public IReadOnlyList<InstanceTileBlueprint> Tiles { get; }

    public IReadOnlyList<InstanceSpawnBlueprint> Spawns { get; }
}

public sealed class ActiveInstance
{
    internal readonly List<Serial> _participantSerials = [];
    internal readonly List<TransientDungeonTile> _placedTiles = [];
    internal readonly List<TransientInstanceCreature> _spawnedCreatures = [];
    internal readonly Queue<Serial> _pendingEntryQueue = new();

    internal TimerExecutionToken _placementTimer;
    internal TimerExecutionToken _entryPacingTimer;
    internal TimerExecutionToken _statusTimer;
    internal TimerExecutionToken _teardownTimer;
    internal int _placedTileCursor;

    internal ActiveInstance(
        int slotIndex,
        long instanceGeneration,
        Rectangle2D slotBounds,
        InstanceBlueprint blueprint,
        byte scalingTier,
        byte difficultyScalar,
        long startTick
    )
    {
        SlotIndex = slotIndex;
        InstanceGeneration = instanceGeneration;
        SlotBounds = slotBounds;
        Blueprint = blueprint;
        ScalingTier = scalingTier;
        DifficultyScalar = difficultyScalar;
        StartTick = startTick;
        State = InstanceWireState.Active;
    }

    public int SlotIndex { get; }

    public long InstanceGeneration { get; }

    public Rectangle2D SlotBounds { get; }

    public InstanceBlueprint Blueprint { get; }

    public InstanceWireState State { get; internal set; }

    public byte ScalingTier { get; }

    public byte DifficultyScalar { get; }

    public long StartTick { get; }

    public ushort ObjectivesMask { get; internal set; }

    public byte BossPhase { get; internal set; }

    public int PlacedTileCount => _placedTiles.Count;

    public bool IsPlacementComplete => _placedTileCursor >= Blueprint.Tiles.Count;

    public IReadOnlyList<Serial> ParticipantSerials => _participantSerials;

    public IReadOnlyList<TransientInstanceCreature> SpawnedCreatures => _spawnedCreatures;

    public Point3D WorldEntryPoint => new(
        SlotBounds.X + Math.Clamp(Blueprint.EntryOffset.X, 0, SlotBounds.Width - 1),
        SlotBounds.Y + Math.Clamp(Blueprint.EntryOffset.Y, 0, SlotBounds.Height - 1),
        Blueprint.EntryOffset.Z
    );

    public InstanceStatusSnapshot CreateStatusSnapshot(long nowTick)
    {
        var rawElapsed = nowTick - StartTick;
        var elapsedMs = rawElapsed <= 0 ? 0u : (uint)Math.Min(rawElapsed, uint.MaxValue);

        uint remainingMs = 0;
        if (Blueprint.DurationMs > 0)
        {
            var dur = (uint)Blueprint.DurationMs;
            remainingMs = elapsedMs >= dur ? 0u : dur - elapsedMs;
        }

        return new InstanceStatusSnapshot(
            Blueprint.InstanceId,
            State,
            ScalingTier,
            DifficultyScalar,
            elapsedMs,
            remainingMs,
            ObjectivesMask,
            BossPhase
        );
    }

    internal void CancelAllTimers()
    {
        _placementTimer.Cancel();
        _entryPacingTimer.Cancel();
        _statusTimer.Cancel();
        _teardownTimer.Cancel();
    }
}

/// <summary>
/// Manages the 4 verified <see cref="Map.Malas"/> <c>128×128</c> transient-static dungeon slots,
/// enforces tile/bounds budgets, handles crash/logout recovery via <see cref="InstanceReturnStore"/>,
/// performs bounded spatial-query corpse/loot recovery, and syncs <c>0x0A InstanceStatus</c>.
/// </summary>
public static class InstanceManager
{
    public const int SlotCount = 4;
    public const int SlotWidth = 128;
    public const int SlotHeight = 128;
    public const int MaxTransientTilesPerSlot = 1500;
    public const int MaxTotalTransientTiles = SlotCount * MaxTransientTilesPerSlot;
    public const int DefaultPlacementChunkSize = 150;
    public const int DefaultEntryBatchSize = 2;
    public const int CompletionTeardownDelaySeconds = 60;

    /// <summary>
    /// Four hardware-verified non-overlapping <c>128×128</c> void slots inside <see cref="Map.Malas"/> (<c>2560×2048</c>).
    /// </summary>
    public static readonly Rectangle2D[] VoidSlots =
    [
        new Rectangle2D(64, 832, SlotWidth, SlotHeight),
        new Rectangle2D(64, 1024, SlotWidth, SlotHeight),
        new Rectangle2D(64, 1216, SlotWidth, SlotHeight),
        new Rectangle2D(256, 1280, SlotWidth, SlotHeight)
    ];

    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(InstanceManager));
    private static readonly ActiveInstance[] _activeSlots = new ActiveInstance[SlotCount];
    private static readonly InstanceDungeonRegion[] _slotRegions = new InstanceDungeonRegion[SlotCount];
    private static readonly Dictionary<Serial, int> _playerToSlot = new();

    private static bool _initialized;
    private static long _nextInstanceGeneration;

    internal static Func<long> TickProvider { get; set; } = static () => Core.TickCount;

    public static void Initialize()
    {
        EnsureInitialized();
    }

    public static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        var map = Map.Malas;
        ValidateSlotLayout(map, VoidSlots);

        for (var i = 0; i < SlotCount; i++)
        {
            if (_slotRegions[i] == null)
            {
                var region = new InstanceDungeonRegion(i, VoidSlots[i], map);
                region.Register();
                _slotRegions[i] = region;
            }
        }

        _initialized = true;
    }

    /// <summary>
    /// Enforces startup bounds and pairwise non-overlap invariants across all configured void slots.
    /// </summary>
    public static void ValidateSlotLayout(Map map, ReadOnlySpan<Rectangle2D> slots)
    {
        if (map == null || map == Map.Internal)
        {
            throw new InvalidOperationException("InstanceManager requires a valid non-internal target map (Map.Malas).");
        }

        if (slots.Length == 0)
        {
            throw new InvalidOperationException("InstanceManager requires at least one void slot.");
        }

        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            if (slot.Width <= 0 || slot.Height <= 0)
            {
                throw new InvalidOperationException($"Instance slot {i} has non-positive dimensions ({slot.Width}x{slot.Height}).");
            }

            if (slot.X < 0 || slot.Y < 0 || slot.X + slot.Width > map.Width || slot.Y + slot.Height > map.Height)
            {
                throw new InvalidOperationException(
                    $"Instance slot {i} ({slot.X},{slot.Y},{slot.Width},{slot.Height}) exceeds {map.Name} bounds ({map.Width}x{map.Height})."
                );
            }

            for (var j = i + 1; j < slots.Length; j++)
            {
                var other = slots[j];
                if (RectanglesOverlap(slot, other))
                {
                    throw new InvalidOperationException(
                        $"Instance slots {i} and {j} overlap on {map.Name}."
                    );
                }
            }
        }
    }

    public static bool RectanglesOverlap(Rectangle2D a, Rectangle2D b) =>
        a.X < b.X + b.Width && a.X + a.Width > b.X && a.Y < b.Y + b.Height && a.Y + a.Height > b.Y;

    public static bool IsInsideAnySlot(Map map, Point3D location) => FindSlotIndex(map, location) >= 0;

    public static int FindSlotIndex(Map map, Point3D location)
    {
        if (map != Map.Malas)
        {
            return -1;
        }

        for (var i = 0; i < VoidSlots.Length; i++)
        {
            if (VoidSlots[i].Contains(location))
            {
                return i;
            }
        }

        return -1;
    }

    public static InstanceDungeonRegion GetSlotRegion(int slotIndex)
    {
        EnsureInitialized();
        return slotIndex >= 0 && slotIndex < SlotCount ? _slotRegions[slotIndex] : null;
    }

    public static ActiveInstance GetActiveSlot(int slotIndex) =>
        slotIndex >= 0 && slotIndex < SlotCount ? _activeSlots[slotIndex] : null;

    public static int TotalActiveTransientTileCount
    {
        get
        {
            var total = 0;
            for (var i = 0; i < SlotCount; i++)
            {
                if (_activeSlots[i] is { } active)
                {
                    total += active.PlacedTileCount;
                }
            }

            return total;
        }
    }

    public static int TotalReservedTransientTileCount
    {
        get
        {
            var total = 0;
            for (var i = 0; i < SlotCount; i++)
            {
                if (_activeSlots[i] is { } active)
                {
                    total += active.Blueprint.Tiles.Count;
                }
            }

            return total;
        }
    }

    public static bool TryGetPlayerInstance(PlayerMobile player, out ActiveInstance instance)
    {
        if (player != null && !player.Deleted &&
            _playerToSlot.TryGetValue(player.Serial, out var slotIndex) &&
            slotIndex >= 0 && slotIndex < SlotCount &&
            _activeSlots[slotIndex] is { } found)
        {
            instance = found;
            return true;
        }

        instance = null;
        return false;
    }

    public static bool TryGetStatusSnapshot(PlayerMobile player, out InstanceStatusSnapshot snapshot)
    {
        if (TryGetPlayerInstance(player, out var active))
        {
            snapshot = active.CreateStatusSnapshot(TickProvider());
            return true;
        }

        snapshot = default;
        return false;
    }

    /// <summary>
    /// Allocates a free <see cref="Map.Malas"/> void slot, validates tile budgets, records return points
    /// for players and all active pets, spawns scaled creatures, and moves entrants into the dungeon.
    /// </summary>
    public static bool TryStartInstance(
        InstanceBlueprint blueprint,
        IReadOnlyList<PlayerMobile> entrants,
        out ActiveInstance instance,
        out string error,
        bool placeSynchronously = false,
        int placementChunkSize = DefaultPlacementChunkSize
    )
    {
        EnsureInitialized();
        instance = null;
        error = null;

        if (blueprint == null)
        {
            error = "Instance blueprint is required.";
            return false;
        }

        if (entrants == null || entrants.Count == 0)
        {
            error = "At least one entrant is required.";
            return false;
        }

        if (blueprint.Tiles.Count > MaxTransientTilesPerSlot)
        {
            error = $"Blueprint exceeds per-slot transient tile budget ({blueprint.Tiles.Count} > {MaxTransientTilesPerSlot}).";
            return false;
        }

        if (TotalReservedTransientTileCount + blueprint.Tiles.Count > MaxTotalTransientTiles)
        {
            error = $"Total active transient tile budget exceeded ({TotalReservedTransientTileCount + blueprint.Tiles.Count} > {MaxTotalTransientTiles}).";
            return false;
        }

        var slotIndex = FindFreeSlotIndex();
        if (slotIndex < 0)
        {
            error = "All instanced dungeon slots are currently occupied.";
            return false;
        }

        using var validEntrants = PooledRefList<PlayerMobile>.Create();
        for (var i = 0; i < entrants.Count; i++)
        {
            var pm = entrants[i];
            if (pm != null && !pm.Deleted && !_playerToSlot.ContainsKey(pm.Serial))
            {
                validEntrants.Add(pm);
            }
        }

        if (validEntrants.Count == 0)
        {
            error = "No eligible entrants available.";
            return false;
        }

        var avgGearScore = ComputeAverageGearScore(validEntrants.AsSpan());
        TransientInstanceCreature.ComputeScalingProfile(
            validEntrants.Count,
            avgGearScore,
            blueprint.BaseScalingTier,
            out _,
            out _,
            out var scalingTier,
            out var difficultyScalar
        );

        var slotBounds = VoidSlots[slotIndex];
        var nowTick = TickProvider();
        var generation = ++_nextInstanceGeneration;
        var active = new ActiveInstance(slotIndex, generation, slotBounds, blueprint, scalingTier, difficultyScalar, nowTick);
        _activeSlots[slotIndex] = active;

        // Place first chunk (or full layout synchronously) before moving entrants in.
        var chunkSize = Math.Max(1, placementChunkSize);
        if (placeSynchronously)
        {
            while (!active.IsPlacementComplete)
            {
                StepTilePlacement(active, chunkSize);
            }
        }
        else
        {
            StepTilePlacement(active, chunkSize);
            if (!active.IsPlacementComplete)
            {
                Timer.StartTimer(
                    TimeSpan.FromMilliseconds(50),
                    TimeSpan.FromMilliseconds(50),
                    () => OnPlacementTick(slotIndex, generation, chunkSize),
                    out active._placementTimer
                );
            }
        }

        SpawnBlueprintCreatures(active, validEntrants.Count, avgGearScore);

        // Persist return entries BEFORE moving players/pets into Map.Malas.
        var entryPoint = active.WorldEntryPoint;
        for (var i = 0; i < validEntrants.Count; i++)
        {
            var pm = validEntrants[i];
            var petSerials = PooledRefList<Serial>.Create();
            try
            {
                CollectActiveFollowers(pm, ref petSerials);

                InstanceReturnStore.RecordReturn(
                    pm,
                    petSerials.AsSpan(),
                    pm.Map,
                    pm.Location,
                    slotIndex
                );
            }
            finally
            {
                petSerials.Dispose();
            }

            active._participantSerials.Add(pm.Serial);
            _playerToSlot[pm.Serial] = slotIndex;

            if (placeSynchronously || i < DefaultEntryBatchSize)
            {
                MoveEntrantAndPetsToInstance(pm, entryPoint);
            }
            else
            {
                active._pendingEntryQueue.Enqueue(pm.Serial);
            }
        }

        if (!placeSynchronously && active._pendingEntryQueue.Count > 0)
        {
            Timer.StartTimer(
                TimeSpan.FromMilliseconds(150),
                TimeSpan.FromMilliseconds(150),
                () => OnEntryPacingTick(slotIndex, generation),
                out active._entryPacingTimer
            );
        }

        if (blueprint.DurationMs > 0 && !placeSynchronously)
        {
            Timer.StartTimer(
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(5),
                () => OnStatusTick(slotIndex, generation),
                out active._statusTimer
            );
        }

        BroadcastInstanceStatus(active, $"Entered instanced dungeon: {blueprint.Name} (Tier {scalingTier}).");
        instance = active;
        return true;
    }

    /// <summary>
    /// Completes any remaining phased tile placement chunks for an active slot.
    /// </summary>
    public static int StepPendingPlacement(int slotIndex, int chunkSize = DefaultPlacementChunkSize)
    {
        var active = GetActiveSlot(slotIndex);
        if (active == null)
        {
            return 0;
        }

        return StepTilePlacement(active, Math.Max(1, chunkSize));
    }

    /// <summary>
    /// Computes a pure, side-effect-free average gear score across entrants at instance entry.
    /// </summary>
    public static int ComputeAverageGearScore(ReadOnlySpan<PlayerMobile> entrants)
    {
        if (entrants.Length == 0)
        {
            return 0;
        }

        var totalScore = 0;
        for (var i = 0; i < entrants.Length; i++)
        {
            totalScore += ComputePlayerGearScore(entrants[i]);
        }

        return totalScore / entrants.Length;
    }

    public static int ComputePlayerGearScore(Mobile mobile)
    {
        if (mobile == null || mobile.Deleted)
        {
            return 0;
        }

        var score = 0;
        var items = mobile.Items;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item == null || item.Deleted)
            {
                continue;
            }

            if (item is BaseWeapon weapon)
            {
                score += 60 + Math.Max(0, weapon.MaxDamage) * 2 + Math.Max(0, weapon.ArtifactRarity) * 15;
            }
            else if (item is BaseArmor armor)
            {
                var resistSum = armor.PhysicalResistance + armor.FireResistance + armor.ColdResistance +
                                armor.PoisonResistance + armor.EnergyResistance;
                score += 30 + Math.Max(0, resistSum) + Math.Max(0, armor.ArtifactRarity) * 12;
            }
            else if (item is BaseJewel jewel)
            {
                score += 25 + Math.Max(0, jewel.ArtifactRarity) * 12;
            }
        }

        return score;
    }

    public static void NotifyBossPhaseChanged(int slotIndex, long instanceGeneration, int newPhase)
    {
        var active = GetActiveSlot(slotIndex);
        if (active == null ||
            active.InstanceGeneration != instanceGeneration ||
            active.State != InstanceWireState.Active)
        {
            return;
        }

        var clampedPhase = (byte)Math.Clamp(newPhase, 0, byte.MaxValue);
        if (active.BossPhase == clampedPhase)
        {
            return;
        }

        active.BossPhase = clampedPhase;
        BroadcastInstanceStatus(active, $"Boss entered phase {clampedPhase}!");
    }

    public static void NotifyCreatureKilled(TransientInstanceCreature creature, Container corpse)
    {
        _ = corpse;

        if (creature == null)
        {
            return;
        }

        var active = GetActiveSlot(creature.InstanceSlotIndex);
        if (active == null ||
            active.State != InstanceWireState.Active ||
            active.InstanceGeneration != creature.InstanceGeneration ||
            !active._spawnedCreatures.Contains(creature))
        {
            return;
        }

        if (creature.ObjectiveBit is >= 0 and < 16)
        {
            active.ObjectivesMask |= (ushort)(1 << creature.ObjectiveBit);
        }

        var snapshot = active.CreateStatusSnapshot(TickProvider());
        var clearTimeMs = (int)Math.Min(snapshot.ElapsedMs, int.MaxValue);

        if (creature.IsInstanceBoss)
        {
            var bossId = string.IsNullOrWhiteSpace(creature.BossCodexId)
                ? (creature.Name ?? active.Blueprint.DefinitionId)
                : creature.BossCodexId;

            for (var i = 0; i < active._participantSerials.Count; i++)
            {
                if (World.FindMobile(active._participantSerials[i]) is PlayerMobile { Deleted: false } pm)
                {
                    CodexRegistry.RecordBossKill(pm, bossId, clearTimeMs);
                }
            }
        }

        var isCleared = active.Blueprint.RequiredObjectivesMask == 0
            ? creature.IsInstanceBoss
            : (active.ObjectivesMask & active.Blueprint.RequiredObjectivesMask) == active.Blueprint.RequiredObjectivesMask;

        if (isCleared)
        {
            for (var i = 0; i < active._participantSerials.Count; i++)
            {
                if (World.FindMobile(active._participantSerials[i]) is PlayerMobile { Deleted: false } pm)
                {
                    CodexRegistry.RecordInstanceClear(pm, active.Blueprint.DefinitionId, clearTimeMs, active.ScalingTier);
                }
            }

            active.State = InstanceWireState.Completed;
            BroadcastInstanceStatus(
                active,
                $"Instance cleared: {active.Blueprint.Name}! Evacuating shortly."
            );

            active._statusTimer.Cancel();
            active._teardownTimer.Cancel();
            var slotIndex = active.SlotIndex;
            var generation = active.InstanceGeneration;
            Timer.StartTimer(
                TimeSpan.FromSeconds(CompletionTeardownDelaySeconds),
                () => TeardownSlotIfGeneration(slotIndex, generation),
                out active._teardownTimer
            );
        }
        else
        {
            BroadcastInstanceStatus(active, null);
        }
    }

    /// <summary>
    /// Runs after world load (<see cref="InstanceReturnStore.PostDeserialize"/>): resolves persisted return
    /// records strictly via <see cref="World.FindMobile"/> (zero <c>World.Mobiles</c> iteration), evacuates
    /// offline and online players plus all bonded/unbonded pets and pack animals, and runs bounded spatial-query
    /// cleanup across the 4 <see cref="Map.Malas"/> void slots.
    /// </summary>
    public static int OnPostWorldLoadRecovery()
    {
        EnsureInitialized();

        var recoveredPlayers = 0;
        var entries = PooledRefList<InstanceReturnEntry>.Create();
        try
        {
            InstanceReturnStore.CopyEntriesSnapshot(ref entries);

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (EvacuateStoredEntry(entry))
                {
                    recoveredPlayers++;
                }

                InstanceReturnStore.Remove(entry.PlayerSerial);
            }
        }
        finally
        {
            entries.Dispose();
        }

        for (var slotIndex = 0; slotIndex < SlotCount; slotIndex++)
        {
            if (_activeSlots[slotIndex] == null)
            {
                SweepSlotEntitiesAndRecoverLoot(VoidSlots[slotIndex], null, null, Point3D.Zero);
            }
        }

        if (recoveredPlayers > 0)
        {
            _logger.Information(
                "InstanceManager post-load recovery evacuated {Count} player record(s) from transient dungeon slots.",
                recoveredPlayers
            );
        }

        return recoveredPlayers;
    }

    [OnEvent(nameof(PlayerMobile.PlayerLoginEvent))]
    public static void OnPlayerLogin(PlayerMobile player)
    {
        if (player == null || player.Deleted)
        {
            return;
        }

        var hasReturnRecord = InstanceReturnStore.TryGet(player.Serial, out var entry);
        var inSlotNow = FindSlotIndex(player.Map, player.Location);
        var inSlotLogout = player.Map == Map.Internal
            ? FindSlotIndex(player.LogoutMap, player.LogoutLocation)
            : -1;

        var activeSlot = TryGetPlayerInstance(player, out var active) ? active.SlotIndex : -1;

        // If player belongs to a live active instance in their current slot, keep them inside.
        if (activeSlot >= 0 && (inSlotNow == activeSlot || inSlotLogout == activeSlot))
        {
            if (player.NetState is { } ns && !ModernProtocolRouter.HasCap(ns, ModernClientCaps.Cap_InstanceStatus))
            {
                player.SendMessage(0x59, $"Reconnected to active instance: {active.Blueprint.Name}.");
            }

            return;
        }

        if (!hasReturnRecord && inSlotNow < 0 && inSlotLogout < 0)
        {
            return;
        }

        var returnMap = entry?.ReturnMap;
        var returnLocation = entry?.ReturnLocation ?? Point3D.Zero;
        InstanceReturnStore.ResolveSafeReturn(returnMap, returnLocation, out var safeMap, out var safeLoc);

        EvacuateMobileAndPets(player, entry?.PetSerials, safeMap, safeLoc);
        InstanceReturnStore.Remove(player.Serial);
        _playerToSlot.Remove(player.Serial);

        if (player.NetState is { } loggedInNs)
        {
            InstanceStatusHandler.SendInstanceCleared(loggedInNs);
        }

        player.SendMessage(0x59, "You and your companions have been safely returned from a closed dungeon instance.");
    }

    /// <summary>
    /// Evacuates all remaining players and pets, recovers player corpses and dropped loot via bounded
    /// spatial queries, deletes all transient tiles and creatures, and releases the slot.
    /// </summary>
    public static int TeardownSlot(int slotIndex, bool sendExitStatus = true)
    {
        if (slotIndex < 0 || slotIndex >= SlotCount)
        {
            return 0;
        }

        var active = _activeSlots[slotIndex];
        var slotBounds = VoidSlots[slotIndex];
        Map fallbackChestMap = InstanceReturnStore.ResolveFallbackMap();
        var fallbackChestLoc = InstanceReturnStore.BritainBankFallbackLocation;
        PlayerMobile primaryParticipant = null;

        if (active != null)
        {
            active.State = InstanceWireState.Evacuating;
            active.CancelAllTimers();

            for (var i = 0; i < active._participantSerials.Count; i++)
            {
                var playerSerial = active._participantSerials[i];
                _playerToSlot.Remove(playerSerial);

                var hasEntry = InstanceReturnStore.TryGet(playerSerial, out var entry);
                InstanceReturnStore.ResolveSafeReturn(
                    entry?.ReturnMap,
                    entry?.ReturnLocation ?? Point3D.Zero,
                    out var safeMap,
                    out var safeLoc
                );

                if (i == 0)
                {
                    fallbackChestMap = safeMap;
                    fallbackChestLoc = safeLoc;
                }

                if (World.FindMobile(playerSerial) is PlayerMobile { Deleted: false } pm)
                {
                    primaryParticipant ??= pm;
                    EvacuateMobileAndPets(pm, entry?.PetSerials, safeMap, safeLoc);

                    if (sendExitStatus && pm.NetState is { } ns)
                    {
                        InstanceStatusHandler.SendInstanceCleared(ns);
                    }
                }
                else if (hasEntry)
                {
                    EvacuateStoredPetsOnly(entry.PetSerials, safeMap, safeLoc);
                }

                InstanceReturnStore.Remove(playerSerial);
            }

            // Delete tracked transient tiles & creatures first, then run spatial sweep for stragglers/corpses.
            for (var i = active._placedTiles.Count - 1; i >= 0; i--)
            {
                var tile = active._placedTiles[i];
                if (tile != null && !tile.Deleted)
                {
                    tile.Delete();
                }
            }

            active._placedTiles.Clear();

            for (var i = active._spawnedCreatures.Count - 1; i >= 0; i--)
            {
                var mob = active._spawnedCreatures[i];
                if (mob != null && !mob.Deleted)
                {
                    mob.Delete();
                }
            }

            active._spawnedCreatures.Clear();
            active._participantSerials.Clear();
            active._pendingEntryQueue.Clear();
            _activeSlots[slotIndex] = null;
        }

        return SweepSlotEntitiesAndRecoverLoot(slotBounds, primaryParticipant, fallbackChestMap, fallbackChestLoc);
    }

    /// <summary>
    /// Counts remaining transient entities (<see cref="TransientDungeonTile"/> + <see cref="TransientInstanceCreature"/>)
    /// inside a single <see cref="Map.Malas"/> slot using bounded spatial queries only.
    /// </summary>
    public static int CountTransientEntitiesInSlot(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= SlotCount || Map.Malas == null)
        {
            return 0;
        }

        var bounds = VoidSlots[slotIndex];
        var count = 0;

        foreach (var item in Map.Malas.GetItemsInBounds<TransientDungeonTile>(bounds))
        {
            if (!item.Deleted)
            {
                count++;
            }
        }

        foreach (var mob in Map.Malas.GetMobilesInBounds<TransientInstanceCreature>(bounds))
        {
            if (!mob.Deleted)
            {
                count++;
            }
        }

        return count;
    }

    internal static void ResetAllForTesting()
    {
        for (var i = 0; i < SlotCount; i++)
        {
            TeardownSlot(i, sendExitStatus: false);
        }

        _playerToSlot.Clear();
        InstanceReturnStore.ClearAllForTesting();
        TickProvider = static () => Core.TickCount;
    }

    private static int FindFreeSlotIndex()
    {
        for (var i = 0; i < SlotCount; i++)
        {
            if (_activeSlots[i] == null)
            {
                return i;
            }
        }

        return -1;
    }

    private static int StepTilePlacement(ActiveInstance active, int chunkSize)
    {
        var tiles = active.Blueprint.Tiles;
        var placedThisStep = 0;
        var slotBounds = active.SlotBounds;

        while (active._placedTileCursor < tiles.Count &&
               placedThisStep < chunkSize &&
               active._placedTiles.Count < MaxTransientTilesPerSlot)
        {
            var spec = tiles[active._placedTileCursor++];
            var worldX = slotBounds.X + Math.Clamp(spec.OffsetX, 0, slotBounds.Width - 1);
            var worldY = slotBounds.Y + Math.Clamp(spec.OffsetY, 0, slotBounds.Height - 1);

            var tile = new TransientDungeonTile(spec.ItemId, spec.Hue);
            tile.MoveToWorld(new Point3D(worldX, worldY, spec.Z), Map.Malas);
            active._placedTiles.Add(tile);
            placedThisStep++;
        }

        return placedThisStep;
    }

    private static void TeardownSlotIfGeneration(int slotIndex, long expectedGeneration)
    {
        var active = GetActiveSlot(slotIndex);
        if (active == null || active.InstanceGeneration != expectedGeneration)
        {
            return;
        }

        TeardownSlot(slotIndex);
    }

    private static void OnPlacementTick(int slotIndex, long expectedGeneration, int chunkSize)
    {
        var active = GetActiveSlot(slotIndex);
        if (active == null || active.InstanceGeneration != expectedGeneration)
        {
            return;
        }

        StepTilePlacement(active, chunkSize);
        if (active.IsPlacementComplete)
        {
            active._placementTimer.Cancel();
        }
    }

    private static void OnEntryPacingTick(int slotIndex, long expectedGeneration)
    {
        var active = GetActiveSlot(slotIndex);
        if (active == null || active.InstanceGeneration != expectedGeneration)
        {
            return;
        }

        var entryPoint = active.WorldEntryPoint;
        var moved = 0;

        while (active._pendingEntryQueue.Count > 0 && moved < DefaultEntryBatchSize)
        {
            var serial = active._pendingEntryQueue.Dequeue();
            if (World.FindMobile(serial) is PlayerMobile { Deleted: false } pm &&
                pm.Map != null && pm.Map != Map.Internal)
            {
                MoveEntrantAndPetsToInstance(pm, entryPoint);
                moved++;
            }
            else
            {
                active._participantSerials.Remove(serial);
                _playerToSlot.Remove(serial);
                InstanceReturnStore.Remove(serial);
            }
        }

        if (active._pendingEntryQueue.Count == 0)
        {
            active._entryPacingTimer.Cancel();
        }
    }

    private static void OnStatusTick(int slotIndex, long expectedGeneration)
    {
        var active = GetActiveSlot(slotIndex);
        if (active == null ||
            active.InstanceGeneration != expectedGeneration ||
            active.State != InstanceWireState.Active)
        {
            return;
        }

        var snapshot = active.CreateStatusSnapshot(TickProvider());
        if (active.Blueprint.DurationMs > 0 && snapshot.RemainingMs == 0)
        {
            active.State = InstanceWireState.Failed;
            BroadcastInstanceStatus(active, $"Instance timed out: {active.Blueprint.Name}. Evacuating.");
            TeardownSlot(slotIndex);
            return;
        }

        BroadcastInstanceStatus(active, null);
    }

    private static void SpawnBlueprintCreatures(ActiveInstance active, int entrantCount, int avgGearScore)
    {
        var spawns = active.Blueprint.Spawns;
        var slotBounds = active.SlotBounds;

        for (var i = 0; i < spawns.Count; i++)
        {
            var spec = spawns[i];
            var creature = new TransientInstanceCreature(spec.DefinitionId)
            {
                InstanceSlotIndex = active.SlotIndex,
                InstanceGeneration = active.InstanceGeneration,
                InstanceId = active.Blueprint.InstanceId,
                IsInstanceBoss = spec.IsBoss,
                BossCodexId = spec.BossCodexId,
                ObjectiveBit = spec.ObjectiveBit
            };

            creature.ApplyInstanceScaling(entrantCount, avgGearScore, active.Blueprint.BaseScalingTier);

            if (spec.BossPhases is { Count: > 0 })
            {
                creature.AttachBossController(spec.BossPhases);
            }

            var worldX = slotBounds.X + Math.Clamp(spec.OffsetX, 0, slotBounds.Width - 1);
            var worldY = slotBounds.Y + Math.Clamp(spec.OffsetY, 0, slotBounds.Height - 1);
            creature.MoveToWorld(new Point3D(worldX, worldY, spec.Z), Map.Malas);
            creature.Home = creature.Location;
            creature.RangeHome = 12;

            active._spawnedCreatures.Add(creature);
        }
    }

    private static void CollectActiveFollowers(PlayerMobile player, ref PooledRefList<Serial> petSerials)
    {
        var followers = player.AllFollowers;
        if (followers == null || followers.Count == 0)
        {
            return;
        }

        foreach (var follower in followers)
        {
            if (follower is BaseCreature { Deleted: false, Controlled: true, IsStabled: false } pet &&
                pet.ControlMaster == player &&
                pet.Map != null && pet.Map != Map.Internal)
            {
                petSerials.Add(pet.Serial);
            }
        }
    }

    private static void MoveEntrantAndPetsToInstance(PlayerMobile player, Point3D entryPoint)
    {
        using var pets = PooledRefList<BaseCreature>.Create();
        var followers = player.AllFollowers;
        if (followers != null)
        {
            foreach (var follower in followers)
            {
                if (follower is BaseCreature { Deleted: false, Controlled: true, IsStabled: false } pet &&
                    pet.ControlMaster == player &&
                    pet.Map != null && pet.Map != Map.Internal)
                {
                    pets.Add(pet);
                }
            }
        }

        player.MoveToWorld(entryPoint, Map.Malas);

        for (var i = 0; i < pets.Count; i++)
        {
            pets[i].MoveToWorld(entryPoint, Map.Malas);
        }
    }

    private static bool EvacuateStoredEntry(InstanceReturnEntry entry)
    {
        InstanceReturnStore.ResolveSafeReturn(
            entry.ReturnMap,
            entry.ReturnLocation,
            out var safeMap,
            out var safeLoc
        );

        var mobile = World.FindMobile(entry.PlayerSerial);
        if (mobile is PlayerMobile { Deleted: false } pm)
        {
            EvacuateMobileAndPets(pm, entry.PetSerials, safeMap, safeLoc);
            return true;
        }

        EvacuateStoredPetsOnly(entry.PetSerials, safeMap, safeLoc);
        return false;
    }

    private static void EvacuateMobileAndPets(
        PlayerMobile player,
        Serial[] storedPetSerials,
        Map safeMap,
        Point3D safeLoc
    )
    {
        if (player.Map == Map.Internal)
        {
            if (IsInsideAnySlot(player.LogoutMap, player.LogoutLocation))
            {
                player.LogoutMap = safeMap;
                player.LogoutLocation = safeLoc;
            }
        }
        else if (IsInsideAnySlot(player.Map, player.Location))
        {
            player.MoveToWorld(safeLoc, safeMap);
        }

        var evacuatedSerials = new HashSet<Serial>();

        if (storedPetSerials != null)
        {
            for (var i = 0; i < storedPetSerials.Length; i++)
            {
                var petSerial = storedPetSerials[i];
                if (petSerial == Serial.Zero || !evacuatedSerials.Add(petSerial))
                {
                    continue;
                }

                if (World.FindMobile(petSerial) is BaseCreature { Deleted: false, IsStabled: false } pet)
                {
                    EvacuateSinglePet(pet, safeMap, safeLoc);
                }
            }
        }

        var followers = player.AllFollowers;
        if (followers != null)
        {
            foreach (var follower in followers)
            {
                if (follower is BaseCreature { Deleted: false, IsStabled: false } pet &&
                    pet.ControlMaster == player &&
                    evacuatedSerials.Add(pet.Serial))
                {
                    EvacuateSinglePet(pet, safeMap, safeLoc);
                }
            }
        }
    }

    private static void EvacuateStoredPetsOnly(Serial[] storedPetSerials, Map safeMap, Point3D safeLoc)
    {
        if (storedPetSerials == null)
        {
            return;
        }

        for (var i = 0; i < storedPetSerials.Length; i++)
        {
            if (World.FindMobile(storedPetSerials[i]) is BaseCreature { Deleted: false, IsStabled: false } pet)
            {
                EvacuateSinglePet(pet, safeMap, safeLoc);
            }
        }
    }

    private static void EvacuateSinglePet(BaseCreature pet, Map safeMap, Point3D safeLoc)
    {
        if (pet.Map == Map.Internal)
        {
            if (IsInsideAnySlot(pet.LogoutMap, pet.LogoutLocation))
            {
                pet.LogoutMap = safeMap;
                pet.LogoutLocation = safeLoc;
            }
        }
        else if (IsInsideAnySlot(pet.Map, pet.Location))
        {
            pet.MoveToWorld(safeLoc, safeMap);
        }
    }

    private static int SweepSlotEntitiesAndRecoverLoot(
        Rectangle2D slotBounds,
        PlayerMobile fallbackOwner,
        Map fallbackChestMap,
        Point3D fallbackChestLoc
    )
    {
        var map = Map.Malas;
        if (map == null)
        {
            return 0;
        }

        var recoveredItems = 0;
        MetalChest recoveryChest = null;

        // 1. Evacuate any remaining mobiles inside the bounded slot rect and delete transient creatures.
        using (var mobiles = PooledRefList<Mobile>.Create())
        {
            foreach (var m in map.GetMobilesInBounds<Mobile>(slotBounds))
            {
                if (!m.Deleted)
                {
                    mobiles.Add(m);
                }
            }

            for (var i = 0; i < mobiles.Count; i++)
            {
                var mob = mobiles[i];
                if (mob.Deleted)
                {
                    continue;
                }

                if (mob is PlayerMobile pm)
                {
                    InstanceReturnStore.TryGet(pm.Serial, out var entry);
                    InstanceReturnStore.ResolveSafeReturn(
                        entry?.ReturnMap,
                        entry?.ReturnLocation ?? Point3D.Zero,
                        out var safeMap,
                        out var safeLoc
                    );
                    EvacuateMobileAndPets(pm, entry?.PetSerials, safeMap, safeLoc);
                    InstanceReturnStore.Remove(pm.Serial);
                    _playerToSlot.Remove(pm.Serial);
                }
                else if (mob is BaseCreature { Controlled: true, ControlMaster: PlayerMobile master } pet)
                {
                    InstanceReturnStore.TryGet(master.Serial, out var entry);
                    InstanceReturnStore.ResolveSafeReturn(
                        entry?.ReturnMap,
                        entry?.ReturnLocation ?? Point3D.Zero,
                        out var safeMap,
                        out var safeLoc
                    );
                    EvacuateSinglePet(pet, safeMap, safeLoc);
                }
                else if (mob is TransientInstanceCreature)
                {
                    mob.Delete();
                }
            }
        }

        // 2. Bounded spatial scan over items in the slot: recover player corpses/loot, delete transient tiles.
        using (var items = PooledRefList<Item>.Create())
        {
            foreach (var item in map.GetItemsInBounds<Item>(slotBounds))
            {
                if (!item.Deleted)
                {
                    items.Add(item);
                }
            }

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.Deleted)
                {
                    continue;
                }

                if (item is TransientDungeonTile)
                {
                    item.Delete();
                    continue;
                }

                if (item is Corpse corpse)
                {
                    PlayerMobile corpseOwner = corpse.Owner switch
                    {
                        PlayerMobile { Deleted: false } pm => pm,
                        BaseCreature { Controlled: true, ControlMaster: PlayerMobile { Deleted: false } petOwner } => petOwner,
                        _ => null
                    };

                    if (corpseOwner != null)
                    {
                        recoveredItems += RecoverCorpseContents(
                            corpse,
                            corpseOwner,
                            ref recoveryChest,
                            fallbackChestMap,
                            fallbackChestLoc
                        );
                    }

                    if (!corpse.Deleted)
                    {
                        corpse.Delete();
                    }

                    continue;
                }

                if (item.Movable && item.Parent == null)
                {
                    if (TryRecoverSingleItem(
                            item,
                            fallbackOwner,
                            ref recoveryChest,
                            fallbackChestMap,
                            fallbackChestLoc
                        ))
                    {
                        recoveredItems++;
                    }
                    else if (!item.Deleted)
                    {
                        item.Delete();
                    }
                }
            }
        }

        return recoveredItems;
    }

    private static int RecoverCorpseContents(
        Corpse corpse,
        PlayerMobile owner,
        ref MetalChest recoveryChest,
        Map fallbackChestMap,
        Point3D fallbackChestLoc
    )
    {
        var recovered = 0;
        using var contents = PooledRefList<Item>.Create();

        var corpseItems = corpse.Items;
        for (var i = 0; i < corpseItems.Count; i++)
        {
            var child = corpseItems[i];
            if (child != null && !child.Deleted)
            {
                contents.Add(child);
            }
        }

        for (var i = 0; i < contents.Count; i++)
        {
            if (TryRecoverSingleItem(contents[i], owner, ref recoveryChest, fallbackChestMap, fallbackChestLoc))
            {
                recovered++;
            }
        }

        return recovered;
    }

    private static bool TryRecoverSingleItem(
        Item item,
        PlayerMobile owner,
        ref MetalChest recoveryChest,
        Map fallbackChestMap,
        Point3D fallbackChestLoc
    )
    {
        if (item == null || item.Deleted)
        {
            return false;
        }

        var bank = owner is { Deleted: false } ? owner.BankBox : null;
        if (bank != null && !bank.Deleted)
        {
            bank.DropItem(item);
            // Item deleted during BankBox.DropItem indicates stack-merge or AccountGold.ConvertOnBank success.
            if (item.Parent == bank || item.Deleted)
            {
                return true;
            }
        }

        var chestMap = fallbackChestMap != null && fallbackChestMap != Map.Internal
            ? fallbackChestMap
            : InstanceReturnStore.ResolveFallbackMap();
        var chestLoc = fallbackChestMap != null && fallbackChestMap != Map.Internal
            ? fallbackChestLoc
            : InstanceReturnStore.BritainBankFallbackLocation;

        if (chestMap != null && chestMap != Map.Internal)
        {
            if (recoveryChest == null || recoveryChest.Deleted)
            {
                recoveryChest = new MetalChest
                {
                    Name = "Instance Recovery Chest",
                    Movable = false
                };
                recoveryChest.MoveToWorld(chestLoc, chestMap);
            }

            recoveryChest.DropItem(item);
            return item.Parent == recoveryChest || item.Deleted;
        }

        return false;
    }

    private static void BroadcastInstanceStatus(ActiveInstance active, string classicFallbackMessage)
    {
        var snapshot = active.CreateStatusSnapshot(TickProvider());

        for (var i = 0; i < active._participantSerials.Count; i++)
        {
            if (World.FindMobile(active._participantSerials[i]) is not PlayerMobile { Deleted: false } pm)
            {
                continue;
            }

            var sentModern = pm.NetState is { } ns && InstanceStatusHandler.SendInstanceStatus(ns, in snapshot);
            if (!sentModern && !string.IsNullOrEmpty(classicFallbackMessage))
            {
                pm.SendMessage(0x59, classicFallbackMessage);
            }
        }
    }
}
