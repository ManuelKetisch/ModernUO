using System;
using System.Buffers.Binary;
using Server;
using Server.Engines.Atlas;
using Server.Engines.ModernProtocol;
using Server.Engines.PartySystem;
using Server.Network;
using Server.Tests;
using Xunit;

namespace UOContent.Tests;

[Collection("Sequential UOContent Tests")]
public sealed class AtlasPartyTests
{
    [Fact]
    public void RallyAndDistressAreSharedWithCurrentPartyMembersOnly()
    {
        using var isolation = ModernProtocolRouter.PushTestIsolationScope();
        using var session = new ModernProtocolTestSession();
        var peer = session.CreateAttachedNetState(out var member);
        var outsider = session.CreateAttachedNetState(out _);
        AtlasParty.Configure();

        var leader = session.Player;
        var party = new Party(leader);
        leader.Party = party;
        member.Party = party;
        party.Members.Add(new PartyMemberInfo(member));
        PlacePlayer(leader, new Point3D(1419, 1690, 0));
        PlacePlayer(member, new Point3D(1350, 1520, 0));
        foreach (var state in new[] { session.NetState, peer, outsider })
        {
            ModernProtocolTestHelpers.DispatchWireFrame(state, ModernProtocolTestHelpers.BuildHelloFrame());
            Assert.True(ModernProtocolRouter.HasCap(state, ModernClientCaps.Cap_AtlasFeatures));
            ModernProtocolTestHelpers.DrainSentBytes(state);
        }

        byte[] setRally = [1, 1, 0x05, 0x91, 0x06, 0x9A, 4, (byte)'B', (byte)'a', (byte)'n', (byte)'k'];
        Dispatch(outsider, setRally);
        Assert.Empty(session.DrainSentBytes());
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(peer));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(outsider));

        Dispatch(session.NetState, setRally);
        var relay = GetPayload(peer);
        byte[] expected = [0, 1, .. setRally.AsSpan(1)];
        Assert.Equal(expected, relay);
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(outsider));
        session.DrainSentBytes();

        Dispatch(peer, [3, 1]);
        var signal = GetPayload(session.NetState);
        Assert.Equal(1, signal[0]);
        Assert.Equal(member.Serial.Value, BinaryPrimitives.ReadUInt32BigEndian(signal.AsSpan(1)));
        Assert.Equal(1, signal[5]);
        Assert.Equal(member.X, BinaryPrimitives.ReadUInt16BigEndian(signal.AsSpan(6)));
        Assert.Equal(member.Y, BinaryPrimitives.ReadUInt16BigEndian(signal.AsSpan(8)));
        Assert.Equal(relay.AsSpan(1).ToArray(), signal.AsSpan(10).ToArray());

        member.Party = null;
        party.Members.RemoveAt(1);
        ModernProtocolTestHelpers.DrainSentBytes(peer);
        Dispatch(peer, [0]);
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(peer));
    }

    private static void PlacePlayer(Mobile player, Point3D location)
    {
        var state = player.NetState;
        player.NetState = null;
        player.MoveToWorld(location, Map.Trammel);
        player.NetState = state;
    }

    private static void Dispatch(NetState state, byte[] payload) =>
        ModernProtocolTestHelpers.DispatchBody(state, ModernProtocolPackets.OpAtlasParty, payload);

    private static byte[] GetPayload(NetState state)
    {
        var frame = ModernProtocolTestHelpers.DrainSentBytes(state);
        Assert.True(frame.Length >= ModernProtocolPackets.EnvelopeHeaderSize);
        Assert.Equal(ModernProtocolPackets.OpAtlasParty, frame[4]);
        Assert.Equal(frame.Length, BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(1)));
        return frame.AsSpan(ModernProtocolPackets.EnvelopeHeaderSize).ToArray();
    }
}
