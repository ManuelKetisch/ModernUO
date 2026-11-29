using System;
using ModernUO.Serialization;
using Server.Engines.BritanniaEconomy;
using Server.Gumps;
using Server.Mobiles;
using Server.Multis;
using Server.Network;
using Server.Targeting;

namespace Server.Items;

[SerializationGenerator(0)]
public sealed partial class BonusPetSlotDeed : Item
{
    [Constructible]
    public BonusPetSlotDeed() : base(0x14F0)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "bonus pet slot deed (+1 max followers)";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Max Pet Slots"}\t{BritanniaEconomyState.MaxPetSlots}");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            TryRedeem(player);
        }
    }

    public bool TryRedeem(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001); // That must be in your pack for you to use it.
            return false;
        }

        if (!BritanniaEconomyState.TryAddBonusPetSlot(player))
        {
            player.SendMessage($"You have already reached the maximum of {BritanniaEconomyState.MaxPetSlots} pet slots.");
            return false;
        }

        player.PlaySound(0x243);
        player.FixedParticles(0x375A, 10, 15, 5018, 0x489, 0, EffectLayer.Waist);
        player.SendMessage($"Your maximum pet slots increased to {player.FollowersMax}.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class BonusHouseSlotDeed : Item
{
    [Constructible]
    public BonusHouseSlotDeed() : base(0x14F0)
    {
        Hue = 0x482;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "bonus house slot deed (+1 account house)";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            TryRedeem(player);
        }
    }

    public bool TryRedeem(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return false;
        }

        if (player.Account == null)
        {
            player.SendMessage("No account was found for this character.");
            return false;
        }

        if (!BritanniaEconomyState.TryAddBonusHouseSlot(player.Account))
        {
            player.SendMessage("Your account has already reached the maximum bonus house slots.");
            return false;
        }

        var bonus = BritanniaEconomyState.GetBonusHouseSlots(player.Account);
        player.PlaySound(0x243);
        player.SendMessage($"Your account gained +1 house slot (total bonus house slots: {bonus}).");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class BonusCharacterSlotDeed : Item
{
    [Constructible]
    public BonusCharacterSlotDeed() : base(0x14F0)
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "deed for an extra character slot";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Max Slots"}\t{BritanniaEconomyState.MaxAccountCharacterLimit}");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            TryRedeem(player);
        }
    }

    public bool TryRedeem(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return false;
        }

        if (player.Account == null)
        {
            player.SendMessage("No account was found for this character.");
            return false;
        }

        if (!BritanniaEconomyState.TryAddBonusCharacterSlot(player.Account))
        {
            player.SendMessage($"Your account is already at the maximum of {BritanniaEconomyState.MaxAccountCharacterLimit} character slots.");
            return false;
        }

        player.PlaySound(0x243);
        player.SendMessage("Your account gained +1 character slot.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class IndividualStatCapDeed : Item
{
    [Constructible]
    public IndividualStatCapDeed() : base(0x14F0)
    {
        Hue = 0x59;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "+5 individual stat cap deed";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Stat Cap Limit"}\t{BritanniaEconomyState.IndividualStatCeiling}");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile player || Deleted)
        {
            return;
        }

        if (!IsChildOf(player.Backpack))
        {
            player.SendLocalizedMessage(1042001);
            return;
        }

        IndividualStatCapGump.DisplayTo(player, this);
    }

    public bool TryApply(PlayerMobile player, Stat stat)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return false;
        }

        if (!BritanniaEconomyState.TryAddBonusIndividualStatCap(player, stat, 5))
        {
            player.SendMessage($"A deed cannot raise your {stat} cap further.");
            return false;
        }

        var newCap = Server.Misc.SkillCheck.GetStatMax(player, stat);
        player.PlaySound(0x243);
        player.FixedParticles(0x375A, 10, 15, 5018, 0x59, 0, EffectLayer.Waist);
        player.SendMessage($"Your maximum {stat} cap increased to {newCap}.");
        Delete();
        return true;
    }

    private sealed class IndividualStatCapGump : DynamicGump
    {
        private const int TextHue = 0x481;
        private readonly PlayerMobile _player;
        private readonly IndividualStatCapDeed _deed;

        private IndividualStatCapGump(PlayerMobile player, IndividualStatCapDeed deed) : base(120, 100)
        {
            _player = player;
            _deed = deed;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, IndividualStatCapDeed deed)
        {
            if (player == null || player.Deleted || player.NetState == null || deed == null || deed.Deleted)
            {
                return;
            }

            player.SendGump(new IndividualStatCapGump(player, deed));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 340, 210, 0x13BE);
            builder.AddImageTiled(12, 12, 316, 32, 0xA40);
            builder.AddLabel(22, 18, 0x44, "+5 Individual Stat Cap Deed");

            var strCap = Server.Misc.SkillCheck.GetStatMax(_player, Stat.Str);
            var dexCap = Server.Misc.SkillCheck.GetStatMax(_player, Stat.Dex);
            var intCap = Server.Misc.SkillCheck.GetStatMax(_player, Stat.Int);
            var ceiling = BritanniaEconomyState.IndividualStatCeiling;

            builder.AddButton(24, 62, 0xFA5, 0xFA7, 1);
            builder.AddLabel(60, 62, TextHue, $"Strength Cap (+5)  [{strCap}/{ceiling}]");

            builder.AddButton(24, 102, 0xFA5, 0xFA7, 2);
            builder.AddLabel(60, 102, TextHue, $"Dexterity Cap (+5)  [{dexCap}/{ceiling}]");

            builder.AddButton(24, 142, 0xFA5, 0xFA7, 3);
            builder.AddLabel(60, 142, TextHue, $"Intelligence Cap (+5)  [{intCap}/{ceiling}]");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _deed.Deleted)
            {
                return;
            }

            switch (info.ButtonID)
            {
                case 1:
                    {
                        _deed.TryApply(_player, Stat.Str);
                        break;
                    }
                case 2:
                    {
                        _deed.TryApply(_player, Stat.Dex);
                        break;
                    }
                case 3:
                    {
                        _deed.TryApply(_player, Stat.Int);
                        break;
                    }
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class MaxStatCapScroll50 : Item
{
    [Constructible]
    public MaxStatCapScroll50() : base(0x14F0)
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "scroll of power (+50 maximum stats)";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        if (SoloProgression.Enabled)
        {
            list.Add($"Unlocks a training cap of {SoloProgression.MaxStat} for Strength, Dexterity, and Intelligence.");
        }
        else
        {
            list.Add("Raises total Stat Cap by +50 (up to 350)");
        }
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            TryRedeem(player);
        }
    }

    public bool TryRedeem(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return false;
        }

        if (!BritanniaEconomyState.TryAddBonusStatTotalCap(player, 50))
        {
            player.SendLocalizedMessage(1049510); // Your stats are too high for this power scroll.
            return false;
        }

        player.PlaySound(0x243);
        player.FixedParticles(0x375A, 10, 15, 5018, 0x481, 0, EffectLayer.Waist);
        player.SendMessage($"Your total stat cap increased to {player.StatCap}.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class SkillBall : Item
{
    [InvalidateProperties]
    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _bonus;

    [Constructible]
    public SkillBall(int bonus = 20) : base(0x0E73)
    {
        _bonus = Math.Clamp(bonus, 1, 120);
        Hue = _bonus switch
        {
            >= 120 => 0x489,
            >= 50  => 0x481,
            >= 20  => 0x59,
            _      => 0x44
        };
        LootType = LootType.Blessed;
    }

    public override string DefaultName => $"skill ball (+{_bonus})";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Skill Boost"}\t+{_bonus}");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile player || Deleted)
        {
            return;
        }

        if (!IsChildOf(player.Backpack))
        {
            player.SendLocalizedMessage(1042001);
            return;
        }

        SkillBallGump.DisplayTo(player, this, 0);
    }

    public bool TryApply(PlayerMobile player, SkillName skillName)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return false;
        }

        var skill = player.Skills[skillName];
        if (skill == null)
        {
            return false;
        }

        var cap = Math.Min(120.0, skill.Cap);
        if (skill.Base >= cap)
        {
            player.SendMessage($"{skill.Name} is already at its cap ({cap:F1}).");
            return false;
        }

        var target = Math.Min(cap, skill.Base + _bonus);
        var gained = target - skill.Base;
        skill.Base = target;

        player.PlaySound(0x243);
        player.FixedParticles(0x375A, 10, 15, 5018, Hue, 0, EffectLayer.Waist);
        player.SendMessage($"{skill.Name} increased by +{gained:F1} to {skill.Base:F1}.");
        Delete();
        return true;
    }

    private sealed class SkillBallGump : DynamicGump
    {
        private const int PerPage = 14;
        private const int PrevButton = 1;
        private const int NextButton = 2;
        private const int SkillButtonBase = 100;
        private const int TextHue = 0x481;

        private readonly PlayerMobile _player;
        private readonly SkillBall _ball;
        private readonly int _page;

        private SkillBallGump(PlayerMobile player, SkillBall ball, int page) : base(70, 50)
        {
            _player = player;
            _ball = ball;
            _page = Math.Max(0, page);
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, SkillBall ball, int page)
        {
            if (player == null || player.Deleted || player.NetState == null || ball == null || ball.Deleted)
            {
                return;
            }

            player.SendGump(new SkillBallGump(player, ball, page));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var skills = SkillInfo.Table;
            var totalPages = Math.Max(1, (skills.Length + PerPage - 1) / PerPage);
            var page = Math.Clamp(_page, 0, totalPages - 1);
            var start = page * PerPage;
            var end = Math.Min(skills.Length, start + PerPage);

            builder.AddPage();
            builder.AddBackground(0, 0, 520, 320, 0x13BE);
            builder.AddImageTiled(12, 12, 496, 32, 0xA40);
            builder.AddLabel(22, 18, 0x44, $"Skill Ball (+{_ball.Bonus})  ·  Page {page + 1}/{totalPages}");

            for (var i = start; i < end; ++i)
            {
                var rel = i - start;
                var col = rel / 7;
                var row = rel % 7;
                var x = 18 + col * 248;
                var y = 56 + row * 30;
                var sk = _player.Skills[i];

                builder.AddButton(x, y, 0xFA5, 0xFA7, SkillButtonBase + i);
                builder.AddLabelCropped(x + 34, y, 206, 22, TextHue, $"{skills[i].Name} ({sk.Base:F1}/{sk.Cap:F0})");
            }

            if (page > 0)
            {
                builder.AddButton(18, 282, 0xFAE, 0xFB0, PrevButton);
                builder.AddLabel(52, 282, TextHue, "Previous");
            }

            if (page + 1 < totalPages)
            {
                builder.AddButton(416, 282, 0xFA5, 0xFA7, NextButton);
                builder.AddLabel(450, 282, TextHue, "Next");
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _ball.Deleted || info.ButtonID == 0)
            {
                return;
            }

            if (info.ButtonID == PrevButton)
            {
                DisplayTo(_player, _ball, _page - 1);
                return;
            }

            if (info.ButtonID == NextButton)
            {
                DisplayTo(_player, _ball, _page + 1);
                return;
            }

            var index = info.ButtonID - SkillButtonBase;
            if ((uint)index < (uint)SkillInfo.Table.Length)
            {
                _ball.TryApply(_player, (SkillName)index);
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class Choose120PowerScrollDeed : Item
{
    [Constructible]
    public Choose120PowerScrollDeed() : base(0x14F0)
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "120 power scroll selector deed";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Choose any 120 Power Scroll (delivered to Bank Box)");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile player || Deleted)
        {
            return;
        }

        if (!IsChildOf(player.Backpack))
        {
            player.SendLocalizedMessage(1042001);
            return;
        }

        PowerScrollSelectorGump.DisplayTo(player, this, 0);
    }

    public PowerScroll TryRedeem(PlayerMobile player, SkillName skillName)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return null;
        }

        var bank = player.BankBox;
        if (bank == null)
        {
            player.SendMessage("Unable to access your bank box.");
            return null;
        }

        var scroll = new PowerScroll(skillName, 120.0);
        bank.DropItem(scroll);
        player.PlaySound(0x243);
        player.SendMessage($"A 120 Power Scroll of {player.Skills[skillName].Name} has been placed in your bank box.");
        Delete();
        return scroll;
    }

    private sealed class PowerScrollSelectorGump : DynamicGump
    {
        private const int PerPage = 14;
        private const int PrevButton = 1;
        private const int NextButton = 2;
        private const int SelectBase = 100;
        private const int TextHue = 0x481;

        private readonly PlayerMobile _player;
        private readonly Choose120PowerScrollDeed _deed;
        private readonly int _page;

        private PowerScrollSelectorGump(PlayerMobile player, Choose120PowerScrollDeed deed, int page) : base(70, 50)
        {
            _player = player;
            _deed = deed;
            _page = Math.Max(0, page);
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, Choose120PowerScrollDeed deed, int page)
        {
            if (player == null || player.Deleted || player.NetState == null || deed == null || deed.Deleted)
            {
                return;
            }

            player.SendGump(new PowerScrollSelectorGump(player, deed, page));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var skills = PowerScroll.Skills;
            var totalPages = Math.Max(1, (skills.Length + PerPage - 1) / PerPage);
            var page = Math.Clamp(_page, 0, totalPages - 1);
            var start = page * PerPage;
            var end = Math.Min(skills.Length, start + PerPage);

            builder.AddPage();
            builder.AddBackground(0, 0, 520, 320, 0x13BE);
            builder.AddImageTiled(12, 12, 496, 32, 0xA40);
            builder.AddLabel(22, 18, 0x44, $"Choose a 120 Power Scroll  ·  Page {page + 1}/{totalPages}");

            for (var i = start; i < end; ++i)
            {
                var rel = i - start;
                var col = rel / 7;
                var row = rel % 7;
                var x = 18 + col * 248;
                var y = 56 + row * 30;
                var skName = skills[i];

                builder.AddButton(x, y, 0xFA5, 0xFA7, SelectBase + i);
                builder.AddLabelCropped(x + 34, y, 206, 22, TextHue, _player.Skills[skName].Name);
            }

            if (page > 0)
            {
                builder.AddButton(18, 282, 0xFAE, 0xFB0, PrevButton);
                builder.AddLabel(52, 282, TextHue, "Previous");
            }

            if (page + 1 < totalPages)
            {
                builder.AddButton(416, 282, 0xFA5, 0xFA7, NextButton);
                builder.AddLabel(450, 282, TextHue, "Next");
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _deed.Deleted || info.ButtonID == 0)
            {
                return;
            }

            if (info.ButtonID == PrevButton)
            {
                DisplayTo(_player, _deed, _page - 1);
                return;
            }

            if (info.ButtonID == NextButton)
            {
                DisplayTo(_player, _deed, _page + 1);
                return;
            }

            var index = info.ButtonID - SelectBase;
            var skills = PowerScroll.Skills;
            if ((uint)index < (uint)skills.Length)
            {
                _deed.TryRedeem(_player, skills[index]);
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class BankStorageExpansionDeed : Item
{
    public const int HardMaxBankItems = 500;

    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _bonusItems;

    [Constructible]
    public BankStorageExpansionDeed(int bonusItems = 25) : base(0x14F0)
    {
        _bonusItems = Math.Clamp(bonusItems, 1, 100);
        Hue = 0x8A5;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => $"+{_bonusItems} bank box items deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            TryRedeem(player);
        }
    }

    public bool TryRedeem(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return false;
        }

        var bank = player.BankBox;
        if (bank == null)
        {
            return false;
        }

        if (bank.MaxItems >= HardMaxBankItems)
        {
            player.SendMessage($"Your bank box has already reached the maximum of {HardMaxBankItems} items.");
            return false;
        }

        bank.MaxItems = Math.Min(HardMaxBankItems, bank.MaxItems + _bonusItems);
        bank.InvalidateProperties();
        player.PlaySound(0x243);
        player.SendMessage($"Your bank box item limit increased to {bank.MaxItems}.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class BackpackStorageExpansionDeed : Item
{
    public const int HardMaxBackpackItems = 400;

    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _bonusItems;

    [Constructible]
    public BackpackStorageExpansionDeed(int bonusItems = 25) : base(0x14F0)
    {
        _bonusItems = Math.Clamp(bonusItems, 1, 100);
        Hue = 0x8A5;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => $"+{_bonusItems} backpack items deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            TryRedeem(player);
        }
    }

    public bool TryRedeem(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return false;
        }

        var pack = player.Backpack;
        if (pack == null)
        {
            return false;
        }

        if (pack.MaxItems >= HardMaxBackpackItems)
        {
            player.SendMessage($"Your backpack has already reached the maximum of {HardMaxBackpackItems} items.");
            return false;
        }

        pack.MaxItems = Math.Min(HardMaxBackpackItems, pack.MaxItems + _bonusItems);
        pack.InvalidateProperties();
        player.PlaySound(0x243);
        player.SendMessage($"Your backpack item limit increased to {pack.MaxItems}.");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class BackpackWeightExpansionDeed : Item
{
    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _bonusWeight;

    [Constructible]
    public BackpackWeightExpansionDeed(int bonusWeight = 25) : base(0x14F0)
    {
        _bonusWeight = Math.Clamp(bonusWeight, 1, 100);
        Hue = 0x8A5;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => $"+{_bonusWeight} backpack weight deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            TryRedeem(player);
        }
    }

    public bool TryRedeem(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return false;
        }

        if (!BritanniaEconomyState.TryAddBonusBackpackWeight(player, _bonusWeight))
        {
            player.SendMessage($"You have already reached the maximum bonus carry weight (+{BritanniaEconomyState.MaxBonusBackpackWeight}).");
            return false;
        }

        var totalBonus = BritanniaEconomyState.GetBonusBackpackWeight(player);
        player.PlaySound(0x243);
        player.SendMessage($"Your backpack weight capacity increased (+{totalBonus} total bonus stones).");
        Delete();
        return true;
    }
}

[SerializationGenerator(0)]
public sealed partial class UniversalDyeTub : DyeTub
{
    private static readonly (string Name, int Hue)[] Palette =
    [
        ("Pure White", 0x481),
        ("Jet Black", 0x0001),
        ("Blaze", 0x0489),
        ("Ice Blue", 0x0480),
        ("Turquoise", 0x0059),
        ("Royal Gold", 0x08A5),
        ("Crimson", 0x0021),
        ("Emerald", 0x0044),
        ("Violet", 0x048D),
        ("Shadow", 0x0455),
        ("Silver", 0x0482),
        ("Forest", 0x048C),
        ("Rose", 0x048E),
        ("Obsidian", 0x0497),
        ("Ocean", 0x04F2),
        ("Clear (0)", 0x0000)
    ];

    [InvalidateProperties]
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _usesRemaining;

    [Constructible]
    public UniversalDyeTub(int uses = -1)
    {
        _usesRemaining = uses < 0 ? -1 : Math.Max(1, uses);
        LootType = LootType.Blessed;
        DyedHue = 0x481;
    }

    public bool IsUnlimited => _usesRemaining < 0;

    public override string DefaultName => IsUnlimited ? "universal dye tub" : "charged universal dye tub";
    public override double DefaultWeight => 1.0;
    public override bool AllowRunebooks => true;
    public override bool AllowFurniture => true;
    public override bool AllowStatuettes => true;
    public override bool AllowLeather => true;
    public override bool AllowDyables => true;
    public override bool MetallicHues => true;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        if (IsUnlimited)
        {
            list.Add("Unlimited Uses · Dyes Any Equipment, Bag, Book, or Furniture");
        }
        else
        {
            list.Add(1060584, _usesRemaining); // uses remaining: ~1_val~
        }
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || from == null || from.Deleted)
        {
            return;
        }

        if (!IsChildOf(from.Backpack) && !from.InRange(GetWorldLocation(), 2))
        {
            from.SendLocalizedMessage(500446); // That is too far away.
            return;
        }

        UniversalDyeTubGump.DisplayTo(from, this);
    }

    public bool TryDyeItem(Mobile from, Item target)
    {
        if (Deleted || from == null || from.Deleted || target == null || target.Deleted)
        {
            return false;
        }

        if (!IsUnlimited && _usesRemaining <= 0)
        {
            from.SendMessage("This dye tub has no charges remaining.");
            return false;
        }

        if (target.QuestItem || target is Gold or BankCheck or BritanniaToken or BritanniaDollar)
        {
            from.SendMessage("You cannot dye that item.");
            return false;
        }

        var inPack = from.Backpack != null && target.IsChildOf(from.Backpack);
        var inOwnedHouse = false;
        if (!inPack && target.Parent == null && from.InRange(target.GetWorldLocation(), 3))
        {
            var house = BaseHouse.FindHouseAt(target);
            inOwnedHouse = house != null && house.IsCoOwner(from);
        }

        if (!inPack && !inOwnedHouse)
        {
            from.SendMessage("The target item must be in your backpack or inside a house you own.");
            return false;
        }

        target.Hue = DyedHue;
        from.PlaySound(0x23E);

        if (!IsUnlimited)
        {
            UsesRemaining--;
            if (_usesRemaining <= 0)
            {
                from.SendMessage("Your universal dye tub has run out of charges.");
                Delete();
            }
        }

        return true;
    }

    private sealed class UniversalDyeTubGump : DynamicGump
    {
        private const int DyeItemButton = 1;
        private const int ApplyCustomHueButton = 2;
        private const int PresetBase = 100;
        private const int TextHue = 0x481;

        private readonly Mobile _owner;
        private readonly UniversalDyeTub _tub;

        private UniversalDyeTubGump(Mobile owner, UniversalDyeTub tub) : base(80, 60)
        {
            _owner = owner;
            _tub = tub;
        }

        public override bool Singleton => true;

        public static void DisplayTo(Mobile owner, UniversalDyeTub tub)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || tub == null || tub.Deleted)
            {
                return;
            }

            owner.SendGump(new UniversalDyeTubGump(owner, tub));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 440, 355, 0x13BE);
            builder.AddImageTiled(12, 12, 416, 32, 0xA40);
            builder.AddLabel(22, 18, 0x44, $"Universal Dye Tub  ·  Hue {_tub.DyedHue}");

            for (var i = 0; i < Palette.Length; ++i)
            {
                var col = i / 8;
                var row = i % 8;
                var x = 18 + col * 208;
                var y = 54 + row * 28;
                var (label, hue) = Palette[i];

                builder.AddButton(x, y, 0xFA5, 0xFA7, PresetBase + i);
                builder.AddLabel(x + 34, y, hue > 0 ? hue : TextHue, $"{label} ({hue})");
            }

            builder.AddLabel(20, 286, TextHue, "Custom Hue (0-2999):");
            builder.AddBackground(170, 282, 90, 26, 0xBBC);
            builder.AddTextEntry(178, 285, 74, 20, 0, 0, _tub.DyedHue.ToString());
            builder.AddButton(270, 284, 0xFA5, 0xFA7, ApplyCustomHueButton);
            builder.AddLabel(304, 284, TextHue, "Set Hue");

            builder.AddButton(20, 318, 0xFA5, 0xFA7, DyeItemButton);
            builder.AddLabel(54, 318, 0x44, "Target Item to Dye");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _tub.Deleted || info.ButtonID == 0)
            {
                return;
            }

            if (info.ButtonID == ApplyCustomHueButton)
            {
                if (int.TryParse(info.GetTextEntry(0), out var customHue) && customHue is >= 0 and <= 2999)
                {
                    _tub.DyedHue = customHue;
                }
                else
                {
                    _owner.SendMessage("Enter a valid hue between 0 and 2999.");
                }

                DisplayTo(_owner, _tub);
                return;
            }

            if (info.ButtonID >= PresetBase && info.ButtonID < PresetBase + Palette.Length)
            {
                _tub.DyedHue = Palette[info.ButtonID - PresetBase].Hue;
                DisplayTo(_owner, _tub);
                return;
            }

            if (info.ButtonID == DyeItemButton)
            {
                _owner.SendMessage("Target the item you wish to dye.");
                _owner.BeginTarget(3, false, TargetFlags.None, (from, targeted) =>
                {
                    if (targeted is Item item)
                    {
                        _tub.TryDyeItem(from, item);
                    }
                    else
                    {
                        from.SendMessage("You can only dye items.");
                    }
                });
            }
        }
    }
}
