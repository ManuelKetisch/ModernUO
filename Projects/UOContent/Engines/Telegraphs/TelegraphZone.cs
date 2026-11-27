using System;
using System.Collections.Generic;
using Server.Collections;
using Server.Logging;

namespace Server.Engines.Telegraphs;

/// <summary>
/// Callback invoked when a <see cref="TelegraphZone"/> detonates with all matching living targets.
/// </summary>
public delegate void TelegraphDetonateCallback(TelegraphZone zone, ReadOnlySpan<Mobile> targets);

/// <summary>
/// Lifecycle state of a <see cref="TelegraphZone"/>.
/// </summary>
public enum TelegraphState : byte
{
    Active = 0,
    Cancelled = 1,
    Detonated = 2
}

/// <summary>
/// Server-authoritative telegraphed ground AoE zone supporting <see cref="TelegraphShape.Circle"/>,
/// <see cref="TelegraphShape.Cone"/>, <see cref="TelegraphShape.Line"/>, and <see cref="TelegraphShape.Ring"/>
/// with exact hit geometry, PRD §8.3 regional operational caps, automatic caster liveness cancellation,
/// and zero-allocation spatial queries for companion dodge (<c>MOD-027</c>).
/// </summary>
public sealed class TelegraphZone
{
    public const int VerticalZTolerance = 12;
    public const int MaxActiveZonesPerRegion = 32;

    private const double DistanceEpsilon = 1e-9;
    private const double AngleEpsilon = 1e-6;
    private const int OwnerLivenessSweepIntervalMs = 100;

    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(TelegraphZone));
    private static readonly List<TelegraphZone> _activeZones = [];

    private static uint _nextTelegraphId = 1;
    private static TimerExecutionToken _ownerSweepToken;

    private Mobile _owner;
    private TelegraphDetonateCallback _onDetonate;
    private TimerExecutionToken _detonateToken;
    private long _spawnTick;
    private long _detonateTick;
    private Region _region;

    internal static Func<long> TickProvider { get; set; } = static () => Core.TickCount;

    private TelegraphZone(
        uint telegraphId,
        Map map,
        Point3D center,
        TelegraphShape shape,
        TelegraphDangerType dangerType,
        ushort primaryRadiusFx16,
        ushort secondaryParamFx16,
        ushort angleDeg,
        ushort arcDeg,
        uint totalDurationMs,
        Mobile owner,
        bool includeOwnerInDetonation,
        TelegraphDetonateCallback onDetonate,
        long spawnTick,
        Region region
    )
    {
        TelegraphId = telegraphId;
        Map = map;
        Center = center;
        Shape = shape;
        DangerType = dangerType;
        PrimaryRadiusFx16 = primaryRadiusFx16;
        SecondaryParamFx16 = shape is TelegraphShape.Ring or TelegraphShape.Line ? secondaryParamFx16 : (ushort)0;
        AngleDeg = angleDeg;
        ArcDeg = shape == TelegraphShape.Cone ? arcDeg : (ushort)0;
        TotalDurationMs = totalDurationMs;
        IncludeOwnerInDetonation = includeOwnerInDetonation;
        _owner = owner;
        _onDetonate = onDetonate;
        _spawnTick = spawnTick;
        _detonateTick = unchecked(spawnTick + totalDurationMs);
        _region = region;
        State = TelegraphState.Active;
    }

    public uint TelegraphId { get; }

    public Map Map { get; }

    public Point3D Center { get; private set; }

    public TelegraphShape Shape { get; }

    public TelegraphDangerType DangerType { get; }

    public ushort PrimaryRadiusFx16 { get; private set; }

    public ushort SecondaryParamFx16 { get; private set; }

    public ushort AngleDeg { get; private set; }

    public ushort ArcDeg { get; private set; }

    public uint TotalDurationMs { get; }

    public bool IncludeOwnerInDetonation { get; }

    public Mobile Owner => _owner;

    public TelegraphState State { get; private set; }

    public bool IsActive => State == TelegraphState.Active;

    public static int ActiveZoneCount => _activeZones.Count;

    internal bool HasPendingTimer => _detonateToken.Running;

    internal static bool HasActiveOwnerSweepTimer => _ownerSweepToken.Running;

    /// <summary>
    /// Computes the UO world-space orientation angle in degrees (<c>0..359</c>, <c>0° = +X</c> East,
    /// clockwise in UO Y-down world space) from <paramref name="origin"/> toward <paramref name="target"/>.
    /// </summary>
    public static ushort ComputeAngleDeg(Point3D origin, Point3D target) =>
        ComputeAngleDeg(origin.X, origin.Y, target.X, target.Y);

    public static ushort ComputeAngleDeg(int originX, int originY, int targetX, int targetY)
    {
        var dx = targetX - originX;
        var dy = targetY - originY;
        if (dx == 0 && dy == 0)
        {
            return 0;
        }

        var deg = (int)Math.Round(Math.Atan2(dy, dx) * (180.0 / Math.PI), MidpointRounding.AwayFromZero);
        return TelegraphPackets.NormalizeAngleDeg(deg);
    }

    /// <summary>
    /// Spawns a new server-authoritative ground telegraph, enforces the regional cap
    /// (<see cref="MaxActiveZonesPerRegion"/> = 32), broadcasts <see cref="TelegraphAction.Spawn"/>,
    /// and arms the single-threaded detonation timer. Returns <c>null</c> if inputs are invalid
    /// or the region is saturated with lethal telegraphs.
    /// </summary>
    public static TelegraphZone Spawn(
        Map map,
        Point3D center,
        TelegraphShape shape,
        TelegraphDangerType dangerType,
        ushort primaryRadiusFx16,
        ushort secondaryParamFx16,
        int angleDeg,
        int arcDeg,
        uint totalDurationMs,
        Mobile owner = null,
        TelegraphDetonateCallback onDetonate = null,
        bool includeOwnerInDetonation = false
    )
    {
        if (map == null || map == Map.Internal)
        {
            return null;
        }

        if (owner != null && (owner.Deleted || !owner.Alive))
        {
            return null;
        }

        SweepOwnerLiveness();

        var region = Region.Find(center, map);
        if (!EnsureRegionCapacity(map, region, dangerType))
        {
            _logger.Warning(
                "TelegraphZone rejected spawn in region {Region} on {Map}: cap ({Cap}) saturated with lethal telegraphs.",
                region?.Name ?? map.Name,
                map.Name,
                MaxActiveZonesPerRegion
            );
            return null;
        }

        var id = AllocateTelegraphId();
        var nowTick = TickProvider();
        var normalizedAngle = TelegraphPackets.NormalizeAngleDeg(angleDeg);
        var clampedArc = TelegraphPackets.ClampArcDeg(arcDeg);

        var zone = new TelegraphZone(
            id,
            map,
            center,
            shape,
            dangerType,
            primaryRadiusFx16,
            secondaryParamFx16,
            normalizedAngle,
            clampedArc,
            totalDurationMs,
            owner,
            includeOwnerInDetonation,
            onDetonate,
            nowTick,
            region
        );

        _activeZones.Add(zone);
        EnsureOwnerSweepRunning();

        TelegraphPackets.Broadcast(zone, TelegraphAction.Spawn, totalDurationMs);

        if (totalDurationMs == 0)
        {
            zone.Detonate();
        }
        else
        {
            Timer.StartTimer(
                TimeSpan.FromMilliseconds(totalDurationMs),
                zone.OnDetonateTimer,
                out zone._detonateToken
            );
        }

        return zone;
    }

    /// <summary>
    /// Computes remaining windup milliseconds using wraparound-safe <see cref="Core.TickCount"/> subtraction.
    /// </summary>
    public uint GetRemainingMs() => GetRemainingMs(TickProvider());

    public uint GetRemainingMs(long nowTick)
    {
        if (!IsActive)
        {
            return 0u;
        }

        var remaining = _detonateTick - nowTick;
        if (remaining <= 0)
        {
            return 0u;
        }

        return remaining > TotalDurationMs ? TotalDurationMs : (uint)remaining;
    }

    /// <summary>
    /// Updates center, angle, or geometry parameters on an active telegraph and broadcasts
    /// <see cref="TelegraphAction.Update"/>. Cancels automatically if the owning caster died or was deleted.
    /// </summary>
    public bool Update(
        Point3D? newCenter = null,
        int? newAngleDeg = null,
        ushort? newPrimaryRadiusFx16 = null,
        ushort? newSecondaryParamFx16 = null,
        int? newArcDeg = null
    )
    {
        if (!IsActive)
        {
            return false;
        }

        if (_owner != null && (_owner.Deleted || !_owner.Alive))
        {
            Cancel();
            return false;
        }

        if (newCenter.HasValue)
        {
            Center = newCenter.Value;
            _region = Region.Find(Center, Map);
        }

        if (newAngleDeg.HasValue)
        {
            AngleDeg = TelegraphPackets.NormalizeAngleDeg(newAngleDeg.Value);
        }

        if (newPrimaryRadiusFx16.HasValue)
        {
            PrimaryRadiusFx16 = newPrimaryRadiusFx16.Value;
        }

        if (newSecondaryParamFx16.HasValue)
        {
            SecondaryParamFx16 = Shape is TelegraphShape.Ring or TelegraphShape.Line
                ? newSecondaryParamFx16.Value
                : (ushort)0;
        }

        if (newArcDeg.HasValue)
        {
            ArcDeg = Shape == TelegraphShape.Cone
                ? TelegraphPackets.ClampArcDeg(newArcDeg.Value)
                : (ushort)0;
        }

        TelegraphPackets.Broadcast(this, TelegraphAction.Update, GetRemainingMs());
        return true;
    }

    /// <summary>
    /// Cancels an active telegraph, stops its timer, unregisters it, broadcasts <see cref="TelegraphAction.Cancel"/>,
    /// and clears entity/delegate references.
    /// </summary>
    public bool Cancel()
    {
        if (!IsActive)
        {
            return false;
        }

        State = TelegraphState.Cancelled;
        _detonateToken.Cancel();
        Unregister(this);

        TelegraphPackets.Broadcast(this, TelegraphAction.Cancel, 0u);

        _owner = null;
        _onDetonate = null;
        _region = null;
        return true;
    }

    /// <summary>
    /// Detonates an active telegraph immediately (or via its timer), collecting victims spatially
    /// with <see cref="Map.GetMobilesInRange{T}(Point3D, int)"/> into a stack-allocated <see cref="PooledRefList{T}"/>
    /// and invoking the detonation callback.
    /// </summary>
    public bool Detonate()
    {
        if (!IsActive)
        {
            return false;
        }

        var owner = _owner;
        if (owner != null && (owner.Deleted || !owner.Alive))
        {
            Cancel();
            return false;
        }

        var callback = _onDetonate;

        State = TelegraphState.Detonated;
        _detonateToken.Cancel();
        Unregister(this);

        _owner = null;
        _onDetonate = null;
        _region = null;

        TelegraphPackets.Broadcast(this, TelegraphAction.Detonate, 0u);

        if (callback != null && Map != null && Map != Map.Internal)
        {
            var searchRange = GetBoundingTileRadius();
            using var targets = PooledRefList<Mobile>.Create();

            foreach (var m in Map.GetMobilesInRange<Mobile>(Center, searchRange))
            {
                if (m == null || m.Deleted || !m.Alive)
                {
                    continue;
                }

                if (!IncludeOwnerInDetonation && ReferenceEquals(m, owner))
                {
                    continue;
                }

                if (ContainsPoint(m.X, m.Y, m.Z))
                {
                    targets.Add(m);
                }
            }

            callback(this, targets.AsSpan());
        }

        return true;
    }

    /// <summary>
    /// Exact 3D hit test combining 2D shape geometry with vertical Z band filtering
    /// (<c>|z - Center.Z| &lt;= 12</c>).
    /// </summary>
    public bool ContainsPoint(Point3D point) => ContainsPoint(point.X, point.Y, point.Z);

    public bool ContainsPoint(int x, int y, int z)
    {
        if (Math.Abs(z - Center.Z) > VerticalZTolerance)
        {
            return false;
        }

        return ContainsPoint2D(x, y);
    }

    /// <summary>
    /// Exact 2D hit test honoring <see cref="PrimaryRadiusFx16"/>, <see cref="SecondaryParamFx16"/>,
    /// <see cref="AngleDeg"/> (<c>0° = +X</c> East, clockwise in UO Y-down space), and <see cref="ArcDeg"/>.
    /// </summary>
    public bool ContainsPoint2D(Point2D point) => ContainsPoint2D(point.X, point.Y);

    public bool ContainsPoint2D(int x, int y)
    {
        double dx = x - Center.X;
        double dy = y - Center.Y;
        var distSq = dx * dx + dy * dy;
        var primary = TelegraphPackets.Fx16ToTiles(PrimaryRadiusFx16);

        switch (Shape)
        {
            case TelegraphShape.Circle:
            {
                return distSq <= primary * primary + DistanceEpsilon;
            }
            case TelegraphShape.Ring:
            {
                var inner = TelegraphPackets.Fx16ToTiles(SecondaryParamFx16);
                if (primary < inner)
                {
                    return false;
                }

                return distSq >= inner * inner - DistanceEpsilon
                    && distSq <= primary * primary + DistanceEpsilon;
            }
            case TelegraphShape.Cone:
            {
                if (ArcDeg == 0)
                {
                    return false;
                }

                if (distSq > primary * primary + DistanceEpsilon)
                {
                    return false;
                }

                if (dx == 0.0 && dy == 0.0)
                {
                    return true;
                }

                if (ArcDeg >= 360)
                {
                    return true;
                }

                var pointAngle = Math.Atan2(dy, dx) * (180.0 / Math.PI);
                if (pointAngle < 0.0)
                {
                    pointAngle += 360.0;
                }

                var diff = Math.Abs(pointAngle - AngleDeg);
                if (diff > 180.0)
                {
                    diff = 360.0 - diff;
                }

                return diff <= ArcDeg * 0.5 + AngleEpsilon;
            }
            case TelegraphShape.Line:
            {
                var halfWidth = TelegraphPackets.Fx16ToTiles(SecondaryParamFx16);
                var rad = AngleDeg * (Math.PI / 180.0);
                var dirX = Math.Cos(rad);
                var dirY = Math.Sin(rad);

                var along = dx * dirX + dy * dirY;
                if (along < -DistanceEpsilon || along > primary + DistanceEpsilon)
                {
                    return false;
                }

                var perp = Math.Abs(-dx * dirY + dy * dirX);
                return perp <= halfWidth + DistanceEpsilon;
            }
            default:
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Returns the conservative integer tile bounding radius from <see cref="Center"/> for spatial queries.
    /// </summary>
    public int GetBoundingTileRadius()
    {
        var primary = TelegraphPackets.Fx16ToTiles(PrimaryRadiusFx16);
        if (Shape == TelegraphShape.Line)
        {
            var halfWidth = TelegraphPackets.Fx16ToTiles(SecondaryParamFx16);
            return (int)Math.Ceiling(Math.Sqrt(primary * primary + halfWidth * halfWidth));
        }

        return (int)Math.Ceiling(primary);
    }

    /// <summary>
    /// Cancels every active telegraph owned by <paramref name="owner"/>.
    /// Safe to invoke from <c>OnDeath</c>, <c>OnDelete</c>, or <see cref="BossEncounterController"/>.
    /// </summary>
    public static int CancelZonesForOwner(Mobile owner)
    {
        if (owner == null || _activeZones.Count == 0)
        {
            return 0;
        }

        using var toCancel = PooledRefList<TelegraphZone>.Create();
        for (var i = 0; i < _activeZones.Count; i++)
        {
            var zone = _activeZones[i];
            if (ReferenceEquals(zone._owner, owner))
            {
                toCancel.Add(zone);
            }
        }

        var cancelled = 0;
        for (var i = 0; i < toCancel.Count; i++)
        {
            if (toCancel[i].Cancel())
            {
                cancelled++;
            }
        }

        return cancelled;
    }

    /// <summary>
    /// Cancels all active telegraphs globally (primarily for test isolation or shard shutdown cleanup).
    /// </summary>
    public static int CancelAllZones()
    {
        if (_activeZones.Count == 0)
        {
            _ownerSweepToken.Cancel();
            return 0;
        }

        using var toCancel = PooledRefList<TelegraphZone>.Create();
        for (var i = 0; i < _activeZones.Count; i++)
        {
            toCancel.Add(_activeZones[i]);
        }

        var cancelled = 0;
        for (var i = 0; i < toCancel.Count; i++)
        {
            if (toCancel[i].Cancel())
            {
                cancelled++;
            }
        }

        _ownerSweepToken.Cancel();
        return cancelled;
    }

    /// <summary>
    /// Sweeps active telegraphs and automatically cancels any whose owning caster is deleted or dead.
    /// </summary>
    public static int SweepOwnerLiveness()
    {
        if (_activeZones.Count == 0)
        {
            _ownerSweepToken.Cancel();
            return 0;
        }

        using var deadZones = PooledRefList<TelegraphZone>.Create();
        for (var i = 0; i < _activeZones.Count; i++)
        {
            var zone = _activeZones[i];
            var owner = zone._owner;
            if (owner != null && (owner.Deleted || !owner.Alive))
            {
                deadZones.Add(zone);
            }
        }

        var cancelled = 0;
        for (var i = 0; i < deadZones.Count; i++)
        {
            if (deadZones[i].Cancel())
            {
                cancelled++;
            }
        }

        if (_activeZones.Count == 0)
        {
            _ownerSweepToken.Cancel();
        }

        return cancelled;
    }

    /// <summary>
    /// Returns <c>true</c> if <paramref name="p"/> lies inside any active hostile telegraph on <paramref name="map"/>
    /// (excluding <see cref="TelegraphDangerType.Heal"/> unless <paramref name="includeHealZones"/> is <c>true</c>).
    /// When multiple telegraphs overlap, prefers <see cref="TelegraphDangerType.Lethal"/> and soonest detonation.
    /// </summary>
    public static bool IsPointInDanger(
        Map map,
        Point3D p,
        out TelegraphZone dangerZone,
        bool includeHealZones = false
    )
    {
        dangerZone = null;
        if (map == null || map == Map.Internal || _activeZones.Count == 0)
        {
            return false;
        }

        SweepOwnerLiveness();

        var nowTick = TickProvider();
        TelegraphZone best = null;
        uint bestRemaining = uint.MaxValue;

        for (var i = 0; i < _activeZones.Count; i++)
        {
            var zone = _activeZones[i];
            if (zone.Map != map)
            {
                continue;
            }

            if (!includeHealZones && zone.DangerType == TelegraphDangerType.Heal)
            {
                continue;
            }

            if (!zone.ContainsPoint(p))
            {
                continue;
            }

            var remaining = zone.GetRemainingMs(nowTick);
            if (best == null)
            {
                best = zone;
                bestRemaining = remaining;
                continue;
            }

            var zoneLethal = zone.DangerType == TelegraphDangerType.Lethal;
            var bestLethal = best.DangerType == TelegraphDangerType.Lethal;
            if ((zoneLethal && !bestLethal) || (zoneLethal == bestLethal && remaining < bestRemaining))
            {
                best = zone;
                bestRemaining = remaining;
            }
        }

        dangerZone = best;
        return best != null;
    }

    /// <summary>
    /// Returns a pooled list of all active telegraphs on <paramref name="map"/> whose bounding radius intersects
    /// <paramref name="center"/> within <paramref name="range"/> tiles. Caller must dispose the returned list.
    /// </summary>
    public static PooledRefList<TelegraphZone> GetActiveZonesInRange(
        Map map,
        Point3D center,
        int range,
        bool includeHealZones = false
    )
    {
        var results = PooledRefList<TelegraphZone>.Create();
        GetActiveZonesInRange(map, center, range, ref results, includeHealZones);
        return results;
    }

    /// <summary>
    /// Appends all active telegraphs on <paramref name="map"/> whose bounding radius intersects
    /// <paramref name="center"/> within <paramref name="range"/> tiles into <paramref name="results"/>.
    /// </summary>
    public static void GetActiveZonesInRange(
        Map map,
        Point3D center,
        int range,
        ref PooledRefList<TelegraphZone> results,
        bool includeHealZones = false
    )
    {
        if (map == null || map == Map.Internal || range < 0 || _activeZones.Count == 0)
        {
            return;
        }

        SweepOwnerLiveness();

        for (var i = 0; i < _activeZones.Count; i++)
        {
            var zone = _activeZones[i];
            if (zone.Map != map)
            {
                continue;
            }

            if (!includeHealZones && zone.DangerType == TelegraphDangerType.Heal)
            {
                continue;
            }

            if (Math.Abs(zone.Center.Z - center.Z) > VerticalZTolerance)
            {
                continue;
            }

            var combinedRange = range + zone.GetBoundingTileRadius();
            var dx = zone.Center.X - center.X;
            var dy = zone.Center.Y - center.Y;
            if (dx * dx + dy * dy <= combinedRange * combinedRange)
            {
                results.Add(zone);
            }
        }
    }

    /// <summary>
    /// Searches expanding concentric rings around <paramref name="origin"/> up to <paramref name="maxSearchRadius"/>
    /// for the nearest tile outside all active hostile telegraphs on <paramref name="map"/>.
    /// Designed for <c>MOD-027</c> companion <c>AIMovement</c> dodge steering.
    /// </summary>
    public static bool TryFindNearestSafeTile(
        Map map,
        Point3D origin,
        int maxSearchRadius,
        out Point3D safeTile,
        bool checkMapCanFit = true,
        Func<Point3D, bool> tileValidator = null
    )
    {
        safeTile = origin;
        if (map == null || map == Map.Internal)
        {
            return false;
        }

        if (!IsPointInDanger(map, origin, out _))
        {
            return true;
        }

        if (maxSearchRadius <= 0)
        {
            return false;
        }

        var useMapCanFit = checkMapCanFit && map.Tiles.MapStream != null;
        var found = false;
        var bestDistSq = int.MaxValue;
        var bestPoint = origin;

        for (var radius = 1; radius <= maxSearchRadius; radius++)
        {
            // Stop once even the closest point on the next ring cannot beat our best candidate.
            if (found && radius * radius >= bestDistSq)
            {
                break;
            }

            for (var dx = -radius; dx <= radius; dx++)
            {
                for (var dy = -radius; dy <= radius; dy++)
                {
                    if (Math.Abs(dx) != radius && Math.Abs(dy) != radius)
                    {
                        continue;
                    }

                    var distSq = dx * dx + dy * dy;
                    if (distSq >= bestDistSq)
                    {
                        continue;
                    }

                    var cx = origin.X + dx;
                    var cy = origin.Y + dy;
                    if (cx < 0 || cy < 0 || cx >= map.Width || cy >= map.Height)
                    {
                        continue;
                    }

                    var cz = origin.Z;
                    if (useMapCanFit)
                    {
                        if (!map.CanFit(cx, cy, cz, 16, false, false))
                        {
                            var avgZ = map.GetAverageZ(cx, cy);
                            if (Math.Abs(avgZ - origin.Z) > VerticalZTolerance
                                || !map.CanFit(cx, cy, avgZ, 16, false, false))
                            {
                                continue;
                            }

                            cz = avgZ;
                        }
                    }

                    var candidate = new Point3D(cx, cy, cz);
                    if (tileValidator != null && !tileValidator(candidate))
                    {
                        continue;
                    }

                    if (!IsPointInHostileZoneNoSweep(map, candidate))
                    {
                        found = true;
                        bestDistSq = distSq;
                        bestPoint = candidate;
                    }
                }
            }
        }

        if (found)
        {
            safeTile = bestPoint;
            return true;
        }

        return false;
    }

    private static bool IsPointInHostileZoneNoSweep(Map map, Point3D p)
    {
        for (var i = 0; i < _activeZones.Count; i++)
        {
            var zone = _activeZones[i];
            if (zone.Map != map || zone.DangerType == TelegraphDangerType.Heal)
            {
                continue;
            }

            if (zone.ContainsPoint(p))
            {
                return true;
            }
        }

        return false;
    }

    internal static IDisposable PushTestIsolationScope() => new TestIsolationScope();

    private void OnDetonateTimer()
    {
        Detonate();
    }

    private static void OnOwnerSweepTimer()
    {
        SweepOwnerLiveness();
    }

    private static void EnsureOwnerSweepRunning()
    {
        if (!_ownerSweepToken.Running && _activeZones.Count > 0)
        {
            Timer.StartTimer(
                TimeSpan.FromMilliseconds(OwnerLivenessSweepIntervalMs),
                TimeSpan.FromMilliseconds(OwnerLivenessSweepIntervalMs),
                OnOwnerSweepTimer,
                out _ownerSweepToken
            );
        }
    }

    private static void Unregister(TelegraphZone zone)
    {
        var index = _activeZones.IndexOf(zone);
        if (index >= 0)
        {
            var last = _activeZones.Count - 1;
            _activeZones[index] = _activeZones[last];
            _activeZones.RemoveAt(last);
        }

        if (_activeZones.Count == 0)
        {
            _ownerSweepToken.Cancel();
        }
    }

    private static bool EnsureRegionCapacity(Map map, Region region, TelegraphDangerType incomingDanger)
    {
        var countInRegion = 0;
        TelegraphZone oldestNonLethal = null;

        for (var i = 0; i < _activeZones.Count; i++)
        {
            var zone = _activeZones[i];
            if (zone.Map != map || !ReferenceEquals(zone._region, region))
            {
                continue;
            }

            countInRegion++;

            if (zone.DangerType != TelegraphDangerType.Lethal)
            {
                if (oldestNonLethal == null || zone._spawnTick - oldestNonLethal._spawnTick < 0)
                {
                    oldestNonLethal = zone;
                }
            }
        }

        if (countInRegion < MaxActiveZonesPerRegion)
        {
            return true;
        }

        if (oldestNonLethal != null)
        {
            oldestNonLethal.Cancel();
            return true;
        }

        // All 32 slots in this region are held by active lethal telegraphs; reject cleanly.
        _ = incomingDanger;
        return false;
    }

    private static uint AllocateTelegraphId()
    {
        var id = _nextTelegraphId++;
        if (_nextTelegraphId == 0)
        {
            _nextTelegraphId = 1;
        }

        return id;
    }

    private sealed class TestIsolationScope : IDisposable
    {
        private readonly Func<long> _prevTickProvider;
        private readonly uint _prevNextId;
        private bool _disposed;

        public TestIsolationScope()
        {
            CancelAllZones();
            _prevTickProvider = TickProvider;
            _prevNextId = _nextTelegraphId;
            TickProvider = static () => Core.TickCount;
            _nextTelegraphId = 1;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CancelAllZones();
            TickProvider = _prevTickProvider;
            _nextTelegraphId = _prevNextId;
        }
    }
}
