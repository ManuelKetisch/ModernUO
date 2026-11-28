using System;
using System.Buffers;
using Server.Engines.ModernProtocol;
using Server.Network;
using Xunit;

namespace Server.Tests.ModernProtocol;

[Collection("Sequential UOContent Tests")]
public sealed class ModernProtocolRouterTests : IDisposable
{
    private static readonly byte[] GoldenHelloBytes =
    [
        0xF0, 0x00, 0x10, 0xB0, 0x01, 0x00, 0x01,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x12
    ];

    private static readonly byte[] GoldenWelcomeBytes =
    [
        0xF0, 0x00, 0x10, 0xB0, 0x02, 0x00, 0x01,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x12
    ];

    private static readonly byte[] GoldenRevokeWelcomeBytes =
    [
        0xF0, 0x00, 0x10, 0xB0, 0x02, 0x00, 0x01,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x12
    ];

    private readonly IDisposable _isolationScope;
    private readonly ModernProtocolTestSession _session;

    public ModernProtocolRouterTests()
    {
        _isolationScope = ModernProtocolRouter.PushTestIsolationScope();
        _session = new ModernProtocolTestSession();
    }

    public void Dispose()
    {
        _session.Dispose();
        _isolationScope.Dispose();
    }

    [Fact]
    public void HelloAndWelcome_MatchSharedGoldenByteVectors()
    {
        var hello = ModernProtocolTestHelpers.BuildHelloFrame(1, 0xFFUL, 18);
        Assert.Equal(GoldenHelloBytes, hello);

        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, hello);

        var welcome = _session.DrainSentBytes();
        Assert.Equal(GoldenWelcomeBytes, welcome);

        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out var caps));
        Assert.Equal((ushort)1, caps.ProtocolVersion);
        Assert.Equal(0xFFUL, caps.EnabledCaps);
        Assert.Equal((byte)18, caps.MaxViewRange);

        Assert.True(ModernProtocolRouter.RevokeCapabilities(_session.NetState, 0UL));
        var revokeWelcome = _session.DrainSentBytes();
        Assert.Equal(GoldenRevokeWelcomeBytes, revokeWelcome);
        Assert.Equal(0UL, caps.EnabledCaps);
    }

    [Fact]
    public void Hello_MasksReservedAndDisabledCaps_AndClampsViewRangeTo18()
    {
        var hello = ModernProtocolTestHelpers.BuildHelloFrame(
            clientProtoVer: 1,
            requestedCapFlags: ulong.MaxValue,
            requestedViewRange: 28
        );

        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, hello);

        var sent = _session.DrainSentBytes();
        var expectedWelcome = ModernProtocolTestHelpers.BuildWelcomeFrame(
            negotiatedProtoVer: 1,
            enabledCapFlags: ModernClientCaps.DefaultServerCapMask,
            maxViewRange: 18
        );
        Assert.Equal(expectedWelcome, sent);
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out var caps));
        Assert.Equal(ModernClientCaps.DefaultServerCapMask, caps.EnabledCaps);
        Assert.True(caps.HasCap(ModernClientCaps.Cap_SilentInventorySync));
        Assert.False(caps.HasCap(ModernClientCaps.Cap_DynamicViewRange));
        Assert.Equal((byte)18, caps.MaxViewRange);
    }

    [Fact]
    public void Hello_DowngradesHigherVersion_AndRejectsZeroVersion()
    {
        var zeroHello = ModernProtocolTestHelpers.BuildHelloFrame(clientProtoVer: 0, requestedCapFlags: 0xFFUL);
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, zeroHello);

        Assert.Empty(_session.DrainSentBytes());
        Assert.False(ModernProtocolRouter.TryGetCaps(_session.NetState, out _));

        var v2Hello = ModernProtocolTestHelpers.BuildHelloFrame(clientProtoVer: 2, requestedCapFlags: 0xFFUL);
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, v2Hello);

        var welcome = _session.DrainSentBytes();
        Assert.Equal(GoldenWelcomeBytes, welcome);
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out var caps));
        Assert.Equal((ushort)1, caps.ProtocolVersion);
    }

    [Fact]
    public void RegisterNegotiatedHandler_FiresStrictlyPostWelcome_OnlyOnMatchingCap_AndNotOnRevoke()
    {
        var petCallbackCount = 0;
        var welcomeAlreadyBuffered = false;
        var instanceCallbackCount = 0;

        ModernProtocolRouter.RegisterNegotiatedHandler(
            ModernClientCaps.Cap_PetDirective,
            (ns, _) =>
            {
                petCallbackCount++;
                welcomeAlreadyBuffered = ns.SendBuffer.GetReadSpan().Length == ModernProtocolPackets.WelcomePacketLength;
            }
        );

        ModernProtocolRouter.RegisterNegotiatedHandler(
            ModernClientCaps.Cap_InstanceStatus,
            (_, _) => instanceCallbackCount++
        );

        var hello = ModernProtocolTestHelpers.BuildHelloFrame(
            clientProtoVer: 1,
            requestedCapFlags: ModernClientCaps.Cap_PetDirective
        );
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, hello);

        Assert.Equal(1, petCallbackCount);
        Assert.True(welcomeAlreadyBuffered);
        Assert.Equal(0, instanceCallbackCount);

        _session.ClearSendBuffer();

        // Revoke-only 0x02 Welcome must not re-fire negotiated handlers and must never expand capabilities.
        Assert.True(ModernProtocolRouter.RevokeCapabilities(_session.NetState, ModernClientCaps.DefaultServerCapMask));
        Assert.Equal(1, petCallbackCount);
        Assert.Equal(0, instanceCallbackCount);
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out var caps));
        Assert.Equal(ModernClientCaps.Cap_PetDirective, caps.EnabledCaps);

        _session.ClearSendBuffer();

        Assert.True(ModernProtocolRouter.RevokeCapabilities(_session.NetState, 0UL));
        Assert.Equal(1, petCallbackCount);
        Assert.Equal(0UL, caps.EnabledCaps);
        Assert.Equal(GoldenRevokeWelcomeBytes, _session.DrainSentBytes());
    }

    [Fact]
    public void RegisterNegotiatedHandler_StopsRemainingCallbacks_WhenEarlierCallbackDisconnects()
    {
        var firstCalls = 0;
        var secondCalls = 0;

        ModernProtocolRouter.RegisterNegotiatedHandler(
            ModernClientCaps.Cap_CastBar,
            (ns, _) =>
            {
                firstCalls++;
                ns.Disconnect("test disconnect inside negotiated callback");
                NetState.Slice();
            }
        );

        ModernProtocolRouter.RegisterNegotiatedHandler(
            ModernClientCaps.Cap_Cooldown,
            (_, _) => secondCalls++
        );

        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, GoldenHelloBytes);

        Assert.Equal(1, firstCalls);
        Assert.Equal(0, secondCalls);
    }

    [Fact]
    public void DuplicateHello_IsIdempotent_DoesNotResendWelcomeOrRefireCallbacks()
    {
        var callbackCount = 0;
        ModernProtocolRouter.RegisterNegotiatedHandler(
            ModernClientCaps.Cap_CastBar,
            (_, _) => callbackCount++
        );

        var firstHello = ModernProtocolTestHelpers.BuildHelloFrame(1, ModernClientCaps.Cap_CastBar, 18);
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, firstHello);
        Assert.Equal(ModernProtocolPackets.WelcomePacketLength, _session.DrainSentBytes().Length);
        Assert.Equal(1, callbackCount);

        var secondHello = ModernProtocolTestHelpers.BuildHelloFrame(1, 0xFFUL, 18);
        ModernProtocolTestHelpers.DispatchWireFrame(_session.NetState, secondHello);

        Assert.Empty(_session.DrainSentBytes());
        Assert.Equal(1, callbackCount);
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out var caps));
        Assert.Equal(ModernClientCaps.Cap_CastBar, caps.EnabledCaps);
    }

    [Fact]
    public void InboundDispatch_EnforcesCapabilityGate_ForOmittedAndRevokedCapabilities()
    {
        var tooltipCalls = 0;
        var stashCalls = 0;

        ModernProtocolRouter.RegisterHandler(ModernProtocolPackets.OpStructuredItemTooltip, (_, _, _) => tooltipCalls++);
        ModernProtocolRouter.RegisterHandler(ModernProtocolPackets.OpStashTabSync, (_, _, _) => stashCalls++);

        // Client negotiates only Cap_StructuredTooltip (omitting Cap_StashTabs).
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_StructuredTooltip));

        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpStructuredItemTooltip, new byte[4]);
        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpStashTabSync, new byte[1]);

        Assert.Equal(1, tooltipCalls);
        Assert.Equal(0, stashCalls);

        // Mid-session server revocation of Cap_StructuredTooltip blocks subsequent 0x06 inbound frames.
        Assert.True(ModernProtocolRouter.RevokeCapabilityForAll(ModernClientCaps.Cap_StructuredTooltip) >= 1);
        _session.ClearSendBuffer();

        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpStructuredItemTooltip, new byte[4]);
        Assert.Equal(1, tooltipCalls);
    }

    [Fact]
    public void InboundValidation_RejectsEmptyOversizedTruncatedTrailingAndUnnegotiatedFrames()
    {
        var tooltipCalls = 0;
        ModernProtocolRouter.RegisterHandler(
            ModernProtocolPackets.OpStructuredItemTooltip,
            (_, _, _) => tooltipCalls++
        );

        // Non-negotiated client must receive zero outbound bytes and cannot invoke handlers.
        Assert.False(
            ModernProtocolPackets.TrySendFrame(
                _session.NetState,
                ModernClientCaps.Cap_CastBar,
                ModernProtocolPackets.OpCastBar,
                new byte[16]
            )
        );
        Assert.Empty(_session.DrainSentBytes());

        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpStructuredItemTooltip, new byte[4]);
        Assert.Equal(0, tooltipCalls);
        Assert.Empty(_session.DrainSentBytes());

        // Empty body (len < 5)
        ModernProtocolTestHelpers.DispatchRawBody(_session.NetState, ReadOnlySpan<byte>.Empty);
        Assert.False(ModernProtocolRouter.TryGetCaps(_session.NetState, out _));
        Assert.Empty(_session.DrainSentBytes());

        // Truncated Hello (10 B) and trailing Hello (12 B)
        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpHello, new byte[10]);
        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpHello, new byte[12]);
        Assert.False(ModernProtocolRouter.TryGetCaps(_session.NetState, out _));
        Assert.Empty(_session.DrainSentBytes());

        // Negotiate cleanly, then test > 512 B inbound rejection.
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState));
        ModernProtocolTestHelpers.DispatchBody(
            _session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            new byte[ModernProtocolPackets.MaxInboundPayloadBytes + 1]
        );
        Assert.Equal(0, tooltipCalls);

        // Exact 512 B payload is accepted.
        ModernProtocolTestHelpers.DispatchBody(
            _session.NetState,
            ModernProtocolPackets.OpStructuredItemTooltip,
            new byte[ModernProtocolPackets.MaxInboundPayloadBytes]
        );
        Assert.Equal(1, tooltipCalls);
    }

    [Fact]
    public void MalformedViolationGuard_DisconnectsSustainedAbuserAtThreshold()
    {
        var fakeTick = 1_000L;
        ModernProtocolRouter.TickProvider = () => fakeTick;

        Assert.True(_session.NetState.Running);

        for (var i = 0; i < ModernProtocolRouter.MaxMalformedViolationsBeforeDisconnect - 1; i++)
        {
            ModernProtocolTestHelpers.DispatchRawBody(_session.NetState, ReadOnlySpan<byte>.Empty);
        }

        NetState.Slice();
        Assert.True(_session.NetState.Running);
        Assert.False(_session.NetState.CannotSendPackets());

        // 16th malformed frame crosses the threshold and queues disconnect on the abusive NetState.
        ModernProtocolTestHelpers.DispatchRawBody(_session.NetState, ReadOnlySpan<byte>.Empty);
        NetState.Slice();
        Assert.True(!_session.NetState.Running || _session.NetState.CannotSendPackets());
    }

    [Fact]
    public void TrySendFrame_SupportsPooledLargePayloads_AndRejectsOverMaxOutbound()
    {
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState));

        // 1024 B exceeds stackalloc threshold (512 B) and exercises STArrayPool<byte>.Shared path.
        var largePayload = new byte[1024];
        for (var i = 0; i < largePayload.Length; i++)
        {
            largePayload[i] = (byte)(i & 0xFF);
        }

        Assert.True(
            ModernProtocolPackets.TrySendFrame(
                _session.NetState,
                ModernClientCaps.Cap_StructuredTooltip,
                ModernProtocolPackets.OpStructuredItemTooltip,
                largePayload
            )
        );

        var sent = _session.DrainSentBytes();
        var expectedTotalLen = ModernProtocolPackets.EnvelopeHeaderSize + largePayload.Length;
        Assert.Equal(expectedTotalLen, sent.Length);
        Assert.Equal(ModernProtocolPackets.PacketId, sent[0]);
        Assert.Equal((byte)(expectedTotalLen >> 8), sent[1]);
        Assert.Equal((byte)(expectedTotalLen & 0xFF), sent[2]);
        Assert.Equal(ModernProtocolPackets.SubcommandId, sent[3]);
        Assert.Equal(ModernProtocolPackets.OpStructuredItemTooltip, sent[4]);
        Assert.Equal(largePayload, sent.AsSpan(ModernProtocolPackets.EnvelopeHeaderSize).ToArray());

        // > 4096 B outbound payload is rejected with zero bytes written.
        Assert.False(
            ModernProtocolPackets.TrySendFrame(
                _session.NetState,
                ModernClientCaps.Cap_StructuredTooltip,
                ModernProtocolPackets.OpStructuredItemTooltip,
                new byte[ModernProtocolPackets.MaxOutboundPayloadBytes + 1]
            )
        );
        Assert.Empty(_session.DrainSentBytes());
    }

    [Fact]
    public void PerOpcodeRateLimits_EnforceTokenBuckets_AcrossTickWraparound()
    {
        // Start right before long.MaxValue to verify wraparound-safe Core.TickCount subtraction.
        var fakeTick = long.MaxValue - 50;
        ModernProtocolRouter.TickProvider = () => fakeTick;

        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState));

        var tooltipCount = 0;
        var stashCount = 0;
        var petCount = 0;

        ModernProtocolRouter.RegisterHandler(ModernProtocolPackets.OpStructuredItemTooltip, (_, _, _) => tooltipCount++);
        ModernProtocolRouter.RegisterHandler(ModernProtocolPackets.OpStashTabSync, (_, _, _) => stashCount++);
        ModernProtocolRouter.RegisterHandler(ModernProtocolPackets.OpPetDirective, (_, _, _) => petCount++);

        // 0x06 StructuredItemTooltip: burst 10, 10/s
        for (var i = 0; i < 12; i++)
        {
            ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpStructuredItemTooltip, new byte[4]);
        }

        Assert.Equal(10, tooltipCount);

        // 0x07 StashTabSync: burst 4, 4/s
        for (var i = 0; i < 6; i++)
        {
            ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpStashTabSync, new byte[1]);
        }

        Assert.Equal(4, stashCount);

        // 0x09 PetDirective: burst 6, 6/s
        for (var i = 0; i < 8; i++)
        {
            ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpPetDirective, new byte[10]);
        }

        Assert.Equal(6, petCount);

        // Advance across long.MaxValue -> long.MinValue by 250 ms (unchecked wraparound).
        fakeTick = unchecked(fakeTick + 250);

        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpStructuredItemTooltip, new byte[4]);
        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpStashTabSync, new byte[1]);
        ModernProtocolTestHelpers.DispatchBody(_session.NetState, ModernProtocolPackets.OpPetDirective, new byte[10]);

        Assert.Equal(11, tooltipCount);
        Assert.Equal(5, stashCount);
        Assert.Equal(7, petCount);
    }

    [Fact]
    public void GlobalInboundRateLimit_ThrottlesAggregateFlood()
    {
        var fakeTick = 10_000L;
        ModernProtocolRouter.TickProvider = () => fakeTick;

        var customCalls = 0;
        ModernProtocolRouter.RegisterHandler(0x20, (_, _, _) => customCalls++);

        // Hello consumes 1 token from the global 30-burst bucket, leaving 29.
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState));

        for (var i = 0; i < 40; i++)
        {
            ModernProtocolTestHelpers.DispatchBody(_session.NetState, 0x20, ReadOnlySpan<byte>.Empty);
        }

        Assert.Equal(ModernProtocolRouter.GlobalInboundBurst - 1, customCalls);

        // Advance 100 ms -> 3 tokens refilled at 30/s.
        fakeTick += 100;
        for (var i = 0; i < 5; i++)
        {
            ModernProtocolTestHelpers.DispatchBody(_session.NetState, 0x20, ReadOnlySpan<byte>.Empty);
        }

        Assert.Equal(ModernProtocolRouter.GlobalInboundBurst - 1 + 3, customCalls);
    }

    [Fact]
    public void BeforeDisconnected_AndPlayerLogin_CleanUpSession_AndGuardNullNetState()
    {
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState));
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out _));

        // Null mobile and mobile with null NetState must not throw.
        ModernProtocolRouter.OnBeforeDisconnected(null);
        ModernProtocolRouter.OnPlayerLogin(null);
        var offlinePlayer = _session.NewPlayer();
        Assert.Null(offlinePlayer.NetState);
        ModernProtocolRouter.OnBeforeDisconnected(offlinePlayer);
        ModernProtocolRouter.OnPlayerLogin(offlinePlayer);
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out _));

        // Relog / character-select transition clears stale capability state before fresh 0x01 Hello.
        ModernProtocolRouter.OnPlayerLogin(_session.Player);
        Assert.False(ModernProtocolRouter.TryGetCaps(_session.NetState, out _));

        // Fresh handshake succeeds after relog cleanup, then BeforeDisconnected removes it again.
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState));
        Assert.True(ModernProtocolRouter.TryGetCaps(_session.NetState, out _));
        ModernProtocolRouter.OnBeforeDisconnected(_session.Player);
        Assert.False(ModernProtocolRouter.TryGetCaps(_session.NetState, out _));
    }

    [Fact]
    public void PushTestIsolationScope_RestoresPriorHandlersAndConfigOnDispose()
    {
        var outerHandlerCalls = 0;
        var outerNegotiatedCalls = 0;
        ModernProtocolRouter.RegisterHandler(0x21, (_, _, _) => outerHandlerCalls++);
        ModernProtocolRouter.RegisterNegotiatedHandler(ModernClientCaps.Cap_CastBar, (_, _) => outerNegotiatedCalls++);

        using (ModernProtocolRouter.PushTestIsolationScope())
        {
            ModernProtocolRouter.SetEnabledForTesting(false);
            Assert.False(ModernProtocolRouter.Enabled);
        }

        // Prior config, opcode handler, and negotiated callback are all intact after inner scope disposes.
        Assert.True(ModernProtocolRouter.Enabled);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState));
        Assert.Equal(1, outerNegotiatedCalls);

        ModernProtocolTestHelpers.DispatchBody(_session.NetState, 0x21, ReadOnlySpan<byte>.Empty);
        Assert.Equal(1, outerHandlerCalls);
    }

    [Fact]
    public void DisableProtocolForAll_RevokesNegotiatedSessions_AndBlocksFutureHandshakes()
    {
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState));

        var revoked = ModernProtocolRouter.DisableProtocolForAll();
        Assert.True(revoked >= 1);
        Assert.False(ModernProtocolRouter.Enabled);
        Assert.Equal(GoldenRevokeWelcomeBytes, _session.DrainSentBytes());
        Assert.False(ModernProtocolRouter.HasCap(_session.NetState, ModernClientCaps.Cap_CastBar));

        // Outbound frames are now blocked.
        Assert.False(
            ModernProtocolPackets.TrySendFrame(
                _session.NetState,
                ModernClientCaps.Cap_CastBar,
                ModernProtocolPackets.OpCastBar,
                new byte[16]
            )
        );
        Assert.Empty(_session.DrainSentBytes());

        // New client cannot negotiate while disabled.
        var otherNs = _session.CreateAttachedNetState(out _);
        ModernProtocolTestHelpers.DispatchWireFrame(otherNs, GoldenHelloBytes);
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(otherNs));
        Assert.False(ModernProtocolRouter.TryGetCaps(otherNs, out _));
    }
}
