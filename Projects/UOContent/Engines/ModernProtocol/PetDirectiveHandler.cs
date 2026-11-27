using System;
using System.Buffers;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.ModernProtocol;

/// <summary>
/// Bidirectional <c>0x09 PetDirective</c> handler and authoritative sync emitter (ADR-002 §3.3, §4.5).
/// Enforces ownership, range, and valid directive values on <c>C -&gt; S</c>, strictly ignores client-supplied
/// <c>roleState</c>, and pushes authoritative updates on post-<c>Welcome</c> negotiation, control-master
/// transitions, and level-10 combat-role unlock/changes.
/// </summary>
public static class PetDirectiveHandler
{
    public const int PayloadSize = 10;
    public const int PacketLength = ModernProtocolPackets.EnvelopeHeaderSize + PayloadSize;
    public const int ControlRange = 18;

    /// <summary>
    /// Server-to-client sentinel <c>directive</c> byte indicating that the pet was released,
    /// deleted, or transferred away so clients prune it immediately. Rejected on <c>C -&gt; S</c>.
    /// </summary>
    public const byte RevokeDirectiveSentinel = 0xFF;

    public const byte RoleStateLocked = BaseCreature.PetRoleLockedState;

    private static bool _controlMasterSubscribed;

    [CallPriority(12)]
    public static void Configure() => RegisterHandlers();

    internal static void RegisterHandlers()
    {
        ModernProtocolRouter.RegisterHandler(
            ModernProtocolPackets.OpPetDirective,
            ModernClientCaps.Cap_PetDirective,
            HandleIncoming
        );

        // Unregister before adding so repeated registrations in isolated test scopes never duplicate callbacks.
        ModernProtocolRouter.UnregisterNegotiatedHandler(ModernClientCaps.Cap_PetDirective, OnClientNegotiated);
        ModernProtocolRouter.RegisterNegotiatedHandler(ModernClientCaps.Cap_PetDirective, OnClientNegotiated);

        if (!_controlMasterSubscribed)
        {
            CreatureEvents.ControlMasterChangedEvent += OnControlMasterChanged;
            _controlMasterSubscribed = true;
        }
    }

    /// <summary>
    /// Writes the exact 10-byte big-endian <c>0x09 PetDirective</c> payload into <paramref name="writer"/>.
    /// </summary>
    public static void WritePayload(
        ref SpanWriter writer,
        Serial petSerial,
        byte directive,
        Serial targetSerial,
        byte roleState
    )
    {
        writer.Write(petSerial.Value);
        writer.Write(directive);
        writer.Write(targetSerial.Value);
        writer.Write(roleState);
    }

    /// <summary>
    /// Writes a complete 15-byte <c>[0xF0][0x00 0x0F][0xB0][0x09][10 B payload]</c> wire frame.
    /// </summary>
    public static void WriteFrame(
        ref SpanWriter writer,
        Serial petSerial,
        byte directive,
        Serial targetSerial,
        byte roleState
    )
    {
        ModernProtocolPackets.WriteEnvelopeHeader(
            ref writer,
            ModernProtocolPackets.OpPetDirective,
            PayloadSize
        );
        WritePayload(ref writer, petSerial, directive, targetSerial, roleState);
    }

    /// <summary>
    /// Reads an exact 10-byte <c>0x09 PetDirective</c> payload positioned immediately after the opcode byte.
    /// Rejects truncated or trailing-byte payloads.
    /// </summary>
    public static bool TryReadPayload(
        ref SpanReader reader,
        out Serial petSerial,
        out byte directive,
        out Serial targetSerial,
        out byte roleState
    )
    {
        if (reader.Remaining != PayloadSize)
        {
            petSerial = Serial.Zero;
            directive = 0;
            targetSerial = Serial.Zero;
            roleState = RoleStateLocked;
            return false;
        }

        petSerial = (Serial)reader.ReadUInt32();
        directive = reader.ReadByte();
        targetSerial = (Serial)reader.ReadUInt32();
        roleState = reader.ReadByte();
        return true;
    }

    /// <summary>
    /// Pushes an authoritative <c>S -&gt; C 0x09 PetDirective</c> snapshot for <paramref name="pet"/>
    /// to <paramref name="ns"/> if <see cref="ModernClientCaps.Cap_PetDirective"/> is enabled.
    /// </summary>
    public static bool SendDirectiveSync(NetState ns, BaseCreature pet)
    {
        if (ns == null || pet == null || pet.Deleted || !pet.Controlled)
        {
            return false;
        }

        var targetSerial = ResolveWireTargetSerial(pet);
        var directive = (byte)pet.TacticalDirective;
        var roleState = pet.AuthoritativePetRoleState;

        Span<byte> payload = stackalloc byte[PayloadSize];
        var writer = new SpanWriter(payload);
        WritePayload(ref writer, pet.Serial, directive, targetSerial, roleState);

        return ModernProtocolPackets.TrySendFrame(
            ns,
            ModernClientCaps.Cap_PetDirective,
            ModernProtocolPackets.OpPetDirective,
            writer.Span
        );
    }

    /// <summary>
    /// Pushes an authoritative <c>S -&gt; C 0x09</c> revocation (<c>directive = 0xFF</c>) so the client
    /// removes a released, deleted, or transferred companion from its HUD immediately.
    /// </summary>
    public static bool SendDirectiveRevoke(NetState ns, Serial petSerial)
    {
        if (ns == null || petSerial == Serial.Zero)
        {
            return false;
        }

        Span<byte> payload = stackalloc byte[PayloadSize];
        var writer = new SpanWriter(payload);
        WritePayload(ref writer, petSerial, RevokeDirectiveSentinel, Serial.Zero, RoleStateLocked);

        return ModernProtocolPackets.TrySendFrame(
            ns,
            ModernClientCaps.Cap_PetDirective,
            ModernProtocolPackets.OpPetDirective,
            writer.Span
        );
    }

    private static Serial ResolveWireTargetSerial(BaseCreature pet)
    {
        if (pet.TacticalDirective == PetTacticalDirective.Passive)
        {
            return Serial.Zero;
        }

        var tactical = pet.TacticalTarget;
        if (tactical is { Deleted: false, Alive: true } && tactical.Map == pet.Map)
        {
            return tactical.Serial;
        }

        var combatant = pet.Combatant;
        if (combatant is { Deleted: false, Alive: true } && combatant.Map == pet.Map)
        {
            return combatant.Serial;
        }

        return Serial.Zero;
    }

    private static void HandleIncoming(NetState ns, ModernClientCaps caps, SpanReader reader)
    {
        _ = caps;

        if (ns?.Mobile is not { Alive: true, Deleted: false } from)
        {
            return;
        }

        if (!TryReadPayload(
                ref reader,
                out var petSerial,
                out var rawDirective,
                out var targetSerial,
                out var clientRoleState
            ))
        {
            return;
        }

        // Server is the sole authority on PetCombatRole unlock/selection; client roleState is ignored.
        _ = clientRoleState;

        if (rawDirective > (byte)PetTacticalDirective.TauntHold)
        {
            return;
        }

        if (World.FindMobile(petSerial) is not BaseCreature pet || pet.Deleted || !pet.Alive || pet.IsDeadPet ||
            !pet.Controlled)
        {
            return;
        }

        if (pet.ControlMaster != from)
        {
            return;
        }

        if (from.Map == null || from.Map == Map.Internal || from.Map != pet.Map ||
            !from.InRange(pet.Location, ControlRange))
        {
            return;
        }

        Mobile target = null;
        if (targetSerial != Serial.Zero)
        {
            var candidate = World.FindMobile(targetSerial);
            if (IsValidDirectiveTarget(from, pet, candidate))
            {
                target = candidate;
            }
        }

        pet.TrySetTacticalDirective(from, (PetTacticalDirective)rawDirective, target, false);
    }

    private static bool IsValidDirectiveTarget(Mobile owner, BaseCreature pet, Mobile candidate)
    {
        if (candidate == null || candidate.Deleted || !candidate.Alive || candidate.IsDeadBondedPet)
        {
            return false;
        }

        if (candidate == owner || candidate == pet)
        {
            return false;
        }

        if (candidate is BaseCreature bc && bc.ControlMaster == owner)
        {
            return false;
        }

        return candidate.Map == pet.Map &&
               owner.CanSee(candidate) &&
               pet.CanSee(candidate) &&
               pet.InRange(candidate, Math.Max(ControlRange, pet.RangePerception * 2));
    }

    private static void OnClientNegotiated(NetState ns, ModernClientCaps caps)
    {
        _ = caps;

        if (ns?.Mobile is not PlayerMobile { Deleted: false } pm)
        {
            return;
        }

        var followers = pm.AllFollowers;
        if (followers == null || followers.Count == 0)
        {
            return;
        }

        foreach (var follower in followers)
        {
            if (follower is BaseCreature { Deleted: false, Controlled: true, IsStabled: false } pet &&
                pet.ControlMaster == pm && pet.Map != null && pet.Map != Map.Internal)
            {
                SendDirectiveSync(ns, pet);
            }
        }
    }

    private static void OnControlMasterChanged(BaseCreature pet, Mobile oldMaster, Mobile newMaster)
    {
        if (pet == null)
        {
            return;
        }

        if (oldMaster != null && oldMaster != newMaster && oldMaster.NetState is { } oldNs)
        {
            SendDirectiveRevoke(oldNs, pet.Serial);
        }

        if (newMaster != null && !pet.Deleted && pet.Controlled && newMaster.NetState is { } newNs)
        {
            SendDirectiveSync(newNs, pet);
        }
    }
}
