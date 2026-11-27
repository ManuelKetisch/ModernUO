using System;
using Server.Engines.ModernProtocol;
using Server.Items;

namespace Server.Mobiles;

internal enum PetCombatRole
{
    None,
    Guardian,
    Striker,
    Scout
}

/// <summary>
/// Canonical <c>0x09 PetDirective</c> tactical AI stance persisted in unused
/// <see cref="BaseCreature.PetTrainingOptions"/> bits <c>0x0E00</c> without a save schema bump.
/// </summary>
public enum PetTacticalDirective : byte
{
    Aggressive = 0,
    Defensive = 1,
    Passive = 2,
    DodgeTelegraph = 3,
    TauntHold = 4
}

public partial class BaseCreature
{
    private const int PetCombatRoleMask = 0xF;
    internal const int PetDirectiveMask = 0x0E00;
    internal const int PetDirectiveShift = 9;
    internal const int PetCombatRoleLevel = 10;
    internal const byte PetRoleLockedState = 0xFF;
    private static readonly TimeSpan _roleInterval = TimeSpan.FromSeconds(10);
    private DateTime _petRoleReadyAt;
    private Mobile _tacticalTarget;

    internal PetCombatRole PetRole => (PetCombatRole)(PetTrainingOptions & PetCombatRoleMask);

    /// <summary>
    /// Tactical AI directive active for all controlled pets from level 1.
    /// Stored in <c>PetTrainingOptions</c> bits <c>9..11</c> (<c>0x0E00</c>) so existing saves default to
    /// <see cref="PetTacticalDirective.Aggressive"/> without bumping serialization version.
    /// </summary>
    public PetTacticalDirective TacticalDirective
    {
        get
        {
            var raw = (PetTrainingOptions & PetDirectiveMask) >> PetDirectiveShift;
            return raw is >= 0 and <= (int)PetTacticalDirective.TauntHold
                ? (PetTacticalDirective)raw
                : PetTacticalDirective.Aggressive;
        }
        set
        {
            var clamped = value <= PetTacticalDirective.TauntHold
                ? (int)value
                : (int)PetTacticalDirective.Aggressive;
            PetTrainingOptions = (PetTrainingOptions & ~PetDirectiveMask) | ((clamped << PetDirectiveShift) & PetDirectiveMask);
        }
    }

    /// <summary>
    /// Server-authoritative <c>0x09</c> <c>roleState</c>: <c>0xFF</c> while below level 10,
    /// otherwise the pet's unlocked <see cref="PetCombatRole"/> enum byte.
    /// </summary>
    public byte AuthoritativePetRoleState =>
        PetLevel < PetCombatRoleLevel ? PetRoleLockedState : (byte)PetRole;

    internal Mobile TacticalTarget
    {
        get => _tacticalTarget;
        set => _tacticalTarget = value;
    }

    public static string GetTacticalDirectiveName(PetTacticalDirective directive) =>
        directive switch
        {
            PetTacticalDirective.Aggressive => "Aggressive",
            PetTacticalDirective.Defensive => "Defensive",
            PetTacticalDirective.Passive => "Passive",
            PetTacticalDirective.DodgeTelegraph => "Dodge Telegraph",
            PetTacticalDirective.TauntHold => "Taunt Hold",
            _ => "Aggressive"
        };

    internal bool TrySetTacticalDirective(
        Mobile owner,
        PetTacticalDirective directive,
        Mobile target = null,
        bool notifyOwner = true
    )
    {
        if (owner is not { Alive: true, Deleted: false } || Deleted || !Alive || IsDeadPet ||
            !Controlled || ControlMaster != owner)
        {
            return false;
        }

        if (directive > PetTacticalDirective.TauntHold)
        {
            return false;
        }

        if (Map == null || Map == Map.Internal || owner.Map != Map ||
            !owner.InRange(Location, PetDirectiveHandler.ControlRange))
        {
            return false;
        }

        TacticalDirective = directive;

        if (AIObject != null)
        {
            AIObject.OnTacticalDirectiveChanged(directive, target);
        }
        else if (directive == PetTacticalDirective.Passive)
        {
            _tacticalTarget = null;
            FocusMob = null;
            Warmode = false;
            Combatant = null;
        }
        else
        {
            _tacticalTarget = target;
        }

        if (notifyOwner)
        {
            var label = GetTacticalDirectiveName(directive);
            owner.SendMessage($"{Name} directive set to {label}.");
        }

        PetDirectiveHandler.SendDirectiveSync(owner.NetState, this);
        return true;
    }

    internal bool TryChoosePetCombatRole(Mobile owner, PetCombatRole role)
    {
        if (role is < PetCombatRole.Guardian or > PetCombatRole.Scout ||
            !CanManagePetProgression(owner) || PetLevel < PetCombatRoleLevel)
        {
            return false;
        }

        if (Combatant is { Alive: true, Deleted: false } || owner.Combatant is { Alive: true, Deleted: false })
        {
            owner.SendMessage("Finish the fight before changing your pet's role.");
            return false;
        }

        PetTrainingOptions = (PetTrainingOptions & ~PetCombatRoleMask) | (int)role;
        owner.SendMessage($"{Name} is now a {role}.");
        PetDirectiveHandler.SendDirectiveSync(owner.NetState, this);
        return true;
    }

    internal void OnPetRoleHit(BaseCreature defender, int actualDamage)
    {
        if (actualDamage <= 0 || !CanProgressAsPet || PetRole == PetCombatRole.None ||
            defender is not { Alive: true, Deleted: false, Player: false, Controlled: false, Summoned: false, IsDeadPet: false }
            || defender.Master != null || defender.IsInvulnerable || defender is BaseVendor || defender.Map != Map ||
            ControlMaster is not PlayerMobile { Alive: true, Deleted: false } owner || owner.Map != Map ||
            !owner.InRange(this, PetInteractionRange) || Core.Now < _petRoleReadyAt)
        {
            return;
        }

        // Arm the cooldown before an effect can cause another damage callback.
        var now = Core.Now;
        _petRoleReadyAt = now + _roleInterval;
        var activated = PetRole switch
        {
            PetCombatRole.Guardian => GuardOwner(owner, defender),
            PetCombatRole.Striker  => StrikeAgain(owner, defender, actualDamage),
            PetCombatRole.Scout    => SlowOpponent(owner, defender),
            _                      => false
        };

        if (!activated)
        {
            _petRoleReadyAt = now;
        }
    }

    private bool GuardOwner(PlayerMobile owner, BaseCreature defender)
    {
        if (!owner.InRange(this, 2) || !InLOS(owner) || owner.Hits >= owner.HitsMax ||
            defender.Combatant != owner || owner.Poisoned || MortalStrike.IsWounded(owner))
        {
            return false;
        }

        owner.Heal(8, this, false);
        owner.SendMessage($"{Name} protects you and restores some health.");
        return true;
    }

    private bool StrikeAgain(PlayerMobile owner, BaseCreature defender, int actualDamage)
    {
        if (!CanBeHarmful(defender, false))
        {
            return false;
        }

        AOS.Damage(defender, this, Math.Clamp(actualDamage / 4, 2, 10), 100, 0, 0, 0, 0);
        owner.SendMessage($"{Name} lands a follow-up strike.");
        return true;
    }

    private bool SlowOpponent(PlayerMobile owner, BaseCreature defender)
    {
        if (!CanBeHarmful(defender, false) || defender.Stam <= 0)
        {
            return false;
        }

        defender.Stam = Math.Max(0, defender.Stam - Math.Clamp(defender.StamMax / 10, 8, 25));
        owner.SendMessage($"{Name} tires the opposing creature.");
        return true;
    }
}
