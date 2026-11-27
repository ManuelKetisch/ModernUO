using System;
using System.Buffers;
using System.Buffers.Binary;
using Server.Engines.ModernProtocol;
using Server.Items;
using Server.Network;
using Xunit;

namespace Server.Tests.ModernProtocol;

[Collection("Sequential UOContent Tests")]
public sealed class DynamicViewRangeContentTests : IDisposable
{
    private readonly IDisposable _isolationScope;
    private readonly ModernProtocolTestSession _session;
    private readonly int _savedGlobalUpdateRange;
    private readonly int _savedGlobalMaxUpdateRange;
    private readonly int _savedGlobalMaxViewRange;
    private readonly bool _savedOplEnabled;

    public DynamicViewRangeContentTests()
    {
        _savedGlobalUpdateRange = Core.GlobalUpdateRange;
        _savedGlobalMaxUpdateRange = Core.GlobalMaxUpdateRange;
        _savedGlobalMaxViewRange = Core.GlobalMaxViewRange;
        _savedOplEnabled = ObjectPropertyList.Enabled;

        Core.GlobalUpdateRange = 18;
        Core.GlobalMaxUpdateRange = 24;
        Core.GlobalMaxViewRange = Core.MaxClientViewRangeCap;
        ObjectPropertyList.Enabled = true;

        _isolationScope = ModernProtocolRouter.PushTestIsolationScope();
        _session = new ModernProtocolTestSession();
    }

    public void Dispose()
    {
        _session.Dispose();
        _isolationScope.Dispose();

        Core.GlobalUpdateRange = _savedGlobalUpdateRange;
        Core.GlobalMaxUpdateRange = _savedGlobalMaxUpdateRange;
        Core.GlobalMaxViewRange = _savedGlobalMaxViewRange;
        ObjectPropertyList.Enabled = _savedOplEnabled;
    }

    private static bool ContainsPacket0xC8(byte[] bytes, byte expectedRange)
    {
        for (var i = 0; i <= bytes.Length - 2; i++)
        {
            if (bytes[i] == 0xC8 && bytes[i + 1] == expectedRange)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsRemoveEntity(byte[] bytes, Serial serial)
    {
        var raw = serial.Value;
        for (var i = 0; i <= bytes.Length - 5; i++)
        {
            if (bytes[i] == 0x1D && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 1, 4)) == raw)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsMobileIncoming(byte[] bytes, Serial serial)
    {
        var raw = serial.Value;
        for (var i = 0; i <= bytes.Length - 7; i++)
        {
            if (bytes[i] == 0x78 && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 3, 4)) == raw)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsWorldItem(byte[] bytes, Serial serial)
    {
        var masked = serial.Value & 0x7FFFFFFFu;
        for (var i = 0; i <= bytes.Length - 7; i++)
        {
            if (bytes[i] == 0x1A &&
                (BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 3, 4)) & 0x7FFFFFFFu) == masked)
            {
                return true;
            }
        }

        for (var i = 0; i <= bytes.Length - 8; i++)
        {
            if (bytes[i] == 0xF3 && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 4, 4)) == serial.Value)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsOplPacket(byte[] bytes, Serial serial)
    {
        var raw = serial.Value;
        for (var i = 0; i <= bytes.Length - 9; i++)
        {
            if (bytes[i] == 0xD6 && BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 5, 4)) == raw)
            {
                return true;
            }
        }

        return false;
    }

    private static void PlacePlayer(Mobile player, Point3D location, Map map)
    {
        var ns = player.NetState;
        if (ns != null)
        {
            player.NetState = null;
        }

        player.MoveToWorld(location, map);

        if (ns != null)
        {
            player.NetState = ns;
            ns.Mobile = player;
        }
    }

    private static void SendSetUpdateRange(NetState ns, byte requestedRange)
    {
        var payload = new[] { requestedRange };
        var reader = new SpanReader(payload);
        IncomingPlayerPackets.SetUpdateRange(ns, reader);
    }

    private static void SendBatchQueryProperties(NetState ns, params Serial[] serials)
    {
        var payload = new byte[serials.Length * 4];
        for (var i = 0; i < serials.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(i * 4, 4), serials[i].Value);
        }

        var reader = new SpanReader(payload);
        IncomingEntityPackets.BatchQueryProperties(ns, reader);
    }

    private static void SendExtendedQueryProperties(NetState ns, Serial serial)
    {
        var payload = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(payload, serial.Value);
        var reader = new SpanReader(payload);
        IncomingExtendedCommandPackets.QueryProperties(ns, reader);
    }

    [Fact]
    public void HelloWelcome_DynamicViewRange_NegotiatesUpTo28_AndRespectsGlobalMaxRollback18()
    {
        ModernProtocolRouter.SetServerEnabledCapFlagsForTesting(ModernClientCaps.AllKnownCapMask);

        var hello = ModernProtocolTestHelpers.BuildHelloFrame(
            clientProtoVer: 1,
            requestedCapFlags: ModernClientCaps.AllKnownCapMask,
            requestedViewRange: 26
        );

        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, hello);

        var welcome = _session.DrainSentBytes();
        Assert.Equal(ModernProtocolPackets.WelcomePacketLength, welcome.Length);
        Assert.Equal((byte)26, welcome[15]);
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out var caps));
        Assert.True(caps.HasCap(ModernClientCaps.Cap_DynamicViewRange));
        Assert.Equal((byte)26, caps.MaxViewRange);

        // Handshake elevates ceiling only; ViewRange stays 18 until client sends 0xC8.
        Assert.Equal(26, _session.NetState.MaxViewRange);
        Assert.Equal(18, _session.NetState.ViewRange);

        // Operator rollback: Core.GlobalMaxViewRange == 18 clamps Welcome ceiling to 18.
        Core.GlobalMaxViewRange = 18;
        var rollbackNs = _session.CreateAttachedNetState(out _);
        ModernProtocolTestHelpers.DispatchWireFrame(rollbackNs, hello);

        var rollbackWelcome = ModernProtocolTestHelpers.DrainSentBytes(rollbackNs);
        Assert.Equal(ModernProtocolPackets.WelcomePacketLength, rollbackWelcome.Length);
        Assert.Equal((byte)18, rollbackWelcome[15]);
        Assert.Equal(18, rollbackNs.MaxViewRange);
        Assert.Equal(18, rollbackNs.ViewRange);
    }

    [Fact]
    public void SetUpdateRange0xC8_ClampsStockTo18_AndExpandsContractsNegotiatedClients()
    {
        var map = Map.Felucca;
        var origin = new Point3D(2600, 2600, 0);

        PlacePlayer(_session.Player, origin, map);
        var stockNs = _session.CreateAttachedNetState(out var stockPlayer);
        PlacePlayer(stockPlayer, origin, map);

        var innerNpc = _session.NewCreature();
        var midNpc = _session.NewCreature();
        var outerNpc = _session.NewCreature();
        var midItem = _session.TrackItem(new Gold(100));
        var outerItem = _session.TrackItem(new Gold(200));

        innerNpc.MoveToWorld(new Point3D(2608, 2600, 0), map);
        midNpc.MoveToWorld(new Point3D(2614, 2600, 0), map);
        outerNpc.MoveToWorld(new Point3D(2625, 2600, 0), map);
        midItem.MoveToWorld(new Point3D(2614, 2601, 0), map);
        outerItem.MoveToWorld(new Point3D(2625, 2601, 0), map);

        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);
        _session.ClearSendBuffer();

        // Stock client sends 0xC8 28: clamped strictly to 18, zero outer entities sent.
        SendSetUpdateRange(stockNs, 28);
        var stockBytes = ModernProtocolTestHelpers.DrainSentBytes(stockNs);
        Assert.Equal(18, stockNs.ViewRange);
        Assert.True(ContainsPacket0xC8(stockBytes, 18));
        Assert.False(ContainsMobileIncoming(stockBytes, outerNpc.Serial));
        Assert.False(ContainsWorldItem(stockBytes, outerItem.Serial));

        // Negotiated client elevates via Hello -> Welcome, then sends 0xC8 26.
        ModernProtocolRouter.SetServerEnabledCapFlagsForTesting(ModernClientCaps.AllKnownCapMask);
        var hello = ModernProtocolTestHelpers.BuildHelloFrame(1, ModernClientCaps.AllKnownCapMask, 26);
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, hello);
        _session.ClearSendBuffer();

        SendSetUpdateRange(_session.NetState, 26);
        var expandBytes = _session.DrainSentBytes();
        Assert.Equal(26, _session.NetState.ViewRange);
        Assert.True(ContainsPacket0xC8(expandBytes, 26));
        Assert.True(ContainsMobileIncoming(expandBytes, outerNpc.Serial));
        Assert.True(ContainsWorldItem(expandBytes, outerItem.Serial));
        Assert.False(ContainsMobileIncoming(expandBytes, innerNpc.Serial));

        // Contract 26 -> 10 removes mid (14) and outer (25) entities, keeping inner (8).
        SendSetUpdateRange(_session.NetState, 10);
        var contractBytes = _session.DrainSentBytes();
        Assert.Equal(10, _session.NetState.ViewRange);
        Assert.True(ContainsPacket0xC8(contractBytes, 10));
        Assert.True(ContainsRemoveEntity(contractBytes, midNpc.Serial));
        Assert.True(ContainsRemoveEntity(contractBytes, midItem.Serial));
        Assert.True(ContainsRemoveEntity(contractBytes, outerNpc.Serial));
        Assert.True(ContainsRemoveEntity(contractBytes, outerItem.Serial));
        Assert.False(ContainsRemoveEntity(contractBytes, innerNpc.Serial));

        // Re-expand 10 -> 26 restores mid and outer entities cleanly.
        SendSetUpdateRange(_session.NetState, 26);
        var reexpandBytes = _session.DrainSentBytes();
        Assert.Equal(26, _session.NetState.ViewRange);
        Assert.True(ContainsMobileIncoming(reexpandBytes, midNpc.Serial));
        Assert.True(ContainsWorldItem(reexpandBytes, midItem.Serial));
        Assert.True(ContainsMobileIncoming(reexpandBytes, outerNpc.Serial));
        Assert.True(ContainsWorldItem(reexpandBytes, outerItem.Serial));
    }

    [Fact]
    public void RevokeCapabilityForAll_DynamicViewRange_ContractsViewRangeAndSendsRemovals()
    {
        var map = Map.Felucca;
        var origin = new Point3D(2800, 2800, 0);

        PlacePlayer(_session.Player, origin, map);
        var outerNpc = _session.NewCreature();
        var outerItem = _session.TrackItem(new Gold(50));
        outerNpc.MoveToWorld(new Point3D(2825, 2800, 0), map);
        outerItem.MoveToWorld(new Point3D(2825, 2801, 0), map);

        ModernProtocolRouter.SetServerEnabledCapFlagsForTesting(ModernClientCaps.AllKnownCapMask);
        var hello = ModernProtocolTestHelpers.BuildHelloFrame(1, ModernClientCaps.AllKnownCapMask, 28);
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, hello);
        SendSetUpdateRange(_session.NetState, 26);
        Assert.Equal(26, _session.NetState.ViewRange);
        _session.ClearSendBuffer();

        var revoked = ModernProtocolRouter.RevokeCapabilityForAll(ModernClientCaps.Cap_DynamicViewRange);
        Assert.True(revoked >= 1);

        Assert.Equal(18, _session.NetState.MaxViewRange);
        Assert.Equal(18, _session.NetState.ViewRange);
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out var caps));
        Assert.False(caps.HasCap(ModernClientCaps.Cap_DynamicViewRange));
        Assert.Equal((byte)18, caps.MaxViewRange);

        var bytes = _session.DrainSentBytes();
        Assert.True(ContainsPacket0xC8(bytes, 18));
        Assert.True(ContainsRemoveEntity(bytes, outerNpc.Serial));
        Assert.True(ContainsRemoveEntity(bytes, outerItem.Serial));

        // Final 16 bytes are the revoke-only 0x02 Welcome with maxViewRange=18.
        Assert.True(bytes.Length >= ModernProtocolPackets.WelcomePacketLength);
        var tail = bytes.AsSpan(bytes.Length - ModernProtocolPackets.WelcomePacketLength);
        Assert.Equal(ModernProtocolPackets.PacketId, tail[0]);
        Assert.Equal(ModernProtocolPackets.SubcommandId, tail[3]);
        Assert.Equal(ModernProtocolPackets.OpWelcome, tail[4]);
        Assert.Equal((byte)18, tail[15]);
    }

    [Fact]
    public void OplQueries_0xD6And0xBF10_AllowDistance26ForNegotiated_DenyForStock18()
    {
        var map = Map.Felucca;
        var origin = new Point3D(3000, 3000, 0);

        PlacePlayer(_session.Player, origin, map);
        var stockNs = _session.CreateAttachedNetState(out var stockPlayer);
        PlacePlayer(stockPlayer, origin, map);

        var farNpc = _session.NewCreature();
        var farItem = _session.TrackItem(new Gold(77));
        farNpc.MoveToWorld(new Point3D(3026, 3000, 0), map);
        farItem.MoveToWorld(new Point3D(3026, 3001, 0), map);

        ModernProtocolRouter.SetServerEnabledCapFlagsForTesting(ModernClientCaps.AllKnownCapMask);
        var hello = ModernProtocolTestHelpers.BuildHelloFrame(1, ModernClientCaps.AllKnownCapMask, 28);
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, hello);
        SendSetUpdateRange(_session.NetState, 28);

        _session.ClearSendBuffer();
        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);

        // 0xD6 BatchQueryProperties at distance 26: allowed for 28-tile observer, denied for 18-tile stock observer.
        SendBatchQueryProperties(_session.NetState, farNpc.Serial, farItem.Serial);
        SendBatchQueryProperties(stockNs, farNpc.Serial, farItem.Serial);

        var modernBatchBytes = _session.DrainSentBytes();
        Assert.True(ContainsOplPacket(modernBatchBytes, farNpc.Serial));
        Assert.True(ContainsOplPacket(modernBatchBytes, farItem.Serial));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(stockNs));

        // 0xBF 0x10 QueryProperties at distance 26: allowed for 28-tile observer, denied for 18-tile stock observer.
        SendExtendedQueryProperties(_session.NetState, farNpc.Serial);
        SendExtendedQueryProperties(_session.NetState, farItem.Serial);
        SendExtendedQueryProperties(stockNs, farNpc.Serial);
        SendExtendedQueryProperties(stockNs, farItem.Serial);

        var modernExtBytes = _session.DrainSentBytes();
        Assert.True(ContainsOplPacket(modernExtBytes, farNpc.Serial));
        Assert.True(ContainsOplPacket(modernExtBytes, farItem.Serial));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(stockNs));
    }
}
