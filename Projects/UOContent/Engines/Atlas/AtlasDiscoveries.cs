using System;
using System.Collections.Generic;
using System.IO;
using ModernUO.CodeGeneratedEvents;
using Server.Engines.Harvest;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.Atlas;

public sealed class AtlasDiscoveries : GenericPersistence
{
    private static readonly Dictionary<Serial, Dictionary<AtlasPoint, Discovery>> _byCharacter = new();

    private readonly record struct Discovery(AtlasPoint Point, CraftResource Resource)
    {
        public AtlasMarker Marker
        {
            get
            {
                var name = CraftResources.GetName(Resource);
                var label = Point.Layer == AtlasLayer.Ore
                    ? $"{name} ore"
                    : Resource == CraftResource.RegularWood ? "Wood" : $"{name} logs";

                return new AtlasMarker(Point, label);
            }
        }
    }

    internal AtlasDiscoveries() : base("AtlasDiscoveries", 10)
    {
    }

    public static void Configure() => _ = new AtlasDiscoveries();

    [OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]
    public static void OnPlayerDeleted(PlayerMobile player) => _byCharacter.Remove(player.Serial);

    internal static void Record(
        PlayerMobile player, HarvestDefinition definition, Map map, Point3D target, Type deliveredType
    )
    {
        var layer = definition.Skill switch
        {
            SkillName.Mining => AtlasLayer.Ore,
            SkillName.Lumberjacking => AtlasLayer.Wood,
            _ => (AtlasLayer?)null
        };

        if (layer is not { } kind || !AtlasPoint.TryCreate(kind, map, target, out var point))
        {
            return;
        }

        var resource = CraftResources.GetFromType(deliveredType);
        var resourceType = kind == AtlasLayer.Ore ? CraftResourceType.Metal : CraftResourceType.Wood;
        if (CraftResources.GetType(resource) != resourceType)
        {
            return;
        }

        var bank = point with
        {
            X = (ushort)(point.X / definition.BankWidth * definition.BankWidth),
            Y = (ushort)(point.Y / definition.BankHeight * definition.BankHeight)
        };
        if (!_byCharacter.TryGetValue(player.Serial, out var discoveries))
        {
            _byCharacter[player.Serial] = discoveries = new Dictionary<AtlasPoint, Discovery>();
        }

        if (discoveries.TryGetValue(bank, out var previous))
        {
            if (previous.Resource == resource)
            {
                return;
            }

            // Keep an actually harvested tile as the marker and preserve its identity on the client.
            point = previous.Point;
        }

        var discovery = new Discovery(point, resource);
        discoveries[bank] = discovery;
        AtlasMarkers.Send(player.NetState, discovery.Marker);
    }

    internal static IEnumerable<AtlasMarker> GetMarkers(PlayerMobile player)
    {
        if (_byCharacter.TryGetValue(player.Serial, out var discoveries))
        {
            foreach (var discovery in discoveries.Values)
            {
                yield return discovery.Marker;
            }
        }
    }

    public override void Serialize(IGenericWriter writer)
    {
        writer.WriteEncodedInt(0);
        writer.WriteEncodedInt(_byCharacter.Count);
        foreach (var (serial, discoveries) in _byCharacter)
        {
            writer.Write(serial);
            writer.WriteEncodedInt(discoveries.Count);
            foreach (var (bank, discovery) in discoveries)
            {
                bank.Write(writer);
                writer.Write(discovery.Point.X);
                writer.Write(discovery.Point.Y);
                writer.Write((ushort)discovery.Resource);
            }
        }
    }

    public override void Deserialize(IGenericReader reader)
    {
        if (reader.ReadEncodedInt() != 0)
        {
            throw new InvalidDataException("Unknown atlas discovery save version.");
        }

        _byCharacter.Clear();
        var characterCount = reader.ReadEncodedInt();
        for (var i = 0; i < characterCount; i++)
        {
            var serial = reader.ReadSerial();
            var count = reader.ReadEncodedInt();
            var discoveries = new Dictionary<AtlasPoint, Discovery>();
            for (var j = 0; j < count; j++)
            {
                var bank = AtlasPoint.Read(reader);
                var target = bank with { X = reader.ReadUShort(), Y = reader.ReadUShort() };
                discoveries[bank] = new Discovery(target, (CraftResource)reader.ReadUShort());
            }

            if (World.FindMobile(serial) is PlayerMobile { Deleted: false })
            {
                _byCharacter[serial] = discoveries;
            }
        }
    }
}
