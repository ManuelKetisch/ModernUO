using System;
using ModernUO.Serialization;
using Server.Engines.BritanniaEconomy;
using Server.Engines.Insurance;
using Server.Targeting;

namespace Server.Items;

[SerializationGenerator(0)]
public sealed partial class SpellChannelingDeed : Item
{
    [Constructible]
    public SpellChannelingDeed() : base(0x14F0)
    {
        Hue = 0x59;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "spell channeling deed";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Adds Spell Channeling without Faster Casting penalty");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target a weapon or shield in your backpack.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) => TryApply(mobile, targeted as Item));
    }

    public bool TryApply(Mobile from, Item target)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (target == null || target.Deleted || !target.IsChildOf(from.Backpack))
        {
            from.SendMessage("The target item must be in your backpack.");
            return false;
        }

        if (target is BaseWeapon weapon)
        {
            if (weapon.Attributes.SpellChanneling != 0)
            {
                from.SendMessage("That weapon already has Spell Channeling.");
                return false;
            }

            weapon.Attributes.SpellChanneling = 1;
            weapon.InvalidateProperties();
        }
        else if (target is BaseShield shield)
        {
            if (shield.Attributes.SpellChanneling != 0)
            {
                from.SendMessage("That shield already has Spell Channeling.");
                return false;
            }

            shield.Attributes.SpellChanneling = 1;
            shield.InvalidateProperties();
        }
        else
        {
            from.SendMessage("You can only apply Spell Channeling to a weapon or shield.");
            return false;
        }

        from.PlaySound(0x243);
        from.SendMessage("Spell Channeling has been applied without a Faster Casting penalty.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class LuckDeed : Item
{
    public const int MaxLuckCap = 400;

    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _bonus;

    [Constructible]
    public LuckDeed(int bonus = 100) : base(0x14F0)
    {
        _bonus = Math.Clamp(bonus, 1, MaxLuckCap);
        Hue = 0x8A5;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => $"luck deed (+{_bonus})";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Max Luck Cap"}\t{MaxLuckCap}");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target an equippable item in your backpack to enhance its Luck.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) => TryApply(mobile, targeted as Item));
    }

    public bool TryApply(Mobile from, Item target)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (target == null || target.Deleted || !target.IsChildOf(from.Backpack))
        {
            from.SendMessage("The target item must be in your backpack.");
            return false;
        }

        var attrs = GetAosAttributes(target);
        if (attrs == null)
        {
            from.SendMessage("You cannot add Luck to that item.");
            return false;
        }

        if (attrs.Luck >= MaxLuckCap)
        {
            from.SendMessage($"That item already has at least {MaxLuckCap} Luck.");
            return false;
        }

        attrs.Luck = Math.Min(MaxLuckCap, attrs.Luck + _bonus);
        target.InvalidateProperties();
        from.PlaySound(0x243);
        from.SendMessage($"The item's Luck is now {attrs.Luck}.");
        Delete();
        return true;
    }

    internal static AosAttributes GetAosAttributes(Item target) => target switch
    {
        BaseWeapon w   => w.Attributes,
        BaseArmor a    => a.Attributes,
        BaseJewel j    => j.Attributes,
        BaseClothing c => c.Attributes,
        Spellbook s    => s.Attributes,
        _              => null
    };
}

[SerializationGenerator(0)]
public sealed partial class ItemAppearanceChangeDeed : Item
{
    [Constructible]
    public ItemAppearanceChangeDeed() : base(0x14F0)
    {
        Hue = 0x48D;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "item appearance change deed";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Changes non-weapon appearance & name to a same-layer sample");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target the non-weapon item whose appearance you want to change.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, first) =>
        {
            if (first is not Item targetItem || !CanTransmogItem(mobile, targetItem))
            {
                mobile.SendMessage("Choose an eligible non-weapon wearable item in your backpack.");
                return;
            }

            mobile.SendMessage("Now target a same-slot sample item in your backpack to copy its look from.");
            mobile.BeginTarget(2, false, TargetFlags.None, (m2, second) =>
                TryApply(m2, targetItem, second as Item));
        });
    }

    public bool TryApply(Mobile from, Item target, Item sample)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (!CanTransmogItem(from, target) || !CanTransmogItem(from, sample) || target == sample)
        {
            from.SendMessage("Both items must be distinct eligible non-weapon wearable items in your backpack.");
            return false;
        }

        if (target.Layer != sample.Layer || target.Layer == Layer.Invalid)
        {
            from.SendMessage("Both items must occupy the exact same equipment slot.");
            return false;
        }

        target.ItemID = sample.ItemID;
        target.Hue = sample.Hue;

        if (!string.IsNullOrWhiteSpace(sample.Name))
        {
            target.Name = sample.Name;
        }
        else if (!string.IsNullOrWhiteSpace(sample.DefaultName))
        {
            target.Name = sample.DefaultName;
        }

        target.InvalidateProperties();
        from.PlaySound(0x243);
        from.SendMessage("The item's appearance has been transformed.");
        Delete();
        return true;
    }

    private static bool CanTransmogItem(Mobile from, Item item) =>
        item is { Deleted: false, QuestItem: false } &&
        item is BaseArmor or BaseClothing or BaseJewel &&
        item is not BaseWeapon &&
        item.Layer != Layer.Invalid &&
        from.Backpack != null &&
        item.IsChildOf(from.Backpack);
}

[SerializationGenerator(0)]
public sealed partial class SelfRepairDeed : Item
{
    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _targetLevel;

    [Constructible]
    public SelfRepairDeed(int targetLevel = 5) : base(0x14F0)
    {
        _targetLevel = Math.Clamp(targetLevel, 1, 10);
        Hue = 0x482;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => $"self repair {_targetLevel} deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target a weapon, armor piece, or shield in your backpack.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) => TryApply(mobile, targeted as Item));
    }

    public bool TryApply(Mobile from, Item target)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (target == null || target.Deleted || !target.IsChildOf(from.Backpack))
        {
            from.SendMessage("The target item must be in your backpack.");
            return false;
        }

        if (target is BaseWeapon weapon)
        {
            if (weapon.WeaponAttributes.SelfRepair >= _targetLevel)
            {
                from.SendMessage($"That weapon already has Self Repair {weapon.WeaponAttributes.SelfRepair}.");
                return false;
            }

            weapon.WeaponAttributes.SelfRepair = _targetLevel;
            weapon.InvalidateProperties();
        }
        else if (target is BaseArmor armor)
        {
            if (armor.ArmorAttributes.SelfRepair >= _targetLevel)
            {
                from.SendMessage($"That armor already has Self Repair {armor.ArmorAttributes.SelfRepair}.");
                return false;
            }

            armor.ArmorAttributes.SelfRepair = _targetLevel;
            armor.InvalidateProperties();
        }
        else
        {
            from.SendMessage("You can only apply Self Repair to a weapon, armor piece, or shield.");
            return false;
        }

        from.PlaySound(0x243);
        from.SendMessage($"Self Repair {_targetLevel} has been applied.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class MageArmorDeed : Item
{
    [Constructible]
    public MageArmorDeed() : base(0x14F0)
    {
        Hue = 0x480;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "mage armor deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target a piece of armor in your backpack.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) => TryApply(mobile, targeted as Item));
    }

    public bool TryApply(Mobile from, Item target)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (target is not BaseArmor armor || armor is BaseShield || armor.Deleted || !armor.IsChildOf(from.Backpack))
        {
            from.SendMessage("Target a non-shield armor piece in your backpack.");
            return false;
        }

        if (armor.ArmorAttributes.MageArmor != 0 || armor.MeditationAllowance == ArmorMeditationAllowance.All)
        {
            from.SendMessage("That armor is already meditatable.");
            return false;
        }

        armor.ArmorAttributes.MageArmor = 1;
        armor.InvalidateProperties();
        from.PlaySound(0x243);
        from.SendMessage("Mage Armor has been applied to the armor.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class ItemBlessDeed : Item
{
    [Constructible]
    public ItemBlessDeed() : base(0x14F0)
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "item bless deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target an item in your backpack to bless.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) => TryApply(mobile, targeted as Item));
    }

    public bool TryApply(Mobile from, Item target)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (target == null || target.Deleted || target == this || !target.IsChildOf(from.Backpack))
        {
            from.SendMessage("The target item must be in your backpack.");
            return false;
        }

        if (target.LootType == LootType.Blessed || target.BlessedFor == from || Insurance.Enabled && target.Insured)
        {
            from.SendLocalizedMessage(1045113); // That item is already blessed.
            return false;
        }

        if (target.LootType != LootType.Regular || target.Stackable ||
            target.QuestItem || target.Nontransferable ||
            target is Gold or BankCheck or BritanniaToken or BritanniaDollar ||
            target is Container { TotalItems: > 0 })
        {
            from.SendLocalizedMessage(1045114); // You can not bless that item.
            return false;
        }

        target.LootType = LootType.Blessed;
        target.InvalidateProperties();
        from.PlaySound(0x243);
        from.SendLocalizedMessage(1010026); // You bless the item....
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class UseBestSkillDeed : Item
{
    [Constructible]
    public UseBestSkillDeed() : base(0x14F0)
    {
        Hue = 0x44;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "use best weapon skill deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target a weapon in your backpack.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) => TryApply(mobile, targeted as Item));
    }

    public bool TryApply(Mobile from, Item target)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (target is not BaseWeapon weapon || weapon is Fists || weapon.Deleted || !weapon.IsChildOf(from.Backpack))
        {
            from.SendMessage("Target an eligible weapon in your backpack.");
            return false;
        }

        if (weapon.WeaponAttributes.UseBestSkill != 0)
        {
            from.SendMessage("That weapon already has Use Best Weapon Skill.");
            return false;
        }

        weapon.WeaponAttributes.UseBestSkill = 1;
        weapon.InvalidateProperties();
        from.PlaySound(0x243);
        from.SendMessage("Use Best Weapon Skill has been applied to the weapon.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class RemoveMageWeaponMalusDeed : Item
{
    [Constructible]
    public RemoveMageWeaponMalusDeed() : base(0x14F0)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "remove mage weapon malus deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target a weapon in your backpack with a Mage Weapon penalty.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) => TryApply(mobile, targeted as Item));
    }

    public bool TryApply(Mobile from, Item target)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (target is not BaseWeapon weapon || weapon.Deleted || !weapon.IsChildOf(from.Backpack))
        {
            from.SendMessage("Target a weapon in your backpack.");
            return false;
        }

        if (weapon.WeaponAttributes.MageWeapon <= 0)
        {
            from.SendMessage("That weapon does not have a Mage Weapon malus.");
            return false;
        }

        weapon.WeaponAttributes.MageWeapon = 0;
        weapon.InvalidateProperties();
        from.PlaySound(0x243);
        from.SendMessage("The Mage Weapon malus has been removed.");
        Delete();
        return true;
    }
}
