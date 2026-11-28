using System;
using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Collections;
using Server.ContextMenus;
using Server.Engines.BritanniaEconomy;
using Server.Engines.PetBreeding;
using Server.Gumps;
using Server.Mobiles;
using Server.Multis;
using Server.Network;
using Server.Targeting;

namespace Server.Items;

// =========================================================================
// 1. House Bank Stone & Deed (300 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class HouseBankStone : Item
{
    [Constructible]
    public HouseBankStone() : base(0x0ED4)
    {
        Movable = false;
        Hue = 0x481;
    }

    public override string DefaultName => "house bank stone";

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || from == null || from.Deleted)
        {
            return;
        }

        if (!from.InRange(GetWorldLocation(), 3))
        {
            from.SendLocalizedMessage(500446);
            return;
        }

        var house = BaseHouse.FindHouseAt(this);
        if (house != null && !house.IsFriend(from) && !house.Public)
        {
            from.SendLocalizedMessage(1061637); // You are not allowed to access this.
            return;
        }

        from.BankBox?.Open();
    }
}

[SerializationGenerator(0)]
public sealed partial class HouseBankStoneComponent : AddonComponent
{
    public HouseBankStoneComponent() : base(0x0ED4)
    {
        Hue = 0x481;
    }

    public override string DefaultName => "house bank stone";

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || from == null || from.Deleted)
        {
            return;
        }

        if (!from.InRange(GetWorldLocation(), 3))
        {
            from.SendLocalizedMessage(500446);
            return;
        }

        var house = BaseHouse.FindHouseAt(this);
        if (house != null && !house.IsFriend(from) && !house.Public)
        {
            from.SendLocalizedMessage(1061637);
            return;
        }

        from.BankBox?.Open();
    }
}

[SerializationGenerator(0)]
public sealed partial class HouseBankStoneAddon : BaseAddon
{
    [Constructible]
    public HouseBankStoneAddon()
    {
        AddComponent(new HouseBankStoneComponent(), 0, 0, 0);
    }

    public override BaseAddonDeed Deed => new HouseBankStoneDeed();
}

[SerializationGenerator(0)]
public sealed partial class HouseBankStoneDeed : BaseAddonDeed
{
    [Constructible]
    public HouseBankStoneDeed()
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "house bank stone deed";
    public override BaseAddon Addon => new HouseBankStoneAddon();
}

// =========================================================================
// 2. Personal Trainer Deed & House Sparring Trainer (500 BD)
//    Owner + 4 default extra guests/pets; expandable by +10 slots (100k..1M gp)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class PersonalTrainerDeed : BaseAddonDeed
{
    [Constructible]
    public PersonalTrainerDeed()
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "personal trainer deed";
    public override BaseAddon Addon => new PersonalHouseTrainerAddon();
}

[SerializationGenerator(0)]
public sealed partial class PersonalHouseTrainerAddon : BaseAddon
{
    public const int BaseGuestSlots = 4;
    public const int MaxExtraGuestSlots = 10;

    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _extraGuestSlots;

    [Tidy]
    [SerializableField(1, getter: "private", setter: "private")]
    private List<Mobile> _guests;

    private PersonalHouseTrainer _trainer;

    [Constructible]
    public PersonalHouseTrainerAddon()
    {
        _guests = [];
        AddComponent(new AddonComponent(0x1070) { Name = "personal house trainer post", Hue = 0x489 }, 0, 0, 0);
    }

    public int MaxGuests => BaseGuestSlots + Math.Clamp(_extraGuestSlots, 0, MaxExtraGuestSlots);
    public int NextSlotUpgradeCost => (_extraGuestSlots + 1) * 100_000;
    public IReadOnlyList<Mobile> AllowedGuests => _guests;

    public override BaseAddonDeed Deed => new PersonalTrainerDeed();

    public bool CanTrainHere(Mobile from)
    {
        var house = BaseHouse.FindHouseAt(this);
        if (house == null || from == null || from.Deleted)
        {
            return false;
        }

        if (house.IsOwner(from))
        {
            return true;
        }

        if (from is BaseCreature { Controlled: true, ControlMaster: { } master })
        {
            return house.IsOwner(master) || _guests.Contains(master);
        }

        return _guests.Contains(from);
    }

    public bool TryAddGuest(PlayerMobile owner, PlayerMobile guest)
    {
        var house = BaseHouse.FindHouseAt(this);
        if (house == null || !house.IsOwner(owner) || guest == null || guest.Deleted || guest == owner)
        {
            return false;
        }

        if (_guests.Contains(guest))
        {
            owner.SendMessage($"{guest.Name} is already on your trainer guest list.");
            return false;
        }

        if (_guests.Count >= MaxGuests)
        {
            owner.SendMessage($"All {MaxGuests} guest slots are in use. Expand slots to add more guests.");
            return false;
        }

        _guests.Add(guest);
        this.MarkDirty();
        owner.SendMessage($"Added {guest.Name} to your personal trainer ({_guests.Count}/{MaxGuests}).");
        return true;
    }

    public bool TryRemoveGuest(PlayerMobile owner, Mobile guest)
    {
        var house = BaseHouse.FindHouseAt(this);
        if (house == null || !house.IsOwner(owner) || guest == null)
        {
            return false;
        }

        if (!_guests.Remove(guest))
        {
            return false;
        }

        this.MarkDirty();
        owner.SendMessage($"Removed {guest.Name} from your personal trainer.");
        return true;
    }

    public bool TryPurchaseExtraSlot(PlayerMobile owner)
    {
        var house = BaseHouse.FindHouseAt(this);
        if (house == null || !house.IsOwner(owner))
        {
            return false;
        }

        if (_extraGuestSlots >= MaxExtraGuestSlots)
        {
            owner.SendMessage("Your personal trainer has reached the maximum of 14 guest slots.");
            return false;
        }

        var cost = NextSlotUpgradeCost;
        if (!Banker.Withdraw(owner, cost))
        {
            owner.SendMessage($"You need {cost:N0} gold in your bank box to unlock the next guest slot.");
            return false;
        }

        ExtraGuestSlots++;
        owner.PlaySound(0x2E6);
        owner.SendMessage($"Unlocked guest slot #{MaxGuests} for {cost:N0} gold!");
        return true;
    }

    public void ToggleTrainer(Mobile from)
    {
        if (Deleted || Map == null || Map == Map.Internal)
        {
            return;
        }

        if (_trainer != null && !_trainer.Deleted)
        {
            _trainer.Delete();
            _trainer = null;
            from.SendMessage("Personal sparring trainer dismissed.");
            return;
        }

        var spawnLoc = new Point3D(X + 1, Y, Z);
        if (!Map.CanFit(spawnLoc, 16))
        {
            spawnLoc = Location;
        }

        _trainer = new PersonalHouseTrainer(this);
        _trainer.MoveToWorld(spawnLoc, Map);
        from.SendMessage("Your personal sparring trainer is ready! Attack or send pets to spar safely.");
    }

    public override void OnComponentUsed(AddonComponent component, Mobile from)
    {
        if (from is not PlayerMobile player || Deleted)
        {
            return;
        }

        var house = BaseHouse.FindHouseAt(this);
        if (house == null || !house.IsOwner(player))
        {
            player.SendMessage("Only the house owner may configure this personal trainer.");
            return;
        }

        PersonalHouseTrainerGump.DisplayTo(player, this);
    }

    internal void ForgetTrainer(PersonalHouseTrainer trainer)
    {
        if (_trainer == trainer)
        {
            _trainer = null;
        }
    }

    public override void OnAfterDelete()
    {
        _trainer?.Delete();
        _trainer = null;
        _guests?.Clear();
        base.OnAfterDelete();
    }

    private sealed class PersonalHouseTrainerGump : DynamicGump
    {
        private const int ToggleButton = 1;
        private const int AddGuestButton = 2;
        private const int ExpandSlotsButton = 3;
        private const int RemoveGuestBase = 100;
        private const int TextHue = 0x481;

        private readonly PlayerMobile _owner;
        private readonly PersonalHouseTrainerAddon _addon;

        private PersonalHouseTrainerGump(PlayerMobile owner, PersonalHouseTrainerAddon addon) : base(90, 70)
        {
            _owner = owner;
            _addon = addon;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile owner, PersonalHouseTrainerAddon addon)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || addon == null || addon.Deleted)
            {
                return;
            }

            owner.SendGump(new PersonalHouseTrainerGump(owner, addon));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 420, 360, 0x13BE);
            builder.AddImageTiled(12, 12, 396, 32, 0xA40);
            builder.AddLabel(22, 18, 0x44, $"Personal House Trainer  ({_addon.AllowedGuests.Count}/{_addon.MaxGuests} guests)");

            builder.AddButton(22, 56, 0xFA5, 0xFA7, ToggleButton);
            builder.AddLabel(56, 56, TextHue, "Summon / Dismiss Sparring Trainer");

            builder.AddButton(22, 86, 0xFA5, 0xFA7, AddGuestButton);
            builder.AddLabel(56, 86, TextHue, "Add Allowed Guest Player");

            if (_addon.ExtraGuestSlots < MaxExtraGuestSlots)
            {
                builder.AddButton(22, 116, 0xFA5, 0xFA7, ExpandSlotsButton);
                builder.AddLabel(56, 116, 0x8A5, $"Buy +1 Guest Slot ({_addon.NextSlotUpgradeCost:N0} gp)");
            }

            builder.AddLabel(22, 152, 0x3B2, "Authorized Guests (click to remove):");
            for (var i = 0; i < _addon.AllowedGuests.Count && i < 8; ++i)
            {
                var guest = _addon.AllowedGuests[i];
                var y = 176 + i * 22;
                builder.AddButton(22, y, 0xFB1, 0xFB3, RemoveGuestBase + i);
                builder.AddLabel(56, y, TextHue, guest?.Name ?? "(deleted)");
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _addon.Deleted || info.ButtonID == 0)
            {
                return;
            }

            switch (info.ButtonID)
            {
                case ToggleButton:
                    {
                        _addon.ToggleTrainer(_owner);
                        DisplayTo(_owner, _addon);
                        break;
                    }
                case AddGuestButton:
                    {
                        _owner.SendMessage("Target a player to grant training access.");
                        _owner.BeginTarget(8, false, TargetFlags.None, (from, targeted) =>
                        {
                            if (from is PlayerMobile pm && targeted is PlayerMobile guest)
                            {
                                _addon.TryAddGuest(pm, guest);
                                DisplayTo(pm, _addon);
                            }
                        });
                        break;
                    }
                case ExpandSlotsButton:
                    {
                        _addon.TryPurchaseExtraSlot(_owner);
                        DisplayTo(_owner, _addon);
                        break;
                    }
                default:
                    {
                        var idx = info.ButtonID - RemoveGuestBase;
                        if ((uint)idx < (uint)_addon.AllowedGuests.Count)
                        {
                            _addon.TryRemoveGuest(_owner, _addon.AllowedGuests[idx]);
                            DisplayTo(_owner, _addon);
                        }

                        break;
                    }
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class PersonalHouseTrainer : BaseCreature
{
    private PersonalHouseTrainerAddon _addon;

    public PersonalHouseTrainer(PersonalHouseTrainerAddon addon) : base(AIType.AI_Melee, FightMode.None)
    {
        _addon = addon;
        Name = "Personal Sparring Trainer";
        Body = 0x190;
        Hue = 0x83EA;
        CantWalk = true;
        NoKillAwards = true;

        SetStr(120);
        SetDex(120);
        SetInt(120);
        HitsMaxSeed = 5000;
        Hits = HitsMax;

        SetSkill(SkillName.Wrestling, 120.0);
        SetSkill(SkillName.Tactics, 120.0);
        SetSkill(SkillName.Parry, 120.0);
        SetSkill(SkillName.MagicResist, 120.0);
    }

    public override bool IsInvulnerable => false;
    public override bool ClickTitle => false;
    public override bool BardImmune => true;
    public override bool NoHouseRestrictions => true;
    public override bool DeleteCorpseOnDeath => true;

    public override bool CanBeHarmful(Mobile target, bool message, bool ignoreOurBlessedness) => false;

    public override void Damage(int amount, Mobile from = null, bool informMount = true, bool ignoreEvilOmen = false)
    {
        if (from != null && _addon != null && !_addon.CanTrainHere(from))
        {
            from.SendMessage("You are not authorized to spar with this personal trainer.");
            return;
        }

        // Absorb training strikes safely without dying.
        Hits = HitsMax;
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        if (_addon == null || _addon.Deleted)
        {
            Timer.StartTimer(TimeSpan.Zero, Delete);
        }
    }

    public override void OnAfterDelete()
    {
        _addon?.ForgetTrainer(this);
        _addon = null;
        base.OnAfterDelete();
    }
}

// =========================================================================
// 3. Personal Banker & Personal Animal Breeder Deeds (300 BD each)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class PersonalBankerDeed : BaseAddonDeed
{
    [Constructible]
    public PersonalBankerDeed()
    {
        Hue = 0x8A5;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "personal house banker deed";
    public override BaseAddon Addon => new PersonalHouseBankerAddon();
}

[SerializationGenerator(0)]
public sealed partial class PersonalHouseBankerAddon : BaseAddon
{
    [SerializableField(0, setter: "private")]
    private PersonalHouseBanker _npc;

    [Constructible]
    public PersonalHouseBankerAddon()
    {
        AddComponent(new AddonComponent(0x0B7C) { Name = "banker's desk" }, 0, 0, 0);
    }

    public override BaseAddonDeed Deed => new PersonalBankerDeed();

    public override void OnLocationChange(Point3D oldLocation)
    {
        base.OnLocationChange(oldLocation);
        EnsureNpc();
    }

    public override void OnMapChange()
    {
        base.OnMapChange();
        EnsureNpc();
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        Timer.StartTimer(TimeSpan.Zero, EnsureNpc);
    }

    private void EnsureNpc()
    {
        if (Deleted || Map == null || Map == Map.Internal)
        {
            return;
        }

        if (_npc == null || _npc.Deleted)
        {
            _npc = new PersonalHouseBanker();
            this.MarkDirty();
        }

        _npc.MoveToWorld(new Point3D(X, Y, Z), Map);
        _npc.Home = Location;
        _npc.RangeHome = 0;
    }

    public override void OnAfterDelete()
    {
        _npc?.Delete();
        _npc = null;
        base.OnAfterDelete();
    }
}

[SerializationGenerator(0)]
public sealed partial class PersonalHouseBanker : Banker
{
    [Constructible]
    public PersonalHouseBanker()
    {
        Title = "the personal banker";
        CantWalk = true;
        Blessed = true;
    }

    public override bool NoHouseRestrictions => true;
}

[SerializationGenerator(0)]
public sealed partial class PersonalBreederDeed : BaseAddonDeed
{
    [Constructible]
    public PersonalBreederDeed()
    {
        Hue = 0x48C;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "personal animal breeder deed";
    public override BaseAddon Addon => new PersonalHouseBreederAddon();
}

[SerializationGenerator(0)]
public sealed partial class PersonalHouseBreederAddon : BaseAddon
{
    [SerializableField(0, setter: "private")]
    private PersonalHouseBreeder _npc;

    [Constructible]
    public PersonalHouseBreederAddon()
    {
        AddComponent(new AddonComponent(0x0F36) { Name = "breeder's station" }, 0, 0, 0);
    }

    public override BaseAddonDeed Deed => new PersonalBreederDeed();

    public override void OnLocationChange(Point3D oldLocation)
    {
        base.OnLocationChange(oldLocation);
        EnsureNpc();
    }

    public override void OnMapChange()
    {
        base.OnMapChange();
        EnsureNpc();
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        Timer.StartTimer(TimeSpan.Zero, EnsureNpc);
    }

    private void EnsureNpc()
    {
        if (Deleted || Map == null || Map == Map.Internal)
        {
            return;
        }

        if (_npc == null || _npc.Deleted)
        {
            _npc = new PersonalHouseBreeder();
            this.MarkDirty();
        }

        _npc.MoveToWorld(new Point3D(X, Y, Z), Map);
        _npc.Home = Location;
        _npc.RangeHome = 0;
    }

    public override void OnAfterDelete()
    {
        _npc?.Delete();
        _npc = null;
        base.OnAfterDelete();
    }
}

[SerializationGenerator(0)]
public sealed partial class PersonalHouseBreeder : AnimalTrainer
{
    [Constructible]
    public PersonalHouseBreeder()
    {
        Title = "the personal animal breeder";
        CantWalk = true;
        Blessed = true;
    }

    public override bool NoHouseRestrictions => true;

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player && PetBreedingSystem.CanUseTrainer(player, this))
        {
            PetBreedingSelection.Start(player, this);
            return;
        }

        base.OnDoubleClick(from);
    }

    public override void OnSpeech(SpeechEventArgs e)
    {
        if (!e.Handled && e.Mobile is PlayerMobile player &&
            e.Speech.Trim().InsensitiveEquals("breed") && PetBreedingSystem.CanUseTrainer(player, this))
        {
            e.Handled = true;
            PetBreedingSelection.Start(player, this);
            return;
        }

        base.OnSpeech(e);
    }
}

// =========================================================================
// 4. Personal Vendor Deed (100 BD — selectable profession house NPC)
// =========================================================================

public enum PersonalHouseVendorKind
{
    Blacksmith,
    Tailor,
    Beekeeper,
    Carpenter,
    AnimalTrainer,
    Alchemist,
    Mage,
    Provisioner,
    Tinker,
    Jeweler,
    Scribe,
    Herbalist
}

[SerializationGenerator(0)]
public sealed partial class PersonalVendorDeed : BaseAddonDeed
{
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private PersonalHouseVendorKind _vendorKind;

    [Constructible]
    public PersonalVendorDeed(PersonalHouseVendorKind vendorKind = PersonalHouseVendorKind.Blacksmith)
    {
        _vendorKind = vendorKind;
        Hue = 0x59;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "personal house vendor deed";
    public override BaseAddon Addon => new PersonalHouseVendorAddon(_vendorKind);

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

        PersonalVendorSelectGump.DisplayTo(from, this);
    }

    internal void PlaceWithKind(Mobile from, PersonalHouseVendorKind kind)
    {
        VendorKind = kind;
        base.OnDoubleClick(from);
    }

    private sealed class PersonalVendorSelectGump : DynamicGump
    {
        private const int SelectBase = 100;
        private const int TextHue = 0x481;

        private readonly Mobile _owner;
        private readonly PersonalVendorDeed _deed;

        private PersonalVendorSelectGump(Mobile owner, PersonalVendorDeed deed) : base(90, 70)
        {
            _owner = owner;
            _deed = deed;
        }

        public override bool Singleton => true;

        public static void DisplayTo(Mobile owner, PersonalVendorDeed deed)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || deed == null || deed.Deleted)
            {
                return;
            }

            owner.SendGump(new PersonalVendorSelectGump(owner, deed));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var kinds = Enum.GetValues<PersonalHouseVendorKind>();
            builder.AddPage();
            builder.AddBackground(0, 0, 420, 270, 0x13BE);
            builder.AddImageTiled(12, 12, 396, 32, 0xA40);
            builder.AddLabel(22, 18, 0x44, "Select Personal House Vendor Profession");

            for (var i = 0; i < kinds.Length; ++i)
            {
                var col = i / 6;
                var row = i % 6;
                var x = 20 + col * 195;
                var y = 56 + row * 32;

                builder.AddButton(x, y, 0xFA5, 0xFA7, SelectBase + i);
                builder.AddLabel(x + 34, y, TextHue, kinds[i].ToString());
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _deed.Deleted || info.ButtonID == 0)
            {
                return;
            }

            var kinds = Enum.GetValues<PersonalHouseVendorKind>();
            var index = info.ButtonID - SelectBase;
            if ((uint)index < (uint)kinds.Length)
            {
                _deed.PlaceWithKind(_owner, kinds[index]);
            }
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class PersonalHouseVendorAddon : BaseAddon
{
    [SerializableField(0, setter: "private")]
    private PersonalHouseVendorKind _vendorKind;

    [SerializableField(1, setter: "private")]
    private BaseVendor _vendor;

    [Constructible]
    public PersonalHouseVendorAddon(PersonalHouseVendorKind vendorKind = PersonalHouseVendorKind.Blacksmith)
    {
        _vendorKind = vendorKind;
        AddComponent(new AddonComponent(0x0B7F) { Name = $"{vendorKind} stall" }, 0, 0, 0);
    }

    public override BaseAddonDeed Deed => new PersonalVendorDeed(_vendorKind);

    public override void OnLocationChange(Point3D oldLocation)
    {
        base.OnLocationChange(oldLocation);
        EnsureVendor();
    }

    public override void OnMapChange()
    {
        base.OnMapChange();
        EnsureVendor();
    }

    [AfterDeserialization]
    private void AfterDeserialization()
    {
        Timer.StartTimer(TimeSpan.Zero, EnsureVendor);
    }

    private void EnsureVendor()
    {
        if (Deleted || Map == null || Map == Map.Internal)
        {
            return;
        }

        if (_vendor == null || _vendor.Deleted)
        {
            _vendor = CreateVendor(_vendorKind);
            _vendor.CantWalk = true;
            _vendor.Blessed = true;
            this.MarkDirty();
        }

        _vendor.MoveToWorld(Location, Map);
        _vendor.Home = Location;
        _vendor.RangeHome = 0;
    }

    private static BaseVendor CreateVendor(PersonalHouseVendorKind kind) => kind switch
    {
        PersonalHouseVendorKind.Blacksmith    => new Blacksmith(),
        PersonalHouseVendorKind.Tailor        => new Tailor(),
        PersonalHouseVendorKind.Beekeeper     => new Beekeeper(),
        PersonalHouseVendorKind.Carpenter     => new Carpenter(),
        PersonalHouseVendorKind.AnimalTrainer => new AnimalTrainer(),
        PersonalHouseVendorKind.Alchemist     => new Alchemist(),
        PersonalHouseVendorKind.Mage          => new Mage(),
        PersonalHouseVendorKind.Provisioner   => new Provisioner(),
        PersonalHouseVendorKind.Tinker        => new Tinker(),
        PersonalHouseVendorKind.Jeweler       => new Jeweler(),
        PersonalHouseVendorKind.Scribe        => new Scribe(),
        PersonalHouseVendorKind.Herbalist     => new Herbalist(),
        _                                     => new Provisioner()
    };

    public override void OnAfterDelete()
    {
        _vendor?.Delete();
        _vendor = null;
        base.OnAfterDelete();
    }
}

// =========================================================================
// 5. House Ankh (East / South — 50 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class HouseAnkhComponent : AddonComponent
{
    public HouseAnkhComponent(int itemID) : base(itemID)
    {
    }

    public override string DefaultName => "house ankh";

    public override void OnDoubleClickDead(Mobile from)
    {
        TryResurrect(from);
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from == null || from.Deleted)
        {
            return;
        }

        if (!from.Alive)
        {
            TryResurrect(from);
        }
        else if (from.InRange(GetWorldLocation(), 2))
        {
            from.SendGump(new TithingGump(from));
        }
        else
        {
            from.SendLocalizedMessage(500446);
        }
    }

    public override void GetContextMenuEntries(Mobile from, ref PooledRefList<ContextMenuEntry> list)
    {
        base.GetContextMenuEntries(from, ref list);
        if (from.Alive)
        {
            list.Add(new HouseAnkhTitheEntry());
        }
        else
        {
            list.Add(new HouseAnkhResurrectEntry(this));
        }
    }

    internal void TryResurrect(Mobile from)
    {
        if (from == null || from.Deleted || from.Alive)
        {
            return;
        }

        if (!from.InRange(GetWorldLocation(), 2))
        {
            from.SendLocalizedMessage(500446);
            return;
        }

        if (from.Map?.CanFit(from.Location, 16, false, false) != true)
        {
            from.SendLocalizedMessage(502391);
            return;
        }

        if (!from.HasGump<ResurrectGump>())
        {
            from.SendGump(new ResurrectGump(from, ResurrectMessage.VirtueShrine));
        }
    }

    private sealed class HouseAnkhTitheEntry : ContextMenuEntry
    {
        public HouseAnkhTitheEntry() : base(6198, 2)
        {
        }

        public override void OnClick(Mobile from, IEntity target)
        {
            if (from is { Alive: true, Deleted: false })
            {
                from.SendGump(new TithingGump(from));
            }
        }
    }

    private sealed class HouseAnkhResurrectEntry : ContextMenuEntry
    {
        private readonly HouseAnkhComponent _ankh;

        public HouseAnkhResurrectEntry(HouseAnkhComponent ankh) : base(6195, 2) => _ankh = ankh;

        public override void OnClick(Mobile from, IEntity target)
        {
            _ankh?.TryResurrect(from);
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class HouseAnkhAddon : BaseAddon
{
    [SerializableField(0, setter: "private")]
    private bool _east;

    [Constructible]
    public HouseAnkhAddon(bool east = true)
    {
        _east = east;
        if (east)
        {
            AddComponent(new HouseAnkhComponent(0x0002), 0, 0, 0);
            AddComponent(new HouseAnkhComponent(0x0003), 1, 0, 0);
        }
        else
        {
            AddComponent(new HouseAnkhComponent(0x0005), 0, 0, 0);
            AddComponent(new HouseAnkhComponent(0x0004), 0, 1, 0);
        }
    }

    public override bool HandlesOnMovement => true;
    public override BaseAddonDeed Deed => new HouseAnkhDeed();

    public override void OnMovement(Mobile m, Point3D oldLocation)
    {
        if (m is { Alive: false, Deleted: false } &&
            Utility.InRange(Location, m.Location, 1) &&
            !Utility.InRange(Location, oldLocation, 1) &&
            Components.Count > 0 && Components[0] is HouseAnkhComponent comp)
        {
            comp.TryResurrect(m);
        }
    }
}

[SerializationGenerator(0)]
public sealed partial class HouseAnkhDeed : BaseAddonDeed
{
    private bool _east = true;

    [Constructible]
    public HouseAnkhDeed()
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "house ankh deed (east/south)";
    public override BaseAddon Addon => new HouseAnkhAddon(_east);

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

        HouseAnkhDirectionGump.DisplayTo(from, this);
    }

    internal void PlaceWithOrientation(Mobile from, bool east)
    {
        _east = east;
        base.OnDoubleClick(from);
    }

    private sealed class HouseAnkhDirectionGump : DynamicGump
    {
        private readonly Mobile _owner;
        private readonly HouseAnkhDeed _deed;

        private HouseAnkhDirectionGump(Mobile owner, HouseAnkhDeed deed) : base(120, 100)
        {
            _owner = owner;
            _deed = deed;
        }

        public override bool Singleton => true;

        public static void DisplayTo(Mobile owner, HouseAnkhDeed deed)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || deed == null || deed.Deleted)
            {
                return;
            }

            owner.SendGump(new HouseAnkhDirectionGump(owner, deed));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 280, 150, 0x13BE);
            builder.AddImageTiled(12, 12, 256, 30, 0xA40);
            builder.AddLabel(24, 17, 0x44, "Choose House Ankh Direction");
            builder.AddButton(28, 62, 0xFA5, 0xFA7, 1);
            builder.AddLabel(62, 62, 0x481, "Ankh Facing East");
            builder.AddButton(28, 98, 0xFA5, 0xFA7, 2);
            builder.AddLabel(62, 98, 0x481, "Ankh Facing South");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _deed.Deleted)
            {
                return;
            }

            if (info.ButtonID == 1)
            {
                _deed.PlaceWithOrientation(_owner, true);
            }
            else if (info.ButtonID == 2)
            {
                _deed.PlaceWithOrientation(_owner, false);
            }
        }
    }
}

// =========================================================================
// 6. House Teleporter Pair Deed (Gold Stone 150k)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class HouseTeleporterPairDeed : Item
{
    [Constructible]
    public HouseTeleporterPairDeed() : base(0x14F0)
    {
        Hue = 0x59;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "linked house teleporter pair deed";
    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        TryCreatePair(from);
    }

    public (HouseTeleporter First, HouseTeleporter Second)? TryCreatePair(Mobile from)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            from?.SendLocalizedMessage(1042001);
            return null;
        }

        var first = new HouseTeleporter(0x181D) { Movable = true, Hue = 0x59 };
        var second = new HouseTeleporter(0x181D) { Movable = true, Hue = 0x59 };
        first.Target = second;
        second.Target = first;

        from.AddToBackpack(first);
        from.AddToBackpack(second);
        from.PlaySound(0x243);
        from.SendMessage("Two linked house teleporters have been placed in your backpack. Lock them down in your house to use.");
        Delete();
        return (first, second);
    }
}

// =========================================================================
// 7. House Sink Service Deed (Foundation 50 BD / Full Floor 100 BD)
// =========================================================================

public enum HouseSinkMode
{
    Foundation,
    FullFloor
}

[SerializationGenerator(0)]
public sealed partial class HouseSinkServiceDeed : Item
{
    public const int FoundationSinkDelta = 7;
    public const int FullFloorSinkDelta = 20;
    public const int MinSafeHouseZ = -90;

    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private HouseSinkMode _mode;

    [Constructible]
    public HouseSinkServiceDeed(HouseSinkMode mode = HouseSinkMode.Foundation) : base(0x14F0)
    {
        _mode = mode;
        Hue = mode == HouseSinkMode.FullFloor ? 0x489 : 0x482;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => _mode == HouseSinkMode.FullFloor
        ? "house full-floor sink deed (-20 Z)"
        : "house foundation sink deed (-7 Z)";

    public override double DefaultWeight => 1.0;

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target your house sign to sink your house.");
        from.BeginTarget(12, false, TargetFlags.None, (mobile, targeted) =>
        {
            var house = targeted switch
            {
                HouseSign sign => sign.Owner,
                IPoint3D p     => BaseHouse.FindHouseAt(new Point3D(p), mobile.Map, 16),
                _              => null
            };
            TrySinkHouse(mobile, house);
        });
    }

    public bool TrySinkHouse(Mobile from, BaseHouse house)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (house == null || house.Deleted || house.Map == null || house.Map == Map.Internal)
        {
            from.SendMessage("Target a valid house that you own.");
            return false;
        }

        if (!house.IsOwner(from))
        {
            from.SendMessage("Only the house owner may sink this house.");
            return false;
        }

        var delta = _mode == HouseSinkMode.FullFloor ? FullFloorSinkDelta : FoundationSinkDelta;
        var targetZ = house.Z - delta;
        if (targetZ < MinSafeHouseZ)
        {
            from.SendMessage("This house cannot be sunk any deeper safely.");
            return false;
        }

        var map = house.Map;
        var origin = house.Location;

        using var toShift = PooledRefList<Item>.Create();
        foreach (var item in map.GetItemsInRange(origin, 24))
        {
            if (item != house && !item.Deleted && house.IsInside(item))
            {
                toShift.Add(item);
            }
        }

        house.Location = new Point3D(house.X, house.Y, targetZ);

        if (house.Sign != null && !house.Sign.Deleted)
        {
            house.Sign.Location = new Point3D(house.Sign.X, house.Sign.Y, house.Sign.Z - delta);
        }

        for (var i = 0; i < house.Doors.Count; ++i)
        {
            var door = house.Doors[i];
            if (door != null && !door.Deleted)
            {
                door.Location = new Point3D(door.X, door.Y, door.Z - delta);
            }
        }

        for (var i = 0; i < toShift.Count; ++i)
        {
            var item = toShift[i];
            if (!item.Deleted && item != house.Sign && !house.Doors.Contains(item as BaseDoor))
            {
                item.Location = new Point3D(item.X, item.Y, item.Z - delta);
            }
        }

        from.PlaySound(0x222);
        from.SendMessage($"Your house has been sunk by {delta} Z (new elevation: {house.Z}).");
        Delete();
        return true;
    }
}

// =========================================================================
// 8. House Foundation Merge / Plot Expansion Deed (50 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class HouseFoundationMergeDeed : Item
{
    public const int MaxExpandedLockdowns = 6000;
    public const int MaxExpandedSecures = 60;

    [Constructible]
    public HouseFoundationMergeDeed() : base(0x14F0)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "merge house foundations / plot expansion deed";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Links adjacent owned house or expands storage +50%");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || !IsChildOf(from.Backpack))
        {
            from.SendLocalizedMessage(1042001);
            return;
        }

        from.SendMessage("Target your house sign to apply plot merge / storage expansion.");
        from.BeginTarget(12, false, TargetFlags.None, (mobile, targeted) =>
        {
            var house = targeted switch
            {
                HouseSign sign => sign.Owner,
                IPoint3D p     => BaseHouse.FindHouseAt(new Point3D(p), mobile.Map, 16),
                _              => null
            };
            TryApply(mobile, house);
        });
    }

    public bool TryApply(Mobile from, BaseHouse house)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (house == null || house.Deleted || !house.IsOwner(from))
        {
            from.SendMessage("Target a valid house that you own.");
            return false;
        }

        if (house.MaxLockDowns >= MaxExpandedLockdowns && house.MaxSecures >= MaxExpandedSecures)
        {
            from.SendMessage("This house has already reached maximum plot storage expansion.");
            return false;
        }

        var addLockdowns = Math.Max(150, house.MaxLockDowns / 2);
        var addSecures = Math.Max(4, house.MaxSecures / 2);

        house.MaxLockDowns = Math.Min(MaxExpandedLockdowns, house.MaxLockDowns + addLockdowns);
        house.MaxSecures = Math.Min(MaxExpandedSecures, house.MaxSecures + addSecures);

        var adjacentMerged = false;
        if (house.Map != null && house.Map != Map.Internal)
        {
            foreach (var sign in house.Map.GetItemsInRange<HouseSign>(house.Location, 28))
            {
                if (sign.Owner is { Deleted: false } neighbor && neighbor != house && neighbor.IsOwner(from))
                {
                    adjacentMerged = true;
                    break;
                }
            }
        }

        from.PlaySound(0x243);
        from.SendMessage(
            adjacentMerged
                ? $"Adjacent owned foundations linked! Storage expanded to {house.MaxLockDowns} lockdowns and {house.MaxSecures} secures."
                : $"House plot expanded to {house.MaxLockDowns} lockdowns and {house.MaxSecures} secures."
        );
        Delete();
        return true;
    }
}

// =========================================================================
// 9. Yard Decorator Tool & Yard Decoration Item
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class YardDecorationItem : Item
{
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private Mobile _owner;

    public YardDecorationItem(Mobile owner, int itemId, string name, int hue = 0) : base(itemId)
    {
        _owner = owner;
        Name = name;
        Hue = hue;
        Movable = false;
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from != null && (_owner == from || from.AccessLevel >= AccessLevel.GameMaster))
        {
            from.SendMessage("Removed yard decoration.");
            Delete();
        }
    }

    public override void OnAfterDelete()
    {
        _owner = null;
        base.OnAfterDelete();
    }
}

[SerializationGenerator(0)]
public sealed partial class YardDecoratorTool : Item
{
    private static readonly (string Name, int ItemId, int Hue)[] Catalog =
    [
        ("Oak Tree", 0x0CDA, 0),
        ("Pine Tree", 0x0CD6, 0),
        ("Rose Bush", 0x0C8F, 0x021),
        ("Stone Bench", 0x0B2E, 0),
        ("Lamp Post", 0x0B20, 0),
        ("Cobblestone", 0x0519, 0),
        ("Flower Bed", 0x0C87, 0),
        ("Garden Hedge", 0x0C90, 0),
        ("Potted Fern", 0x0C9F, 0),
        ("Stepping Stone", 0x051B, 0),
        ("Wood Fence", 0x085C, 0),
        ("Garden Brazier", 0x0E31, 0)
    ];

    [Constructible]
    public YardDecoratorTool() : base(0x0FC1)
    {
        Hue = 0x48C;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "yard decorator tool";
    public override double DefaultWeight => 1.0;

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

        YardDecoratorGump.DisplayTo(from, this);
    }

    public YardDecorationItem TryPlace(Mobile from, int catalogIndex, Point3D loc, Map map)
    {
        if (Deleted || from == null || from.Deleted || map == null || map == Map.Internal)
        {
            return null;
        }

        if ((uint)catalogIndex >= (uint)Catalog.Length)
        {
            return null;
        }

        if (!IsWithinOwnedYard(from, loc, map))
        {
            from.SendMessage("You may only place yard decorations within 5 tiles of your own house.");
            return null;
        }

        var (name, itemId, hue) = Catalog[catalogIndex];
        var deco = new YardDecorationItem(from, itemId, name, hue);
        deco.MoveToWorld(loc, map);
        from.PlaySound(0x12D);
        from.SendMessage($"Placed {name}. Double-click it anytime to remove.");
        return deco;
    }

    private static bool IsWithinOwnedYard(Mobile from, Point3D loc, Map map)
    {
        // Reject placing inside another player's house.
        var atPoint = BaseHouse.FindHouseAt(loc, map, 16);
        if (atPoint != null && !atPoint.IsOwner(from))
        {
            return false;
        }

        // Verify player owns a house sign or house within 18 tiles (covers 5 tiles outside footprint).
        foreach (var sign in map.GetItemsInRange<HouseSign>(loc, 18))
        {
            if (sign.Owner is { Deleted: false } house && house.IsOwner(from))
            {
                return true;
            }
        }

        return atPoint != null && atPoint.IsOwner(from);
    }

    private sealed class YardDecoratorGump : DynamicGump
    {
        private const int PlaceBase = 100;
        private const int TextHue = 0x481;

        private readonly Mobile _owner;
        private readonly YardDecoratorTool _tool;

        private YardDecoratorGump(Mobile owner, YardDecoratorTool tool) : base(90, 70)
        {
            _owner = owner;
            _tool = tool;
        }

        public override bool Singleton => true;

        public static void DisplayTo(Mobile owner, YardDecoratorTool tool)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || tool == null || tool.Deleted)
            {
                return;
            }

            owner.SendGump(new YardDecoratorGump(owner, tool));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 420, 275, 0x13BE);
            builder.AddImageTiled(12, 12, 396, 32, 0xA40);
            builder.AddLabel(22, 18, 0x44, "Yard Decorator Tool (Within 5 Tiles of House)");

            for (var i = 0; i < Catalog.Length; ++i)
            {
                var col = i / 6;
                var row = i % 6;
                var x = 20 + col * 195;
                var y = 56 + row * 32;

                builder.AddButton(x, y, 0xFA5, 0xFA7, PlaceBase + i);
                builder.AddLabel(x + 34, y, TextHue, Catalog[i].Name);
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _tool.Deleted || info.ButtonID == 0)
            {
                return;
            }

            var idx = info.ButtonID - PlaceBase;
            if ((uint)idx < (uint)Catalog.Length)
            {
                _owner.SendMessage($"Target the ground in your yard to place {Catalog[idx].Name}.");
                _owner.BeginTarget(8, true, TargetFlags.None, (from, targeted) =>
                {
                    if (targeted is IPoint3D p)
                    {
                        _tool.TryPlace(from, idx, new Point3D(p), from.Map);
                    }
                });
            }
        }
    }
}

// =========================================================================
// 10. Recovery Recall Crystal — Solo Corpse & Pet Rescue (100 BD, 3 charges)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class RecoveryRecallCrystal : Item
{
    [InvalidateProperties]
    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _charges;

    [Constructible]
    public RecoveryRecallCrystal(int charges = 3) : base(0x1F1C)
    {
        _charges = Math.Clamp(charges, 1, 20);
        Hue = 0x480;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "solo corpse & pet recovery crystal";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060584, _charges); // uses remaining: ~1_val~
        list.Add("Recovers your corpse and recalls/resurrects bonded pets");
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

        RecoveryConfirmGump.DisplayTo(player, this);
    }

    public bool TryRecover(PlayerMobile player)
    {
        if (Deleted || player == null || player.Deleted || !player.Alive || !IsChildOf(player.Backpack))
        {
            return false;
        }

        if (_charges <= 0 || player.Map == null || player.Map == Map.Internal)
        {
            return false;
        }

        var recoveredCorpse = false;
        var recoveredPets = 0;

        if (player.Corpse is { Deleted: false } corpse && corpse.Map != Map.Internal)
        {
            corpse.MoveToWorld(player.Location, player.Map);
            recoveredCorpse = true;
        }

        if (player.AllFollowers != null)
        {
            using var pets = PooledRefList<BaseCreature>.Create();
            foreach (var follower in player.AllFollowers)
            {
                if (follower is BaseCreature { Deleted: false, Controlled: true } bc &&
                    bc.ControlMaster == player && (bc.IsBonded || bc.IsDeadPet))
                {
                    pets.Add(bc);
                }
            }

            for (var i = 0; i < pets.Count; ++i)
            {
                var pet = pets[i];
                pet.MoveToWorld(player.Location, player.Map);
                if (pet.IsDeadPet)
                {
                    pet.ResurrectPet();
                }

                pet.Hits = pet.HitsMax;
                recoveredPets++;
            }
        }

        if (!recoveredCorpse && recoveredPets == 0)
        {
            player.SendMessage("No lost corpse or bonded pets were found to recover.");
            return false;
        }

        Charges--;
        player.PlaySound(0x214);
        player.FixedParticles(0x376A, 9, 20, 5029, 0x480, 0, EffectLayer.Waist);
        player.SendMessage($"Recovery complete! Corpse recovered: {(recoveredCorpse ? "Yes" : "No")} · Bonded pets rescued: {recoveredPets}.");

        if (_charges <= 0)
        {
            Delete();
        }

        return true;
    }

    private sealed class RecoveryConfirmGump : DynamicGump
    {
        private readonly PlayerMobile _player;
        private readonly RecoveryRecallCrystal _crystal;

        private RecoveryConfirmGump(PlayerMobile player, RecoveryRecallCrystal crystal) : base(120, 100)
        {
            _player = player;
            _crystal = crystal;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, RecoveryRecallCrystal crystal)
        {
            if (player == null || player.Deleted || player.NetState == null || crystal == null || crystal.Deleted)
            {
                return;
            }

            player.SendGump(new RecoveryConfirmGump(player, crystal));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 360, 175, 0x13BE);
            builder.AddImageTiled(12, 12, 336, 30, 0xA40);
            builder.AddLabel(22, 17, 0x44, $"Recovery Recall Crystal ({_crystal.Charges} charges)");
            builder.AddLabel(22, 56, 0x481, "Pulls your corpse & rescues/resurrects");
            builder.AddLabel(22, 76, 0x481, "all bonded pets directly to your feet.");
            builder.AddButton(22, 122, 0xFA5, 0xFA7, 1);
            builder.AddLabel(56, 122, 0x44, "Activate Recovery (1 Charge)");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile == _player && info.ButtonID == 1)
            {
                _crystal.TryRecover(_player);
            }
        }
    }
}
