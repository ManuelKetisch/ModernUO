using System;
using System.Collections.Generic;
using Server.Engines.BioEngineering;
using Server.Engines.PetBreeding;
using Server.Gumps;
using Server.Items;

namespace Server.Mobiles;

internal sealed partial class PetProgressionGump
{
    private const int ColumnWidth = 296;
    private const int ListRowsPerColumn = 9;
    private const int ListPageSize = ListRowsPerColumn * 2;

    private static readonly (FoodType Food, string Name)[] _foods =
    [
        (FoodType.Meat, "Meat"),
        (FoodType.FruitsAndVeggies, "Fruit and vegetables"),
        (FoodType.GrainsAndHay, "Grain and hay"),
        (FoodType.Fish, "Fish"),
        (FoodType.Eggs, "Eggs"),
        (FoodType.Gold, "Gold"),
        (FoodType.Leather, "Leather"),
        (FoodType.Metal, "Metal")
    ];

    private static void DrawVital(ref DynamicGumpBuilder builder, int x, string label, int current, int maximum)
    {
        builder.AddImageTiled(x, 112, 193, 56, 2624);
        builder.AddAlphaRegion(x, 112, 193, 56);
        builder.AddLabel(x + 9, 119, MutedHue, label);
        builder.AddLabel(x + 84, 119, TextHue, $"{current:N0} / {maximum:N0}");
        DrawMeter(ref builder, x + 10, 148, 173, current, maximum);
    }

    private static void DrawMeter(
        ref DynamicGumpBuilder builder, int x, int y, int width, int current, int maximum
    )
    {
        builder.AddImageTiled(x, y, width, 8, 9354);
        if (current > 0 && maximum > 0)
        {
            var fill = Math.Max(1, (int)(width * Math.Min(1.0, (double)current / maximum)));
            builder.AddImageTiled(x, y, fill, 8, 9752);
        }
    }

    private static void AddAction(ref DynamicGumpBuilder builder, int x, int y, int id, string label)
    {
        builder.AddButton(x, y, 4005, 4007, id);
        builder.AddLabel(x + 34, y, TextHue, label);
    }

    private static void AddValue(
        ref DynamicGumpBuilder builder, int x, int y, string label, string value, int hue = TextHue
    )
    {
        builder.AddLabel(x, y, MutedHue, label);
        builder.AddLabelCropped(x + 124, y, ColumnWidth - 124, 21, hue, value);
    }

    private void DrawOverview(ref DynamicGumpBuilder builder)
    {
        builder.AddLabel(Left, BodyTop, AccentHue, "Progression");
        builder.AddLabel(Right, BodyTop, AccentHue, "Companion status");

        var y = BodyTop + 27;
        if (!pet.Summoned)
        {
            AddValue(ref builder, Left, y, "Ability points", $"{pet.PetAbilityPoints:N0}");
            y += 24;

            var next = pet.PetExperienceForNextLevel;
            if (next > 0)
            {
                AddValue(ref builder, Left, y, "Experience", $"{pet.PetExperience:N0} / {next:N0}");
                DrawMeter(ref builder, Left, y + 24, 280, pet.PetExperience, next);
                builder.AddLabel(Left, y + 38, MutedHue,
                    $"{Math.Max(0, next - pet.PetExperience):N0} XP to level {pet.PetLevel + 1}");
                y += 66;
            }
            else
            {
                var status = pet.CanPausePetAtBreedingLimit && pet.PetBreedingPauseEnabled
                    ? "Paused for breeding"
                    : "Maximum level reached";
                builder.AddLabel(Left, y, MutedHue, status);
                y += 29;
            }

            DrawCombatRole(ref builder, Left, y);
            if (pet.PetRole != PetCombatRole.None)
            {
                builder.AddHtml(Left, y + 24, ColumnWidth, 42,
                    PetCombatRoleGump.Describe(pet.PetRole), color: "#E2DFD5");
            }
            DrawNextTrainingUnlock(ref builder);
        }
        else if (pet.PetSummonRemaining > TimeSpan.Zero)
        {
            AddValue(ref builder, Left, y, "Summon expires", $"In {FormatTime(pet.PetSummonRemaining)}");
        }
        else
        {
            builder.AddLabel(Left, y, MutedHue, "Summoned companions cannot train.");
        }

        y = BodyTop + 27;
        if (!string.IsNullOrWhiteSpace(pet.DefaultName))
        {
            AddValue(ref builder, Right, y, "Species", pet.DefaultName);
            y += 24;
        }

        AddValue(ref builder, Right, y, "Follower slots", $"{pet.ControlSlots}");
        AddValue(ref builder, Right, y + 24, "Order", pet.ControlOrder == OrderType.None ? "Idle" : $"{pet.ControlOrder}");
        AddValue(ref builder, Right, y + 48, "Bond", pet.IsBonded ? "Bonded" : pet.IsBondable ? "Unbonded" : "Unavailable");
        var conditions = GetConditions();
        builder.AddLabel(Right, y + 72, MutedHue, "Condition");
        builder.AddHtml(Right + 124, y + 72, ColumnWidth - 124, 45, conditions,
            color: conditions == "Normal" ? "#91D795" : "#FFD09A");

        if (pet.Combatant is Mobile target && !target.Deleted && pet.GetMaster()?.CanSee(target) == true)
        {
            AddValue(ref builder, Right, y + 121, "Combat target", target.Name ?? "Unnamed target");
        }

        if (pet is IMount || pet.CanFly)
        {
            AddValue(ref builder, Right, y + 145, "Movement",
                pet is IMount && pet.CanFly ? "Mountable, can fly" : pet is IMount ? "Mountable" : "Can fly");
        }

        if (pet.Backpack is { } pack)
        {
            var weight = pack.MaxWeight == 0 ? $"{pack.TotalWeight}" : $"{pack.TotalWeight} / {pack.MaxWeight}";
            AddValue(ref builder, Right, 402, "Pack weight", $"{weight} stones");
        }
    }

    private void DrawNextTrainingUnlock(ref DynamicGumpBuilder builder)
    {
        var next = pet.PetMaxLevel + 1;
        foreach (var (stat, _) in _stats)
        {
            var unlock = pet.GetPetTrainingStat(stat).Unlock;
            if (unlock > pet.PetLevel)
            {
                next = Math.Min(next, unlock);
            }
        }

        if (next <= pet.PetMaxLevel)
        {
            AddValue(ref builder, Left, 402, "Next stat unlock", $"Level {next}");
        }
    }

    private string GetConditions()
    {
        if (pet.IsDeadPet || !pet.Alive)
        {
            return pet.IsBonded ? "Bonded ghost" : "Dead";
        }

        var conditions = new List<string>(4);
        if (pet.Poison is { } poison)
        {
            conditions.Add($"{poison.Name} poison");
        }

        if (MortalStrike.IsWounded(pet))
        {
            conditions.Add("Mortally wounded");
        }

        if (pet.Paralyzed)
        {
            conditions.Add("Paralyzed");
        }

        if (pet.Frozen)
        {
            conditions.Add("Frozen");
        }

        return conditions.Count == 0 ? "Normal" : string.Join(", ", conditions);
    }

    private void DrawCombat(ref DynamicGumpBuilder builder)
    {
        builder.AddLabel(Left, BodyTop, AccentHue, "Attributes and attacks");
        builder.AddLabel(Right, BodyTop, AccentHue, "Defenses");
        var y = BodyTop + 27;
        AddValue(ref builder, Left, y, "Strength", FormatAttribute(pet.Str, pet.RawStr));
        AddValue(ref builder, Left, y + 23, "Dexterity", FormatAttribute(pet.Dex, pet.RawDex));
        AddValue(ref builder, Left, y + 46, "Intelligence", FormatAttribute(pet.Int, pet.RawInt));
        var (minimum, maximum) = pet.GetPetBaseDamage();
        AddValue(ref builder, Left, y + 69, "Innate damage", $"{minimum}–{maximum}");

        var types = new List<string>(7);
        AddDamageType(types, "Physical", pet.PhysicalDamage);
        AddDamageType(types, "Fire", pet.FireDamage);
        AddDamageType(types, "Cold", pet.ColdDamage);
        AddDamageType(types, "Poison", pet.PoisonDamage);
        AddDamageType(types, "Energy", pet.EnergyDamage);
        AddDamageType(types, "Chaos", pet.ChaosDamage);
        AddDamageType(types, "Direct", pet.DirectDamage);
        builder.AddLabel(Left, y + 96, MutedHue, "Innate damage types");
        var damageTypes = types.Count == 0 ? "Physical 100%" : string.Join("  ·  ", types);
        builder.AddHtml(Left, y + 116, ColumnWidth, 40, damageTypes, color: "#E2DFD5");

        if (pet.HitPoison is { } attackPoison)
        {
            AddValue(ref builder, Left, y + 162, "Attack poison", $"{attackPoison.Name} ({pet.HitPoisonChance:P0})");
        }

        if (pet.Weapon is BaseWeapon weapon && weapon.Parent == pet && weapon.Visible)
        {
            AddValue(ref builder, Left, y + 184, "Equipped weapon", GetItemName(weapon));
        }

        AddValue(ref builder, Right, y, "Physical resist", $"{pet.PhysicalResistance}%");
        AddValue(ref builder, Right, y + 23, "Fire resist", $"{pet.FireResistance}%");
        AddValue(ref builder, Right, y + 46, "Cold resist", $"{pet.ColdResistance}%");
        AddValue(ref builder, Right, y + 69, "Poison resist", $"{pet.PoisonResistance}%");
        AddValue(ref builder, Right, y + 92, "Energy resist", $"{pet.EnergyResistance}%");
        AddValue(ref builder, Right, y + 115, "Innate armor", $"{pet.VirtualArmor}");
        AddValue(ref builder, Right, y + 138, "Barding difficulty", $"{BaseInstrument.GetBaseDifficulty(pet):0.#}");
        if (pet.PoisonImmune is { } immune)
        {
            AddValue(ref builder, Right, y + 161, "Poison immunity", $"Up to {immune.Name}");
        }

        DrawCombatRole(ref builder, Right, y + 190);
    }

    private static string FormatAttribute(int effective, int raw) =>
        effective == raw ? $"{effective}" : $"{effective}  (base {raw})";

    private static void AddDamageType(List<string> types, string label, int percent)
    {
        if (percent > 0)
        {
            types.Add($"{label} {percent}%");
        }
    }

    private void DrawCombatRole(ref DynamicGumpBuilder builder, int x, int y)
    {
        if (pet.PetLevel < BaseCreature.PetCombatRoleLevel)
        {
            AddValue(ref builder, x, y, "Combat role", $"Unlocks at level {BaseCreature.PetCombatRoleLevel}");
        }
        else if (pet.CanManagePetProgression(pet.ControlMaster))
        {
            AddAction(ref builder, x, y, CombatRoleButton,
                pet.PetRole == PetCombatRole.None ? "Choose combat role" : $"Combat role · {pet.PetRole}");
        }
        else
        {
            AddValue(ref builder, x, y, "Combat role", pet.PetRole == PetCombatRole.None ? "Unassigned" : $"{pet.PetRole}");
        }
    }

    private void DrawSkills(ref DynamicGumpBuilder builder)
    {
        var skills = new List<Skill>();
        for (var i = 0; i < pet.Skills.Length; i++)
        {
            var skill = pet.Skills[i];
            if (skill != null && (skill.Base > 0 || skill.Value > 0))
            {
                skills.Add(skill);
            }
        }

        builder.AddLabel(Left, BodyTop, AccentHue, $"Skills with a value   {skills.Count}");
        if (skills.Count == 0)
        {
            builder.AddLabel(Left, BodyTop + 28, MutedHue, "This companion has no skills above zero.");
            return;
        }

        skills.Sort(static (a, b) =>
        {
            var byValue = b.Base.CompareTo(a.Base);
            return byValue != 0 ? byValue : a.Info.SkillID.CompareTo(b.Info.SkillID);
        });
        var offset = BeginListPage(skills.Count);
        foreach (var x in new[] { Left, Right })
        {
            builder.AddLabel(x, BodyTop + 26, MutedHue, "Skill");
            builder.AddLabel(x + 135, BodyTop + 26, MutedHue, "Effective");
            builder.AddLabel(x + 207, BodyTop + 26, MutedHue, "Base / cap");
        }

        for (var i = offset; i < Math.Min(skills.Count, offset + ListPageSize); i++)
        {
            var (x, y) = ListPosition(i - offset, BodyTop + 48);
            var skill = skills[i];
            builder.AddLabelCropped(x, y, 133, 20, TextHue, skill.Info.Name);
            builder.AddLabel(x + 135, y, TextHue, $"{skill.Value:F1}");
            builder.AddLabel(x + 207, y, MutedHue, $"{skill.Base:F1} / {skill.Cap:F1}");
        }

        DrawListPager(ref builder, skills.Count);
    }

    private void DrawCare(ref DynamicGumpBuilder builder)
    {
        builder.AddLabel(Left, BodyTop, AccentHue, "Feeding and bonding");
        builder.AddLabel(Right, BodyTop, AccentHue, "Breeding");
        var diet = new List<string>(_foods.Length);
        foreach (var (food, name) in _foods)
        {
            if ((pet.FavoriteFood & food) != 0)
            {
                diet.Add(name);
            }
        }

        builder.AddLabel(Left, BodyTop + 26, MutedHue, "Accepted food");
        builder.AddHtml(Left, BodyTop + 47, ColumnWidth, 42,
            diet.Count == 0 ? "None" : string.Join(", ", diet), color: "#E2DFD5");
        AddValue(ref builder, Left, BodyTop + 91, "Bonding", GetBondingState());
        if (!pet.IsBonded && pet.IsBondable && !pet.IsDeadPet)
        {
            builder.AddHtml(Left, BodyTop + 116, ColumnWidth, 42, GetBondingHint(), color: "#E2DFD5");
        }

        if (pet.Tamable)
        {
            AddValue(ref builder, Left, BodyTop + 168, "Taming required", $"{pet.MinTameSkill:F1}");
        }
        AddValue(ref builder, Left, BodyTop + 192, "Pack instinct", $"{pet.PackInstinct}");

        if (pet.ControlMaster is not PlayerMobile owner || !pet.Tamable || pet.Summoned)
        {
            builder.AddLabel(Right, BodyTop + 26, MutedHue, "Breeding is unavailable for this companion.");
            return;
        }

        var now = Core.Now;
        var reason = PetBreedingSystem.CheckParent(owner, pet, null, now);
        if (reason == null)
        {
            builder.AddLabel(Right, BodyTop + 26, GoodHue, "Ready to breed");
            AddAction(ref builder, Right, BodyTop + 79, BreedButton, "Breed this pet");
        }
        else
        {
            builder.AddHtml(Right, BodyTop + 26, ColumnWidth, 48, reason, color: "#E2DFD5");
        }

        if (pet.PetBreedingReadyAt > now)
        {
            AddValue(ref builder, Right, BodyTop + 79, "Rest remaining", FormatTime(pet.PetBreedingReadyAt - now));
            var outing = PetBreedingOuting.GetStatus(owner, pet, now);
            if (outing.Active || outing.CompletedForLitter)
            {
                AddValue(ref builder, Right, BodyTop + 106, "Breeding outing",
                    outing.CompletedForLitter ? "Complete" : $"{outing.Completed} / {outing.Required} families");
            }
        }

        if (pet.CanPausePetAtBreedingLimit && pet.CanManagePetProgression(owner))
        {
            var label = !pet.PetBreedingPauseEnabled ? $"Pause at level {BaseCreature.LastBreedingLevel}" :
                 pet.PetExperienceForNextLevel == 0 ? "Resume experience" : "Remove breeding pause";
            AddAction(ref builder, Right, BodyTop + 153, PauseButton, label);
        }
    }

    private string GetBondingState()
    {
        if (pet.IsBonded)
        {
            return "Bonded";
        }

        if (!pet.IsBondable || pet.IsDeadPet)
        {
            return "Unavailable";
        }

        if (pet.BondingBegin == DateTime.MinValue)
        {
            return "Waiting for first feeding";
        }

        var remaining = pet.BondingBegin + pet.BondingDelay - Core.Now;
        return remaining > TimeSpan.Zero ? FormatTime(remaining) + " remaining" : "Ready to bond";
    }

    private string GetBondingHint()
    {
        var taming = pet.ControlMaster?.Skills.AnimalTaming;
        if (pet.MinTameSkill > 29.1 && !pet.OverrideBondingReqs() &&
            taming != null && taming.Base < pet.MinTameSkill && (!Core.ML || taming.Value < pet.MinTameSkill))
        {
            return $"You need {pet.MinTameSkill:F1} Animal Taming to bond with this pet.";
        }

        if (pet.BondingBegin == DateTime.MinValue)
        {
            return $"Feed this pet to start its {FormatTime(pet.BondingDelay)} bonding period.";
        }

        return pet.BondingBegin + pet.BondingDelay <= Core.Now
            ? "Feed this pet to complete the bond."
            : "Feed it again after the bonding period ends.";
    }

    private static string FormatTime(TimeSpan duration)
    {
        if (duration.TotalDays >= 1)
        {
            return $"{duration.Days}d {duration.Hours}h";
        }
        if (duration.TotalHours >= 1)
        {
            return $"{duration.Hours}h {duration.Minutes}m";
        }
        return $"{Math.Max(1, (int)Math.Ceiling(duration.TotalMinutes))}m";
    }

    private void DrawGear(ref DynamicGumpBuilder builder)
    {
        builder.AddLabel(Left, BodyTop, AccentHue, "Equipment");
        if (pet.Backpack is { } pack)
        {
            var items = pack.MaxItems == 0 ? $"{pack.TotalItems}" : $"{pack.TotalItems} / {pack.MaxItems}";
            var weight = pack.MaxWeight == 0 ? $"{pack.TotalWeight}" : $"{pack.TotalWeight} / {pack.MaxWeight}";
            builder.AddLabel(Right, BodyTop, TextHue, $"Pack  {items} items  ·  {weight} stones");
        }

        if (pet is BioConstruct)
        {
            AddAction(ref builder, Left, BodyTop + 24, BioDetailsButton, "Open bio construct sheet");
        }

        var equipment = new List<Item>();
        foreach (var item in pet.Items)
        {
            if (item.Visible && item.Layer is >= Layer.OneHanded and <= Layer.InnerLegs and
                not (Layer.Backpack or Layer.Hair or Layer.FacialHair))
            {
                equipment.Add(item);
            }
        }

        if (equipment.Count == 0)
        {
            builder.AddLabel(Left, BodyTop + 54, MutedHue, "No visible equipment.");
            return;
        }

        equipment.Sort(static (a, b) => a.Layer.CompareTo(b.Layer));
        var offset = BeginListPage(equipment.Count);
        for (var i = offset; i < Math.Min(equipment.Count, offset + ListPageSize); i++)
        {
            var (x, y) = ListPosition(i - offset, BodyTop + 47);
            var item = equipment[i];
            builder.AddLabelCropped(x, y, 98, 20, MutedHue, LayerName(item.Layer));
            builder.AddLabelCropped(x + 102, y, ColumnWidth - 102, 20, TextHue, GetItemName(item));
        }

        DrawListPager(ref builder, equipment.Count);
    }

    private static string LayerName(Layer layer) => layer switch
    {
        Layer.OneHanded => "One hand",
        Layer.TwoHanded => "Two hands",
        Layer.InnerTorso => "Inner torso",
        Layer.MiddleTorso => "Middle torso",
        Layer.OuterTorso => "Outer torso",
        Layer.InnerLegs => "Inner legs",
        Layer.OuterLegs => "Outer legs",
        Layer.Waist => "Belt",
        _ => layer.ToString()
    };

    private static string GetItemName(Item item) =>
        item.Name ?? Localization.GetText(item.LabelNumber) ?? "Unnamed item";

    private int BeginListPage(int count)
    {
        _shownListPage = Math.Clamp(listPage, 0, (count - 1) / ListPageSize);
        return _shownListPage * ListPageSize;
    }

    private static (int X, int Y) ListPosition(int index, int top) =>
        (index < ListRowsPerColumn ? Left : Right, top + index % ListRowsPerColumn * 19);

    private void DrawListPager(ref DynamicGumpBuilder builder, int count)
    {
        var pageCount = (count - 1) / ListPageSize + 1;
        if (pageCount <= 1)
        {
            return;
        }

        const int y = 406;
        builder.AddLabel(271, y, MutedHue, $"Page {_shownListPage + 1} / {pageCount}");
        if (_shownListPage > 0)
        {
            AddAction(ref builder, Left, y, PreviousListButton, "Previous");
        }
        if (_shownListPage + 1 < pageCount)
        {
            AddAction(ref builder, 535, y, NextListButton, "Next");
        }
    }
}
