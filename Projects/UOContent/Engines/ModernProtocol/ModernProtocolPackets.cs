using System;
using System.Buffers;
using Server.Buffers;
using Server.Network;

namespace Server.Engines.ModernProtocol;

/// <summary>
/// Canonical wire constants, big-endian framing helpers, and zero-allocation packet writers
/// for the multiplexed <c>0xF0 0xB0</c> protocol (ADR-002).
/// </summary>
public static class ModernProtocolPackets
{
    public const byte PacketId = 0xF0;
    public const byte SubcommandId = 0xB0;
    public const int EnvelopeHeaderSize = 5;

    public const ushort CurrentProtocolVersion = 1;
    public const int MaxInboundPayloadBytes = 512;
    public const int MaxOutboundPayloadBytes = 4096;

    public const int HelloPayloadSize = 11;
    public const int WelcomePayloadSize = 11;
    public const int WelcomePacketLength = EnvelopeHeaderSize + WelcomePayloadSize;

    public const byte DefaultMaxViewRange = 18;
    public const byte MinViewRange = 5;

    // Canonical opcodes (ADR-002 §3.3)
    public const byte OpHello = 0x01;
    public const byte OpWelcome = 0x02;
    public const byte OpCastBar = 0x03;
    public const byte OpCooldown = 0x04;
    public const byte OpGroundTelegraph = 0x05;
    public const byte OpStructuredItemTooltip = 0x06;
    public const byte OpStashTabSync = 0x07;
    public const byte OpCombatEvent = 0x08;
    public const byte OpPetDirective = 0x09;
    public const byte OpInstanceStatus = 0x0A;
    public const byte OpInventorySync = 0x0B;
    public const byte OpAtlas = 0x0C;
    public const byte OpAtlasParty = 0x0D;
    public const byte OpCompanionOrders = 0x0E;

    private const int StackAllocPayloadThreshold = 512;

    /// <summary>
    /// Writes the 5-byte envelope header <c>[0xF0][u16 len][0xB0][u8 op]</c> in big-endian byte order.
    /// </summary>
    public static void WriteEnvelopeHeader(ref SpanWriter writer, byte op, int payloadLength)
    {
        if (payloadLength < 0 || payloadLength > MaxOutboundPayloadBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(payloadLength),
                payloadLength,
                $"Payload length must be between 0 and {MaxOutboundPayloadBytes} bytes."
            );
        }

        writer.Write(PacketId);
        writer.Write((ushort)(EnvelopeHeaderSize + payloadLength));
        writer.Write(SubcommandId);
        writer.Write(op);
    }

    /// <summary>
    /// Writes a complete 16-byte <c>0x02 Welcome</c> frame into <paramref name="writer"/>.
    /// </summary>
    public static void WriteWelcome(
        ref SpanWriter writer,
        ushort negotiatedProtoVer,
        ulong enabledCapFlags,
        byte maxViewRange
    )
    {
        WriteEnvelopeHeader(ref writer, OpWelcome, WelcomePayloadSize);
        writer.Write(negotiatedProtoVer);
        writer.Write(enabledCapFlags);
        writer.Write(maxViewRange);
    }

    /// <summary>
    /// Parses a <c>0x01 Hello</c> payload (<c>11 B</c> exact) from <paramref name="reader"/> positioned after the opcode byte.
    /// Rejects both truncated and trailing-byte payloads.
    /// </summary>
    public static bool TryReadHello(
        ref SpanReader reader,
        out ushort clientProtoVer,
        out ulong requestedCapFlags,
        out byte requestedViewRange
    )
    {
        if (reader.Remaining != HelloPayloadSize)
        {
            clientProtoVer = 0;
            requestedCapFlags = 0;
            requestedViewRange = 0;
            return false;
        }

        clientProtoVer = reader.ReadUInt16();
        requestedCapFlags = reader.ReadUInt64();
        requestedViewRange = reader.ReadByte();
        return true;
    }

    /// <summary>
    /// Sends a <c>0x02 Welcome</c> (or revoke-only <c>0x02 Welcome</c>) frame directly to <paramref name="ns"/>.
    /// Callers must only invoke this for sessions that initiated <c>0x01 Hello</c> or are already negotiated.
    /// </summary>
    internal static void SendWelcome(
        NetState ns,
        ushort negotiatedProtoVer,
        ulong enabledCapFlags,
        byte maxViewRange
    )
    {
        if (ns.CannotSendPackets())
        {
            return;
        }

        var writer = new SpanWriter(stackalloc byte[WelcomePacketLength]);
        WriteWelcome(ref writer, negotiatedProtoVer, enabledCapFlags, maxViewRange);
        ns.Send(writer.Span);
    }

    /// <summary>
    /// Sends an outbound <c>0xF0 0xB0</c> frame to <paramref name="ns"/> strictly if the protocol is enabled,
    /// <paramref name="ns"/> has negotiated <paramref name="requiredCapBit"/>, and <paramref name="payload"/>
    /// does not exceed <see cref="MaxOutboundPayloadBytes"/>. Stock / non-negotiated clients receive zero bytes.
    /// </summary>
    public static bool TrySendFrame(NetState ns, ulong requiredCapBit, byte op, ReadOnlySpan<byte> payload)
    {
        if (ns == null || ns.CannotSendPackets() || !ModernProtocolRouter.Enabled)
        {
            return false;
        }

        if (payload.Length > MaxOutboundPayloadBytes)
        {
            return false;
        }

        if (!ModernProtocolRouter.TryGetCaps(ns, out var caps) || !caps.HasCap(requiredCapBit))
        {
            return false;
        }

        var totalLength = EnvelopeHeaderSize + payload.Length;
        if (payload.Length <= StackAllocPayloadThreshold)
        {
            var writer = new SpanWriter(stackalloc byte[totalLength]);
            WriteEnvelopeHeader(ref writer, op, payload.Length);
            writer.Write(payload);
            ns.Send(writer.Span);
            return true;
        }

        var rented = STArrayPool<byte>.Shared.Rent(totalLength);
        try
        {
            var writer = new SpanWriter(rented.AsSpan(0, totalLength));
            WriteEnvelopeHeader(ref writer, op, payload.Length);
            writer.Write(payload);
            ns.Send(writer.Span);
            return true;
        }
        finally
        {
            STArrayPool<byte>.Shared.Return(rented);
        }
    }
}
