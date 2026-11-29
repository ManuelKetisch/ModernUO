using System;
using Server.Gumps;
using Server.Misc;
using Server.Network;

namespace Server.Mobiles;

internal sealed class PetRenameGump(
    BaseCreature pet, Mobile owner, PetProfileTab? returnTab, int listPage, string draft, string error
) : DynamicGump(100, 76)
{
    internal const int NameLimit = 16;
    internal const int MenuCliloc = 3006098;
    private const int ApplyButton = 1;
    private const int NameEntry = 0;
    private const int TextHue = 0x481;

    public override bool Singleton => true;

    internal static void DisplayTo(
        Mobile from, BaseCreature pet, PetProfileTab? returnTab = null, int listPage = 0
    )
    {
        if (from?.NetState == null)
        {
            return;
        }

        if (!RenameRequests.CanRenamePet(from, pet))
        {
            from.SendMessage(pet.Summoned ? "Summoned creatures cannot be renamed." : "Move closer to a pet you own to rename it.");
            return;
        }

        var name = pet.Name;
        var initial = NameVerification.ValidatePetName(name.AsSpan()) ? name : "";
        from.SendGump(new PetRenameGump(pet, from, returnTab, listPage, initial, null));
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        builder.AddPage();
        builder.AddBackground(0, 0, 410, 220, 9270);
        builder.AddAlphaRegion(12, 12, 386, 196);
        builder.AddLabel(24, 20, 0x35, "Rename pet");
        builder.AddLabelCropped(24, 47, 360, 21, TextHue, $"Current name   {pet.Name}");
        builder.AddLabel(24, 79, 0x555, "New name");
        builder.AddImageTiled(24, 104, 360, 32, 2624);
        builder.AddAlphaRegion(24, 104, 360, 32);
        builder.AddTextEntryLimited(32, 110, 342, 23, TextHue, NameEntry, draft, NameLimit);
        builder.AddLabel(24, 143, error == null ? 0x555 : 0x22, error ?? "Use 1 to 16 letters.");
        builder.AddButton(24, 176, 4005, 4007, ApplyButton);
        builder.AddLabel(59, 176, TextHue, "Save name");
        builder.AddButton(234, 176, 4017, 4019, 0);
        builder.AddLabel(269, 176, TextHue, "Cancel");
    }

    public override void OnResponse(NetState sender, in RelayInfo info)
    {
        var from = sender.Mobile;
        if (from != owner)
        {
            return;
        }

        if (info.ButtonID == ApplyButton)
        {
            if (!RenameRequests.CanRenamePet(from, pet))
            {
                from.SendMessage("Move closer to a pet you own to rename it.");
                return;
            }

            var name = info.GetTextEntry(NameEntry) ?? "";
            if (RenameRequests.ApplyName(from, pet, name) is { } validationError)
            {
                var draftName = name.Length <= NameLimit ? name : "";
                from.SendGump(new PetRenameGump(pet, owner, returnTab, listPage, draftName, validationError));
                return;
            }
        }

        if (returnTab is { } tab && info.ButtonID is 0 or ApplyButton)
        {
            PetProgressionGump.DisplayTo(from, pet, tab, listPage);
        }
    }
}
