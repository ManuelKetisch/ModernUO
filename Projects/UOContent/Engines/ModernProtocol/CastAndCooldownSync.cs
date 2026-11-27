using System;
using System.Buffers;
using Server.Items;
using Server.Network;
using Server.Spells;

namespace Server.Engines.ModernProtocol;

/// <summary>
/// Wire state byte for canonical <c>0x03 CastBar</c> (ADR-002 §3.3).
/// </summary>
public enum CastBarState : byte
{
    Start = 0,
    Update = 1,
    Finish = 2,
    Interrupt = 3
}

/// <summary>
/// Wire flags bitmask for canonical <c>0x03 CastBar</c> (ADR-002 §3.3).
/// Reserved bits <c>2..7</c> are masked off on serialization.
/// </summary>
[Flags]
public enum CastBarFlags : byte
{
    None = 0,
    Interruptible = 1 << 0,
    Channeled = 1 << 1,
    KnownMask = Interruptible | Channeled
}

/// <summary>
/// Wire category byte for canonical <c>0x04 Cooldown</c> (ADR-002 §3.3).
/// </summary>
public enum CooldownCategory : byte
{
    Spell = 0,
    Potion = 1,
    Bandage = 2,
    Skill = 3,
    Ability = 4
}

/// <summary>
/// Zero-allocation encoders and capability-gated senders for canonical <c>0x03 CastBar</c>
/// (<c>16 B</c> payload / <c>21 B</c> frame) and <c>0x04 Cooldown</c> (<c>11 B</c> payload / <c>16 B</c> frame).
/// </summary>
public static class CastAndCooldownSync
{
    public const int CastBarPayloadSize = 16;
    public const int CastBarPacketLength = ModernProtocolPackets.EnvelopeHeaderSize + CastBarPayloadSize;

    public const int CooldownPayloadSize = 11;
    public const int CooldownPacketLength = ModernProtocolPackets.EnvelopeHeaderSize + CooldownPayloadSize;

    /// <summary>
    /// Sentinel <c>spellId</c> emitted for unregistered <see cref="Spell"/> / <see cref="SpecialMove"/> types
    /// so they never collide with registered ID <c>0</c> (<c>ClumsySpell</c>) or <c>WeaponAbility</c> IDs.
    /// </summary>
    public const ushort UnknownSpellId = ushort.MaxValue;

    /// <summary>
    /// Wildcard <c>actionId</c> for <see cref="CooldownCategory.Spell"/> representing the shared
    /// <c>Mobile.NextSpellTime</c> cast/disturb recovery cooldown across all spell slots.
    /// </summary>
    public const ushort GlobalSpellCooldownId = ushort.MaxValue;

    /// <summary>
    /// Clamps a <see cref="TimeSpan"/> to an unsigned millisecond duration without negative or overflow wraparound.
    /// </summary>
    public static uint ClampDurationMs(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return 0u;
        }

        var totalMs = Math.Round(duration.TotalMilliseconds, MidpointRounding.AwayFromZero);
        if (totalMs <= 0.0)
        {
            return 0u;
        }

        return totalMs >= uint.MaxValue ? uint.MaxValue : (uint)totalMs;
    }

    public static ushort GetSpellRegistryId(Spell spell)
    {
        if (spell == null)
        {
            return UnknownSpellId;
        }

        var id = SpellRegistry.GetRegistryNumber(spell);
        return id is >= 0 and < ushort.MaxValue ? (ushort)id : UnknownSpellId;
    }

    public static ushort GetSpecialMoveId(SpecialMove move)
    {
        if (move == null)
        {
            return UnknownSpellId;
        }

        var id = SpellRegistry.GetRegistryNumber(move);
        return id is >= 0 and < ushort.MaxValue ? (ushort)id : UnknownSpellId;
    }

    public static CastBarFlags GetSpellCastBarFlags(Spell spell)
    {
        if (spell?.Caster == null)
        {
            return CastBarFlags.None;
        }

        // Monsters and pets cannot be disturbed by hurt in Spell.OnCasterHurt; wands resist disturbance.
        var interruptible = spell.Caster.Player && spell.CheckDisturb(DisturbType.Hurt, true, true);
        return interruptible ? CastBarFlags.Interruptible : CastBarFlags.None;
    }

    /// <summary>
    /// Writes the exact 16-byte big-endian <c>0x03 CastBar</c> payload into <paramref name="writer"/>.
    /// </summary>
    public static void WriteCastBarPayload(
        ref SpanWriter writer,
        Serial casterSerial,
        CastBarState state,
        ushort spellId,
        uint remainingMs,
        uint totalDurationMs,
        CastBarFlags flags
    )
    {
        var wireRemaining = state is CastBarState.Finish or CastBarState.Interrupt ? 0u : remainingMs;
        var wireFlags = (byte)(flags & CastBarFlags.KnownMask);

        writer.Write(casterSerial.Value);
        writer.Write((byte)state);
        writer.Write(spellId);
        writer.Write(wireRemaining);
        writer.Write(totalDurationMs);
        writer.Write(wireFlags);
    }

    /// <summary>
    /// Writes a complete 21-byte <c>[0xF0][0x00 0x15][0xB0][0x03][16 B payload]</c> wire frame.
    /// </summary>
    public static void WriteCastBarFrame(
        ref SpanWriter writer,
        Serial casterSerial,
        CastBarState state,
        ushort spellId,
        uint remainingMs,
        uint totalDurationMs,
        CastBarFlags flags
    )
    {
        ModernProtocolPackets.WriteEnvelopeHeader(
            ref writer,
            ModernProtocolPackets.OpCastBar,
            CastBarPayloadSize
        );
        WriteCastBarPayload(ref writer, casterSerial, state, spellId, remainingMs, totalDurationMs, flags);
    }

    /// <summary>
    /// Writes the exact 11-byte big-endian <c>0x04 Cooldown</c> payload into <paramref name="writer"/>.
    /// </summary>
    public static void WriteCooldownPayload(
        ref SpanWriter writer,
        CooldownCategory category,
        ushort actionId,
        uint remainingMs,
        uint totalDurationMs
    )
    {
        writer.Write((byte)category);
        writer.Write(actionId);
        writer.Write(remainingMs);
        writer.Write(totalDurationMs);
    }

    /// <summary>
    /// Writes a complete 16-byte <c>[0xF0][0x00 0x10][0xB0][0x04][11 B payload]</c> wire frame.
    /// </summary>
    public static void WriteCooldownFrame(
        ref SpanWriter writer,
        CooldownCategory category,
        ushort actionId,
        uint remainingMs,
        uint totalDurationMs
    )
    {
        ModernProtocolPackets.WriteEnvelopeHeader(
            ref writer,
            ModernProtocolPackets.OpCooldown,
            CooldownPayloadSize
        );
        WriteCooldownPayload(ref writer, category, actionId, remainingMs, totalDurationMs);
    }

    /// <summary>
    /// Broadcasts <c>0x03 CastBar</c> to the caster (if negotiated with <see cref="ModernClientCaps.Cap_CastBar"/>)
    /// and nearby negotiated viewers in spatial range (<see cref="Map.GetClientsInRange(Point3D)"/>) who can see the caster.
    /// Non-negotiated, hidden-blocked, and out-of-range clients receive zero bytes.
    /// </summary>
    public static int BroadcastCastBar(
        Mobile caster,
        CastBarState state,
        ushort spellId,
        uint remainingMs,
        uint totalDurationMs,
        CastBarFlags flags
    )
    {
        if (caster == null || caster.Deleted || !ModernProtocolRouter.Enabled)
        {
            return 0;
        }

        Span<byte> payload = stackalloc byte[CastBarPayloadSize];
        var writer = new SpanWriter(payload);
        WriteCastBarPayload(ref writer, caster.Serial, state, spellId, remainingMs, totalDurationMs, flags);

        var selfNs = caster.NetState;
        var sentSelf = false;
        var recipients = 0;

        var map = caster.Map;
        if (map != null && map != Map.Internal)
        {
            foreach (var ns in map.GetClientsInRange(caster.Location))
            {
                if (ns == null || ns.CannotSendPackets())
                {
                    continue;
                }

                var isSelf = ReferenceEquals(ns, selfNs);
                if (isSelf)
                {
                    sentSelf = true;
                }
                else
                {
                    var viewer = ns.Mobile;
                    if (viewer == null || !Utility.InUpdateRange(viewer.Location, caster.Location) || !viewer.CanSee(caster))
                    {
                        continue;
                    }
                }

                if (ModernProtocolPackets.TrySendFrame(
                        ns,
                        ModernClientCaps.Cap_CastBar,
                        ModernProtocolPackets.OpCastBar,
                        payload
                    ))
                {
                    recipients++;
                }
            }
        }

        if (!sentSelf && selfNs != null && !selfNs.CannotSendPackets())
        {
            if (ModernProtocolPackets.TrySendFrame(
                    selfNs,
                    ModernClientCaps.Cap_CastBar,
                    ModernProtocolPackets.OpCastBar,
                    payload
                ))
            {
                recipients++;
            }
        }

        return recipients;
    }

    /// <summary>
    /// Sends <c>0x04 Cooldown</c> exclusively to <paramref name="mobile"/> if negotiated with
    /// <see cref="ModernClientCaps.Cap_Cooldown"/>.
    /// </summary>
    public static bool SendCooldown(
        Mobile mobile,
        CooldownCategory category,
        ushort actionId,
        uint remainingMs,
        uint totalDurationMs
    )
    {
        if (mobile?.NetState is not { } ns || ns.CannotSendPackets() || !ModernProtocolRouter.Enabled)
        {
            return false;
        }

        Span<byte> payload = stackalloc byte[CooldownPayloadSize];
        var writer = new SpanWriter(payload);
        WriteCooldownPayload(ref writer, category, actionId, remainingMs, totalDurationMs);

        return ModernProtocolPackets.TrySendFrame(
            ns,
            ModernClientCaps.Cap_Cooldown,
            ModernProtocolPackets.OpCooldown,
            payload
        );
    }

    public static int BroadcastSpellCastStart(Spell spell, TimeSpan castDelay, out uint totalDurationMs)
    {
        totalDurationMs = ClampDurationMs(castDelay);
        if (spell?.Caster == null || totalDurationMs == 0u)
        {
            return 0;
        }

        return BroadcastCastBar(
            spell.Caster,
            CastBarState.Start,
            GetSpellRegistryId(spell),
            totalDurationMs,
            totalDurationMs,
            GetSpellCastBarFlags(spell)
        );
    }

    public static int BroadcastSpellCastFinish(Spell spell, uint totalDurationMs)
    {
        if (spell?.Caster == null)
        {
            return 0;
        }

        return BroadcastCastBar(
            spell.Caster,
            CastBarState.Finish,
            GetSpellRegistryId(spell),
            0u,
            totalDurationMs,
            GetSpellCastBarFlags(spell)
        );
    }

    public static int BroadcastSpellCastInterrupt(Spell spell, uint totalDurationMs)
    {
        if (spell?.Caster == null)
        {
            return 0;
        }

        return BroadcastCastBar(
            spell.Caster,
            CastBarState.Interrupt,
            GetSpellRegistryId(spell),
            0u,
            totalDurationMs,
            GetSpellCastBarFlags(spell)
        );
    }

    public static bool SendSpellCooldown(Mobile caster, Spell spell, TimeSpan cooldown)
    {
        var durationMs = ClampDurationMs(cooldown);
        if (caster == null || spell == null || durationMs == 0u)
        {
            return false;
        }

        var spellId = GetSpellRegistryId(spell);
        if (spellId == UnknownSpellId)
        {
            return false;
        }

        return SendCooldown(caster, CooldownCategory.Spell, spellId, durationMs, durationMs);
    }

    public static bool SendGlobalSpellRecoveryCooldown(Mobile caster, TimeSpan cooldown)
    {
        var durationMs = ClampDurationMs(cooldown);
        if (caster == null || durationMs == 0u)
        {
            return false;
        }

        return SendCooldown(caster, CooldownCategory.Spell, GlobalSpellCooldownId, durationMs, durationMs);
    }

    public static bool SendWeaponAbilityCooldown(Mobile from, WeaponAbility ability, TimeSpan cooldown)
    {
        var durationMs = ClampDurationMs(cooldown);
        if (from == null || durationMs == 0u)
        {
            return false;
        }

        var abilityId = WeaponAbility.GetAbilityId(ability);
        return SendCooldown(from, CooldownCategory.Ability, abilityId, durationMs, durationMs);
    }

    public static bool SendSpecialMoveCooldown(Mobile from, SpecialMove move, TimeSpan cooldown)
    {
        var durationMs = ClampDurationMs(cooldown);
        if (from == null || move == null || durationMs == 0u)
        {
            return false;
        }

        var moveId = GetSpecialMoveId(move);
        if (moveId == UnknownSpellId)
        {
            return false;
        }

        return SendCooldown(from, CooldownCategory.Ability, moveId, durationMs, durationMs);
    }

    public static bool SendPotionCooldown(Mobile from, PotionEffect potionEffect, TimeSpan cooldown)
    {
        var durationMs = ClampDurationMs(cooldown);
        if (from == null || durationMs == 0u)
        {
            return false;
        }

        return SendCooldown(from, CooldownCategory.Potion, (ushort)potionEffect, durationMs, durationMs);
    }
}
