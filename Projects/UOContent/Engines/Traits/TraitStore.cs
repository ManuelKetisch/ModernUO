using System;
using System.Collections.Generic;
using System.IO;
using ModernUO.CodeGeneratedEvents;
using Server.Collections;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.Traits;

/// <summary>
/// Side-table persistence for modular entity traits (<see cref="TraitBag"/>) backed by <see cref="GenericPersistence"/>.
/// Protects against recycled serials using <c>(AssemblyHandler.GetTypeHash, entity.Created.Ticks)</c> and keeps
/// background snapshot serialization strictly read-only.
/// </summary>
public sealed class TraitStore : GenericPersistence
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(TraitStore));

    public const string PersistenceName = "BritanniaTraits";
    public const int PersistencePriority = 15;
    public const int DefaultPruneBatchSize = 256;

    // "BRTR" magic distinguishes a corrupt post-rollout payload from a missing first-rollout file.
    internal const uint FileMagic = 0x42525452;
    internal const int CurrentVersion = 1;

    private static readonly TimeSpan PruneInterval = TimeSpan.FromMinutes(2.0);
    private static readonly Dictionary<Serial, TraitEntry> _entries = new();

    // Main-loop-only key snapshot refreshed once per full sweep cycle; never touched by Serialize().
    private static readonly List<Serial> _pruneQueue = new();

    private static TimerExecutionToken _pruneTimerToken;
    private static int _pruneCursor;

    internal TraitStore() : base(PersistenceName, PersistencePriority)
    {
    }

    public static TraitStore Instance { get; private set; }

    public static int Count => _entries.Count;

    public static void Configure()
    {
        Instance ??= new TraitStore();
    }

    public static void Initialize()
    {
        if (!_pruneTimerToken.Running)
        {
            Timer.StartTimer(PruneInterval, PruneInterval, OnPruneTick, out _pruneTimerToken);
        }
    }

    [OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]
    public static void OnPlayerDeleted(PlayerMobile player)
    {
        if (player != null)
        {
            _entries.Remove(player.Serial);
        }
    }

    [OnEvent(nameof(CreatureEvents.CreatureDeletedEvent))]
    public static void OnCreatureDeleted(BaseCreature creature)
    {
        if (creature != null)
        {
            _entries.Remove(creature.Serial);
        }
    }

    public static bool TryGet(IEntity entity, out TraitBag bag)
    {
        if (!IsEligibleEntity(entity))
        {
            bag = null;
            return false;
        }

        if (!_entries.TryGetValue(entity.Serial, out var entry))
        {
            bag = null;
            return false;
        }

        if (!MatchesIdentity(entity, entry))
        {
            _entries.Remove(entity.Serial);
            bag = null;
            return false;
        }

        if (entry.Bag == null || entry.Bag.IsEmpty)
        {
            bag = null;
            return false;
        }

        bag = entry.Bag;
        return true;
    }

    public static TraitBag GetOrCreate(IEntity entity)
    {
        if (!IsEligibleEntity(entity))
        {
            return null;
        }

        var typeHash = AssemblyHandler.GetTypeHash(entity.GetType());
        var createdTicks = entity.Created.Ticks;

        if (_entries.TryGetValue(entity.Serial, out var existing))
        {
            if (existing.TypeHash == typeHash && existing.CreatedTicks == createdTicks && existing.Bag != null)
            {
                return existing.Bag;
            }
        }

        var bag = new TraitBag();
        _entries[entity.Serial] = new TraitEntry(typeHash, createdTicks, bag);
        return bag;
    }

    public static bool Remove(IEntity entity)
    {
        if (entity == null || !_entries.TryGetValue(entity.Serial, out var existing))
        {
            return false;
        }

        if (!IsEligibleEntity(entity))
        {
            if (MatchesIdentity(entity, existing))
            {
                _entries.Remove(entity.Serial);
                return true;
            }

            return false;
        }

        if (!MatchesIdentity(entity, existing))
        {
            _entries.Remove(entity.Serial);
            return false;
        }

        _entries.Remove(entity.Serial);
        return true;
    }

    public static bool HasTraits(IEntity entity) => TryGet(entity, out var bag) && !bag.IsEmpty;

    /// <summary>
    /// Bounded main-loop sweep that inspects at most <paramref name="maxEntries"/> entries from an
    /// incremental cursor and removes dead, <c>SkipSerialization</c>, empty, or generation-mismatched entries.
    /// </summary>
    public static int PruneStep(int maxEntries = DefaultPruneBatchSize)
    {
        if (_entries.Count == 0 || maxEntries <= 0)
        {
            if (_entries.Count == 0)
            {
                _pruneQueue.Clear();
                _pruneCursor = 0;
            }

            return 0;
        }

        if (_pruneCursor >= _pruneQueue.Count)
        {
            _pruneQueue.Clear();
            _pruneCursor = 0;
            _pruneQueue.EnsureCapacity(_entries.Count);
            foreach (var serial in _entries.Keys)
            {
                _pruneQueue.Add(serial);
            }
        }

        var end = Math.Min(_pruneCursor + maxEntries, _pruneQueue.Count);
        var removed = 0;

        for (var i = _pruneCursor; i < end; i++)
        {
            var serial = _pruneQueue[i];
            if (_entries.TryGetValue(serial, out var entry) && !IsLiveMatchingEntry(serial, entry))
            {
                _entries.Remove(serial);
                removed++;
            }
        }

        _pruneCursor = end;
        if (_pruneCursor >= _pruneQueue.Count)
        {
            _pruneQueue.Clear();
            _pruneCursor = 0;
        }

        return removed;
    }

    /// <summary>
    /// Executes on a background serialization worker thread while the main loop is frozen in <c>World.Snapshot()</c>.
    /// Strictly read-only: never mutates <see cref="_entries"/> or uses single-threaded pools.
    /// </summary>
    public override void Serialize(IGenericWriter writer)
    {
        var validCount = 0;
        foreach (var (serial, entry) in _entries)
        {
            if (IsLiveMatchingEntry(serial, entry))
            {
                validCount++;
            }
        }

        writer.Write(FileMagic);
        writer.Write(CurrentVersion);
        writer.WriteEncodedInt(validCount);

        var written = 0;
        foreach (var (serial, entry) in _entries)
        {
            if (written >= validCount)
            {
                break;
            }

            if (!IsLiveMatchingEntry(serial, entry))
            {
                continue;
            }

            writer.Write(serial);
            writer.Write(entry.TypeHash);
            writer.Write(entry.CreatedTicks);
            entry.Bag.Serialize(writer);
            written++;
        }
    }

    public override void Deserialize(IGenericReader reader)
    {
        _entries.Clear();
        _pruneQueue.Clear();
        _pruneCursor = 0;

        try
        {
            var magic = reader.ReadUInt();
            if (magic != FileMagic)
            {
                throw new InvalidDataException(
                    $"Corrupt {PersistenceName} header: expected magic 0x{FileMagic:X8}, found 0x{magic:X8}."
                );
            }

            var version = reader.ReadInt();
            if (version != CurrentVersion)
            {
                throw new InvalidDataException(
                    $"Unsupported {PersistenceName} version {version} (expected {CurrentVersion})."
                );
            }

            var count = reader.ReadEncodedInt();
            if (count < 0)
            {
                throw new InvalidDataException($"Invalid {PersistenceName} entry count {count}.");
            }

            for (var i = 0; i < count; i++)
            {
                var serial = reader.ReadSerial();
                var typeHash = reader.ReadULong();
                var createdTicks = reader.ReadLong();
                var bag = TraitBag.Deserialize(reader);

                if (serial != Serial.Zero && bag != null && !bag.IsEmpty)
                {
                    _entries[serial] = new TraitEntry(typeHash, createdTicks, bag);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            _entries.Clear();
            _pruneQueue.Clear();
            _pruneCursor = 0;
            _logger.Error(ex, "Failed to deserialize {PersistenceName}; discarding corrupt payload.", PersistenceName);
            throw;
        }
    }

    public override void PostDeserialize()
    {
        base.PostDeserialize();

        if (_entries.Count == 0)
        {
            _pruneQueue.Clear();
            _pruneCursor = 0;
            return;
        }

        using var invalid = PooledRefList<Serial>.Create();
        foreach (var (serial, entry) in _entries)
        {
            if (!IsLiveMatchingEntry(serial, entry))
            {
                invalid.Add(serial);
            }
        }

        for (var i = 0; i < invalid.Count; i++)
        {
            _entries.Remove(invalid[i]);
        }

        _pruneQueue.Clear();
        _pruneCursor = 0;

        if (invalid.Count > 0)
        {
            _logger.Information(
                "Pruned {Count} orphaned or mismatched entries from {PersistenceName} during PostDeserialize.",
                invalid.Count,
                PersistenceName
            );
        }
    }

    internal static void ClearAllForTesting()
    {
        _entries.Clear();
        _pruneQueue.Clear();
        _pruneCursor = 0;
    }

    internal static void InjectRawEntryForTesting(Serial serial, TraitEntry entry)
    {
        _entries[serial] = entry;
    }

    internal static bool ContainsRawSerialForTesting(Serial serial) => _entries.ContainsKey(serial);

    private static void OnPruneTick() => PruneStep(DefaultPruneBatchSize);

    private static bool IsEligibleEntity(IEntity entity) =>
        entity != null
        && !entity.Deleted
        && entity is Item { SkipSerialization: false } or Mobile { SkipSerialization: false };

    private static bool MatchesIdentity(IEntity entity, in TraitEntry entry) =>
        entry.TypeHash == AssemblyHandler.GetTypeHash(entity.GetType())
        && entry.CreatedTicks == entity.Created.Ticks;

    private static bool IsLiveMatchingEntry(Serial serial, in TraitEntry entry)
    {
        if (entry.Bag == null || entry.Bag.IsEmpty)
        {
            return false;
        }

        var entity = World.FindEntity(serial);
        return IsEligibleEntity(entity) && MatchesIdentity(entity, entry);
    }
}
