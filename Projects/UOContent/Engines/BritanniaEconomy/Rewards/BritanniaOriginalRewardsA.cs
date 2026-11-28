using System;
using ModernUO.Serialization;
using Server.Collections;
using Server.Engines.AccountStash;
using Server.Engines.BritanniaEconomy;
using Server.Engines.Craft;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;
using Server.Targeting;

namespace Server.Items;

// =========================================================================
// Original #1: Aetheric Repair Stone (50 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class AethericRepairStone : Item
{
    public const int MaxCharges = 20;
    public const int RechargeGoldPerCharge = 1000;
    public const int RechargeTokensPerCharge = 50;

    [InvalidateProperties]
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _charges;

    [Constructible]
    public AethericRepairStone(int charges = MaxCharges) : base(0x136C)
    {
        _charges = Math.Clamp(charges, 0, MaxCharges);
        Hue = 0x480;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "aetheric repair stone";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Charges"}\t{_charges}/{MaxCharges}");
        list.Add("Repairs all equipped gear to 100% with zero max-durability loss");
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

        AethericRepairGump.DisplayTo(player, this);
    }

    public int TryRepairEquipped(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            return 0;
        }

        if (_charges <= 0)
        {
            player.SendMessage("Your Aetheric Repair Stone has no charges left. Recharge it with Gold or Tokens.");
            return 0;
        }

        var repaired = 0;
        var items = player.Items;
        for (var i = 0; i < items.Count; ++i)
        {
            var item = items[i];
            if (item is BaseWeapon weapon && weapon.MaxHitPoints > 0 && weapon.HitPoints < weapon.MaxHitPoints)
            {
                weapon.HitPoints = weapon.MaxHitPoints;
                weapon.InvalidateProperties();
                repaired++;
            }
            else if (item is BaseArmor armor && armor.MaxHitPoints > 0 && armor.HitPoints < armor.MaxHitPoints)
            {
                armor.HitPoints = armor.MaxHitPoints;
                armor.InvalidateProperties();
                repaired++;
            }
            else if (item is BaseClothing clothing && clothing.MaxHitPoints > 0 && clothing.HitPoints < clothing.MaxHitPoints)
            {
                clothing.HitPoints = clothing.MaxHitPoints;
                clothing.InvalidateProperties();
                repaired++;
            }
        }

        if (repaired == 0)
        {
            player.SendMessage("All of your equipped gear is already at full durability.");
            return 0;
        }

        Charges--;
        player.PlaySound(0x2A);
        player.FixedParticles(0x375A, 10, 15, 5018, 0x480, 0, EffectLayer.Waist);
        player.SendMessage($"Restored {repaired} equipped item(s) to 100% durability without max-durability loss.");
        return repaired;
    }

    public bool TryRechargeWithGold(PlayerMobile player)
    {
        var missing = MaxCharges - _charges;
        if (missing <= 0 || player == null || player.Deleted)
        {
            return false;
        }

        var cost = missing * RechargeGoldPerCharge;
        if (!BritanniaCurrencyService.TryConsumeGold(player, cost))
        {
            player.SendMessage($"You need {cost:N0} gold to refill {missing} charge(s).");
            return false;
        }

        Charges = MaxCharges;
        player.PlaySound(0x243);
        player.SendMessage($"Recharged stone to {MaxCharges}/{MaxCharges} for {cost:N0} gold.");
        return true;
    }

    public bool TryRechargeWithTokens(PlayerMobile player)
    {
        var missing = MaxCharges - _charges;
        if (missing <= 0 || player == null || player.Deleted)
        {
            return false;
        }

        var cost = missing * RechargeTokensPerCharge;
        if (!BritanniaCurrencyService.TryConsumeTokens(player, cost))
        {
            player.SendMessage($"You need {cost:N0} Britannia Tokens to refill {missing} charge(s).");
            return false;
        }

        Charges = MaxCharges;
        player.PlaySound(0x243);
        player.SendMessage($"Recharged stone to {MaxCharges}/{MaxCharges} for {cost:N0} Britannia Tokens.");
        return true;
    }

    private sealed class AethericRepairGump : DynamicGump
    {
        private readonly PlayerMobile _player;
        private readonly AethericRepairStone _stone;

        private AethericRepairGump(PlayerMobile player, AethericRepairStone stone) : base(110, 90)
        {
            _player = player;
            _stone = stone;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, AethericRepairStone stone)
        {
            if (player == null || player.Deleted || player.NetState == null || stone == null || stone.Deleted)
            {
                return;
            }

            player.SendGump(new AethericRepairGump(player, stone));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var missing = MaxCharges - _stone.Charges;
            builder.AddPage();
            builder.AddBackground(0, 0, 380, 210, 0x13BE);
            builder.AddImageTiled(12, 12, 356, 30, 0xA40);
            builder.AddLabel(22, 17, 0x44, $"Aetheric Repair Stone ({_stone.Charges}/{MaxCharges})");

            builder.AddButton(22, 60, 0xFA5, 0xFA7, 1);
            builder.AddLabel(56, 60, 0x481, "Repair All Equipped Gear (1 Charge)");

            if (missing > 0)
            {
                builder.AddButton(22, 104, 0xFA5, 0xFA7, 2);
                builder.AddLabel(56, 104, 0x8A5, $"Refill with Gold ({missing * RechargeGoldPerCharge:N0} gp)");

                builder.AddButton(22, 140, 0xFA5, 0xFA7, 3);
                builder.AddLabel(56, 140, 0x59, $"Refill with Tokens ({missing * RechargeTokensPerCharge:N0} Tokens)");
            }
            else
            {
                builder.AddLabel(22, 114, 0x3B2, "Stone is fully charged.");
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _stone.Deleted || info.ButtonID == 0)
            {
                return;
            }

            switch (info.ButtonID)
            {
                case 1:
                    {
                        _stone.TryRepairEquipped(_player);
                        break;
                    }
                case 2:
                    {
                        _stone.TryRechargeWithGold(_player);
                        DisplayTo(_player, _stone);
                        break;
                    }
                case 3:
                    {
                        _stone.TryRechargeWithTokens(_player);
                        DisplayTo(_player, _stone);
                        break;
                    }
            }
        }
    }
}

// =========================================================================
// Original #2: Mobile Forge & Anvil Satchel (75 BD)
// =========================================================================

[Forge]
[Anvil]
[SerializationGenerator(0)]
public sealed partial class MobileForgeAnvilSatchel : Item
{
    [Constructible]
    public MobileForgeAnvilSatchel() : base(0x0E75)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "mobile forge & anvil satchel";
    public override double DefaultWeight => 2.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Portable Forge & Anvil · Double-click to smelt ore");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || from == null || from.Deleted)
        {
            return;
        }

        if (!IsChildOf(from.Backpack) && !from.InRange(GetWorldLocation(), 2))
        {
            from.SendMessage("Keep the satchel in your backpack or within 2 tiles to use it.");
            return;
        }

        from.SendMessage("Target raw ore in your backpack to smelt it, or craft near this satchel as a Forge & Anvil.");
        from.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) => TrySmeltOre(mobile, targeted as BaseOre));
    }

    public bool TrySmeltOre(Mobile from, BaseOre ore)
    {
        if (Deleted || from == null || from.Deleted || ore == null || ore.Deleted ||
            from.Backpack == null || !ore.IsChildOf(from.Backpack))
        {
            from?.SendMessage("Target raw ore in your backpack.");
            return false;
        }

        var ingot = ore.GetIngot();
        if (ingot == null)
        {
            return false;
        }

        var count = ore.Amount * 2;
        ingot.Amount = count;
        ore.Delete();
        from.AddToBackpack(ingot);
        from.PlaySound(0x2B);
        from.SendMessage($"You smelt the ore into {count} ingot(s).");
        return true;
    }
}

// =========================================================================
// Original #3: Master Crafter's Charm (100 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class MasterCraftersCharm : Item
{
    public const double ExceptionalChanceBonus = 0.10;
    public const double CraftBdPointsMultiplier = 1.15;

    [Constructible]
    public MasterCraftersCharm() : base(0x2F5B)
    {
        Hue = 0x8A5;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "master crafter's charm";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("+10% Exceptional Craft Chance · +15% Craft BD Points");
        list.Add("Active while carried in your backpack");
    }

    public static bool HasInBackpack(Mobile from)
    {
        var pack = from?.Backpack;
        if (pack == null || pack.Deleted)
        {
            return false;
        }

        for (var i = 0; i < pack.Items.Count; ++i)
        {
            var item = pack.Items[i];
            if (item is MasterCraftersCharm { Deleted: false })
            {
                return true;
            }

            if (item is BaseHoldingBag { Deleted: false } bag)
            {
                for (var j = 0; j < bag.Items.Count; ++j)
                {
                    if (bag.Items[j] is MasterCraftersCharm { Deleted: false })
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }
}

// =========================================================================
// Original #4: Account Stash Tab Deed (100 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class AccountStashTabDeed : Item
{
    public const int UpgradedTabMaxItems = 175;

    [Constructible]
    public AccountStashTabDeed() : base(0x14F0)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "account stash tab deed (+50 capacity tab)";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Unlocks an upgraded 175-item Bank Stash Tab");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            TryRedeem(player);
        }
    }

    public BankTabBag TryRedeem(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack))
        {
            player?.SendLocalizedMessage(1042001);
            return null;
        }

        var bank = player.BankBox;
        if (bank == null || bank.Deleted)
        {
            player.SendMessage("Unable to access your bank box.");
            return null;
        }

        var existingTabs = BankTabMetadata.GetValidTabs(player);
        if (existingTabs.Count >= BankTabMetadata.MaxTabsPerPlayer)
        {
            player.SendMessage($"You have already reached the maximum of {BankTabMetadata.MaxTabsPerPlayer} stash tabs.");
            return null;
        }

        if (player.Account != null && !BritanniaEconomyState.TryAddBonusStashTab(player.Account))
        {
            player.SendMessage("Your account has already unlocked the maximum bonus stash tabs.");
            return null;
        }

        var tabIndex = existingTabs.Count + 1;
        var bag = new BankTabBag(player, $"Vault {tabIndex}", 0x489)
        {
            MaxItems = UpgradedTabMaxItems
        };
        bank.DropItem(bag);

        if (!BankTabMetadata.TryAddTab(player, bag, bag.Name, BankTabMetadata.DefaultIconGraphic, (ushort)bag.Hue, out _))
        {
            bag.Delete();
            player.SendMessage("Failed to register the new stash tab.");
            return null;
        }

        player.PlaySound(0x243);
        player.SendMessage($"Unlocked upgraded stash tab '{bag.Name}' ({UpgradedTabMaxItems} item capacity) in your bank box!");
        Delete();
        return bag;
    }
}

// =========================================================================
// Original #5: Slayer Imbue Deed (150 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class SlayerImbueDeed : Item
{
    private static readonly (string Label, SlayerName Slayer)[] SuperSlayers =
    [
        ("Undead (Silver)", SlayerName.Silver),
        ("Repond (Humanoid)", SlayerName.Repond),
        ("Daemon (Exorcism)", SlayerName.Exorcism),
        ("Dragon Slaying", SlayerName.DragonSlaying),
        ("Elemental Ban", SlayerName.ElementalBan),
        ("Fey Slayer", SlayerName.Fey),
        ("Arachnid Doom", SlayerName.ArachnidDoom),
        ("Reptilian Death", SlayerName.ReptilianDeath)
    ];

    [Constructible]
    public SlayerImbueDeed() : base(0x14F0)
    {
        Hue = 0x21;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "super-slayer imbue deed";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Imbues any Super-Slayer onto a weapon or spellbook");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || from == null || from.Deleted)
        {
            return;
        }

        if (!IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        SlayerImbueGump.DisplayTo(from, this);
    }

    public bool TryApply(Mobile from, Item target, SlayerName slayer)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack) || slayer == SlayerName.None)
        {
            return false;
        }

        if (target == null || target.Deleted || !target.IsChildOf(from.Backpack))
        {
            from.SendMessage("The target weapon or spellbook must be in your backpack.");
            return false;
        }

        if (target is not ISlayer slayerItem || target is not BaseWeapon and not Spellbook)
        {
            from.SendMessage("You can only imbue a Super-Slayer onto a weapon or spellbook.");
            return false;
        }

        if (slayerItem.Slayer == slayer || slayerItem.Slayer2 == slayer)
        {
            from.SendMessage("That item already possesses that slayer property.");
            return false;
        }

        if (slayerItem.Slayer == SlayerName.None)
        {
            slayerItem.Slayer = slayer;
        }
        else if (slayerItem.Slayer2 == SlayerName.None)
        {
            slayerItem.Slayer2 = slayer;
        }
        else
        {
            from.SendMessage("That item already has two slayer properties.");
            return false;
        }

        target.InvalidateProperties();
        from.PlaySound(0x243);
        from.SendMessage($"Imbued {slayer} onto the item!");
        Delete();
        return true;
    }

    private sealed class SlayerImbueGump : DynamicGump
    {
        private const int SelectBase = 100;
        private readonly Mobile _owner;
        private readonly SlayerImbueDeed _deed;

        private SlayerImbueGump(Mobile owner, SlayerImbueDeed deed) : base(100, 80)
        {
            _owner = owner;
            _deed = deed;
        }

        public override bool Singleton => true;

        public static void DisplayTo(Mobile owner, SlayerImbueDeed deed)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || deed == null || deed.Deleted)
            {
                return;
            }

            owner.SendGump(new SlayerImbueGump(owner, deed));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 360, 320, 0x13BE);
            builder.AddImageTiled(12, 12, 336, 30, 0xA40);
            builder.AddLabel(22, 17, 0x44, "Choose Super-Slayer to Imbue");

            for (var i = 0; i < SuperSlayers.Length; ++i)
            {
                var y = 54 + i * 30;
                builder.AddButton(22, y, 0xFA5, 0xFA7, SelectBase + i);
                builder.AddLabel(56, y, 0x481, SuperSlayers[i].Label);
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _deed.Deleted || info.ButtonID == 0)
            {
                return;
            }

            var idx = info.ButtonID - SelectBase;
            if ((uint)idx < (uint)SuperSlayers.Length)
            {
                var chosen = SuperSlayers[idx].Slayer;
                _owner.SendMessage($"Target a weapon or spellbook in your backpack to imbue {SuperSlayers[idx].Label}.");
                _owner.BeginTarget(2, false, TargetFlags.None, (from, targeted) =>
                    _deed.TryApply(from, targeted as Item, chosen));
            }
        }
    }
}

// =========================================================================
// Original #6: Loot Collector Charm (150 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class LootCollectorCharm : Item
{
    public const int SweepRange = 4;

    [InvalidateProperties]
    [SerializableField(0, fieldChanged: nameof(OnEnabledChanged))]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private bool _enabled;

    private TimerExecutionToken _sweepTimer;

    [Constructible]
    public LootCollectorCharm() : base(0x2F59)
    {
        Hue = 0x59;
        LootType = LootType.Blessed;
        _enabled = true;
        EnsureSweepTimer();
    }

    public override string DefaultName => "loot collector charm";
    public override double DefaultWeight => 1.0;

    private void OnEnabledChanged(bool oldValue, bool newValue)
    {
        EnsureSweepTimer();
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        EnsureSweepTimer();
    }

    private void EnsureSweepTimer()
    {
        if (_enabled && !Deleted && !_sweepTimer.Running)
        {
            Timer.StartTimer(TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(2.5), OnSweepTick, out _sweepTimer);
        }
        else if ((!_enabled || Deleted) && _sweepTimer.Running)
        {
            _sweepTimer.Cancel();
        }
    }

    private void OnSweepTick()
    {
        if (Deleted || !_enabled)
        {
            _sweepTimer.Cancel();
            return;
        }

        if (RootParent is PlayerMobile { Alive: true, Deleted: false } player &&
            player.Backpack != null && IsChildOf(player.Backpack))
        {
            SweepNearbyCorpses(player);
        }
    }

    public int SweepNearbyCorpses(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !player.Alive ||
            player.Map == null || player.Map == Map.Internal || player.Backpack == null)
        {
            return 0;
        }

        using var corpses = PooledRefList<Corpse>.Create();
        foreach (var corpse in player.Map.GetItemsInRange<Corpse>(player.Location, SweepRange))
        {
            if (!corpse.Deleted && corpse.Owner != player)
            {
                corpses.Add(corpse);
            }
        }

        var collected = 0;
        for (var i = 0; i < corpses.Count; ++i)
        {
            var corpse = corpses[i];
            if (corpse.Deleted)
            {
                continue;
            }

            using var loot = PooledRefList<Item>.Create();
            for (var j = 0; j < corpse.Items.Count; ++j)
            {
                var item = corpse.Items[j];
                if (!item.Deleted && IsSweepable(item) && corpse.CanLoot(player, item))
                {
                    loot.Add(item);
                }
            }

            for (var j = 0; j < loot.Count; ++j)
            {
                var item = loot[j];
                if (item.Deleted)
                {
                    continue;
                }

                if (item is BritanniaToken tok)
                {
                    var amt = tok.Amount;
                    tok.Delete();
                    BritanniaCurrencyService.AwardTokens(player, amt, "Loot Collector Sweep", CurrencySource.MonsterKill);
                    collected++;
                }
                else if (item is BritanniaDollar bd)
                {
                    var amt = bd.Amount;
                    bd.Delete();
                    BritanniaCurrencyService.AwardBritanniaDollars(player, amt, "Loot Collector Sweep", CurrencySource.MonsterKill);
                    collected++;
                }
                else if (player.Backpack.TryDropItem(player, item, false))
                {
                    collected++;
                }
            }
        }

        if (collected > 0)
        {
            player.PlaySound(0x048);
        }

        return collected;
    }

    public static bool IsSweepable(Item item) => item is
        Gold or
        BaseReagent or
        BritanniaToken or
        BritanniaDollar or
        WeaponRecyclingToken or
        Amber or Amethyst or Citrine or Diamond or Emerald or Ruby or Sapphire or StarSapphire or Tourmaline or
        BlueDiamond or BrilliantAmber or DarkSapphire or EcruCitrine or FireRuby or PerfectEmerald or Turquoise or WhitePearl;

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

        LootCollectorGump.DisplayTo(player, this);
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Auto-Sweep"}\t{(_enabled ? "Enabled" : "Disabled")}");
        list.Add("Sweeps Gold, Gems, Reagents & Currencies within 4 tiles");
    }

    public override void OnAfterDelete()
    {
        _sweepTimer.Cancel();
        base.OnAfterDelete();
    }

    private sealed class LootCollectorGump : DynamicGump
    {
        private readonly PlayerMobile _player;
        private readonly LootCollectorCharm _charm;

        private LootCollectorGump(PlayerMobile player, LootCollectorCharm charm) : base(120, 100)
        {
            _player = player;
            _charm = charm;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, LootCollectorCharm charm)
        {
            if (player == null || player.Deleted || player.NetState == null || charm == null || charm.Deleted)
            {
                return;
            }

            player.SendGump(new LootCollectorGump(player, charm));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 340, 175, 0x13BE);
            builder.AddImageTiled(12, 12, 316, 30, 0xA40);
            builder.AddLabel(22, 17, 0x44, $"Loot Collector Charm ({(_charm.Enabled ? "ON" : "OFF")})");

            builder.AddButton(22, 62, 0xFA5, 0xFA7, 1);
            builder.AddLabel(56, 62, 0x481, _charm.Enabled ? "Disable Auto-Sweep" : "Enable Auto-Sweep");

            builder.AddButton(22, 104, 0xFA5, 0xFA7, 2);
            builder.AddLabel(56, 104, 0x59, "Sweep Nearby Corpses Now");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _charm.Deleted)
            {
                return;
            }

            if (info.ButtonID == 1)
            {
                _charm.Enabled = !_charm.Enabled;
                DisplayTo(_player, _charm);
            }
            else if (info.ButtonID == 2)
            {
                var swept = _charm.SweepNearbyCorpses(_player);
                _player.SendMessage(swept > 0 ? $"Collected {swept} item stack(s)." : "No eligible loot found nearby.");
            }
        }
    }
}

// =========================================================================
// Original #7: Pet Trait & Evolution Elixir (150 BD)
// =========================================================================

public enum PetTraitBonusKind
{
    MaxHits,
    Strength,
    Dexterity,
    Intelligence,
    AllResists,
    Damage
}

[SerializationGenerator(0)]
public sealed partial class PetTraitElixir : Item
{
    public const int BonusXp = 500;

    [Constructible]
    public PetTraitElixir() : base(0x0F0B)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "pet trait & evolution elixir";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Clears breeding cooldown, +500 Pet XP & Trait Upgrade");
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

        player.SendMessage("Target your living bonded pet to infuse with evolution energy.");
        player.BeginTarget(BaseCreature.PetInteractionRange, false, TargetFlags.None, (mobile, targeted) =>
        {
            if (mobile is PlayerMobile pm && targeted is BaseCreature pet && CanInfuse(pm, pet))
            {
                PetTraitChoiceGump.DisplayTo(pm, this, pet);
            }
            else
            {
                mobile.SendMessage("Choose one of your living bonded pets within reach.");
            }
        });
    }

    private static bool CanInfuse(PlayerMobile player, BaseCreature pet) =>
        pet != null && !pet.Deleted && pet.IsBonded && pet.CanManagePetProgression(player);

    public bool TryApply(PlayerMobile player, BaseCreature pet, PetTraitBonusKind bonus)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack) || !CanInfuse(player, pet))
        {
            return false;
        }

        pet.PetBreedingReadyAt = Core.Now;
        pet.AwardPetExperience(BonusXp);

        switch (bonus)
        {
            case PetTraitBonusKind.MaxHits:
                {
                    pet.HitsMaxSeed = Math.Min(1200, Math.Max(pet.HitsMaxSeed, pet.HitsMax) + 25);
                    pet.Hits = pet.HitsMax;
                    break;
                }
            case PetTraitBonusKind.Strength:
                {
                    pet.RawStr = Math.Min(1200, pet.RawStr + 15);
                    break;
                }
            case PetTraitBonusKind.Dexterity:
                {
                    pet.RawDex = Math.Min(300, pet.RawDex + 15);
                    break;
                }
            case PetTraitBonusKind.Intelligence:
                {
                    pet.RawInt = Math.Min(750, pet.RawInt + 15);
                    break;
                }
            case PetTraitBonusKind.AllResists:
                {
                    pet.SetResistance(ResistanceType.Physical, Math.Min(75, pet.PhysicalResistanceSeed + 5));
                    pet.SetResistance(ResistanceType.Fire, Math.Min(75, pet.FireResistSeed + 5));
                    pet.SetResistance(ResistanceType.Cold, Math.Min(75, pet.ColdResistSeed + 5));
                    pet.SetResistance(ResistanceType.Poison, Math.Min(75, pet.PoisonResistSeed + 5));
                    pet.SetResistance(ResistanceType.Energy, Math.Min(75, pet.EnergyResistSeed + 5));
                    break;
                }
            case PetTraitBonusKind.Damage:
                {
                    var min = Math.Min(26, pet.DamageMin + 2);
                    var max = Math.Min(34, Math.Max(min, pet.DamageMax + 2));
                    pet.SetDamage(min, max);
                    break;
                }
        }

        pet.PlaySound(0x243);
        pet.FixedParticles(0x375A, 10, 15, 5018, 0x489, 0, EffectLayer.Waist);
        player.SendMessage($"{pet.Name} gained +{BonusXp} XP, refreshed breeding readiness, and evolved ({bonus})!");
        Delete();
        return true;
    }

    private sealed class PetTraitChoiceGump : DynamicGump
    {
        private readonly PlayerMobile _player;
        private readonly PetTraitElixir _elixir;
        private readonly BaseCreature _pet;

        private PetTraitChoiceGump(PlayerMobile player, PetTraitElixir elixir, BaseCreature pet) : base(100, 80)
        {
            _player = player;
            _elixir = elixir;
            _pet = pet;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, PetTraitElixir elixir, BaseCreature pet)
        {
            if (player == null || player.Deleted || player.NetState == null ||
                elixir == null || elixir.Deleted || pet == null || pet.Deleted)
            {
                return;
            }

            player.SendGump(new PetTraitChoiceGump(player, elixir, pet));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 360, 270, 0x13BE);
            builder.AddImageTiled(12, 12, 336, 30, 0xA40);
            builder.AddLabel(22, 17, 0x44, $"Evolve {_pet.Name} (+500 XP + Reset)");

            builder.AddButton(22, 56, 0xFA5, 0xFA7, 1);
            builder.AddLabel(56, 56, 0x481, "+25 Max Hit Points");
            builder.AddButton(22, 88, 0xFA5, 0xFA7, 2);
            builder.AddLabel(56, 88, 0x481, "+15 Strength");
            builder.AddButton(22, 120, 0xFA5, 0xFA7, 3);
            builder.AddLabel(56, 120, 0x481, "+15 Dexterity");
            builder.AddButton(22, 152, 0xFA5, 0xFA7, 4);
            builder.AddLabel(56, 152, 0x481, "+15 Intelligence");
            builder.AddButton(22, 184, 0xFA5, 0xFA7, 5);
            builder.AddLabel(56, 184, 0x481, "+5 All Resistances (up to 75)");
            builder.AddButton(22, 216, 0xFA5, 0xFA7, 6);
            builder.AddLabel(56, 216, 0x481, "+2 Base Min/Max Damage");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _elixir.Deleted || _pet.Deleted || info.ButtonID == 0)
            {
                return;
            }

            var kind = info.ButtonID switch
            {
                1 => PetTraitBonusKind.MaxHits,
                2 => PetTraitBonusKind.Strength,
                3 => PetTraitBonusKind.Dexterity,
                4 => PetTraitBonusKind.Intelligence,
                5 => PetTraitBonusKind.AllResists,
                6 => PetTraitBonusKind.Damage,
                _ => (PetTraitBonusKind)(-1)
            };

            if ((int)kind >= 0)
            {
                _elixir.TryApply(_player, _pet, kind);
            }
        }
    }
}

// =========================================================================
// Original #8: Artifact Reforge & Unbind Deed (300 BD)
// =========================================================================

public enum ArtifactReforgeBoost
{
    DamageIncrease,
    SwingSpeed,
    HitChance,
    DefenseChance,
    LowerManaCost,
    SpellDamage,
    Luck,
    LowerRegCost
}

[SerializationGenerator(0)]
public sealed partial class ArtifactReforgeDeed : Item
{
    [Constructible]
    public ArtifactReforgeDeed() : base(0x14F0)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "artifact reforge & unbind deed";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Removes artifact leveling penalty & adds 1 capped property boost");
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

        player.SendMessage("Target an artifact weapon, armor piece, jewel, clothing, or spellbook in your backpack.");
        player.BeginTarget(2, false, TargetFlags.None, (mobile, targeted) =>
        {
            if (mobile is PlayerMobile pm && targeted is Item item && CanReforge(pm, item))
            {
                ArtifactReforgeGump.DisplayTo(pm, this, item);
            }
            else
            {
                mobile.SendMessage("Target an eligible equippable item in your backpack.");
            }
        });
    }

    private static bool CanReforge(PlayerMobile player, Item item) =>
        item is { Deleted: false } &&
        player.Backpack != null &&
        item.IsChildOf(player.Backpack) &&
        LuckDeed.GetAosAttributes(item) != null;

    public bool TryReforge(PlayerMobile player, Item target, ArtifactReforgeBoost boost)
    {
        if (Deleted || player == null || player.Deleted || !IsChildOf(player.Backpack) || !CanReforge(player, target))
        {
            return false;
        }

        var attrs = LuckDeed.GetAosAttributes(target);
        if (attrs == null)
        {
            return false;
        }

        var changed = false;

        if (target is BaseWeapon weapon)
        {
            if (weapon.HasWeaponLevelingArtifactTag)
            {
                weapon.TryRemoveWeaponLevelingArtifactTag(player);
                changed = true;
            }

            if (!weapon.IsWeaponLevelingEnabled && weapon.TryEnableWeaponLeveling(player))
            {
                changed = true;
            }
        }

        var boosted = boost switch
        {
            ArtifactReforgeBoost.DamageIncrease => TryRaise(attrs, AosAttribute.WeaponDamage, 10, 70),
            ArtifactReforgeBoost.SwingSpeed     => TryRaise(attrs, AosAttribute.WeaponSpeed, 10, 40),
            ArtifactReforgeBoost.HitChance      => TryRaise(attrs, AosAttribute.AttackChance, 10, 45),
            ArtifactReforgeBoost.DefenseChance  => TryRaise(attrs, AosAttribute.DefendChance, 10, 45),
            ArtifactReforgeBoost.LowerManaCost  => TryRaise(attrs, AosAttribute.LowerManaCost, 10, 40),
            ArtifactReforgeBoost.SpellDamage    => TryRaise(attrs, AosAttribute.SpellDamage, 10, 30),
            ArtifactReforgeBoost.Luck           => TryRaise(attrs, AosAttribute.Luck, 100, 400),
            ArtifactReforgeBoost.LowerRegCost   => TryRaise(attrs, AosAttribute.LowerRegCost, 15, 100),
            _                                   => false
        };

        if (!changed && !boosted)
        {
            player.SendMessage("That property is already at its maximum reforging cap.");
            return false;
        }

        target.InvalidateProperties();
        player.PlaySound(0x243);
        player.FixedParticles(0x375A, 10, 15, 5018, 0x489, 0, EffectLayer.Waist);
        player.SendMessage("Artifact reforging complete!");
        Delete();
        return true;
    }

    private static bool TryRaise(AosAttributes attrs, AosAttribute key, int delta, int cap)
    {
        var current = attrs[key];
        if (current >= cap)
        {
            return false;
        }

        attrs[key] = Math.Min(cap, current + delta);
        return true;
    }

    private sealed class ArtifactReforgeGump : DynamicGump
    {
        private static readonly (string Label, ArtifactReforgeBoost Boost)[] Options =
        [
            ("+10% Weapon Damage (cap 70%)", ArtifactReforgeBoost.DamageIncrease),
            ("+10% Swing Speed (cap 40%)", ArtifactReforgeBoost.SwingSpeed),
            ("+10% Hit Chance (cap 45%)", ArtifactReforgeBoost.HitChance),
            ("+10% Defense Chance (cap 45%)", ArtifactReforgeBoost.DefenseChance),
            ("+10% Lower Mana Cost (cap 40%)", ArtifactReforgeBoost.LowerManaCost),
            ("+10% Spell Damage (cap 30%)", ArtifactReforgeBoost.SpellDamage),
            ("+100 Luck (cap 400)", ArtifactReforgeBoost.Luck),
            ("+15% Lower Reagent Cost (cap 100%)", ArtifactReforgeBoost.LowerRegCost)
        ];

        private readonly PlayerMobile _player;
        private readonly ArtifactReforgeDeed _deed;
        private readonly Item _target;

        private ArtifactReforgeGump(PlayerMobile player, ArtifactReforgeDeed deed, Item target) : base(95, 75)
        {
            _player = player;
            _deed = deed;
            _target = target;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, ArtifactReforgeDeed deed, Item target)
        {
            if (player == null || player.Deleted || player.NetState == null ||
                deed == null || deed.Deleted || target == null || target.Deleted)
            {
                return;
            }

            player.SendGump(new ArtifactReforgeGump(player, deed, target));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 390, 325, 0x13BE);
            builder.AddImageTiled(12, 12, 366, 30, 0xA40);
            builder.AddLabel(22, 17, 0x44, "Artifact Reforge — Choose Property Boost");

            for (var i = 0; i < Options.Length; ++i)
            {
                var y = 54 + i * 31;
                builder.AddButton(22, y, 0xFA5, 0xFA7, 100 + i);
                builder.AddLabel(56, y, 0x481, Options[i].Label);
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _deed.Deleted || _target.Deleted || info.ButtonID == 0)
            {
                return;
            }

            var idx = info.ButtonID - 100;
            if ((uint)idx < (uint)Options.Length)
            {
                _deed.TryReforge(_player, _target, Options[idx].Boost);
            }
        }
    }
}
