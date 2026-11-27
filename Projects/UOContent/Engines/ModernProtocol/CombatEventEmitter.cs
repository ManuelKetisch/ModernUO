using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.ModernProtocol;

/// <summary>
/// Wire <c>eventType</c> byte for canonical <c>0x08 CombatEvent</c> (ADR-002 §3.3).
/// </summary>
public enum CombatEventType : byte
{
    Damage = 0,
    Heal = 1,
    Crit = 2,
    Resist = 3,
    Miss = 4,
    Block = 5,
    Immune = 6,
    Interrupt = 7
}

/// <summary>
/// Wire <c>element</c> byte for canonical <c>0x08 CombatEvent</c> (ADR-002 §3.3).
/// </summary>
public enum CombatEventElement : byte
{
    Physical = 0,
    Fire = 1,
    Cold = 2,
    Poison = 3,
    Energy = 4,
    Direct = 5
}

/// <summary>
/// Wire <c>flags</c> bitmask for canonical <c>0x08 CombatEvent</c> (ADR-002 §3.3).
/// Reserved bits <c>3..15</c> are masked off on serialization.
/// </summary>
[Flags]
public enum CombatEventFlags : ushort
{
    None = 0,
    PetOwned = 1 << 0,
    Dot = 1 << 1,
    Overkill = 1 << 2,
    KnownMask = PetOwned | Dot | Overkill
}

/// <summary>
/// Zero-allocation target-keyed scoped stack and capability-gated emitter for canonical
/// <c>0x08 CombatEvent</c> (<c>20 B</c> payload / <c>25 B</c> frame, ADR-002 §3.3).
/// </summary>
public static class CombatEventEmitter
{
    public const int PayloadSize = 20;
    public const int PacketLength = ModernProtocolPackets.EnvelopeHeaderSize + PayloadSize;

    private const int MaxScopeDepth = 16;

    private static readonly CombatContextFrame[] _scopeStack = new CombatContextFrame[MaxScopeDepth];
    private static int _scopeDepth;
    private static readonly ConditionalWeakTable<NetState, SessionSequence> _sequences = new();

    internal static int ActiveScopeDepth => _scopeDepth;

    /// <summary>
    /// Pushes a target-keyed combat context frame onto the fixed-depth stack.
    /// When the active top frame is unconsumed and shares the exact same <c>(ExpectedTarget, ExpectedSource)</c>
    /// pair (e.g. <c>BaseWeapon</c> -> <c>AOS.Damage</c>), the pushed frame inherits non-default
    /// <see cref="CombatEventType"/> (preserving <see cref="CombatEventType.Crit"/> over <see cref="CombatEventType.Damage"/>),
    /// ORs <see cref="CombatEventFlags"/>, and retains the parent element when <paramref name="hasElement"/> is false.
    /// </summary>
    public static CombatEventScope BeginScope(
        Mobile target,
        Mobile source,
        CombatEventElement element = CombatEventElement.Physical,
        CombatEventType eventType = CombatEventType.Damage,
        CombatEventFlags flags = CombatEventFlags.None,
        bool hasElement = true
    )
    {
        if (target == null || _scopeDepth >= MaxScopeDepth)
        {
            return new CombatEventScope(-1);
        }

        var expectedTarget = target.Serial;
        var expectedSource = source?.Serial ?? Serial.Zero;
        var mergedType = eventType;
        var mergedElement = element;
        var mergedFlags = flags & CombatEventFlags.KnownMask;
        var mergedHasElement = hasElement;

        if (_scopeDepth > 0)
        {
            ref readonly var parent = ref _scopeStack[_scopeDepth - 1];
            if (!parent.Consumed
                && parent.ExpectedTarget == expectedTarget
                && parent.ExpectedSource == expectedSource)
            {
                if (mergedType == CombatEventType.Damage && parent.EventType != CombatEventType.Damage)
                {
                    mergedType = parent.EventType;
                }

                mergedFlags |= parent.Flags;

                if (!mergedHasElement && parent.HasElement)
                {
                    mergedElement = parent.Element;
                    mergedHasElement = true;
                }
            }
        }

        var pushedIndex = _scopeDepth++;
        _scopeStack[pushedIndex] = new CombatContextFrame(
            expectedTarget,
            expectedSource,
            mergedElement,
            mergedType,
            mergedFlags,
            mergedHasElement
        );

        return new CombatEventScope(pushedIndex);
    }

    /// <summary>
    /// Pushes a weapon-hit scope whose dominant element will be supplied by a nested <c>AOS.Damage</c> scope.
    /// </summary>
    public static CombatEventScope BeginWeaponHitScope(
        Mobile target,
        Mobile source,
        bool isCrit,
        CombatEventFlags flags = CombatEventFlags.None
    ) =>
        BeginScope(
            target,
            source,
            CombatEventElement.Physical,
            isCrit ? CombatEventType.Crit : CombatEventType.Damage,
            flags,
            hasElement: false
        );

    /// <summary>
    /// Pushes an elemental damage scope (e.g. from <c>AOS.Damage</c>) that merges with any matching outer weapon scope.
    /// </summary>
    public static CombatEventScope BeginDamageScope(
        Mobile target,
        Mobile source,
        CombatEventElement element,
        CombatEventType eventType = CombatEventType.Damage,
        CombatEventFlags flags = CombatEventFlags.None
    ) =>
        BeginScope(target, source, element, eventType, flags, hasElement: true);

    /// <summary>
    /// Selects the dominant <see cref="CombatEventElement"/> from an AOS elemental damage split.
    /// </summary>
    public static CombatEventElement ResolveDominantElement(
        int phys,
        int fire,
        int cold,
        int pois,
        int nrgy,
        int direct = 0
    )
    {
        var bestVal = phys;
        var bestElem = CombatEventElement.Physical;

        if (fire > bestVal)
        {
            bestVal = fire;
            bestElem = CombatEventElement.Fire;
        }

        if (cold > bestVal)
        {
            bestVal = cold;
            bestElem = CombatEventElement.Cold;
        }

        if (pois > bestVal)
        {
            bestVal = pois;
            bestElem = CombatEventElement.Poison;
        }

        if (nrgy > bestVal)
        {
            bestVal = nrgy;
            bestElem = CombatEventElement.Energy;
        }

        if (direct > bestVal)
        {
            bestElem = CombatEventElement.Direct;
        }

        return bestElem;
    }

    /// <summary>
    /// Writes the exact 20-byte big-endian <c>0x08 CombatEvent</c> payload into <paramref name="writer"/>.
    /// </summary>
    public static void WriteCombatEventPayload(
        ref SpanWriter writer,
        uint eventSeq,
        Serial sourceSerial,
        Serial targetSerial,
        int amount,
        CombatEventType eventType,
        CombatEventElement element,
        CombatEventFlags flags
    )
    {
        writer.Write(eventSeq);
        writer.Write(sourceSerial.Value);
        writer.Write(targetSerial.Value);
        writer.Write(amount);
        writer.Write((byte)eventType);
        writer.Write((byte)element);
        writer.Write((ushort)(flags & CombatEventFlags.KnownMask));
    }

    /// <summary>
    /// Writes a complete 25-byte <c>[0xF0][0x00 0x19][0xB0][0x08][20 B payload]</c> wire frame.
    /// </summary>
    public static void WriteCombatEventFrame(
        ref SpanWriter writer,
        uint eventSeq,
        Serial sourceSerial,
        Serial targetSerial,
        int amount,
        CombatEventType eventType,
        CombatEventElement element,
        CombatEventFlags flags
    )
    {
        ModernProtocolPackets.WriteEnvelopeHeader(
            ref writer,
            ModernProtocolPackets.OpCombatEvent,
            PayloadSize
        );
        WriteCombatEventPayload(ref writer, eventSeq, sourceSerial, targetSerial, amount, eventType, element, flags);
    }

    /// <summary>
    /// Consumes the top combat scope ONLY on exact <c>(target.Serial, source?.Serial ?? Serial.Zero)</c> match
    /// and emits a <c>0x08 CombatEvent</c> to involved negotiated players. Called post-<c>Region.OnDamage</c>
    /// from <see cref="PlayerMobile.OnDamage"/> and <see cref="BaseCreature.OnDamage"/>.
    /// </summary>
    public static int EmitDamage(Mobile target, Mobile source, int amount, bool willKill)
    {
        if (target == null || target.Deleted || amount <= 0)
        {
            return 0;
        }

        var eventType = CombatEventType.Damage;
        var element = CombatEventElement.Physical;
        var flags = CombatEventFlags.None;

        var targetSerial = target.Serial;
        var sourceSerial = source?.Serial ?? Serial.Zero;

        if (_scopeDepth > 0)
        {
            ref var top = ref _scopeStack[_scopeDepth - 1];
            if (!top.Consumed && top.ExpectedTarget == targetSerial && top.ExpectedSource == sourceSerial)
            {
                top.Consumed = true;
                eventType = top.EventType;
                element = top.Element;
                flags = top.Flags;
            }
        }

        if (willKill)
        {
            flags |= CombatEventFlags.Overkill;
        }

        return EmitEvent(source, target, amount, eventType, element, flags);
    }

    /// <summary>
    /// Emits a <see cref="CombatEventType.Heal"/> event when actual HP restored is positive.
    /// </summary>
    public static int EmitHeal(Mobile source, Mobile target, int amount, CombatEventFlags flags = CombatEventFlags.None)
    {
        if (target == null || target.Deleted || amount <= 0)
        {
            return 0;
        }

        return EmitEvent(source, target, amount, CombatEventType.Heal, CombatEventElement.Direct, flags);
    }

    /// <summary>
    /// Emits a <see cref="CombatEventType.Miss"/> callout over <paramref name="target"/>.
    /// </summary>
    public static int EmitMiss(Mobile source, Mobile target)
    {
        if (target == null || target.Deleted)
        {
            return 0;
        }

        return EmitEvent(source, target, 0, CombatEventType.Miss, CombatEventElement.Physical, CombatEventFlags.None);
    }

    /// <summary>
    /// Emits a <see cref="CombatEventType.Block"/> (parry/shield block) callout over <paramref name="target"/>.
    /// </summary>
    public static int EmitBlock(Mobile source, Mobile target)
    {
        if (target == null || target.Deleted)
        {
            return 0;
        }

        return EmitEvent(source, target, 0, CombatEventType.Block, CombatEventElement.Physical, CombatEventFlags.None);
    }

    /// <summary>
    /// Emits a <c>0x08 CombatEvent</c> to involved negotiated players: the target (or controlled pet's
    /// <see cref="BaseCreature.ControlMaster"/>) and the source (or controlled pet's master), enforcing
    /// <see cref="Mobile.CanSee(Mobile)"/> and update-range visibility checks so hidden entities are never leaked.
    /// </summary>
    public static int EmitEvent(
        Mobile source,
        Mobile target,
        int amount,
        CombatEventType eventType,
        CombatEventElement element,
        CombatEventFlags flags
    )
    {
        if (target == null || target.Deleted || !ModernProtocolRouter.Enabled)
        {
            return 0;
        }

        var wireFlags = flags & CombatEventFlags.KnownMask;
        if (IsControlledPet(target) || IsControlledPet(source))
        {
            wireFlags |= CombatEventFlags.PetOwned;
        }

        var targetNs = ResolveRecipientNetState(target);
        var sourceNs = ResolveRecipientNetState(source);
        var sentCount = 0;

        if (targetNs != null && CanReceiveEvent(targetNs, target, isTargetSide: true))
        {
            var visibleSourceSerial = ResolveVisibleSourceSerial(targetNs.Mobile, source);
            if (TrySendToNetState(targetNs, visibleSourceSerial, target.Serial, amount, eventType, element, wireFlags))
            {
                sentCount++;
            }
        }

        if (sourceNs != null && !ReferenceEquals(sourceNs, targetNs) && CanReceiveEvent(sourceNs, target, isTargetSide: false))
        {
            var visibleSourceSerial = source?.Serial ?? Serial.Zero;
            if (TrySendToNetState(sourceNs, visibleSourceSerial, target.Serial, amount, eventType, element, wireFlags))
            {
                sentCount++;
            }
        }

        return sentCount;
    }

    internal static void ResetSequenceForTesting(NetState ns)
    {
        if (ns != null)
        {
            _sequences.Remove(ns);
        }
    }

    internal static void ResetScopeStackForTesting()
    {
        Array.Clear(_scopeStack, 0, _scopeDepth);
        _scopeDepth = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsControlledPet(Mobile m) =>
        m is BaseCreature { Controlled: true, ControlMaster: not null };

    private static NetState ResolveRecipientNetState(Mobile m)
    {
        if (m == null || m.Deleted)
        {
            return null;
        }

        if (m.NetState is { } directNs)
        {
            return directNs;
        }

        if (m is BaseCreature { Controlled: true, ControlMaster: { Deleted: false } master })
        {
            return master.NetState;
        }

        return null;
    }

    private static bool CanReceiveEvent(NetState ns, Mobile target, bool isTargetSide)
    {
        if (ns.CannotSendPackets() || !ModernProtocolRouter.HasCap(ns, ModernClientCaps.Cap_CombatEvent))
        {
            return false;
        }

        var viewer = ns.Mobile;
        if (viewer == null || viewer.Deleted)
        {
            return false;
        }

        if (isTargetSide && ReferenceEquals(viewer, target))
        {
            return true;
        }

        if (viewer.Map == null || viewer.Map == Map.Internal || viewer.Map != target.Map)
        {
            return false;
        }

        return Utility.InUpdateRange(viewer.Location, target.Location) && viewer.CanSee(target);
    }

    private static Serial ResolveVisibleSourceSerial(Mobile viewer, Mobile source)
    {
        if (source == null || source.Deleted)
        {
            return Serial.Zero;
        }

        if (viewer == null || ReferenceEquals(viewer, source))
        {
            return source.Serial;
        }

        return viewer.CanSee(source) ? source.Serial : Serial.Zero;
    }

    private static bool TrySendToNetState(
        NetState ns,
        Serial sourceSerial,
        Serial targetSerial,
        int amount,
        CombatEventType eventType,
        CombatEventElement element,
        CombatEventFlags flags
    )
    {
        var seqState = _sequences.GetOrCreateValue(ns);
        var eventSeq = ++seqState.LastSeq;

        Span<byte> payload = stackalloc byte[PayloadSize];
        var writer = new SpanWriter(payload);
        WriteCombatEventPayload(ref writer, eventSeq, sourceSerial, targetSerial, amount, eventType, element, flags);

        return ModernProtocolPackets.TrySendFrame(
            ns,
            ModernClientCaps.Cap_CombatEvent,
            ModernProtocolPackets.OpCombatEvent,
            payload
        );
    }

    private struct CombatContextFrame
    {
        public Serial ExpectedTarget;
        public Serial ExpectedSource;
        public CombatEventElement Element;
        public CombatEventType EventType;
        public CombatEventFlags Flags;
        public bool HasElement;
        public bool Consumed;

        public CombatContextFrame(
            Serial expectedTarget,
            Serial expectedSource,
            CombatEventElement element,
            CombatEventType eventType,
            CombatEventFlags flags,
            bool hasElement
        )
        {
            ExpectedTarget = expectedTarget;
            ExpectedSource = expectedSource;
            Element = element;
            EventType = eventType;
            Flags = flags;
            HasElement = hasElement;
            Consumed = false;
        }
    }

    private sealed class SessionSequence
    {
        public uint LastSeq;
    }

    /// <summary>
    /// Stack-allocated RAII guard that unconditionally pops its pushed <see cref="CombatContextFrame"/> on disposal.
    /// </summary>
    public readonly ref struct CombatEventScope
    {
        private readonly int _pushedIndex;

        internal CombatEventScope(int pushedIndex) => _pushedIndex = pushedIndex;

        public void Dispose()
        {
            if (_pushedIndex >= 0 && _scopeDepth > _pushedIndex)
            {
                Array.Clear(_scopeStack, _pushedIndex, _scopeDepth - _pushedIndex);
                _scopeDepth = _pushedIndex;
            }
        }
    }
}
