using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using Server.Engines.ModernProtocol;
using Server.Engines.Spawners;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Regions;

namespace Server.Engines.Atlas;

internal enum AtlasLayer : byte
{
    Banks,
    WeaponsAndArmor,
    Magic,
    Healers,
    Inns,
    Stables,
    Shops,
    Ore,
    Wood,
    Towns,
    Dungeons,
    Moongates
}

internal readonly record struct AtlasPoint(AtlasLayer Layer, byte Facet, ushort X, ushort Y)
{
    public static bool TryCreate(AtlasLayer layer, Map map, Point3D location, out AtlasPoint point)
    {
        // Instance maps may reuse a client's terrain. Keep their discoveries off the public facet.
        if (map == null || (uint)map.MapID >= 6 || Map.Maps[map.MapID] != map ||
            (uint)location.X >= map.Width || (uint)location.Y >= map.Height)
        {
            point = default;
            return false;
        }

        point = new AtlasPoint(layer, (byte)map.MapID, (ushort)location.X, (ushort)location.Y);
        return true;
    }

    public void Write(IGenericWriter writer)
    {
        writer.Write((byte)Layer);
        writer.Write(Facet);
        writer.Write(X);
        writer.Write(Y);
    }

    public static AtlasPoint Read(IGenericReader reader) =>
        new((AtlasLayer)reader.ReadByte(), reader.ReadByte(), reader.ReadUShort(), reader.ReadUShort());
}

internal readonly record struct AtlasMarker(AtlasPoint Point, string Label);

internal static class AtlasMarkers
{
    private static readonly Dictionary<AtlasPoint, string> _places = new();

    public static void Configure() =>
        ModernProtocolRouter.RegisterNegotiatedHandler(ModernClientCaps.Cap_Atlas, OnNegotiated);

    public static void Initialize()
    {
        if (Core.IsRunningFromXUnit)
        {
            return;
        }

        foreach (var region in Region.Regions)
        {
            switch (region)
            {
                case TownRegion { Registered: true } town:
                    AddLandmark(AtlasLayer.Towns, town.Map, town.GoLocation, town.Name);
                    break;
                case DungeonRegion { Registered: true } dungeon:
                    var entrance = dungeon.Entrance != Point3D.Zero ? dungeon.Entrance : dungeon.GoLocation;
                    AddLandmark(AtlasLayer.Dungeons, dungeon.Map, entrance, dungeon.Name);
                    break;
            }
        }

        foreach (var list in PMList.TOLLists)
        {
            foreach (var entry in list.Entries)
            {
                foreach (var gate in list.Map.GetItemsInRange<PublicMoongate>(entry.Location, 2))
                {
                    var destination = Localization.GetText(entry.Number);
                    AddLandmark(AtlasLayer.Moongates, list.Map, gate.Location,
                        string.IsNullOrEmpty(destination) ? "Public moongate" : $"{destination} moongate");
                }
            }
        }
    }

    private static void AddLandmark(AtlasLayer layer, Map map, Point3D location, string label)
    {
        if (!string.IsNullOrWhiteSpace(label) && location != Point3D.Zero &&
            AtlasPoint.TryCreate(layer, map, location, out var point))
        {
            _places.TryAdd(point, label);
        }
    }

    internal static void RegisterTownServices(SpawnerDto definition)
    {
        if (definition.EntryView == null)
        {
            return;
        }

        foreach (var entry in definition.EntryView)
        {
            if (!entry.Enabled || entry.SpawnedProbability <= 0 ||
                AssemblyHandler.FindTypeByName(entry.SpawnedName) is not { } type ||
                !typeof(BaseVendor).IsAssignableFrom(type))
            {
                continue;
            }

            var (layer, label) = GetService(type);
            if (AtlasPoint.TryCreate(layer, definition.Map, definition.Location, out var point))
            {
                _places.TryAdd(point, label);
            }
        }
    }

    internal static (AtlasLayer Layer, string Label) GetService(Type type) =>
        type.Name switch
        {
            _ when typeof(Banker).IsAssignableFrom(type) => (AtlasLayer.Banks, "Bank"),
            nameof(Weaponsmith) => (AtlasLayer.WeaponsAndArmor, "Weaponsmith"),
            nameof(Armorer) => (AtlasLayer.WeaponsAndArmor, "Armorer"),
            nameof(Blacksmith) => (AtlasLayer.WeaponsAndArmor, "Blacksmith"),
            nameof(Bowyer) => (AtlasLayer.WeaponsAndArmor, "Bowyer"),
            nameof(Mage) or nameof(HolyMage) => (AtlasLayer.Magic, "Mage"),
            nameof(Alchemist) => (AtlasLayer.Magic, "Alchemist"),
            nameof(Scribe) => (AtlasLayer.Magic, "Scribe"),
            nameof(InnKeeper) => (AtlasLayer.Inns, "Inn"),
            _ when typeof(AnimalTrainer).IsAssignableFrom(type) => (AtlasLayer.Stables, "Stables"),
            _ when typeof(BaseHealer).IsAssignableFrom(type) => (AtlasLayer.Healers, "Healer"),
            _ => (AtlasLayer.Shops, type.Name)
        };

    private static void OnNegotiated(NetState state, ModernClientCaps caps)
    {
        if (state.Mobile is PlayerMobile player)
        {
            Send(state, EnumerateMarkers(player, caps.HasCap(ModernClientCaps.Cap_AtlasFeatures)));
        }
    }

    private static IEnumerable<AtlasMarker> EnumerateMarkers(PlayerMobile player, bool includeLandmarks)
    {
        foreach (var (point, label) in _places)
        {
            if (includeLandmarks || point.Layer <= AtlasLayer.Wood)
            {
                yield return new AtlasMarker(point, label);
            }
        }

        foreach (var marker in AtlasDiscoveries.GetMarkers(player))
        {
            yield return marker;
        }
    }

    // Each frame contains whole records: layer, facet, x/y (u16 BE), label length, ASCII label.
    private const int FixedRecordSize = 7;
    private const int MaxLabelSize = 63;

    internal static void Send(NetState state, AtlasMarker marker)
    {
        if (!ModernProtocolRouter.HasCap(state, ModernClientCaps.Cap_Atlas))
        {
            return;
        }

        var writer = new SpanWriter(stackalloc byte[FixedRecordSize + MaxLabelSize]);
        WriteMarker(ref writer, marker);
        SendFrame(state, writer.Span);
    }

    private static void Send(NetState state, IEnumerable<AtlasMarker> markers)
    {
        var writer = new SpanWriter(stackalloc byte[ModernProtocolPackets.MaxOutboundPayloadBytes]);
        foreach (var marker in markers)
        {
            if (writer.Position + FixedRecordSize + marker.Label.Length > ModernProtocolPackets.MaxOutboundPayloadBytes)
            {
                if (!SendFrame(state, writer.Span))
                {
                    return;
                }

                writer.Seek(0, SeekOrigin.Begin);
            }

            WriteMarker(ref writer, marker);
        }

        if (writer.Position > 0)
        {
            SendFrame(state, writer.Span);
        }
    }

    internal static void WriteMarker(ref SpanWriter writer, AtlasMarker marker)
    {
        var (point, label) = marker;
        var name = label.AsSpan(0, Math.Min(label.Length, MaxLabelSize));
        writer.Write((byte)point.Layer);
        writer.Write(point.Facet);
        writer.Write(point.X);
        writer.Write(point.Y);
        writer.Write((byte)name.Length);
        foreach (var character in name)
        {
            writer.Write((byte)(character is >= ' ' and <= '~' ? character : '?'));
        }
    }

    private static bool SendFrame(NetState state, ReadOnlySpan<byte> payload) =>
        ModernProtocolPackets.TrySendFrame(state, ModernClientCaps.Cap_Atlas, ModernProtocolPackets.OpAtlas, payload);
}
