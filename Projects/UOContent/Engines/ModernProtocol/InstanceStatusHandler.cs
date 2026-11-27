using System;
using System.Buffers;
using Server.Engines.Instances;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.ModernProtocol;

/// <summary>
/// Canonical <c>0x0A InstanceStatus</c> state byte values (ADR-002 §3.3).
/// </summary>
public enum InstanceWireState : byte
{
    None = 0,
    Active = 1,
    Completed = 2,
    Failed = 3,
    Evacuating = 4
}

/// <summary>
/// Immutable wire payload representation for <c>0x0A InstanceStatus</c> (<c>16 B</c> payload / <c>21 B</c> frame).
/// </summary>
public readonly record struct InstanceStatusSnapshot(
    ushort InstanceId,
    InstanceWireState State,
    byte ScalingTier,
    byte DifficultyScalar,
    uint ElapsedMs,
    uint RemainingMs,
    ushort ObjectivesMask,
    byte BossPhase
);

/// <summary>
/// Server-to-client <c>0x0A InstanceStatus</c> wire encoder and post-<c>Welcome</c> sync hook (ADR-002 §3.3).
/// Strictly gated on <see cref="ModernClientCaps.Cap_InstanceStatus"/>; stock clients receive zero bytes.
/// </summary>
public static class InstanceStatusHandler
{
    public const int PayloadSize = 16;
    public const int PacketLength = ModernProtocolPackets.EnvelopeHeaderSize + PayloadSize;

    [CallPriority(12)]
    public static void Configure() => RegisterHandlers();

    internal static void RegisterHandlers()
    {
        // Unregister before adding so repeated registrations in isolated test scopes never duplicate callbacks.
        ModernProtocolRouter.UnregisterNegotiatedHandler(ModernClientCaps.Cap_InstanceStatus, OnClientNegotiated);
        ModernProtocolRouter.RegisterNegotiatedHandler(ModernClientCaps.Cap_InstanceStatus, OnClientNegotiated);
    }

    /// <summary>
    /// Writes the exact 16-byte big-endian <c>0x0A InstanceStatus</c> payload into <paramref name="writer"/>.
    /// </summary>
    public static void WritePayload(ref SpanWriter writer, in InstanceStatusSnapshot snapshot)
    {
        writer.Write(snapshot.InstanceId);
        writer.Write((byte)snapshot.State);
        writer.Write(snapshot.ScalingTier);
        writer.Write(snapshot.DifficultyScalar);
        writer.Write(snapshot.ElapsedMs);
        writer.Write(snapshot.RemainingMs);
        writer.Write(snapshot.ObjectivesMask);
        writer.Write(snapshot.BossPhase);
    }

    /// <summary>
    /// Writes a complete 21-byte <c>[0xF0][0x00 0x15][0xB0][0x0A][16 B payload]</c> wire frame.
    /// </summary>
    public static void WriteFrame(ref SpanWriter writer, in InstanceStatusSnapshot snapshot)
    {
        ModernProtocolPackets.WriteEnvelopeHeader(
            ref writer,
            ModernProtocolPackets.OpInstanceStatus,
            PayloadSize
        );
        WritePayload(ref writer, in snapshot);
    }

    /// <summary>
    /// Reads an exact 16-byte <c>0x0A InstanceStatus</c> payload positioned immediately after the opcode byte.
    /// Rejects truncated, trailing-byte, or out-of-range state payloads.
    /// </summary>
    public static bool TryReadPayload(ref SpanReader reader, out InstanceStatusSnapshot snapshot)
    {
        if (reader.Remaining != PayloadSize)
        {
            snapshot = default;
            return false;
        }

        var instanceId = reader.ReadUInt16();
        var rawState = reader.ReadByte();
        var scalingTier = reader.ReadByte();
        var difficultyScalar = reader.ReadByte();
        var elapsedMs = reader.ReadUInt32();
        var remainingMs = reader.ReadUInt32();
        var objectivesMask = reader.ReadUInt16();
        var bossPhase = reader.ReadByte();

        if (rawState > (byte)InstanceWireState.Evacuating)
        {
            snapshot = default;
            return false;
        }

        snapshot = new InstanceStatusSnapshot(
            instanceId,
            (InstanceWireState)rawState,
            scalingTier,
            difficultyScalar,
            elapsedMs,
            remainingMs,
            objectivesMask,
            bossPhase
        );
        return true;
    }

    /// <summary>
    /// Sends an authoritative <c>0x0A InstanceStatus</c> frame to <paramref name="ns"/> strictly if
    /// <see cref="ModernClientCaps.Cap_InstanceStatus"/> is negotiated.
    /// </summary>
    public static bool SendInstanceStatus(NetState ns, in InstanceStatusSnapshot snapshot)
    {
        if (ns == null)
        {
            return false;
        }

        Span<byte> payload = stackalloc byte[PayloadSize];
        var writer = new SpanWriter(payload);
        WritePayload(ref writer, in snapshot);

        return ModernProtocolPackets.TrySendFrame(
            ns,
            ModernClientCaps.Cap_InstanceStatus,
            ModernProtocolPackets.OpInstanceStatus,
            writer.Span
        );
    }

    /// <summary>
    /// Pushes a <c>State = None (0)</c> frame instructing the client to clear its instance HUD.
    /// </summary>
    public static bool SendInstanceCleared(NetState ns)
    {
        var cleared = new InstanceStatusSnapshot(0, InstanceWireState.None, 0, 0, 0, 0, 0, 0);
        return SendInstanceStatus(ns, in cleared);
    }

    private static void OnClientNegotiated(NetState ns, ModernClientCaps caps)
    {
        _ = caps;

        if (ns?.Mobile is not PlayerMobile { Deleted: false } pm)
        {
            return;
        }

        if (InstanceManager.TryGetStatusSnapshot(pm, out var snapshot))
        {
            SendInstanceStatus(ns, in snapshot);
        }
    }
}
