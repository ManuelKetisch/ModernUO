using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModernUO.CodeGeneratedEvents;
using Server.Logging;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.ModernProtocol;

public delegate void ModernProtocolHandler(NetState ns, ModernClientCaps caps, SpanReader reader);

/// <summary>
/// Multiplexed router, capability registry, and abuse guard for <c>0xF0 0xB0</c> (ADR-002 Option A).
/// Claims subcommand <c>0xB0</c> on <see cref="AssistantProtocol"/> at <c>[CallPriority(11)]</c> with <c>ingame: true</c>.
/// </summary>
public static class ModernProtocolRouter
{
    public const int GlobalInboundRatePerSecond = 30;
    public const int GlobalInboundBurst = 30;

    public const int TooltipRatePerSecond = 10;
    public const int TooltipBurst = 10;

    public const int StashRatePerSecond = 4;
    public const int StashBurst = 4;

    public const int PetDirectiveRatePerSecond = 6;
    public const int PetDirectiveBurst = 6;

    public const int InventorySyncRatePerSecond = 2;
    public const int InventorySyncBurst = 4;

    public const int MaxMalformedViolationsBeforeDisconnect = 16;

    private const long LogThrottleIntervalMs = 5000;

    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(ModernProtocolRouter));
    private static readonly ConditionalWeakTable<NetState, ModernClientCaps> _sessions = new();
    private static readonly RegisteredHandler[] _handlers = new RegisteredHandler[0x100];
    private static readonly List<NegotiatedCallback> _negotiatedHandlers = [];

    private static bool _configured;

    public static bool Enabled { get; private set; } = true;

    public static ulong ServerEnabledCapFlags { get; private set; } = ModernClientCaps.DefaultServerCapMask;

    internal static Func<long> TickProvider { get; set; } = static () => Core.TickCount;

    [CallPriority(11)]
    public static unsafe void Configure()
    {
        Enabled = ServerConfiguration.GetOrUpdateSetting("modernProtocol.enabled", true);
        var dynamicViewRangeEnabled = ServerConfiguration.GetOrUpdateSetting("modernProtocol.dynamicViewRange", true);
        ServerEnabledCapFlags = dynamicViewRangeEnabled && Core.GlobalMaxViewRange > Core.GlobalUpdateRange
            ? ModernClientCaps.AllKnownCapMask
            : ModernClientCaps.DefaultServerCapMask;

        AssistantProtocol.Register(ModernProtocolPackets.SubcommandId, true, &HandleIncoming);

        if (!_configured)
        {
            EventSink.BeforeDisconnected += OnBeforeDisconnected;
            _configured = true;
        }
    }

    /// <summary>
    /// Returns the capability required for the opcode, or zero when no mapping is defined.
    /// </summary>
    public static ulong GetRequiredCapBit(byte op) =>
        op switch
        {
            ModernProtocolPackets.OpCastBar => ModernClientCaps.Cap_CastBar,
            ModernProtocolPackets.OpCooldown => ModernClientCaps.Cap_Cooldown,
            ModernProtocolPackets.OpGroundTelegraph => ModernClientCaps.Cap_GroundTelegraph,
            ModernProtocolPackets.OpStructuredItemTooltip => ModernClientCaps.Cap_StructuredTooltip,
            ModernProtocolPackets.OpStashTabSync => ModernClientCaps.Cap_StashTabs,
            ModernProtocolPackets.OpCombatEvent => ModernClientCaps.Cap_CombatEvent,
            ModernProtocolPackets.OpPetDirective => ModernClientCaps.Cap_PetDirective,
            ModernProtocolPackets.OpInstanceStatus => ModernClientCaps.Cap_InstanceStatus,
            ModernProtocolPackets.OpInventorySync => ModernClientCaps.Cap_SilentInventorySync,
            ModernProtocolPackets.OpAtlasParty => ModernClientCaps.Cap_AtlasFeatures,
            ModernProtocolPackets.OpCompanionOrders => ModernClientCaps.Cap_CompanionOrders,
            _ => 0UL
        };

    public static void RegisterHandler(byte op, ModernProtocolHandler handler) =>
        RegisterHandler(op, GetRequiredCapBit(op), handler);

    public static void RegisterHandler(byte op, ulong requiredCapBit, ModernProtocolHandler handler)
    {
        if (op == ModernProtocolPackets.OpHello || op == ModernProtocolPackets.OpWelcome)
        {
            throw new ArgumentException($"Opcode 0x{op:X2} is reserved for handshake management.", nameof(op));
        }

        _handlers[op] = handler != null ? new RegisteredHandler(handler, requiredCapBit) : default;
    }

    public static void UnregisterHandler(byte op)
    {
        _handlers[op] = default;
    }

    /// <summary>
    /// Registers a callback invoked strictly after <c>0x02 Welcome</c> is queued on initial handshake
    /// whenever the negotiated session enables <paramref name="capBit"/>.
    /// Never re-invoked on revoke-only <c>0x02 Welcome</c> pushes or duplicate <c>0x01 Hello</c> frames.
    /// </summary>
    public static void RegisterNegotiatedHandler(ulong capBit, Action<NetState, ModernClientCaps> callback)
    {
        if (capBit == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capBit), "Capability bit must be non-zero.");
        }

        ArgumentNullException.ThrowIfNull(callback);
        _negotiatedHandlers.Add(new NegotiatedCallback(capBit, callback));
    }

    public static bool UnregisterNegotiatedHandler(ulong capBit, Action<NetState, ModernClientCaps> callback) =>
        callback != null && _negotiatedHandlers.Remove(new NegotiatedCallback(capBit, callback));

    public static bool TryGetCaps(NetState ns, out ModernClientCaps caps)
    {
        if (ns != null && _sessions.TryGetValue(ns, out var entry) && entry.Negotiated)
        {
            caps = entry;
            return true;
        }

        caps = null;
        return false;
    }

    public static bool HasCap(NetState ns, ulong capBit) => TryGetCaps(ns, out var caps) && caps.HasCap(capBit);

    public static void ClearSession(NetState ns)
    {
        if (ns != null)
        {
            _sessions.Remove(ns);
            ns.ResetViewRange();
        }
    }

    /// <summary>
    /// Pushes a server-initiated revoke-only <c>0x02 Welcome</c> strictly intersecting the session's active
    /// capabilities with <paramref name="newEnabledCaps"/> (including <c>0</c> for live rollback).
    /// Never expands capabilities and never re-fires <see cref="RegisterNegotiatedHandler"/>.
    /// </summary>
    public static bool RevokeCapabilities(NetState ns, ulong newEnabledCaps)
    {
        if (!TryGetCaps(ns, out var caps))
        {
            return false;
        }

        caps.EnabledCaps &= newEnabledCaps & ModernClientCaps.AllKnownCapMask;
        if ((caps.EnabledCaps & ModernClientCaps.Cap_DynamicViewRange) == 0)
        {
            var stockRange = (byte)Math.Clamp(
                Core.GlobalUpdateRange,
                ModernProtocolPackets.MinViewRange,
                ModernProtocolPackets.DefaultMaxViewRange
            );
            caps.MaxViewRange = stockRange;

            var oldRange = ns.ViewRange;
            ns.MaxViewRange = stockRange;
            if (oldRange > ns.ViewRange)
            {
                ns.SendChangeUpdateRange((byte)ns.ViewRange);
                ns.Mobile?.SendViewRangeContraction(oldRange, ns.ViewRange);
            }
        }

        ModernProtocolPackets.SendWelcome(ns, caps.ProtocolVersion, caps.EnabledCaps, caps.MaxViewRange);
        return true;
    }

    /// <summary>
    /// Disables the protocol for all currently negotiated sessions by pushing revoke-only <c>0x02 Welcome</c>
    /// frames with <c>enabledCapFlags = 0</c>, and optionally flips <see cref="Enabled"/> off to block future handshakes.
    /// </summary>
    public static int DisableProtocolForAll(bool disableConfig = true)
    {
        if (disableConfig)
        {
            Enabled = false;
        }

        var revokedCount = 0;
        foreach (var ns in NetState.Instances)
        {
            if (ns != null && ns.Running && RevokeCapabilities(ns, 0UL))
            {
                revokedCount++;
            }
        }

        return revokedCount;
    }

    /// <summary>
    /// Revokes one or more capability bits server-wide and pushes revoke-only <c>0x02 Welcome</c>
    /// updates to all already-negotiated sessions.
    /// </summary>
    public static int RevokeCapabilityForAll(ulong capBitsToRevoke)
    {
        ServerEnabledCapFlags &= ~capBitsToRevoke;

        var revokedCount = 0;
        foreach (var ns in NetState.Instances)
        {
            if (ns != null && ns.Running && RevokeCapabilities(ns, ServerEnabledCapFlags))
            {
                revokedCount++;
            }
        }

        return revokedCount;
    }

    [OnEvent(nameof(PlayerMobile.PlayerLoginEvent))]
    public static void OnPlayerLogin(PlayerMobile pm)
    {
        // Clear any stale capability state when switching characters on the same socket before 0x55 LoginComplete.
        if (pm?.NetState is { } ns)
        {
            _sessions.Remove(ns);
            ns.ResetViewRange();
        }
    }

    internal static void OnBeforeDisconnected(Mobile m)
    {
        if (m?.NetState is { } ns)
        {
            _sessions.Remove(ns);
            ns.ResetViewRange();
        }
    }

    internal static void SetEnabledForTesting(bool enabled)
    {
        Enabled = enabled;
    }

    internal static void SetServerEnabledCapFlagsForTesting(ulong flags)
    {
        ServerEnabledCapFlags = flags & ModernClientCaps.AllKnownCapMask;
    }

    /// <summary>
    /// Snapshots all process-global router configuration and registered handlers, resets to clean defaults for
    /// isolated unit tests, and restores the exact prior state on <see cref="IDisposable.Dispose"/> so
    /// <c>Configure()</c>-registered handlers are never erased across a shared test host process.
    /// </summary>
    internal static IDisposable PushTestIsolationScope() => new TestIsolationScope();

    private static void HandleIncoming(NetState state, SpanReader reader) => DispatchIncoming(state, reader);

    internal static void DispatchIncoming(NetState state, SpanReader reader)
    {
        if (state == null)
        {
            return;
        }

        var entry = _sessions.GetOrCreateValue(state);
        var nowTick = TickProvider();

        if (!entry.GlobalInboundBucket.TryConsume(nowTick, GlobalInboundRatePerSecond, GlobalInboundBurst))
        {
            LogThrottled(state, entry, nowTick, "global inbound 0xF0 0xB0 rate limit");
            return;
        }

        if (reader.Remaining < 1)
        {
            RecordMalformedViolation(state, entry, nowTick, "empty 0xF0 0xB0 frame (missing opcode)");
            return;
        }

        var op = reader.ReadByte();
        if (reader.Remaining > ModernProtocolPackets.MaxInboundPayloadBytes)
        {
            RecordMalformedViolation(
                state,
                entry,
                nowTick,
                "inbound payload exceeds max limit",
                op,
                reader.Remaining
            );
            return;
        }

        if (op == ModernProtocolPackets.OpHello)
        {
            HandleHello(state, entry, ref reader, nowTick);
            return;
        }

        if (!Enabled || !entry.Negotiated)
        {
            RecordMalformedViolation(
                state,
                entry,
                nowTick,
                "opcode received before negotiation or while disabled",
                op,
                reader.Remaining
            );
            return;
        }

        var registration = _handlers[op];
        var requiredCapBit = registration.RequiredCapBit != 0
            ? registration.RequiredCapBit
            : GetRequiredCapBit(op);

        if (requiredCapBit != 0 && !entry.HasCap(requiredCapBit))
        {
            RecordMalformedViolation(
                state,
                entry,
                nowTick,
                "opcode capability not enabled or revoked",
                op,
                reader.Remaining
            );
            return;
        }

        if (!TryConsumeOpcodeRateLimit(op, entry, nowTick))
        {
            LogThrottled(state, entry, nowTick, "per-opcode 0xF0 0xB0 rate limit", op);
            return;
        }

        if (registration.Handler == null)
        {
            RecordMalformedViolation(state, entry, nowTick, "unregistered 0xF0 0xB0 opcode", op, reader.Remaining);
            return;
        }

        registration.Handler(state, entry, reader);
    }

    private static void HandleHello(NetState state, ModernClientCaps entry, ref SpanReader reader, long nowTick)
    {
        if (!Enabled)
        {
            return;
        }

        if (entry.Negotiated)
        {
            // Single-handshake idempotency: ignore duplicate Hello without re-sending Welcome or re-firing callbacks.
            return;
        }

        if (!ModernProtocolPackets.TryReadHello(
                ref reader,
                out var clientProtoVer,
                out var requestedCapFlags,
                out var requestedViewRange
            ))
        {
            RecordMalformedViolation(
                state,
                entry,
                nowTick,
                "malformed 0x01 Hello payload length",
                ModernProtocolPackets.OpHello,
                reader.Remaining
            );
            return;
        }

        if (clientProtoVer == 0)
        {
            RecordMalformedViolation(
                state,
                entry,
                nowTick,
                "invalid 0x01 Hello clientProtoVer=0",
                ModernProtocolPackets.OpHello,
                ModernProtocolPackets.HelloPayloadSize
            );
            return;
        }

        var negotiatedProtoVer = Math.Min(clientProtoVer, ModernProtocolPackets.CurrentProtocolVersion);
        var enabledCapFlags = requestedCapFlags & ServerEnabledCapFlags & ModernClientCaps.AllKnownCapMask;

        byte maxViewRange;
        if ((enabledCapFlags & ModernClientCaps.Cap_DynamicViewRange) != 0)
        {
            var minDynamic = (byte)Math.Clamp(Core.GlobalUpdateRange, ModernProtocolPackets.MinViewRange, byte.MaxValue);
            var serverCeiling = (byte)Math.Clamp(Core.GlobalMaxViewRange, minDynamic, byte.MaxValue);
            maxViewRange = Math.Clamp(requestedViewRange, minDynamic, serverCeiling);
        }
        else
        {
            maxViewRange = (byte)Math.Clamp(
                Core.GlobalUpdateRange,
                ModernProtocolPackets.MinViewRange,
                ModernProtocolPackets.DefaultMaxViewRange
            );
        }

        state.MaxViewRange = maxViewRange;

        entry.ProtocolVersion = negotiatedProtoVer;
        entry.RequestedCaps = requestedCapFlags;
        entry.EnabledCaps = enabledCapFlags;
        entry.MaxViewRange = maxViewRange;
        entry.Negotiated = true;

        ModernProtocolPackets.SendWelcome(state, negotiatedProtoVer, enabledCapFlags, maxViewRange);

        for (var i = 0; i < _negotiatedHandlers.Count; i++)
        {
            if (!state.Running
                || state.CannotSendPackets()
                || !entry.Negotiated
                || !_sessions.TryGetValue(state, out var active)
                || !ReferenceEquals(active, entry))
            {
                break;
            }

            var registered = _negotiatedHandlers[i];
            if (entry.HasCap(registered.CapBit))
            {
                registered.Callback(state, entry);
            }
        }
    }

    private static bool TryConsumeOpcodeRateLimit(byte op, ModernClientCaps entry, long nowTick) =>
        op switch
        {
            ModernProtocolPackets.OpStructuredItemTooltip => entry.TooltipBucket.TryConsume(
                nowTick,
                TooltipRatePerSecond,
                TooltipBurst
            ),
            ModernProtocolPackets.OpStashTabSync => entry.StashBucket.TryConsume(
                nowTick,
                StashRatePerSecond,
                StashBurst
            ),
            ModernProtocolPackets.OpPetDirective => entry.PetDirectiveBucket.TryConsume(
                nowTick,
                PetDirectiveRatePerSecond,
                PetDirectiveBurst
            ),
            ModernProtocolPackets.OpAtlasParty => entry.AtlasPartyBucket.TryConsume(nowTick, 3, 5),
            ModernProtocolPackets.OpCompanionOrders => entry.CompanionOrdersBucket.TryConsume(nowTick, 4, 4),
            ModernProtocolPackets.OpInventorySync => entry.InventorySyncBucket.TryConsume(
                nowTick,
                InventorySyncRatePerSecond,
                InventorySyncBurst
            ),
            _ => true
        };

    private static void RecordMalformedViolation(
        NetState state,
        ModernClientCaps entry,
        long nowTick,
        string reason,
        byte op = 0,
        int payloadBytes = 0
    )
    {
        entry.MalformedViolationCount++;

        if (!entry.HasLoggedViolation || nowTick - entry.LastViolationLogTick >= LogThrottleIntervalMs)
        {
            entry.HasLoggedViolation = true;
            entry.LastViolationLogTick = nowTick;
            _logger.Warning(
                "ModernProtocol dropped malformed frame from {NetState}: {Reason} (op=0x{Op:X2}, bytes={PayloadBytes}, violations={Count})",
                state,
                reason,
                op,
                payloadBytes,
                entry.MalformedViolationCount
            );
        }

        if (entry.MalformedViolationCount >= MaxMalformedViolationsBeforeDisconnect && state.Running)
        {
            state.Disconnect($"Excessive malformed 0xF0 0xB0 frames ({entry.MalformedViolationCount}).");
        }
    }

    private static void LogThrottled(
        NetState state,
        ModernClientCaps entry,
        long nowTick,
        string reason,
        byte op = 0
    )
    {
        if (!entry.HasLoggedThrottle || nowTick - entry.LastThrottleLogTick >= LogThrottleIntervalMs)
        {
            entry.HasLoggedThrottle = true;
            entry.LastThrottleLogTick = nowTick;
            _logger.Warning(
                "ModernProtocol throttled {NetState}: {Reason} (op=0x{Op:X2})",
                state,
                reason,
                op
            );
        }
    }

    private readonly record struct RegisteredHandler(ModernProtocolHandler Handler, ulong RequiredCapBit);

    private readonly record struct NegotiatedCallback(ulong CapBit, Action<NetState, ModernClientCaps> Callback);

    private sealed class TestIsolationScope : IDisposable
    {
        private readonly bool _prevEnabled;
        private readonly ulong _prevServerCapFlags;
        private readonly Func<long> _prevTickProvider;
        private readonly RegisteredHandler[] _prevHandlers;
        private readonly NegotiatedCallback[] _prevNegotiatedHandlers;
        private bool _disposed;

        public TestIsolationScope()
        {
            _prevEnabled = Enabled;
            _prevServerCapFlags = ServerEnabledCapFlags;
            _prevTickProvider = TickProvider;
            _prevHandlers = (RegisteredHandler[])_handlers.Clone();
            _prevNegotiatedHandlers = _negotiatedHandlers.ToArray();

            Enabled = true;
            ServerEnabledCapFlags = ModernClientCaps.DefaultServerCapMask;
            TickProvider = static () => Core.TickCount;
            Array.Clear(_handlers);
            _negotiatedHandlers.Clear();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Enabled = _prevEnabled;
            ServerEnabledCapFlags = _prevServerCapFlags;
            TickProvider = _prevTickProvider;
            Array.Copy(_prevHandlers, _handlers, _handlers.Length);
            _negotiatedHandlers.Clear();
            _negotiatedHandlers.AddRange(_prevNegotiatedHandlers);
        }
    }
}
