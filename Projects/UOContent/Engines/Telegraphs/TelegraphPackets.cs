using System;
using System.Buffers;
using Server.Collections;
using Server.Engines.ModernProtocol;
using Server.Network;

namespace Server.Engines.Telegraphs;

/// <summary>
/// Wire action byte for canonical <c>0x05 GroundTelegraph</c> (ADR-002 §3.3).
/// </summary>
public enum TelegraphAction : byte
{
    Spawn = 0,
    Update = 1,
    Cancel = 2,
    Detonate = 3
}

/// <summary>
/// Wire shape byte for canonical <c>0x05 GroundTelegraph</c> (ADR-002 §3.3).
/// </summary>
public enum TelegraphShape : byte
{
    Circle = 0,
    Cone = 1,
    Line = 2,
    Ring = 3
}

/// <summary>
/// Wire danger classification byte for canonical <c>0x05 GroundTelegraph</c> (ADR-002 §3.3).
/// </summary>
public enum TelegraphDangerType : byte
{
    Damage = 0,
    Lethal = 1,
    Interrupt = 2,
    Heal = 3
}

/// <summary>
/// Zero-allocation encoder and spatial broadcaster for canonical <c>0x05 GroundTelegraph</c>
/// (<c>[0xF0][u16 len=33][0xB0][u8 op=0x05][28 B payload]</c>, big-endian) with capped
/// stock-client particle fallback.
/// </summary>
public static class TelegraphPackets
{
    public const int GroundTelegraphPayloadSize = 28;
    public const int GroundTelegraphPacketLength = ModernProtocolPackets.EnvelopeHeaderSize + GroundTelegraphPayloadSize;

    public const int Fx16Scale = 16;
    public const int MaxStockFallbackPoints = 12;
    public const int MaxBroadcastRange = 48;

    private const int SpawnFallbackItemId = 0x376A;
    private const int SpawnFallbackEffect = 9907;
    private const int DetonateFallbackItemId = 0x36BD;
    private const int DetonateFallbackEffect = 5044;

    /// <summary>
    /// Normalizes an angle in degrees into <c>[0..359]</c> using <c>0° = +X</c> East,
    /// clockwise in UO Y-down world space (<c>90° = +Y</c> South, <c>180° = -X</c> West, <c>270° = -Y</c> North).
    /// </summary>
    public static ushort NormalizeAngleDeg(int angleDeg)
    {
        var mod = angleDeg % 360;
        return (ushort)(mod < 0 ? mod + 360 : mod);
    }

    public static ushort ClampArcDeg(int arcDeg) => (ushort)Math.Clamp(arcDeg, 0, 360);

    public static short ClampWorldCoord(int coord) => (short)Math.Clamp(coord, short.MinValue, short.MaxValue);

    public static sbyte ClampWorldZ(int z) => (sbyte)Math.Clamp(z, sbyte.MinValue, sbyte.MaxValue);

    public static ushort TilesToFx16(double tiles) =>
        (ushort)Math.Clamp((int)Math.Round(tiles * Fx16Scale, MidpointRounding.AwayFromZero), 0, ushort.MaxValue);

    public static double Fx16ToTiles(ushort fx16) => fx16 / (double)Fx16Scale;

    /// <summary>
    /// Writes the exact 28-byte big-endian <c>0x05 GroundTelegraph</c> payload into <paramref name="writer"/>.
    /// </summary>
    public static void WriteGroundTelegraphPayload(
        ref SpanWriter writer,
        uint telegraphId,
        TelegraphAction action,
        TelegraphShape shape,
        TelegraphDangerType dangerType,
        int worldX,
        int worldY,
        int worldZ,
        ushort primaryRadiusFx16,
        ushort secondaryParamFx16,
        int angleDeg,
        int arcDeg,
        uint remainingMs,
        uint totalDurationMs
    )
    {
        var wireSecondary = shape is TelegraphShape.Ring or TelegraphShape.Line ? secondaryParamFx16 : (ushort)0;
        var wireAngle = NormalizeAngleDeg(angleDeg);
        var wireArc = shape == TelegraphShape.Cone ? ClampArcDeg(arcDeg) : (ushort)0;
        var wireRemaining = action is TelegraphAction.Cancel or TelegraphAction.Detonate ? 0u : remainingMs;

        writer.Write(telegraphId);
        writer.Write((byte)action);
        writer.Write((byte)shape);
        writer.Write((byte)dangerType);
        writer.Write(ClampWorldCoord(worldX));
        writer.Write(ClampWorldCoord(worldY));
        writer.Write(ClampWorldZ(worldZ));
        writer.Write(primaryRadiusFx16);
        writer.Write(wireSecondary);
        writer.Write(wireAngle);
        writer.Write(wireArc);
        writer.Write(wireRemaining);
        writer.Write(totalDurationMs);
    }

    /// <summary>
    /// Writes a complete 33-byte <c>[0xF0][0x00 0x21][0xB0][0x05][28 B payload]</c> wire frame.
    /// </summary>
    public static void WriteGroundTelegraphFrame(
        ref SpanWriter writer,
        uint telegraphId,
        TelegraphAction action,
        TelegraphShape shape,
        TelegraphDangerType dangerType,
        int worldX,
        int worldY,
        int worldZ,
        ushort primaryRadiusFx16,
        ushort secondaryParamFx16,
        int angleDeg,
        int arcDeg,
        uint remainingMs,
        uint totalDurationMs
    )
    {
        ModernProtocolPackets.WriteEnvelopeHeader(
            ref writer,
            ModernProtocolPackets.OpGroundTelegraph,
            GroundTelegraphPayloadSize
        );
        WriteGroundTelegraphPayload(
            ref writer,
            telegraphId,
            action,
            shape,
            dangerType,
            worldX,
            worldY,
            worldZ,
            primaryRadiusFx16,
            secondaryParamFx16,
            angleDeg,
            arcDeg,
            remainingMs,
            totalDurationMs
        );
    }

    /// <summary>
    /// Broadcasts a <see cref="TelegraphZone"/> event spatially via <see cref="Map.GetClientsInRange(Point3D, int)"/>.
    /// Clients negotiated with <see cref="ModernClientCaps.Cap_GroundTelegraph"/> receive <c>0x05 GroundTelegraph</c>;
    /// stock / un-negotiated clients receive capped location particle fallbacks and zero <c>0xF0 0xB0</c> frames.
    /// </summary>
    public static int Broadcast(TelegraphZone zone, TelegraphAction action, uint remainingMs)
    {
        if (zone == null)
        {
            return 0;
        }

        var map = zone.Map;
        if (map == null || map == Map.Internal)
        {
            return 0;
        }

        Span<byte> payload = stackalloc byte[GroundTelegraphPayloadSize];
        var writer = new SpanWriter(payload);
        WriteGroundTelegraphPayload(
            ref writer,
            zone.TelegraphId,
            action,
            zone.Shape,
            zone.DangerType,
            zone.Center.X,
            zone.Center.Y,
            zone.Center.Z,
            zone.PrimaryRadiusFx16,
            zone.SecondaryParamFx16,
            zone.AngleDeg,
            zone.ArcDeg,
            remainingMs,
            zone.TotalDurationMs
        );

        var range = GetBroadcastRange(zone);
        var modernRecipients = 0;

        using var stockClients = PooledRefList<NetState>.Create();

        foreach (var ns in map.GetClientsInRange(zone.Center, range))
        {
            if (ns == null || ns.CannotSendPackets())
            {
                continue;
            }

            if (ModernProtocolPackets.TrySendFrame(
                    ns,
                    ModernClientCaps.Cap_GroundTelegraph,
                    ModernProtocolPackets.OpGroundTelegraph,
                    payload
                ))
            {
                modernRecipients++;
            }
            else
            {
                stockClients.Add(ns);
            }
        }

        if (stockClients.Count > 0 && action != TelegraphAction.Cancel)
        {
            SendStockFallbackParticles(zone, action, stockClients.AsSpan());
        }

        return modernRecipients;
    }

    /// <summary>
    /// Computes up to <see cref="MaxStockFallbackPoints"/> deduplicated world tiles representing
    /// <paramref name="zone"/> for stock-client particle visualization.
    /// </summary>
    public static int SampleFallbackTiles(TelegraphZone zone, Span<Point3D> destination)
    {
        if (zone == null || destination.IsEmpty)
        {
            return 0;
        }

        var maxPoints = Math.Min(destination.Length, MaxStockFallbackPoints);
        var count = 0;
        var center = zone.Center;
        var primary = Fx16ToTiles(zone.PrimaryRadiusFx16);
        var secondary = Fx16ToTiles(zone.SecondaryParamFx16);

        switch (zone.Shape)
        {
            case TelegraphShape.Circle:
            {
                AddUniquePoint(destination, ref count, maxPoints, center);
                var remaining = maxPoints - count;
                if (primary >= 0.5 && remaining > 0)
                {
                    var perimeterSamples = Math.Clamp((int)Math.Ceiling(primary * 2.0), Math.Min(4, remaining), remaining);
                    for (var i = 0; i < perimeterSamples && count < maxPoints; i++)
                    {
                        var rad = i * (2.0 * Math.PI / perimeterSamples);
                        var x = center.X + (int)Math.Round(Math.Cos(rad) * primary, MidpointRounding.AwayFromZero);
                        var y = center.Y + (int)Math.Round(Math.Sin(rad) * primary, MidpointRounding.AwayFromZero);
                        AddUniquePoint(destination, ref count, maxPoints, new Point3D(x, y, center.Z));
                    }
                }

                break;
            }
            case TelegraphShape.Ring:
            {
                var outerSamples = Math.Min(8, maxPoints);
                for (var i = 0; i < outerSamples && count < maxPoints; i++)
                {
                    var rad = i * (2.0 * Math.PI / outerSamples);
                    var x = center.X + (int)Math.Round(Math.Cos(rad) * primary, MidpointRounding.AwayFromZero);
                    var y = center.Y + (int)Math.Round(Math.Sin(rad) * primary, MidpointRounding.AwayFromZero);
                    AddUniquePoint(destination, ref count, maxPoints, new Point3D(x, y, center.Z));
                }

                if (secondary >= 0.5 && count < maxPoints)
                {
                    var innerSamples = Math.Min(4, maxPoints - count);
                    for (var i = 0; i < innerSamples && count < maxPoints; i++)
                    {
                        var rad = (i + 0.5) * (2.0 * Math.PI / innerSamples);
                        var x = center.X + (int)Math.Round(Math.Cos(rad) * secondary, MidpointRounding.AwayFromZero);
                        var y = center.Y + (int)Math.Round(Math.Sin(rad) * secondary, MidpointRounding.AwayFromZero);
                        AddUniquePoint(destination, ref count, maxPoints, new Point3D(x, y, center.Z));
                    }
                }

                break;
            }
            case TelegraphShape.Cone:
            {
                AddUniquePoint(destination, ref count, maxPoints, center);
                var halfArc = zone.ArcDeg * 0.5;
                var raySamples = Math.Min(5, maxPoints - count);
                for (var i = 0; i < raySamples && count < maxPoints; i++)
                {
                    var t = raySamples == 1 ? 0.5 : i / (double)(raySamples - 1);
                    var deg = zone.AngleDeg - halfArc + (zone.ArcDeg * t);
                    var rad = deg * (Math.PI / 180.0);
                    var x = center.X + (int)Math.Round(Math.Cos(rad) * primary, MidpointRounding.AwayFromZero);
                    var y = center.Y + (int)Math.Round(Math.Sin(rad) * primary, MidpointRounding.AwayFromZero);
                    AddUniquePoint(destination, ref count, maxPoints, new Point3D(x, y, center.Z));
                }

                if (primary >= 2.0 && count < maxPoints)
                {
                    var midDist = primary * 0.5;
                    var midRad = zone.AngleDeg * (Math.PI / 180.0);
                    var mx = center.X + (int)Math.Round(Math.Cos(midRad) * midDist, MidpointRounding.AwayFromZero);
                    var my = center.Y + (int)Math.Round(Math.Sin(midRad) * midDist, MidpointRounding.AwayFromZero);
                    AddUniquePoint(destination, ref count, maxPoints, new Point3D(mx, my, center.Z));
                }

                break;
            }
            case TelegraphShape.Line:
            {
                var rad = zone.AngleDeg * (Math.PI / 180.0);
                var dirX = Math.Cos(rad);
                var dirY = Math.Sin(rad);
                var steps = Math.Clamp((int)Math.Ceiling(primary) + 1, 1, maxPoints);
                for (var i = 0; i < steps && count < maxPoints; i++)
                {
                    var dist = steps == 1 ? 0.0 : primary * i / (steps - 1);
                    var x = center.X + (int)Math.Round(dirX * dist, MidpointRounding.AwayFromZero);
                    var y = center.Y + (int)Math.Round(dirY * dist, MidpointRounding.AwayFromZero);
                    AddUniquePoint(destination, ref count, maxPoints, new Point3D(x, y, center.Z));
                }

                break;
            }
        }

        return count;
    }

    private static void SendStockFallbackParticles(
        TelegraphZone zone,
        TelegraphAction action,
        ReadOnlySpan<NetState> stockClients
    )
    {
        // Only emit stock particles on Spawn and Detonate (avoid re-flooding on Update ticks).
        if (action == TelegraphAction.Update)
        {
            return;
        }

        Span<Point3D> points = stackalloc Point3D[MaxStockFallbackPoints];
        var pointCount = SampleFallbackTiles(zone, points);
        if (pointCount <= 0)
        {
            return;
        }

        var hue = GetFallbackHue(zone.DangerType);
        var isDetonate = action == TelegraphAction.Detonate;
        var itemId = isDetonate ? DetonateFallbackItemId : SpawnFallbackItemId;
        var effectId = isDetonate ? DetonateFallbackEffect : SpawnFallbackEffect;
        var duration = isDetonate ? 10 : Math.Clamp((int)(zone.TotalDurationMs / 100), 8, 25);
        const int speed = 10;

        Span<byte> particleBuf = stackalloc byte[OutgoingEffectPackets.ParticleEffectLength];
        Span<byte> huedBuf = stackalloc byte[OutgoingEffectPackets.HuedEffectLength];

        for (var pIdx = 0; pIdx < pointCount; pIdx++)
        {
            var pt = points[pIdx];
            var builtParticle = false;
            var builtHued = false;

            for (var cIdx = 0; cIdx < stockClients.Length; cIdx++)
            {
                var ns = stockClients[cIdx];
                if (ns == null || ns.CannotSendPackets())
                {
                    continue;
                }

                ns.Mobile?.ProcessDelta();

                // Mirrors Effects.SendLocationParticles without allocating temporary Entity objects
                // and without emitting fallback particles to negotiated Cap_GroundTelegraph clients.
                if (Effects.SendParticlesTo(ns))
                {
                    if (!builtParticle)
                    {
                        particleBuf.InitializePacket();
                        OutgoingEffectPackets.CreateParticleEffect(
                            particleBuf,
                            EffectType.FixedXYZ,
                            Serial.Zero,
                            Serial.Zero,
                            itemId,
                            pt,
                            pt,
                            speed,
                            duration,
                            true,
                            false,
                            hue,
                            0,
                            effectId,
                            1,
                            0,
                            Serial.Zero,
                            255,
                            0
                        );
                        builtParticle = true;
                    }

                    ns.Send(particleBuf);
                }
                else
                {
                    if (!builtHued)
                    {
                        huedBuf.InitializePacket();
                        OutgoingEffectPackets.CreateLocationHuedEffect(
                            huedBuf,
                            pt,
                            itemId,
                            speed,
                            duration,
                            hue,
                            0
                        );
                        builtHued = true;
                    }

                    ns.Send(huedBuf);
                }
            }
        }
    }

    private static int GetBroadcastRange(TelegraphZone zone)
    {
        var outerTiles = zone.GetBoundingTileRadius();
        return Math.Clamp(Core.GlobalUpdateRange + outerTiles, Core.GlobalMaxUpdateRange, MaxBroadcastRange);
    }

    private static int GetFallbackHue(TelegraphDangerType dangerType) =>
        dangerType switch
        {
            TelegraphDangerType.Damage => 33,
            TelegraphDangerType.Lethal => 1157,
            TelegraphDangerType.Interrupt => 1161,
            TelegraphDangerType.Heal => 68,
            _ => 33
        };

    private static void AddUniquePoint(Span<Point3D> destination, ref int count, int maxPoints, Point3D point)
    {
        if (count >= maxPoints)
        {
            return;
        }

        for (var i = 0; i < count; i++)
        {
            if (destination[i].X == point.X && destination[i].Y == point.Y)
            {
                return;
            }
        }

        destination[count++] = point;
    }
}
