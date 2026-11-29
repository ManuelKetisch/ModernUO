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
    private const int SaveVersion = 2;
    private static readonly Dictionary<Serial, Dictionary<AtlasPoint, Discovery>> _byCharacter = new();

    private enum DiscoveryKind : byte
    {
        Harvested,
        Unidentified,
        Confirmed
    }

    private readonly record struct Discovery(AtlasPoint Point, CraftResource Resource, DiscoveryKind Kind)
    {
        public AtlasMarker Marker
        {
            get
            {
                var name = CraftResources.GetName(Resource);
                var ore = Point.Layer == AtlasLayer.Ore;
                var label = ore
                    ? $"{name} ore"
                    : Resource == CraftResource.RegularWood ? "Wood" : $"{name} logs";

                var description = Kind switch
                {
                    DiscoveryKind.Confirmed => label,
                    DiscoveryKind.Unidentified => ore ? $"{label} (unidentified metal)" : $"{label} (unidentified wood)",
                    _ => $"{label} (harvested)"
                };
                return new AtlasMarker(Point, description);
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
        PlayerMobile player, HarvestDefinition definition, Map map, Point3D target, Type resourceType,
        bool confirmed = true, bool unidentified = false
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

        var resource = CraftResources.GetFromType(resourceType);
        var expectedType = kind == AtlasLayer.Ore ? CraftResourceType.Metal : CraftResourceType.Wood;
        if (CraftResources.GetType(resource) != expectedType)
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

        var discoveryKind = confirmed ? DiscoveryKind.Confirmed :
            unidentified ? DiscoveryKind.Unidentified : DiscoveryKind.Harvested;
        if (discoveries.TryGetValue(bank, out var previous))
        {
            if (previous.Kind > discoveryKind || (previous.Resource == resource && previous.Kind == discoveryKind))
            {
                return;
            }

            // Keep an actually harvested tile as the marker and preserve its identity on the client.
            point = previous.Point;
        }

        var discovery = new Discovery(point, resource, discoveryKind);
        discoveries[bank] = discovery;
        AtlasMarkers.Send(player.NetState, discovery.Marker);
        if (discoveryKind == DiscoveryKind.Unidentified)
        {
            player.SendMessage(kind == AtlasLayer.Ore
                ? "You notice an unfamiliar metal in this vein. Return when your Mining skill is higher."
                : "You notice an unfamiliar wood in this grove. Return when your Lumberjacking skill is higher.");
        }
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
        writer.WriteEncodedInt(SaveVersion);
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
                writer.Write((byte)discovery.Kind);
            }
        }
    }

    public override void Deserialize(IGenericReader reader)
    {
        var version = reader.ReadEncodedInt();
        if (version is < 0 or > SaveVersion)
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
                var resource = (CraftResource)reader.ReadUShort();
                var kind = version switch
                {
                    0 => DiscoveryKind.Confirmed,
                    1 => reader.ReadBool() ? DiscoveryKind.Confirmed : DiscoveryKind.Harvested,
                    _ => (DiscoveryKind)reader.ReadByte()
                };
                discoveries[bank] = new Discovery(target, resource, kind);
            }

            if (World.FindMobile(serial) is PlayerMobile { Deleted: false })
            {
                _byCharacter[serial] = discoveries;
            }
        }
    }
}
