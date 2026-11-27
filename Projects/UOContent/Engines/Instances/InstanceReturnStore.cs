using System;
using System.Collections.Generic;
using ModernUO.CodeGeneratedEvents;
using Server.Collections;
using Server.Mobiles;

namespace Server.Engines.Instances;

/// <summary>
/// Persisted crash/logout recovery record tying an instanced player and their active pets
/// (bonded, unbonded, and pack animals) back to a safe overworld return point.
/// </summary>
public sealed class InstanceReturnEntry
{
    public InstanceReturnEntry(
        Serial playerSerial,
        Serial[] petSerials,
        Map returnMap,
        Point3D returnLocation,
        int slotIndex
    )
    {
        PlayerSerial = playerSerial;
        PetSerials = petSerials ?? [];
        ReturnMap = returnMap;
        ReturnLocation = returnLocation;
        SlotIndex = slotIndex;
    }

    public Serial PlayerSerial { get; }

    public Serial[] PetSerials { get; }

    public Map ReturnMap { get; }

    public Point3D ReturnLocation { get; }

    public int SlotIndex { get; }
}

/// <summary>
/// Persists active instance return coordinates across server restarts and crashes.
/// Priority &gt; 10 ensures entity indexes and mobiles deserialize first; <see cref="Serialize(IGenericWriter)"/>
/// is strictly read-only.
/// </summary>
public sealed class InstanceReturnStore : GenericPersistence
{
    public const int PersistencePriority = 15;
    public static readonly Point3D BritainBankFallbackLocation = new(1434, 1699, 0);

    private static readonly Dictionary<Serial, InstanceReturnEntry> _entries = new();

    internal InstanceReturnStore() : base("BritanniaInstanceReturns", PersistencePriority)
    {
    }

    [CallPriority(PersistencePriority)]
    public static void Configure() => _ = new InstanceReturnStore();

    public static int Count => _entries.Count;

    [OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]
    public static void OnPlayerDeleted(PlayerMobile player)
    {
        if (player != null)
        {
            _entries.Remove(player.Serial);
        }
    }

    public static Map ResolveFallbackMap()
    {
        if (Map.Trammel != null && Map.Trammel != Map.Internal)
        {
            return Map.Trammel;
        }

        return Map.Felucca;
    }

    public static void ResolveSafeReturn(
        Map returnMap,
        Point3D returnLocation,
        out Map safeMap,
        out Point3D safeLocation
    )
    {
        if (returnMap != null && returnMap != Map.Internal && !InstanceManager.IsInsideAnySlot(returnMap, returnLocation))
        {
            safeMap = returnMap;
            safeLocation = returnLocation;
            return;
        }

        safeMap = ResolveFallbackMap();
        safeLocation = BritainBankFallbackLocation;
    }

    public static void RecordReturn(
        PlayerMobile player,
        ReadOnlySpan<Serial> petSerials,
        Map returnMap,
        Point3D returnLocation,
        int slotIndex
    )
    {
        if (player == null || player.Deleted)
        {
            return;
        }

        ResolveSafeReturn(returnMap, returnLocation, out var safeMap, out var safeLocation);
        var copiedPets = petSerials.Length > 0 ? petSerials.ToArray() : [];
        _entries[player.Serial] = new InstanceReturnEntry(
            player.Serial,
            copiedPets,
            safeMap,
            safeLocation,
            slotIndex
        );
    }

    public static bool TryGet(Serial playerSerial, out InstanceReturnEntry entry)
    {
        if (playerSerial == Serial.Zero)
        {
            entry = null;
            return false;
        }

        return _entries.TryGetValue(playerSerial, out entry);
    }

    public static bool Remove(Serial playerSerial) => playerSerial != Serial.Zero && _entries.Remove(playerSerial);

    internal static void CopyEntriesSnapshot(ref PooledRefList<InstanceReturnEntry> output)
    {
        foreach (var entry in _entries.Values)
        {
            output.Add(entry);
        }
    }

    internal static void ClearAllForTesting() => _entries.Clear();

    public override void Serialize(IGenericWriter writer)
    {
        // Strictly read-only during world save (never mutate _entries here).
        writer.WriteEncodedInt(0);
        writer.WriteEncodedInt(_entries.Count);

        foreach (var entry in _entries.Values)
        {
            writer.Write(entry.PlayerSerial.Value);
            writer.Write(entry.ReturnMap);
            writer.Write(entry.ReturnLocation);
            writer.WriteEncodedInt(entry.SlotIndex);

            var pets = entry.PetSerials;
            writer.WriteEncodedInt(pets.Length);
            for (var i = 0; i < pets.Length; i++)
            {
                writer.Write(pets[i].Value);
            }
        }
    }

    public override void Deserialize(IGenericReader reader)
    {
        _entries.Clear();

        var version = reader.ReadEncodedInt();
        if (version != 0)
        {
            return;
        }

        var count = reader.ReadEncodedInt();
        for (var i = 0; i < count; i++)
        {
            var playerSerial = (Serial)reader.ReadUInt();
            var returnMap = reader.ReadMap();
            var returnLocation = reader.ReadPoint3D();
            var slotIndex = reader.ReadEncodedInt();

            var petCount = reader.ReadEncodedInt();
            var pets = petCount > 0 ? new Serial[petCount] : [];
            for (var j = 0; j < petCount; j++)
            {
                pets[j] = (Serial)reader.ReadUInt();
            }

            if (playerSerial != Serial.Zero)
            {
                _entries[playerSerial] = new InstanceReturnEntry(
                    playerSerial,
                    pets,
                    returnMap,
                    returnLocation,
                    slotIndex
                );
            }
        }
    }

    public override void PostDeserialize()
    {
        InstanceManager.OnPostWorldLoadRecovery();
    }
}
