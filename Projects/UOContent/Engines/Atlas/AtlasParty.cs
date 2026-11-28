using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Server.Engines.ModernProtocol;
using Server.Engines.PartySystem;
using Server.Network;

namespace Server.Engines.Atlas;

internal static class AtlasParty
{
    private const int MaxLabelBytes = 63;
    private const int MaxPartySize = 10;
    private const long DistressDurationMs = 60_000;
    private static readonly ConditionalWeakTable<Party, PartyState> _states = new();

    private sealed class PartyState
    {
        public AtlasMarker? Rally { get; set; }
        public Dictionary<Serial, long> Distress { get; } = new();
    }

    public static void Configure() =>
        ModernProtocolRouter.RegisterHandler(ModernProtocolPackets.OpAtlasParty, HandleRequest);

    private static void HandleRequest(NetState state, ModernClientCaps caps, SpanReader reader)
    {
        if (reader.Remaining < 1)
        {
            return;
        }

        var from = state.Mobile;
        var party = Party.Get(from);
        if (party is not { Active: true } || party[from] == null)
        {
            return;
        }

        var data = _states.GetValue(party, static _ => new PartyState());
        var action = reader.ReadByte();
        switch (action)
        {
            case 0 when reader.Remaining == 0:
                Send(state, party, data);
                return;
            case 1 when TryReadRally(ref reader, out var rally):
                data.Rally = rally;
                break;
            case 2 when reader.Remaining == 0:
                data.Rally = null;
                break;
            case 3 when reader.Remaining == 1:
                var toggle = reader.ReadByte();
                if (toggle > 1)
                {
                    return;
                }

                if (toggle == 1)
                {
                    data.Distress[from.Serial] = Core.TickCount + DistressDurationMs;
                }
                else
                {
                    data.Distress.Remove(from.Serial);
                }

                break;
            default:
                return;
        }

        foreach (var member in party.Members)
        {
            Send(member.Mobile.NetState, party, data);
        }
    }

    private static bool TryReadRally(ref SpanReader reader, out AtlasMarker marker)
    {
        marker = default;
        if (reader.Remaining < 6)
        {
            return false;
        }

        var facet = reader.ReadByte();
        var x = reader.ReadUInt16();
        var y = reader.ReadUInt16();
        var length = reader.ReadByte();
        if (length is 0 or > MaxLabelBytes || length != reader.Remaining || facet >= 6 ||
            !AtlasPoint.TryCreate(AtlasLayer.Towns, Map.Maps[facet], new Point3D(x, y, 0), out var point))
        {
            return false;
        }

        Span<char> label = stackalloc char[length];
        for (var i = 0; i < label.Length; i++)
        {
            var character = reader.ReadByte();
            if (character is < 32 or > 126)
            {
                return false;
            }

            label[i] = (char)character;
        }

        marker = new AtlasMarker(point, new string(label));
        return true;
    }

    private static void Send(NetState state, Party party, PartyState data)
    {
        if (state == null || !ModernProtocolRouter.HasCap(state, ModernClientCaps.Cap_AtlasFeatures))
        {
            return;
        }

        // One optional rally point follows up to ten fixed-size distress entries.
        var writer = new SpanWriter(stackalloc byte[2 + MaxPartySize * 9 + 6 + MaxLabelBytes]);
        var now = Core.TickCount;
        Span<(Serial Serial, AtlasPoint Position)> distress = stackalloc (Serial, AtlasPoint)[MaxPartySize];
        var count = 0;

        foreach (var (serial, deadline) in data.Distress)
        {
            if (now - deadline >= 0 || World.FindMobile(serial) is not { NetState: not null } player ||
                Party.Get(player) != party)
            {
                data.Distress.Remove(serial);
                continue;
            }

            if (count < MaxPartySize &&
                AtlasPoint.TryCreate(AtlasLayer.Towns, player.Map, player.Location, out var position))
            {
                distress[count++] = (serial, position);
            }
        }

        writer.Write((byte)count);
        for (var i = 0; i < count; i++)
        {
            var (serial, position) = distress[i];
            writer.Write(serial);
            WritePosition(ref writer, position);
        }

        if (data.Rally is { } rally)
        {
            writer.Write(true);
            WritePosition(ref writer, rally.Point);
            writer.Write((byte)rally.Label.Length);
            writer.WriteAscii(rally.Label);
        }
        else
        {
            writer.Write(false);
        }

        ModernProtocolPackets.TrySendFrame(
            state, ModernClientCaps.Cap_AtlasFeatures, ModernProtocolPackets.OpAtlasParty, writer.Span
        );
    }

    private static void WritePosition(ref SpanWriter writer, AtlasPoint point)
    {
        writer.Write(point.Facet);
        writer.Write(point.X);
        writer.Write(point.Y);
    }
}
