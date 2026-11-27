using System;
using System.Buffers;
using System.Collections.Generic;
using Server.Collections;
using Server.Engines.ModernProtocol;
using Server.Engines.Telegraphs;
using Server.Mobiles;
using Server.Network;
using Xunit;

namespace Server.Tests.Telegraphs;

[Collection("Sequential UOContent Tests")]
public sealed class TelegraphZoneTests : IDisposable
{
    // Shared golden 33-byte wire vector for 0x05 GroundTelegraph (ADR-002 §3.3):
    // Header: [0xF0][0x00 0x21 (len=33)][0xB0][0x05]
    // Payload (28 B, big-endian):
    //   telegraphId       = 0x01020304
    //   action            = 0 (Spawn)
    //   shape             = 1 (Cone)
    //   dangerType        = 1 (Lethal)
    //   worldX            = 1425 (0x0591)
    //   worldY            = 1697 (0x06A1)
    //   worldZ            = -5   (0xFB)
    //   primaryRadiusFx16 = 80   (5.0 tiles, 0x0050)
    //   secondaryParamFx16= 0    (0x0000, forced 0 for Cone)
    //   angleDeg          = 270  (North, 0x010E)
    //   arcDeg            = 90   (0x005A)
    //   remainingMs       = 2500 (0x000009C4)
    //   totalDurationMs   = 3000 (0x00000BB8)
    private static readonly byte[] GoldenConeSpawnFrame =
    [
        0xF0, 0x00, 0x21, 0xB0, 0x05,
        0x01, 0x02, 0x03, 0x04,
        0x00, 0x01, 0x01,
        0x05, 0x91, 0x06, 0xA1, 0xFB,
        0x00, 0x50, 0x00, 0x00,
        0x01, 0x0E, 0x00, 0x5A,
        0x00, 0x00, 0x09, 0xC4,
        0x00, 0x00, 0x0B, 0xB8
    ];

    private readonly IDisposable _protocolScope;
    private readonly IDisposable _telegraphScope;
    private readonly ModernProtocolTestSession _session;

    public TelegraphZoneTests()
    {
        _protocolScope = ModernProtocolRouter.PushTestIsolationScope();
        _telegraphScope = TelegraphZone.PushTestIsolationScope();
        _session = new ModernProtocolTestSession();
    }

    public void Dispose()
    {
        _session.Dispose();
        _telegraphScope.Dispose();
        _protocolScope.Dispose();
    }

    [Fact]
    public void GroundTelegraphWireFrame_MatchesGoldenByteVector_AndNormalizesProtocolInvariants()
    {
        var frame = new byte[TelegraphPackets.GroundTelegraphPacketLength];
        var writer = new SpanWriter(frame);
        TelegraphPackets.WriteGroundTelegraphFrame(
            ref writer,
            telegraphId: 0x01020304u,
            action: TelegraphAction.Spawn,
            shape: TelegraphShape.Cone,
            dangerType: TelegraphDangerType.Lethal,
            worldX: 1425,
            worldY: 1697,
            worldZ: -5,
            primaryRadiusFx16: 80,
            secondaryParamFx16: 999, // Must be normalized to 0 for Cone.
            angleDeg: -90,           // Normalizes to 270 (North).
            arcDeg: 90,
            remainingMs: 2500,
            totalDurationMs: 3000
        );

        Assert.Equal(33, frame.Length);
        Assert.Equal(GoldenConeSpawnFrame, frame);

        // Verify Ring preserves secondaryParamFx16, zeroes arcDeg, clamps Z, and Cancel zeroes remainingMs.
        var ringCancel = new byte[TelegraphPackets.GroundTelegraphPacketLength];
        var ringWriter = new SpanWriter(ringCancel);
        TelegraphPackets.WriteGroundTelegraphFrame(
            ref ringWriter,
            telegraphId: 0x0000002Au,
            action: TelegraphAction.Cancel,
            shape: TelegraphShape.Ring,
            dangerType: TelegraphDangerType.Damage,
            worldX: 1500,
            worldY: 1600,
            worldZ: 200, // Clamped to sbyte.MaxValue (127 = 0x7F).
            primaryRadiusFx16: 96,
            secondaryParamFx16: 32,
            angleDeg: 450, // Normalizes to 90 (0x005A).
            arcDeg: 120,   // Forced 0 for Ring.
            remainingMs: 1234,
            totalDurationMs: 4000
        );

        Assert.Equal((byte)TelegraphAction.Cancel, ringCancel[9]);
        Assert.Equal((byte)TelegraphShape.Ring, ringCancel[10]);
        Assert.Equal((byte)0x7F, ringCancel[16]); // worldZ clamped to 127
        Assert.Equal((byte)0x00, ringCancel[17]); // primaryRadiusFx16 high
        Assert.Equal((byte)0x60, ringCancel[18]); // primaryRadiusFx16 low (96)
        Assert.Equal((byte)0x00, ringCancel[19]); // secondaryParamFx16 high
        Assert.Equal((byte)0x20, ringCancel[20]); // secondaryParamFx16 low (32)
        Assert.Equal((byte)0x00, ringCancel[21]); // angleDeg high
        Assert.Equal((byte)0x5A, ringCancel[22]); // angleDeg low (90)
        Assert.Equal((byte)0x00, ringCancel[23]); // arcDeg forced 0
        Assert.Equal((byte)0x00, ringCancel[24]);
        // remainingMs forced 0 on Cancel (bytes 25..28)
        Assert.Equal((byte)0x00, ringCancel[25]);
        Assert.Equal((byte)0x00, ringCancel[26]);
        Assert.Equal((byte)0x00, ringCancel[27]);
        Assert.Equal((byte)0x00, ringCancel[28]);
    }

    [Fact]
    public void CircleAndRingGeometry_HonorsFx16RadiiAndVerticalZBand()
    {
        var center = new Point3D(1400, 1400, 10);

        // Circle: radius = 4.0 tiles (64 fx16)
        var circle = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Circle,
            TelegraphDangerType.Damage,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(4.0),
            secondaryParamFx16: 0,
            angleDeg: 0,
            arcDeg: 0,
            totalDurationMs: 3000
        );

        Assert.NotNull(circle);
        Assert.True(circle.ContainsPoint(1400, 1400, 10));
        Assert.True(circle.ContainsPoint(1404, 1400, 10));  // Exact boundary East
        Assert.True(circle.ContainsPoint(1400, 1396, 22));  // Exact Z tolerance (+12)
        Assert.True(circle.ContainsPoint(1400, 1404, -2));  // Exact Z tolerance (-12)
        Assert.False(circle.ContainsPoint(1400, 1400, 23)); // Z tolerance exceeded (+13)
        Assert.False(circle.ContainsPoint(1400, 1400, -3)); // Z tolerance exceeded (-13)
        Assert.False(circle.ContainsPoint(1405, 1400, 10)); // Outside radius
        Assert.False(circle.ContainsPoint(1403, 1403, 10)); // sqrt(18) = 4.24 > 4.0

        // Ring: inner = 2.0 tiles (32 fx16), outer = 5.0 tiles (80 fx16)
        var ring = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Ring,
            TelegraphDangerType.Lethal,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(5.0),
            secondaryParamFx16: TelegraphPackets.TilesToFx16(2.0),
            angleDeg: 0,
            arcDeg: 0,
            totalDurationMs: 3000
        );

        Assert.NotNull(ring);
        Assert.False(ring.ContainsPoint(1400, 1400, 10)); // Safe center hole
        Assert.False(ring.ContainsPoint(1401, 1400, 10)); // Inside inner radius (1 < 2)
        Assert.True(ring.ContainsPoint(1402, 1400, 10));  // On inner edge
        Assert.True(ring.ContainsPoint(1403, 1402, 10));  // sqrt(13) = 3.60 in [2, 5]
        Assert.True(ring.ContainsPoint(1400, 1405, 10));  // On outer edge
        Assert.False(ring.ContainsPoint(1406, 1400, 10)); // Beyond outer radius
        Assert.False(ring.ContainsPoint(1403, 1400, 25)); // Outside Z band
    }

    [Fact]
    public void ConeGeometry_HonorsClockwiseYDownCardinalsAndWraparoundAcrossZero()
    {
        var center = new Point3D(1400, 1400, 0);
        var radius = TelegraphPackets.TilesToFx16(6.0);

        // Verify ComputeAngleDeg matches ADR-002 convention (0°=+X East, 90°=+Y South, 180°=-X West, 270°=-Y North).
        Assert.Equal((ushort)0, TelegraphZone.ComputeAngleDeg(center, new Point3D(1405, 1400, 0)));
        Assert.Equal((ushort)90, TelegraphZone.ComputeAngleDeg(center, new Point3D(1400, 1405, 0)));
        Assert.Equal((ushort)180, TelegraphZone.ComputeAngleDeg(center, new Point3D(1395, 1400, 0)));
        Assert.Equal((ushort)270, TelegraphZone.ComputeAngleDeg(center, new Point3D(1400, 1395, 0)));

        // South cone (90° = +Y, arc 90° => covers 45°..135°)
        var southCone = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Cone,
            TelegraphDangerType.Damage,
            radius,
            0,
            angleDeg: 90,
            arcDeg: 90,
            totalDurationMs: 3000
        );

        Assert.NotNull(southCone);
        Assert.True(southCone.ContainsPoint2D(1400, 1400));  // Apex
        Assert.True(southCone.ContainsPoint2D(1400, 1405));  // Due South (+Y)
        Assert.True(southCone.ContainsPoint2D(1403, 1403));  // 45° boundary (SE)
        Assert.True(southCone.ContainsPoint2D(1397, 1403));  // 135° boundary (SW)
        Assert.False(southCone.ContainsPoint2D(1400, 1395)); // Due North (-Y)
        Assert.False(southCone.ContainsPoint2D(1405, 1400)); // Due East (+X)
        Assert.False(southCone.ContainsPoint2D(1400, 1407)); // Beyond radius

        // North cone (270° = -Y, arc 60° => covers 240°..300°)
        var northCone = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Cone,
            TelegraphDangerType.Damage,
            radius,
            0,
            angleDeg: 270,
            arcDeg: 60,
            totalDurationMs: 3000
        );

        Assert.NotNull(northCone);
        Assert.True(northCone.ContainsPoint2D(1400, 1396));  // Due North (-Y)
        Assert.False(northCone.ContainsPoint2D(1400, 1404)); // Due South (+Y)

        // Wraparound cone centered at 355° with 30° arc => covers 340°..10° across 0° (+X East)
        var wrapCone = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Cone,
            TelegraphDangerType.Lethal,
            TelegraphPackets.TilesToFx16(10.0),
            0,
            angleDeg: 355,
            arcDeg: 30,
            totalDurationMs: 3000
        );

        Assert.NotNull(wrapCone);
        Assert.True(wrapCone.ContainsPoint2D(1408, 1400));  // 0° (diff 5° <= 15°)
        Assert.True(wrapCone.ContainsPoint2D(1408, 1401));  // ~7.1° (diff 12.1° <= 15°)
        Assert.True(wrapCone.ContainsPoint2D(1408, 1398));  // ~346° (diff 9° <= 15°)
        Assert.False(wrapCone.ContainsPoint2D(1405, 1403)); // ~31° (diff 36° > 15°)
        Assert.False(wrapCone.ContainsPoint2D(1392, 1400)); // 180° West
    }

    [Fact]
    public void LineGeometry_HonorsLengthHalfWidthAndRotatedAngles()
    {
        var center = new Point3D(1400, 1400, 0);

        // East line (0° = +X): length 8 tiles, half-width 1.5 tiles
        var eastLine = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Line,
            TelegraphDangerType.Interrupt,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(8.0),
            secondaryParamFx16: TelegraphPackets.TilesToFx16(1.5),
            angleDeg: 0,
            arcDeg: 0,
            totalDurationMs: 2000
        );

        Assert.NotNull(eastLine);
        Assert.True(eastLine.ContainsPoint2D(1400, 1400));
        Assert.True(eastLine.ContainsPoint2D(1404, 1401));  // along=4, perp=1 <= 1.5
        Assert.True(eastLine.ContainsPoint2D(1408, 1399));  // along=8, perp=1 <= 1.5
        Assert.False(eastLine.ContainsPoint2D(1404, 1402)); // perp=2 > 1.5
        Assert.False(eastLine.ContainsPoint2D(1399, 1400)); // Behind origin (along=-1)
        Assert.False(eastLine.ContainsPoint2D(1409, 1400)); // Beyond length (along=9)

        // Rotated 45° SE (+X, +Y): length 6 tiles, half-width 1.0 tile
        var seLine = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Line,
            TelegraphDangerType.Damage,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(6.0),
            secondaryParamFx16: TelegraphPackets.TilesToFx16(1.0),
            angleDeg: 45,
            arcDeg: 0,
            totalDurationMs: 2000
        );

        Assert.NotNull(seLine);
        Assert.True(seLine.ContainsPoint2D(1403, 1403));  // along = 3*sqrt(2) = 4.24, perp = 0
        Assert.True(seLine.ContainsPoint2D(1403, 1402));  // along = 3.53, perp = 0.707 <= 1.0
        Assert.False(seLine.ContainsPoint2D(1403, 1400)); // perp = 2.12 > 1.0
        Assert.False(seLine.ContainsPoint2D(1398, 1398)); // Behind origin (NW)
    }

    [Fact]
    public void LifecycleBroadcasts_Deliver0x05ToModernClient_AndCappedFallbackOnlyToStockClient()
    {
        var fakeTick = long.MaxValue - 200;
        TelegraphZone.TickProvider = () => fakeTick;

        var center = new Point3D(1450, 1450, 0);

        // Modern negotiated client with Cap_GroundTelegraph in range
        MovePlayerToWorld(_session.Player, new Point3D(1452, 1450, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_GroundTelegraph));
        _session.ClearSendBuffer();

        // Stock un-negotiated client in range
        var stockNs = _session.CreateAttachedNetState(out var stockPlayer);
        MovePlayerToWorld(stockPlayer, new Point3D(1448, 1450, 0), Map.Felucca);
        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);

        // Negotiated client WITHOUT Cap_GroundTelegraph (only Cap_CastBar) in range
        var castOnlyNs = _session.CreateAttachedNetState(out var castOnlyPlayer);
        MovePlayerToWorld(castOnlyPlayer, new Point3D(1450, 1452, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(castOnlyNs, ModernClientCaps.Cap_CastBar));
        ModernProtocolTestHelpers.ClearSendBuffer(castOnlyNs);

        // Out-of-range modern client (must receive nothing — proves spatial GetClientsInRange)
        var farNs = _session.CreateAttachedNetState(out var farPlayer);
        MovePlayerToWorld(farPlayer, new Point3D(1700, 1700, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(farNs, ModernClientCaps.Cap_GroundTelegraph));
        ModernProtocolTestHelpers.ClearSendBuffer(farNs);

        // 1. Spawn
        var zone = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Circle,
            TelegraphDangerType.Lethal,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(4.0),
            secondaryParamFx16: 0,
            angleDeg: 0,
            arcDeg: 0,
            totalDurationMs: 2000
        );

        Assert.NotNull(zone);
        Assert.True(zone.IsActive);
        Assert.True(zone.HasPendingTimer);

        var modernSpawn = _session.DrainSentBytes();
        Assert.Equal(TelegraphPackets.GroundTelegraphPacketLength, modernSpawn.Length);
        Assert.Equal(ModernProtocolPackets.PacketId, modernSpawn[0]);
        Assert.Equal((byte)0x21, modernSpawn[2]);
        Assert.Equal(ModernProtocolPackets.SubcommandId, modernSpawn[3]);
        Assert.Equal(ModernProtocolPackets.OpGroundTelegraph, modernSpawn[4]);
        Assert.Equal((byte)TelegraphAction.Spawn, modernSpawn[9]);
        Assert.Equal(2000u, ReadUInt32BigEndian(modernSpawn, 25));
        Assert.Equal(2000u, ReadUInt32BigEndian(modernSpawn, 29));

        // Stock client and Cap_CastBar-only client must receive ZERO 0xF0 0xB0 frames, only capped 0xC0/0xC7 effects.
        var stockSpawn = ModernProtocolTestHelpers.DrainSentBytes(stockNs);
        Assert.NotEmpty(stockSpawn);
        AssertNoModernProtocolFrame(stockSpawn);
        Assert.True(stockSpawn.Length <= TelegraphPackets.MaxStockFallbackPoints * OutgoingEffectPackets.ParticleEffectLength);

        var castOnlySpawn = ModernProtocolTestHelpers.DrainSentBytes(castOnlyNs);
        Assert.NotEmpty(castOnlySpawn);
        AssertNoModernProtocolFrame(castOnlySpawn);

        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(farNs));

        // 2. Update across long.MaxValue tick wraparound (+500 ms -> 1500 ms remaining)
        fakeTick = unchecked(fakeTick + 500);
        Assert.True(zone.Update(newCenter: new Point3D(1451, 1450, 0), newAngleDeg: 90));

        var modernUpdate = _session.DrainSentBytes();
        Assert.Equal(TelegraphPackets.GroundTelegraphPacketLength, modernUpdate.Length);
        Assert.Equal((byte)TelegraphAction.Update, modernUpdate[9]);
        Assert.Equal(1500u, ReadUInt32BigEndian(modernUpdate, 25));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(stockNs));

        // 3. Cancel
        Assert.True(zone.Cancel());
        Assert.False(zone.IsActive);
        Assert.False(zone.HasPendingTimer);
        Assert.Equal(TelegraphState.Cancelled, zone.State);
        Assert.Equal(0, TelegraphZone.ActiveZoneCount);

        var modernCancel = _session.DrainSentBytes();
        Assert.Equal(TelegraphPackets.GroundTelegraphPacketLength, modernCancel.Length);
        Assert.Equal((byte)TelegraphAction.Cancel, modernCancel[9]);
        Assert.Equal(0u, ReadUInt32BigEndian(modernCancel, 25));
        Assert.Empty(ModernProtocolTestHelpers.DrainSentBytes(stockNs));

        // 4. Detonate collects exact victims and broadcasts action=3 Detonate
        var victimInside = _session.NewCreature();
        victimInside.MoveToWorld(new Point3D(1452, 1450, 0), Map.Felucca);

        var victimOutside = _session.NewCreature();
        victimOutside.MoveToWorld(new Point3D(1460, 1450, 0), Map.Felucca);

        var victimHighZ = _session.NewCreature();
        victimHighZ.MoveToWorld(new Point3D(1450, 1450, 20), Map.Felucca);

        var caster = _session.NewCreature();
        caster.MoveToWorld(center, Map.Felucca);

        var hitSerials = new List<Serial>();
        var detonateZone = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Circle,
            TelegraphDangerType.Damage,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(3.0),
            secondaryParamFx16: 0,
            angleDeg: 0,
            arcDeg: 0,
            totalDurationMs: 1000,
            owner: caster,
            onDetonate: (_, targets) =>
            {
                for (var i = 0; i < targets.Length; i++)
                {
                    hitSerials.Add(targets[i].Serial);
                }
            }
        );

        Assert.NotNull(detonateZone);
        _session.ClearSendBuffer();
        ModernProtocolTestHelpers.ClearSendBuffer(stockNs);

        Assert.True(detonateZone.Detonate());
        Assert.False(detonateZone.IsActive);
        Assert.False(detonateZone.HasPendingTimer);
        Assert.Null(detonateZone.Owner);

        // Victim inside + players inside hit; caster excluded; out-of-range and high-Z excluded.
        Assert.Contains(victimInside.Serial, hitSerials);
        Assert.Contains(_session.Player.Serial, hitSerials);
        Assert.DoesNotContain(caster.Serial, hitSerials);
        Assert.DoesNotContain(victimOutside.Serial, hitSerials);
        Assert.DoesNotContain(victimHighZ.Serial, hitSerials);

        var modernDetonate = _session.DrainSentBytes();
        Assert.Equal(TelegraphPackets.GroundTelegraphPacketLength, modernDetonate.Length);
        Assert.Equal((byte)TelegraphAction.Detonate, modernDetonate[9]);
        Assert.Equal(0u, ReadUInt32BigEndian(modernDetonate, 25));

        var stockDetonate = ModernProtocolTestHelpers.DrainSentBytes(stockNs);
        Assert.NotEmpty(stockDetonate);
        AssertNoModernProtocolFrame(stockDetonate);
    }

    [Fact]
    public void CasterDelete_AutomaticallyCancelsZone_StopsTimers_AndSkipsDetonationCallback()
    {
        var caster = _session.NewCreature();
        caster.MoveToWorld(new Point3D(1500, 1500, 0), Map.Felucca);

        MovePlayerToWorld(_session.Player, new Point3D(1501, 1500, 0), Map.Felucca);
        Assert.NotNull(ModernProtocolTestHelpers.Negotiate(_session.NetState, ModernClientCaps.Cap_GroundTelegraph));
        _session.ClearSendBuffer();

        var detonated = false;
        var zone = TelegraphZone.Spawn(
            Map.Felucca,
            caster.Location,
            TelegraphShape.Circle,
            TelegraphDangerType.Lethal,
            TelegraphPackets.TilesToFx16(3.0),
            0,
            0,
            0,
            5000,
            owner: caster,
            onDetonate: (_, _) => detonated = true
        );

        Assert.NotNull(zone);
        Assert.True(zone.HasPendingTimer);
        Assert.True(TelegraphZone.HasActiveOwnerSweepTimer);
        _session.ClearSendBuffer();

        // Deleting caster sends 0x1D RemoveEntity; clear that so we assert strictly on the 0x05 Cancel frame.
        caster.Delete();
        _session.ClearSendBuffer();

        var swept = TelegraphZone.SweepOwnerLiveness();
        Assert.Equal(1, swept);
        Assert.False(zone.IsActive);
        Assert.Equal(TelegraphState.Cancelled, zone.State);
        Assert.False(zone.HasPendingTimer);
        Assert.False(TelegraphZone.HasActiveOwnerSweepTimer);
        Assert.Null(zone.Owner);
        Assert.False(detonated);
        Assert.Equal(0, TelegraphZone.ActiveZoneCount);

        var cancelPacket = _session.DrainSentBytes();
        Assert.Equal(TelegraphPackets.GroundTelegraphPacketLength, cancelPacket.Length);
        Assert.Equal((byte)TelegraphAction.Cancel, cancelPacket[9]);
    }

    [Fact]
    public void RegionalCap_EvictsOldestNonLethalFirst_AndRejectsWhenSaturatedWithLethal()
    {
        var fakeTick = 50_000L;
        TelegraphZone.TickProvider = () => fakeTick;

        var center = new Point3D(1600, 1600, 0);
        var zones = new List<TelegraphZone>();

        for (var i = 0; i < TelegraphZone.MaxActiveZonesPerRegion; i++)
        {
            fakeTick += 10;
            var z = TelegraphZone.Spawn(
                Map.Felucca,
                center,
                TelegraphShape.Circle,
                TelegraphDangerType.Damage,
                TelegraphPackets.TilesToFx16(2.0),
                0,
                0,
                0,
                10_000
            );
            Assert.NotNull(z);
            zones.Add(z);
        }

        Assert.Equal(TelegraphZone.MaxActiveZonesPerRegion, TelegraphZone.ActiveZoneCount);

        // 33rd zone evicts the oldest non-lethal zone (zones[0]).
        fakeTick += 10;
        var extra = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Circle,
            TelegraphDangerType.Damage,
            TelegraphPackets.TilesToFx16(2.0),
            0,
            0,
            0,
            10_000
        );

        Assert.NotNull(extra);
        Assert.Equal(TelegraphZone.MaxActiveZonesPerRegion, TelegraphZone.ActiveZoneCount);
        Assert.Equal(TelegraphState.Cancelled, zones[0].State);
        Assert.True(zones[1].IsActive);

        // Clear and saturate with 32 Lethal zones: 33rd spawn must be cleanly rejected.
        TelegraphZone.CancelAllZones();
        for (var i = 0; i < TelegraphZone.MaxActiveZonesPerRegion; i++)
        {
            fakeTick += 10;
            Assert.NotNull(
                TelegraphZone.Spawn(
                    Map.Felucca,
                    center,
                    TelegraphShape.Circle,
                    TelegraphDangerType.Lethal,
                    TelegraphPackets.TilesToFx16(2.0),
                    0,
                    0,
                    0,
                    10_000
                )
            );
        }

        var rejected = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Circle,
            TelegraphDangerType.Damage,
            TelegraphPackets.TilesToFx16(2.0),
            0,
            0,
            0,
            10_000
        );

        Assert.Null(rejected);
        Assert.Equal(TelegraphZone.MaxActiveZonesPerRegion, TelegraphZone.ActiveZoneCount);
    }

    [Fact]
    public void SpatialQueries_AndNearestSafeTile_SupportCompanionPetDodge()
    {
        var center = new Point3D(1420, 1420, 0);

        // Heal zone must NOT register as danger by default.
        var healZone = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Circle,
            TelegraphDangerType.Heal,
            TelegraphPackets.TilesToFx16(3.0),
            0,
            0,
            0,
            5000
        );
        Assert.NotNull(healZone);
        Assert.False(TelegraphZone.IsPointInDanger(Map.Felucca, center, out _));
        Assert.True(TelegraphZone.IsPointInDanger(Map.Felucca, center, out var foundHeal, includeHealZones: true));
        Assert.Same(healZone, foundHeal);

        // Overlapping Damage and Lethal zones: Lethal wins priority.
        var damageZone = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Circle,
            TelegraphDangerType.Damage,
            TelegraphPackets.TilesToFx16(2.0),
            0,
            0,
            0,
            1000
        );
        var lethalZone = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Circle,
            TelegraphDangerType.Lethal,
            TelegraphPackets.TilesToFx16(2.0),
            0,
            0,
            0,
            4000
        );

        Assert.NotNull(damageZone);
        Assert.NotNull(lethalZone);
        Assert.True(TelegraphZone.IsPointInDanger(Map.Felucca, center, out var priorityZone));
        Assert.Same(lethalZone, priorityZone);

        // Zero-allocation range queries (both ref-append and pooled-return overloads) return both hostile zones.
        var inRange = PooledRefList<TelegraphZone>.Create();
        try
        {
            TelegraphZone.GetActiveZonesInRange(Map.Felucca, new Point3D(1423, 1420, 0), 2, ref inRange);
            Assert.Equal(2, inRange.Count);
        }
        finally
        {
            inRange.Dispose();
        }

        using (var inRangeOwned = TelegraphZone.GetActiveZonesInRange(Map.Felucca, new Point3D(1423, 1420, 0), 2))
        {
            Assert.Equal(2, inRangeOwned.Count);
        }

        // Pet standing at (1422, 1420, 0) on the East edge of radius-2 circle steps 1 tile East to (1423, 1420, 0).
        Assert.True(
            TelegraphZone.TryFindNearestSafeTile(
                Map.Felucca,
                new Point3D(1422, 1420, 0),
                maxSearchRadius: 5,
                out var safeTile,
                checkMapCanFit: false
            )
        );
        Assert.False(TelegraphZone.IsPointInDanger(Map.Felucca, safeTile, out _));
        Assert.Equal(1, Math.Abs(safeTile.X - 1422) + Math.Abs(safeTile.Y - 1420));

        // Ring telegraph: pet standing on inner ring edge (1422, 1420) can dodge inward into the safe eye!
        TelegraphZone.CancelAllZones();
        var ring = TelegraphZone.Spawn(
            Map.Felucca,
            center,
            TelegraphShape.Ring,
            TelegraphDangerType.Lethal,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(5.0),
            secondaryParamFx16: TelegraphPackets.TilesToFx16(2.0),
            angleDeg: 0,
            arcDeg: 0,
            totalDurationMs: 4000
        );
        Assert.NotNull(ring);
        Assert.True(TelegraphZone.IsPointInDanger(Map.Felucca, new Point3D(1422, 1420, 0), out _));

        Assert.True(
            TelegraphZone.TryFindNearestSafeTile(
                Map.Felucca,
                new Point3D(1422, 1420, 0),
                maxSearchRadius: 4,
                out var ringSafeTile,
                checkMapCanFit: false
            )
        );
        Assert.False(TelegraphZone.IsPointInDanger(Map.Felucca, ringSafeTile, out _));
        Assert.Equal(new Point3D(1421, 1420, 0), ringSafeTile);
    }

    [Fact]
    public void BossEncounterController_DrivesPhaseTransitions_CooldownTelegraphs_AndCleanupOnDeathAndDelete()
    {
        var fakeTick = long.MaxValue - 100;
        TelegraphZone.TickProvider = () => fakeTick;

        var boss = _session.NewCreature();
        boss.SetHits(1000);
        boss.Hits = 1000;
        boss.MoveToWorld(new Point3D(1480, 1480, 0), Map.Felucca);

        var opponent = _session.NewCreature();
        opponent.MoveToWorld(new Point3D(1484, 1480, 0), Map.Felucca);
        boss.Combatant = opponent;

        var phaseTransitions = new List<(int Prev, int Next)>();
        var enteredPhases = new List<int>();

        var phase1Ability = new BossTelegraphAbility(
            id: "cleave_cone",
            shape: TelegraphShape.Cone,
            dangerType: TelegraphDangerType.Damage,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(5.0),
            secondaryParamFx16: 0,
            arcDeg: 90,
            windupMs: 2000,
            cooldownMs: 3000,
            onDetonate: (_, _) => { }
        );

        var phase2Ability = new BossTelegraphAbility(
            id: "inferno_ring",
            shape: TelegraphShape.Ring,
            dangerType: TelegraphDangerType.Lethal,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(6.0),
            secondaryParamFx16: TelegraphPackets.TilesToFx16(2.0),
            arcDeg: 0,
            windupMs: 2500,
            cooldownMs: 4000,
            onDetonate: (_, _) => { }
        );

        // Intentionally supply out of order to verify controller sorts descending by HP ratio.
        var phases = new[]
        {
            new BossPhaseDefinition(
                phaseIndex: 3,
                healthThresholdRatio: 0.30,
                outgoingDamageScalar: 1.5,
                incomingDamageScalar: 0.8,
                onEnterPhase: (_, p) => enteredPhases.Add(p.PhaseIndex)
            ),
            new BossPhaseDefinition(
                phaseIndex: 1,
                healthThresholdRatio: 1.0,
                abilities: [phase1Ability],
                outgoingDamageScalar: 1.0,
                incomingDamageScalar: 1.0,
                onEnterPhase: (_, p) => enteredPhases.Add(p.PhaseIndex)
            ),
            new BossPhaseDefinition(
                phaseIndex: 2,
                healthThresholdRatio: 0.65,
                abilities: [phase2Ability],
                outgoingDamageScalar: 1.25,
                incomingDamageScalar: 0.9,
                onEnterPhase: (_, p) => enteredPhases.Add(p.PhaseIndex)
            )
        };

        var controller = new BossEncounterController(
            boss,
            phases,
            (c, prev, next) =>
            {
                Assert.Same(boss, c.Boss);
                phaseTransitions.Add((prev, next));
            }
        );

        // First OnThink activates Phase 1 (100% HP) and triggers phase1Ability toward combatant (East = 0°).
        controller.OnThink();
        Assert.Equal(1, controller.CurrentPhaseIndex);
        Assert.Equal(1, controller.ActiveTrackedZoneCount);
        Assert.Equal(1, TelegraphZone.ActiveZoneCount);
        Assert.Equal(100, controller.ScaleIncomingDamage(100));
        Assert.Equal(100, controller.ScaleOutgoingDamage(100));

        // Cooldown prevents immediate re-cast on same tick.
        controller.OnThink();
        Assert.Equal(1, controller.ActiveTrackedZoneCount);

        // Advance past wraparound (3000 ms) -> ability fires again.
        fakeTick = unchecked(fakeTick + 3000);
        controller.OnThink();
        Assert.Equal(2, controller.ActiveTrackedZoneCount);

        // Mobile.Damage invokes OnDamage BEFORE subtracting amount from Hits:
        // keep boss.Hits at 1000 and pass amount=750 -> effective 250 HP monotonically transitions 1 -> 2 -> 3.
        controller.OnDamage(750, _session.Player, willKill: false);
        boss.Hits = 250;

        Assert.Equal(3, controller.CurrentPhaseIndex);
        Assert.Equal([1, 2, 3], enteredPhases);
        Assert.Equal([(0, 1), (1, 2), (2, 3)], phaseTransitions);
        Assert.Equal(80, controller.ScaleIncomingDamage(100));
        Assert.Equal(150, controller.ScaleOutgoingDamage(100));

        // OnDeath cancels all active telegraphs, marks encounter ended, and nulls Boss reference.
        controller.OnDeath();
        Assert.True(controller.IsEnded);
        Assert.Null(controller.Boss);
        Assert.Equal(0, controller.ActiveTrackedZoneCount);
        Assert.Equal(0, TelegraphZone.ActiveZoneCount);
        Assert.False(TelegraphZone.HasActiveOwnerSweepTimer);

        // Verify OnDelete path on a fresh boss also cancels all telegraphs and clears refs.
        var boss2 = _session.NewCreature();
        boss2.SetHits(500);
        boss2.Hits = 500;
        boss2.MoveToWorld(new Point3D(1490, 1490, 0), Map.Felucca);
        var controller2 = new BossEncounterController(boss2, [phases[1]]);
        var spawned2 = controller2.SpawnTelegraph(
            boss2.Location,
            TelegraphShape.Circle,
            TelegraphDangerType.Damage,
            TelegraphPackets.TilesToFx16(3.0),
            0,
            0,
            0,
            5000,
            null
        );
        Assert.NotNull(spawned2);
        Assert.True(spawned2.IsActive);

        controller2.OnDelete();
        Assert.True(controller2.IsEnded);
        Assert.Null(controller2.Boss);
        Assert.False(spawned2.IsActive);
        Assert.False(spawned2.HasPendingTimer);
        Assert.Equal(0, TelegraphZone.ActiveZoneCount);
    }

    [Fact]
    public void BossEncounterController_ExitsCleanly_WhenPhaseCallbackEndsEncounter()
    {
        // Case 1: Multi-threshold OnDamage where Phase 2's OnEnterPhase ends the encounter must not throw or enter Phase 3.
        var boss1 = _session.NewCreature();
        boss1.SetHits(1000);
        boss1.Hits = 1000;
        boss1.MoveToWorld(new Point3D(1495, 1495, 0), Map.Felucca);

        var entered1 = new List<int>();
        var phases1 = new[]
        {
            new BossPhaseDefinition(1, 1.0, onEnterPhase: (_, p) => entered1.Add(p.PhaseIndex)),
            new BossPhaseDefinition(
                2,
                0.65,
                onEnterPhase: (c, p) =>
                {
                    entered1.Add(p.PhaseIndex);
                    c.OnDeath();
                }
            ),
            new BossPhaseDefinition(3, 0.30, onEnterPhase: (_, p) => entered1.Add(p.PhaseIndex))
        };

        var controller1 = new BossEncounterController(boss1, phases1);
        controller1.OnDamage(800, null, willKill: false); // Pre-decrement: 1000 - 800 = 200 (20% HP).

        Assert.True(controller1.IsEnded);
        Assert.Null(controller1.Boss);
        Assert.Equal([1, 2], entered1);

        // Case 2: OnThink where Phase 1's OnEnterPhase ends the encounter must exit without dereferencing _boss.
        var boss2 = _session.NewCreature();
        boss2.SetHits(500);
        boss2.Hits = 500;
        boss2.MoveToWorld(new Point3D(1496, 1496, 0), Map.Felucca);

        var phases2 = new[]
        {
            new BossPhaseDefinition(1, 1.0, onEnterPhase: (c, _) => c.OnDeath())
        };

        var controller2 = new BossEncounterController(boss2, phases2);
        controller2.OnThink();

        Assert.True(controller2.IsEnded);
        Assert.Null(controller2.Boss);
    }

    [Fact]
    public void SampleFallbackTiles_HandlesSmallDestinationSpansWithoutThrowing()
    {
        var zone = TelegraphZone.Spawn(
            Map.Felucca,
            new Point3D(1410, 1410, 0),
            TelegraphShape.Circle,
            TelegraphDangerType.Damage,
            primaryRadiusFx16: TelegraphPackets.TilesToFx16(4.0),
            secondaryParamFx16: 0,
            angleDeg: 0,
            arcDeg: 0,
            totalDurationMs: 2000
        );
        Assert.NotNull(zone);

        Assert.Equal(0, TelegraphPackets.SampleFallbackTiles(zone, Span<Point3D>.Empty));

        for (var len = 1; len <= 4; len++)
        {
            var buf = new Point3D[len];
            var written = TelegraphPackets.SampleFallbackTiles(zone, buf);
            Assert.InRange(written, 1, len);
        }
    }

    private static void MovePlayerToWorld(PlayerMobile player, Point3D location, Map map)
    {
        var ns = player.NetState;
        player.NetState = null;
        player.MoveToWorld(location, map);
        player.NetState = ns;
    }

    private static uint ReadUInt32BigEndian(byte[] buffer, int offset) =>
        ((uint)buffer[offset] << 24)
        | ((uint)buffer[offset + 1] << 16)
        | ((uint)buffer[offset + 2] << 8)
        | buffer[offset + 3];

    private static void AssertNoModernProtocolFrame(byte[] sent)
    {
        for (var i = 0; i < sent.Length; i++)
        {
            if (sent[i] == ModernProtocolPackets.PacketId
                && i + 3 < sent.Length
                && sent[i + 3] == ModernProtocolPackets.SubcommandId)
            {
                Assert.Fail($"Unexpected 0xF0 0xB0 frame found at byte offset {i}.");
            }
        }
    }
}
