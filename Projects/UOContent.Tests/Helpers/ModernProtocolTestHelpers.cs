using System;
using System.Buffers;
using System.Collections.Generic;
using Server.Engines.ModernProtocol;
using Server.Mobiles;
using Server.Network;
using Server.Tests.Network;

namespace Server.Tests;

/// <summary>
/// Owns a <see cref="MobileTestHarness"/> plus test <see cref="NetState"/> instances for <c>0xF0 0xB0</c>
/// protocol tests in <c>UOContent.Tests</c>. Uses only public <see cref="PacketTestUtilities"/> APIs so
/// downstream content tests never reference internal <c>Server.Tests</c> helpers.
/// </summary>
internal sealed class ModernProtocolTestSession : IDisposable
{
    private readonly MobileTestHarness _harness = new();
    private readonly List<NetState> _extraNetStates = [];

    public ModernProtocolTestSession()
    {
        Player = _harness.NewPlayer();
        NetState = PacketTestUtilities.CreateTestNetState();
        Player.NetState = NetState;
        NetState.Mobile = Player;
    }

    public PlayerMobile Player { get; }

    public NetState NetState { get; }

    public T Track<T>(T mobile) where T : Mobile => _harness.Track(mobile);

    public T TrackItem<T>(T item) where T : Item => _harness.TrackItem(item);

    public PlayerMobile NewPlayer() => _harness.NewPlayer();

    public TestCreature NewCreature() => _harness.NewCreature();

    public NetState CreateAttachedNetState(out PlayerMobile player)
    {
        player = _harness.NewPlayer();
        var ns = PacketTestUtilities.CreateTestNetState();
        player.NetState = ns;
        ns.Mobile = player;
        _extraNetStates.Add(ns);
        return ns;
    }

    public NetState CreateUnattachedNetState()
    {
        var ns = PacketTestUtilities.CreateTestNetState();
        _extraNetStates.Add(ns);
        return ns;
    }

    public byte[] PeekSentBytes() => ModernProtocolTestHelpers.PeekSentBytes(NetState);

    public byte[] DrainSentBytes() => ModernProtocolTestHelpers.DrainSentBytes(NetState);

    public void ClearSendBuffer() => ModernProtocolTestHelpers.ClearSendBuffer(NetState);

    public void Dispose()
    {
        for (var i = 0; i < _extraNetStates.Count; i++)
        {
            var ns = _extraNetStates[i];
            ModernProtocolRouter.ClearSession(ns);
            if (ns.Mobile != null)
            {
                ns.Mobile.NetState = null;
                ns.Mobile = null;
            }

            ns.Dispose();
        }

        _extraNetStates.Clear();

        ModernProtocolRouter.ClearSession(NetState);
        if (Player.NetState == NetState)
        {
            Player.NetState = null;
        }

        NetState.Mobile = null;
        NetState.Dispose();
        _harness.Dispose();
    }
}

/// <summary>
/// Reusable wire-frame builders, inbound dispatchers, and outbound buffer helpers for
/// <c>UOContent.Tests</c> covering <c>0xF0 0xB0</c> handlers.
/// </summary>
internal static class ModernProtocolTestHelpers
{
    public static byte[] BuildEnvelope(byte op, ReadOnlySpan<byte> payload)
    {
        var totalLength = ModernProtocolPackets.EnvelopeHeaderSize + payload.Length;
        var buffer = new byte[totalLength];
        var writer = new SpanWriter(buffer);
        writer.Write(ModernProtocolPackets.PacketId);
        writer.Write((ushort)totalLength);
        writer.Write(ModernProtocolPackets.SubcommandId);
        writer.Write(op);
        writer.Write(payload);
        return buffer;
    }

    public static byte[] BuildHelloFrame(
        ushort clientProtoVer = ModernProtocolPackets.CurrentProtocolVersion,
        ulong requestedCapFlags = ModernClientCaps.DefaultServerCapMask,
        byte requestedViewRange = ModernProtocolPackets.DefaultMaxViewRange
    )
    {
        var payload = new byte[ModernProtocolPackets.HelloPayloadSize];
        var writer = new SpanWriter(payload);
        writer.Write(clientProtoVer);
        writer.Write(requestedCapFlags);
        writer.Write(requestedViewRange);
        return BuildEnvelope(ModernProtocolPackets.OpHello, payload);
    }

    public static byte[] BuildWelcomeFrame(
        ushort negotiatedProtoVer = ModernProtocolPackets.CurrentProtocolVersion,
        ulong enabledCapFlags = ModernClientCaps.DefaultServerCapMask,
        byte maxViewRange = ModernProtocolPackets.DefaultMaxViewRange
    )
    {
        var buffer = new byte[ModernProtocolPackets.WelcomePacketLength];
        var writer = new SpanWriter(buffer);
        ModernProtocolPackets.WriteWelcome(ref writer, negotiatedProtoVer, enabledCapFlags, maxViewRange);
        return buffer;
    }

    /// <summary>
    /// Dispatches a full <c>[0xF0][u16 len][0xB0][u8 op][payload]</c> wire frame through
    /// <see cref="ModernProtocolRouter.DispatchIncoming"/>, matching <c>AssistantProtocol</c>'s
    /// post-subcommand <see cref="SpanReader"/> offset.
    /// </summary>
    public static void DispatchWireFrame(NetState ns, ReadOnlySpan<byte> fullWireFrame)
    {
        if (fullWireFrame.Length < 4
            || fullWireFrame[0] != ModernProtocolPackets.PacketId
            || fullWireFrame[3] != ModernProtocolPackets.SubcommandId)
        {
            throw new ArgumentException("Wire frame must begin with [0xF0][u16 len][0xB0].", nameof(fullWireFrame));
        }

        var body = fullWireFrame.Slice(4);
        var reader = new SpanReader(body);
        ModernProtocolRouter.DispatchIncoming(ns, reader);
    }

    public static void DispatchBody(NetState ns, byte op, ReadOnlySpan<byte> payload)
    {
        var body = new byte[1 + payload.Length];
        body[0] = op;
        payload.CopyTo(body.AsSpan(1));
        var reader = new SpanReader(body);
        ModernProtocolRouter.DispatchIncoming(ns, reader);
    }

    public static void DispatchRawBody(NetState ns, ReadOnlySpan<byte> rawBodyAfterSubcommand)
    {
        var reader = new SpanReader(rawBodyAfterSubcommand);
        ModernProtocolRouter.DispatchIncoming(ns, reader);
    }

    public static ModernClientCaps Negotiate(
        NetState ns,
        ulong requestedCapFlags = ModernClientCaps.DefaultServerCapMask,
        ushort clientProtoVer = ModernProtocolPackets.CurrentProtocolVersion,
        byte requestedViewRange = ModernProtocolPackets.DefaultMaxViewRange,
        bool drainWelcome = true
    )
    {
        var hello = BuildHelloFrame(clientProtoVer, requestedCapFlags, requestedViewRange);
        DispatchWireFrame(ns, hello);

        if (drainWelcome)
        {
            ClearSendBuffer(ns);
        }

        return ModernProtocolRouter.TryGetCaps(ns, out var caps) ? caps : null;
    }

    public static byte[] PeekSentBytes(NetState ns) => ns.SendBuffer.GetReadSpan().ToArray();

    public static byte[] DrainSentBytes(NetState ns)
    {
        var span = ns.SendBuffer.GetReadSpan();
        var copy = span.ToArray();
        if (span.Length > 0)
        {
            ns.SendBuffer.CommitRead(span.Length);
        }

        return copy;
    }

    public static void ClearSendBuffer(NetState ns)
    {
        var span = ns.SendBuffer.GetReadSpan();
        if (span.Length > 0)
        {
            ns.SendBuffer.CommitRead(span.Length);
        }
    }
}
