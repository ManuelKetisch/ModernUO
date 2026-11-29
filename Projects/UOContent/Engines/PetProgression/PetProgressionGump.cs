using Server.Engines.BioEngineering;
using Server.Engines.PetBreeding;
using Server.Gumps;
using Server.Misc;
using Server.Network;

namespace Server.Mobiles;

internal enum PetProfileTab
{
    Overview,
    Combat,
    Skills,
    Training,
    Care,
    Gear
}

internal sealed partial class PetProgressionGump(
    BaseCreature pet, PetProfileTab tab = PetProfileTab.Overview, int listPage = 0
) : DynamicGump(68, 48)
{
    private const int Width = 652;
    private const int Height = 468;
    private const int BodyTop = 183;
    private const int Left = 24;
    private const int Right = 331;
    private const int TextHue = 0x481;
    private const int MutedHue = 0x555;
    private const int AccentHue = 0x35;
    private const int GoodHue = 0x44;
    private const int AlertHue = 0x22;
    private const int BreedButton = 101;
    private const int PauseButton = 102;
    private const int CombatRoleButton = 103;
    private const int BioDetailsButton = 104;
    private const int RefreshButton = 105;
    private const int PreviousListButton = 106;
    private const int NextListButton = 107;
    private const int RenameButton = 108;
    private const int FirstTabButton = 120;
    private static readonly string[] _tabs = ["Overview", "Combat", "Skills", "Training", "Care", "Gear"];

    private static readonly (PetTrainingStat Stat, string Label)[] _stats =
    [
        (PetTrainingStat.Hits, "Hit points"),
        (PetTrainingStat.Stamina, "Stamina"),
        (PetTrainingStat.Mana, "Mana"),
        (PetTrainingStat.PhysicalResistance, "Physical resist"),
        (PetTrainingStat.FireResistance, "Fire resist"),
        (PetTrainingStat.ColdResistance, "Cold resist"),
        (PetTrainingStat.PoisonResistance, "Poison resist"),
        (PetTrainingStat.EnergyResistance, "Energy resist"),
        (PetTrainingStat.MinimumDamage, "Minimum damage"),
        (PetTrainingStat.MaximumDamage, "Maximum damage"),
        (PetTrainingStat.Armor, "Armor"),
        (PetTrainingStat.Strength, "Strength"),
        (PetTrainingStat.Dexterity, "Dexterity"),
        (PetTrainingStat.Intelligence, "Intelligence")
    ];

    public override bool Singleton => true;

    private int _shownListPage;

    public static void DisplayTo(
        Mobile from, BaseCreature pet, PetProfileTab tab = PetProfileTab.Overview, int listPage = 0
    )
    {
        if (from?.NetState == null || !pet.CanInspectPetProfile(from))
        {
            return;
        }

        from.SendGump(new PetProgressionGump(pet, tab, listPage));
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        builder.AddPage();
        builder.AddBackground(0, 0, Width, Height, 9270);
        builder.AddAlphaRegion(12, 12, Width - 24, Height - 24);

        builder.AddLabelCropped(Left, 20, 460, 22, AccentHue, pet.Name ?? "Companion");
        builder.AddLabel(522, 20, MutedHue, "Pet profile");

        var progress = pet.Summoned
            ? "Summoned companion"
            : $"Level {pet.PetLevel} / {pet.PetMaxLevel}   ·   Generation {pet.PetGeneration}   ·   {(pet.PetFemale ? "Female" : "Male")}";
        builder.AddLabel(Left, 47, TextHue, progress);
        if (!pet.Summoned)
        {
            builder.AddLabel(343, 47, MutedHue, "Loyalty");
            builder.AddHtmlLocalized(407, 47, 166, 22, pet.LoyaltyRatingCliloc, 0x7FFF);
            builder.AddLabel(576, 47, TextHue, $"{pet.Loyalty} / {BaseCreature.MaxLoyalty}");
        }

        for (var i = 0; i < _tabs.Length; i++)
        {
            var x = Left + 100 * i;
            var selected = i == (int)tab;
            if (selected)
            {
                builder.AddImageTiled(x, 99, 93, 3, 9752);
            }
            else
            {
                builder.AddButton(x, 75, 4005, 4007, FirstTabButton + i);
            }

            builder.AddLabel(x + 31, 75, selected ? AccentHue : TextHue, _tabs[i]);
        }

        DrawVital(ref builder, Left, "Health", pet.Hits, pet.HitsMax);
        DrawVital(ref builder, 227, "Stamina", pet.Stam, pet.StamMax);
        DrawVital(ref builder, 430, "Mana", pet.Mana, pet.ManaMax);

        switch (tab)
        {
            case PetProfileTab.Overview: DrawOverview(ref builder); break;
            case PetProfileTab.Combat:   DrawCombat(ref builder); break;
            case PetProfileTab.Skills:   DrawSkills(ref builder); break;
            case PetProfileTab.Training: DrawTraining(ref builder); break;
            case PetProfileTab.Care:     DrawCare(ref builder); break;
            case PetProfileTab.Gear:     DrawGear(ref builder); break;
        }

        builder.AddLabel(Left, 432, MutedHue, $"Snapshot {Core.Now:HH:mm:ss} UTC");
        if (RenameRequests.CanRenamePet(pet.ControlMaster, pet))
        {
            AddAction(ref builder, 337, 432, RenameButton, "Rename pet");
        }
        AddAction(ref builder, 498, 432, RefreshButton, "Refresh values");
    }

    private void DrawTraining(ref DynamicGumpBuilder builder)
    {
        var canTrain = pet.CanManagePetProgression(pet.ControlMaster);
        if (!canTrain)
        {
            builder.AddLabel(Left, BodyTop, MutedHue, "Training is unavailable for this companion.");
            return;
        }

        builder.AddLabel(Left, BodyTop, AccentHue, $"Ability points   {pet.PetAbilityPoints:N0}");
        builder.AddLabel(Right, BodyTop, MutedHue, "Choose an increase to preview its cost.");

        foreach (var x in new[] { Left, Right })
        {
            builder.AddLabel(x, BodyTop + 28, MutedHue, "Attribute");
            builder.AddLabel(x + 122, BodyTop + 28, MutedHue, "Value / cap");
            builder.AddLabel(x + 211, BodyTop + 28, MutedHue, "+1");
            builder.AddLabel(x + 252, BodyTop + 28, MutedHue, "+10");
        }

        for (var i = 0; i < _stats.Length; i++)
        {
            var (stat, label) = _stats[i];
            var (value, cap, unlock) = pet.GetPetTrainingStat(stat);
            var x = i < 7 ? Left : Right;
            var y = BodyTop + 51 + i % 7 * 25;
            builder.AddLabel(x, y, TextHue, label);
            builder.AddLabel(x + 122, y, TextHue, $"{value} / {cap}");

            if (pet.PetLevel < unlock)
            {
                var aboveCap = pet.PetMaxLevel < unlock;
                if (aboveCap)
                {
                    builder.AddLabel(x + 211, y, AlertHue, $"Lv {unlock} > cap");
                }
                else
                {
                    builder.AddLabel(x + 211, y, MutedHue, $"Unlocks at {unlock}");
                }
            }
            else if (value < cap && pet.PetAbilityPoints > 0)
            {
                builder.AddButton(x + 211, y, 4005, 4007, i * 2 + 1);
                builder.AddButton(x + 252, y, 4005, 4007, i * 2 + 2);
            }
        }
    }

    private bool CanBreed(Mobile from) =>
        from is PlayerMobile player && pet.Tamable && pet.CanManagePetProgression(from) &&
        PetBreedingSystem.CheckParent(player, pet, null, Core.Now) == null;

    public override void OnResponse(NetState sender, in RelayInfo info)
    {
        var from = sender.Mobile;
        if (!pet.CanInspectPetProfile(from))
        {
            return;
        }

        var button = info.ButtonID;
        if (button >= FirstTabButton && button < FirstTabButton + _tabs.Length)
        {
            DisplayTo(from, pet, (PetProfileTab)(button - FirstTabButton));
            return;
        }

        switch (button)
        {
            case RefreshButton:
                DisplayTo(from, pet, tab, _shownListPage);
                return;
            case PreviousListButton when tab is PetProfileTab.Skills or PetProfileTab.Gear:
                DisplayTo(from, pet, tab, _shownListPage - 1);
                return;
            case NextListButton when tab is PetProfileTab.Skills or PetProfileTab.Gear:
                DisplayTo(from, pet, tab, _shownListPage + 1);
                return;
            case RenameButton:
                PetRenameGump.DisplayTo(from, pet, tab, _shownListPage);
                return;
            case BioDetailsButton when tab == PetProfileTab.Gear && pet is BioConstruct bio:
                if (!bio.TryOpenSheet(from))
                {
                    DisplayTo(from, pet, tab, _shownListPage);
                }
                return;
        }

        if (!pet.CanManagePetProgression(from))
        {
            return;
        }

        switch (button)
        {
            case BreedButton when from is PlayerMobile player && CanBreed(player):
                PetBreedingSelection.Start(player, PetBreedingSystem.FindNearbyTrainer(player), pet);
                return;
            case CombatRoleButton when pet.PetLevel >= BaseCreature.PetCombatRoleLevel:
                PetCombatRoleGump.DisplayTo(from, pet);
                return;
            case PauseButton when pet.CanPausePetAtBreedingLimit:
                pet.TrySetPetBreedingPause(from, !pet.PetBreedingPauseEnabled);
                DisplayTo(from, pet, PetProfileTab.Care);
                return;
        }

        if (button < 1 || button > _stats.Length * 2)
        {
            return;
        }

        var index = info.ButtonID - 1;
        var (stat, label) = _stats[index / 2];
        var amount = index % 2 == 0 ? 1 : 10;
        if (PetAbilitySpendQuote.TryCreate(pet, from, stat, amount, out var quote))
        {
            from.SendGump(new ConfirmSpendGump(pet, from, label, quote));
        }
        else
        {
            DisplayTo(from, pet, PetProfileTab.Training);
        }
    }

    internal sealed class ConfirmSpendGump(
        BaseCreature pet, Mobile owner, string label, PetAbilitySpendQuote quote
    ) : DynamicGump(90, 85)
    {
        public override bool Singleton => true;

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 355, 160, 9270);
            builder.AddAlphaRegion(12, 12, 331, 136);
            builder.AddLabel(24, 19, TextHue, $"Raise {label.ToLowerInvariant()}");
            builder.AddLabel(24, 47, TextHue, $"{quote.Current} → {quote.Result}   (cap {quote.Cap})");
            builder.AddLabel(24, 75, TextHue, $"Spend {quote.Cost} of {quote.PointsBefore} ability points");
            builder.AddButton(24, 110, 4005, 4007, 1);
            builder.AddLabel(59, 110, TextHue, "Apply");
            builder.AddButton(178, 110, 4017, 4019, 0);
            builder.AddLabel(214, 110, TextHue, "Back");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != owner)
            {
                return;
            }

            if (info.ButtonID == 1)
            {
                if (PetAbilitySpendQuote.TryCreate(pet, owner, quote.Stat, quote.Requested, out var current) &&
                    current == quote)
                {
                    pet.TrySpendPetAbilityPoints(owner, quote.Stat, quote.Requested);
                }
                else
                {
                    owner.SendMessage("Your pet's training changed. Review the new values.");
                }
            }

            DisplayTo(owner, pet, PetProfileTab.Training);
        }
    }
}
