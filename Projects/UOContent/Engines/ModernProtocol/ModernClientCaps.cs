using System.Runtime.CompilerServices;

namespace Server.Engines.ModernProtocol;

/// <summary>
/// Per-connection capability and rate-limit state for the canonical 0xF0 0xB0 protocol (ADR-002).
/// Stored externally in a <see cref="ConditionalWeakTable{TKey, TValue}"/> keyed by <see cref="Server.Network.NetState"/>
/// so <c>Projects/Server/</c> requires zero edits.
/// </summary>
public sealed class ModernClientCaps
{
    public const ulong Cap_CastBar = 1UL << 0;
    public const ulong Cap_Cooldown = 1UL << 1;
    public const ulong Cap_GroundTelegraph = 1UL << 2;
    public const ulong Cap_StructuredTooltip = 1UL << 3;
    public const ulong Cap_StashTabs = 1UL << 4;
    public const ulong Cap_CombatEvent = 1UL << 5;
    public const ulong Cap_PetDirective = 1UL << 6;
    public const ulong Cap_InstanceStatus = 1UL << 7;
    public const ulong Cap_DynamicViewRange = 1UL << 8;
    public const ulong Cap_SilentInventorySync = 1UL << 9;
    public const ulong Cap_Atlas = 1UL << 10;
    public const ulong Cap_AtlasFeatures = 1UL << 11;
    public const ulong Cap_CompanionOrders = 1UL << 12;

    /// <summary>
    /// Base UOContent-only capabilities, excluding <see cref="Cap_DynamicViewRange"/> (<c>bit 8</c>).
    /// Live servers enable <see cref="AllKnownCapMask"/> in <see cref="ModernProtocolRouter.Configure"/> when
    /// <see cref="Core.GlobalMaxViewRange"/> exceeds <see cref="Core.GlobalUpdateRange"/>.
    /// </summary>
    public const ulong DefaultServerCapMask =
        Cap_CastBar
        | Cap_Cooldown
        | Cap_GroundTelegraph
        | Cap_StructuredTooltip
        | Cap_StashTabs
        | Cap_CombatEvent
        | Cap_PetDirective
        | Cap_InstanceStatus
        | Cap_SilentInventorySync
        | Cap_Atlas
        | Cap_AtlasFeatures
        | Cap_CompanionOrders;

    /// <summary>
    /// Mask of all defined capability bits. Reserved bits are always masked off.
    /// </summary>
    public const ulong AllKnownCapMask = DefaultServerCapMask | Cap_DynamicViewRange;

    internal TokenBucket GlobalInboundBucket;
    internal TokenBucket TooltipBucket;
    internal TokenBucket StashBucket;
    internal TokenBucket PetDirectiveBucket;
    internal TokenBucket CompanionOrdersBucket;
    internal TokenBucket InventorySyncBucket;
    internal TokenBucket AtlasPartyBucket;
    internal int MalformedViolationCount;
    internal long LastViolationLogTick;
    internal bool HasLoggedViolation;
    internal long LastThrottleLogTick;
    internal bool HasLoggedThrottle;

    public bool Negotiated { get; internal set; }

    public ushort ProtocolVersion { get; internal set; }

    public ulong RequestedCaps { get; internal set; }

    public ulong EnabledCaps { get; internal set; }

    public byte MaxViewRange { get; internal set; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool HasCap(ulong capBit) => Negotiated && capBit != 0 && (EnabledCaps & capBit) == capBit;

    /// <summary>
    /// Zero-allocation fixed-point token bucket (1000 millitokens per token) using wraparound-safe
    /// <see cref="Core.TickCount"/> subtraction.
    /// </summary>
    internal struct TokenBucket
    {
        private const int Scale = 1000;

        private long _lastRefillTick;
        private int _tokensScaled;
        private bool _initialized;

        public bool TryConsume(long nowTick, int ratePerSecond, int burstCapacity)
        {
            var maxScaled = burstCapacity * Scale;

            if (!_initialized)
            {
                _initialized = true;
                _lastRefillTick = nowTick;
                _tokensScaled = maxScaled;
            }
            else
            {
                var elapsedMs = nowTick - _lastRefillTick;
                if (elapsedMs > 0)
                {
                    // 1 token = 1000 millitokens, so ratePerSecond tokens / 1000 ms == ratePerSecond millitokens / ms.
                    var maxAdd = maxScaled - _tokensScaled;
                    if (maxAdd > 0)
                    {
                        var add = elapsedMs > maxAdd / ratePerSecond ? maxAdd : (int)(elapsedMs * ratePerSecond);
                        _tokensScaled += add;
                        if (_tokensScaled > maxScaled)
                        {
                            _tokensScaled = maxScaled;
                        }
                    }

                    _lastRefillTick = nowTick;
                }
            }

            if (_tokensScaled < Scale)
            {
                return false;
            }

            _tokensScaled -= Scale;
            return true;
        }
    }
}
