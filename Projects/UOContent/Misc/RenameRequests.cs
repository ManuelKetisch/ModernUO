using System;
using Server.Mobiles;

namespace Server.Misc;

public static class RenameRequests
{
    internal const int PetRange = 12;

    internal static bool CanRenamePet(Mobile from, BaseCreature pet) =>
        from is { Alive: true, Deleted: false } && pet is { Deleted: false, Controlled: true, Summoned: false } &&
        pet.ControlMaster == from && from.InRange(pet, PetRange) && from.CanSee(pet) && pet.CanBeRenamedBy(from);

    public static void RenameRequest(Mobile from, Mobile targ, string name)
    {
        if (!from.CanSee(targ) || !from.InRange(targ, PetRange) || !targ.CanBeRenamedBy(from) ||
            (targ is BaseCreature pet && pet.ControlMaster == from && !CanRenamePet(from, pet)))
        {
            return;
        }

        if (ApplyName(from, targ, name) is { } error)
        {
            from.SendMessage(error);
        }
    }

    internal static string ApplyName(Mobile from, Mobile targ, string name)
    {
        var span = name.AsSpan().Trim();

        if (NameVerification.ValidatePetName(span))
        {
            // Pet ~1_OLDPETNAME~ renamed to ~2_NEWPETNAME~.
            from.SendLocalizedMessage(1072623, $"{targ.Name}\t{span}");
            targ.Name = span.ToString();
            return null;
        }

        return span.IndexOfAny(ProfanityProtection.DisallowedSearchValues) != -1
            ? "Choose a different name."
            : "Choose a name using 1 to 16 letters.";
    }
}
