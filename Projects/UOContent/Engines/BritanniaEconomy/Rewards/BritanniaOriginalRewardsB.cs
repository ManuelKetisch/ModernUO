using System;
using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Collections;
using Server.Engines.CannedEvil;
using Server.Factions;
using Server.Gumps;
using Server.Misc;
using Server.Mobiles;
using Server.Multis;
using Server.Network;
using Server.Spells;
using Server.Targeting;

namespace Server.Items;

// =========================================================================
// Original #9: Dungeon Waypoint Compass (75 BD)
//   6-slot blessed dungeon recall compass, 15-min wraparound-safe cooldown,
//   strictly checks SpellHelper.CheckTravel (blocks anti-portal escorts!).
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class DungeonWaypointCompass : Item
{
    public const int SlotCount = 6;
    public const long CooldownMs = 15L * 60L * 1000L; // 15 minutes

    [SerializableField(0, getter: "private", setter: "private")]
    private List<string> _slotNames;

    [SerializableField(1, getter: "private", setter: "private")]
    private List<Point3D> _slotLocations;

    [SerializableField(2, getter: "private", setter: "private")]
    private List<Map> _slotMaps;

    private long _lastUseTick;
    private bool _hasUsed;

    [Constructible]
    public DungeonWaypointCompass() : base(0x1057)
    {
        Hue = 0x489;
        LootType = LootType.Blessed;
        _slotNames =
        [
            "Despise Entrance",
            "Shame Entrance",
            "Deceit Entrance",
            "Covetous Entrance",
            "Destard Entrance",
            "Hythloth Entrance"
        ];
        _slotLocations =
        [
            new Point3D(1301, 1080, 0),
            new Point3D(511, 1565, 0),
            new Point3D(4111, 434, 5),
            new Point3D(2498, 921, 0),
            new Point3D(1176, 2639, 0),
            new Point3D(4721, 3824, 0)
        ];
        _slotMaps =
        [
            Map.Trammel,
            Map.Trammel,
            Map.Trammel,
            Map.Trammel,
            Map.Trammel,
            Map.Trammel
        ];
    }

    public override string DefaultName => "dungeon waypoint compass";
    public override double DefaultWeight => 1.0;

    public bool IsOnCooldown(out int remainingSeconds)
    {
        if (!_hasUsed)
        {
            remainingSeconds = 0;
            return false;
        }

        var elapsed = Core.TickCount - _lastUseTick;
        if (elapsed >= CooldownMs)
        {
            remainingSeconds = 0;
            return false;
        }

        remainingSeconds = (int)Math.Max(1, (CooldownMs - elapsed + 999) / 1000);
        return true;
    }

    public bool TryMarkSlot(Mobile from, int slot, string label = null)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack) || (uint)slot >= SlotCount)
        {
            return false;
        }

        if (!SpellHelper.CheckTravel(from, TravelCheckType.Mark, out var failure))
        {
            failure.SendMessageTo(from);
            return false;
        }

        EnsureSlots();
        _slotLocations[slot] = from.Location;
        _slotMaps[slot] = from.Map;
        _slotNames[slot] = string.IsNullOrWhiteSpace(label) ? $"{from.Region?.Name ?? "Waypoint"} ({from.Map})" : label.Trim();
        this.MarkDirty();
        from.PlaySound(0x1FA);
        from.SendMessage($"Marked compass slot #{slot + 1}: {_slotNames[slot]}.");
        return true;
    }

    public bool TryTravelToSlot(Mobile from, int slot)
    {
        if (Deleted || from == null || from.Deleted || !from.Alive || !IsChildOf(from.Backpack) || (uint)slot >= SlotCount)
        {
            return false;
        }

        if (IsOnCooldown(out var rem))
        {
            from.SendMessage($"The compass must recharge for {rem} more second(s).");
            return false;
        }

        EnsureSlots();
        var dest = _slotLocations[slot];
        var map = _slotMaps[slot];

        if (!ValidatePortalTravel(from, dest, map, out var error))
        {
            if (error != null)
            {
                from.SendMessage(0x22, error);
            }

            return false;
        }

        BaseCreature.TeleportPets(from, dest, map, true);
        from.PlaySound(0x1FC);
        from.MoveToWorld(dest, map);
        from.PlaySound(0x1FC);
        from.FixedParticles(0x373A, 10, 15, 5026, 0x489, 0, EffectLayer.Waist);

        _lastUseTick = Core.TickCount;
        _hasUsed = true;
        InvalidateProperties();
        return true;
    }

    internal static bool ValidatePortalTravel(Mobile from, Point3D dest, Map map, out string error)
    {
        error = null;

        if (map == null || map == Map.Internal)
        {
            error = "That destination is invalid.";
            return false;
        }

        if (Sigil.ExistsOn(from))
        {
            from.SendLocalizedMessage(1061632);
            return false;
        }

        if (from.Criminal)
        {
            from.SendLocalizedMessage(1005561, "", 0x22);
            return false;
        }

        if (SpellHelper.CheckCombat(from))
        {
            from.SendLocalizedMessage(1005564, "", 0x22);
            return false;
        }

        if (StaminaSystem.IsOverloaded(from))
        {
            from.SendLocalizedMessage(502359, "", 0x22);
            return false;
        }

        if (!SpellHelper.CheckTravel(from, TravelCheckType.RecallFrom, out var failureMessage))
        {
            failureMessage.SendMessageTo(from);
            return false;
        }

        if (!SpellHelper.CheckTravel(from, map, dest, TravelCheckType.RecallTo, out failureMessage))
        {
            failureMessage.SendMessageTo(from);
            return false;
        }

        if (!map.CanSpawnMobile(dest.X, dest.Y, dest.Z) &&
            !(from.Map == map && from.Location == dest && map.CanFit(dest.X, dest.Y, dest.Z, 16, false, false)))
        {
            from.SendLocalizedMessage(501942);
            return false;
        }

        return true;
    }

    private void EnsureSlots()
    {
        _slotNames ??= [];
        _slotLocations ??= [];
        _slotMaps ??= [];

        while (_slotNames.Count < SlotCount)
        {
            _slotNames.Add($"Waypoint {_slotNames.Count + 1}");
        }

        while (_slotLocations.Count < SlotCount)
        {
            _slotLocations.Add(new Point3D(1824, 2823, 0));
        }

        while (_slotMaps.Count < SlotCount)
        {
            _slotMaps.Add(Map.Trammel);
        }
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

        EnsureSlots();
        DungeonCompassGump.DisplayTo(from, this);
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Waypoints"}\t{SlotCount}");
        list.Add("15-min Cooldown · Respects Travel Restrictions");
    }

    private sealed class DungeonCompassGump : DynamicGump
    {
        private const int TravelBase = 100;
        private const int MarkBase = 200;

        private readonly Mobile _owner;
        private readonly DungeonWaypointCompass _compass;

        private DungeonCompassGump(Mobile owner, DungeonWaypointCompass compass) : base(90, 75)
        {
            _owner = owner;
            _compass = compass;
        }

        public override bool Singleton => true;

        public static void DisplayTo(Mobile owner, DungeonWaypointCompass compass)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || compass == null || compass.Deleted)
            {
                return;
            }

            owner.SendGump(new DungeonCompassGump(owner, compass));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var onCd = _compass.IsOnCooldown(out var rem);
            builder.AddPage();
            builder.AddBackground(0, 0, 440, 290, 0x13BE);
            builder.AddImageTiled(12, 12, 416, 30, 0xA40);
            builder.AddLabel(
                22, 17, 0x44,
                onCd ? $"Dungeon Waypoint Compass (Recharging: {rem}s)" : "Dungeon Waypoint Compass (Ready)"
            );

            for (var i = 0; i < SlotCount; ++i)
            {
                var y = 56 + i * 34;
                builder.AddButton(20, y, 0xFA5, 0xFA7, TravelBase + i);
                builder.AddLabelCropped(54, y, 250, 22, 0x481, _compass._slotNames[i]);
                builder.AddButton(320, y, 0xFAB, 0xFAD, MarkBase + i);
                builder.AddLabel(354, y, 0x3B2, "Mark");
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _compass.Deleted || info.ButtonID == 0)
            {
                return;
            }

            if (info.ButtonID >= TravelBase && info.ButtonID < TravelBase + SlotCount)
            {
                _compass.TryTravelToSlot(_owner, info.ButtonID - TravelBase);
            }
            else if (info.ButtonID >= MarkBase && info.ButtonID < MarkBase + SlotCount)
            {
                _compass.TryMarkSlot(_owner, info.ButtonID - MarkBase);
                DisplayTo(_owner, _compass);
            }
        }
    }
}

// =========================================================================
// Original #10: Champion Summoning Seal (200 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class ChampionSummoningSeal : Item
{
    [Constructible]
    public ChampionSummoningSeal() : base(0x14F0)
    {
        Hue = 0x21;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "champion summoning seal";
    public override double DefaultWeight => 1.0;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Awakens a solo-scaled Champion encounter at any Champion Altar");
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

        if (from.Map == null || from.Map == Map.Internal)
        {
            return;
        }

        ChampionSpawn nearby = null;
        foreach (var spawn in from.Map.GetItemsInRange<ChampionSpawn>(from.Location, 12))
        {
            if (!spawn.Deleted)
            {
                nearby = spawn;
                break;
            }
        }

        if (nearby != null)
        {
            TryActivate(from, nearby);
            return;
        }

        from.SendMessage("Target a Champion Altar within 12 tiles to awaken the encounter.");
        from.BeginTarget(12, false, TargetFlags.None, (mobile, targeted) =>
        {
            var spawn = targeted switch
            {
                ChampionSpawn cs     => cs,
                ChampionAltar altar  => FindSpawnNear(mobile.Map, altar.Location),
                IdolOfTheChampion id => FindSpawnNear(mobile.Map, id.Location),
                _                    => null
            };
            TryActivate(mobile, spawn);
        });
    }

    private static ChampionSpawn FindSpawnNear(Map map, Point3D loc)
    {
        if (map == null || map == Map.Internal)
        {
            return null;
        }

        foreach (var spawn in map.GetItemsInRange<ChampionSpawn>(loc, 6))
        {
            if (!spawn.Deleted)
            {
                return spawn;
            }
        }

        return null;
    }

    public bool TryActivate(Mobile from, ChampionSpawn spawn)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (spawn == null || spawn.Deleted || spawn.Map != from.Map || !from.InRange(spawn.Location, 14))
        {
            from.SendMessage("Stand near a Champion Altar to break this summoning seal.");
            return false;
        }

        // Solo-scale maximum wave count for solo target-farming.
        if (spawn.MaxLevel == 0 || spawn.MaxLevel > 8)
        {
            spawn.MaxLevel = 8;
        }

        if (!spawn.Active)
        {
            spawn.Active = true;
            from.SendMessage("The Champion Summoning Seal shatters! A solo-scaled Champion encounter awakens!");
        }
        else if (spawn.Level < spawn.MaxLevel)
        {
            spawn.Level++;
            from.SendMessage($"The seal surges into the altar, advancing the Champion spawn to level {spawn.Level}!");
        }
        else
        {
            from.SendMessage("This Champion encounter is already at its climax!");
            return false;
        }

        Effects.PlaySound(spawn.Location, spawn.Map, 0x208);
        Effects.SendLocationParticles(
            EffectItem.Create(spawn.Location, spawn.Map, EffectItem.DefaultDuration),
            0x3709, 10, 30, 5052
        );

        Delete();
        return true;
    }
}

// =========================================================================
// Original #11: Runic Atlas (48-Slot Searchable Auto-Recharging Book — 250 BD)
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class RunicAtlas : Item
{
    public const int MaxEntries = 48;
    public const int MaxCharges = 30;
    public const int RechargeMinutesPerCharge = 5;

    [SerializableField(0, getter: "private", setter: "private")]
    private List<string> _entryNames;

    [SerializableField(1, getter: "private", setter: "private")]
    private List<Point3D> _entryLocations;

    [SerializableField(2, getter: "private", setter: "private")]
    private List<Map> _entryMaps;

    [InvalidateProperties]
    [SerializableField(3)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _charges;

    [AnchoredDateTime]
    [SerializableField(4, setter: "private")]
    private DateTime _lastRechargeUtc;

    [Constructible]
    public RunicAtlas() : base(0x22C5)
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
        _entryNames = [];
        _entryLocations = [];
        _entryMaps = [];
        _charges = MaxCharges;
        _lastRechargeUtc = Core.Now;
    }

    public override string DefaultName => "runic atlas";
    public override double DefaultWeight => 1.0;

    public int EntryCount => _entryNames?.Count ?? 0;

    public void RefreshCharges()
    {
        if (_charges >= MaxCharges)
        {
            _lastRechargeUtc = Core.Now;
            return;
        }

        if (_lastRechargeUtc == DateTime.MinValue)
        {
            _lastRechargeUtc = Core.Now;
            return;
        }

        var elapsedMinutes = (int)Math.Max(0, (Core.Now - _lastRechargeUtc).TotalMinutes);
        var gained = elapsedMinutes / RechargeMinutesPerCharge;
        if (gained > 0)
        {
            Charges = Math.Min(MaxCharges, _charges + gained);
            _lastRechargeUtc = _lastRechargeUtc.AddMinutes(gained * RechargeMinutesPerCharge);
            this.MarkDirty();
        }
    }

    public bool TryAddRune(Mobile from, RecallRune rune)
    {
        if (Deleted || from == null || from.Deleted || rune == null || rune.Deleted)
        {
            return false;
        }

        if (!rune.Marked || rune.TargetMap == null || rune.TargetMap == Map.Internal)
        {
            from.SendLocalizedMessage(501805); // That rune is not yet marked.
            return false;
        }

        EnsureLists();
        if (_entryNames.Count >= MaxEntries)
        {
            from.SendMessage($"This Runic Atlas already holds its maximum of {MaxEntries} runes.");
            return false;
        }

        var label = string.IsNullOrWhiteSpace(rune.Description)
            ? $"{rune.Target.X},{rune.Target.Y} ({rune.TargetMap})"
            : rune.Description;

        _entryNames.Add(label);
        _entryLocations.Add(rune.Target);
        _entryMaps.Add(rune.TargetMap);
        rune.Delete();
        this.MarkDirty();
        InvalidateProperties();
        from.PlaySound(0x249);
        from.SendMessage($"Added '{label}' to the Runic Atlas ({_entryNames.Count}/{MaxEntries}).");
        return true;
    }

    public bool TryRemoveRune(Mobile from, int index)
    {
        EnsureLists();
        if (Deleted || from == null || from.Deleted || (uint)index >= (uint)_entryNames.Count)
        {
            return false;
        }

        var rune = new RecallRune
        {
            Description = _entryNames[index],
            Target = _entryLocations[index],
            TargetMap = _entryMaps[index],
            Marked = true
        };

        _entryNames.RemoveAt(index);
        _entryLocations.RemoveAt(index);
        _entryMaps.RemoveAt(index);
        this.MarkDirty();
        InvalidateProperties();

        from.AddToBackpack(rune);
        from.SendLocalizedMessage(502421); // You have removed the rune.
        return true;
    }

    public bool TryRecall(Mobile from, int index)
    {
        EnsureLists();
        RefreshCharges();

        if (Deleted || from == null || from.Deleted || !from.Alive || (uint)index >= (uint)_entryNames.Count)
        {
            return false;
        }

        if (!IsChildOf(from.Backpack) && !from.InRange(GetWorldLocation(), 2))
        {
            from.SendLocalizedMessage(500446);
            return false;
        }

        if (_charges <= 0)
        {
            from.SendMessage("The Runic Atlas is recharging (1 charge every 5 minutes).");
            return false;
        }

        var dest = _entryLocations[index];
        var map = _entryMaps[index];

        if (!DungeonWaypointCompass.ValidatePortalTravel(from, dest, map, out var err))
        {
            if (err != null)
            {
                from.SendMessage(0x22, err);
            }

            return false;
        }

        Charges--;
        if (_charges == MaxCharges - 1)
        {
            _lastRechargeUtc = Core.Now;
        }

        BaseCreature.TeleportPets(from, dest, map, true);
        from.PlaySound(0x1FC);
        from.MoveToWorld(dest, map);
        from.PlaySound(0x1FC);
        from.FixedParticles(0x373A, 10, 15, 5026, 0x481, 0, EffectLayer.Waist);
        return true;
    }

    private void EnsureLists()
    {
        _entryNames ??= [];
        _entryLocations ??= [];
        _entryMaps ??= [];
    }

    public override bool OnDragDrop(Mobile from, Item dropped)
    {
        if (dropped is RecallRune rune)
        {
            return TryAddRune(from, rune);
        }

        return base.OnDragDrop(from, dropped);
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (Deleted || from == null || from.Deleted)
        {
            return;
        }

        if (!IsChildOf(from.Backpack) && !from.InRange(GetWorldLocation(), 2))
        {
            from.SendLocalizedMessage(500446);
            return;
        }

        EnsureLists();
        RefreshCharges();
        RunicAtlasGump.DisplayTo(from, this, 0, string.Empty);
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Runes"}\t{EntryCount}/{MaxEntries}");
        list.Add(1060658, $"{"Charges"}\t{_charges}/{MaxCharges}");
    }

    private sealed class RunicAtlasGump : DynamicGump
    {
        private const int PerPage = 12;
        private const int SearchButton = 1;
        private const int PrevButton = 2;
        private const int NextButton = 3;
        private const int RecallBase = 100;
        private const int DropBase = 200;

        private readonly Mobile _owner;
        private readonly RunicAtlas _atlas;
        private readonly int _page;
        private readonly string _filter;

        private RunicAtlasGump(Mobile owner, RunicAtlas atlas, int page, string filter) : base(70, 50)
        {
            _owner = owner;
            _atlas = atlas;
            _page = Math.Max(0, page);
            _filter = filter ?? string.Empty;
        }

        public override bool Singleton => true;

        public static void DisplayTo(Mobile owner, RunicAtlas atlas, int page, string filter)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || atlas == null || atlas.Deleted)
            {
                return;
            }

            owner.SendGump(new RunicAtlasGump(owner, atlas, page, filter));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            using var matched = PooledRefList<int>.Create();
            for (var i = 0; i < _atlas._entryNames.Count; ++i)
            {
                if (string.IsNullOrEmpty(_filter) ||
                    _atlas._entryNames[i].Contains(_filter, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(i);
                }
            }

            var totalPages = Math.Max(1, (matched.Count + PerPage - 1) / PerPage);
            var page = Math.Clamp(_page, 0, totalPages - 1);
            var start = page * PerPage;
            var end = Math.Min(matched.Count, start + PerPage);

            builder.AddPage();
            builder.AddBackground(0, 0, 520, 390, 0x13BE);
            builder.AddImageTiled(12, 12, 496, 32, 0xA40);
            builder.AddLabel(22, 18, 0x44, $"Runic Atlas ({_atlas.EntryCount}/{MaxEntries}) · Charges {_atlas.Charges}/{MaxCharges}");

            builder.AddLabel(20, 54, 0x481, "Search:");
            builder.AddBackground(82, 50, 220, 26, 0xBBC);
            builder.AddTextEntry(90, 53, 204, 20, 0, 0, _filter);
            builder.AddButton(312, 52, 0xFA5, 0xFA7, SearchButton);
            builder.AddLabel(346, 52, 0x481, "Filter");

            if (matched.Count == 0)
            {
                builder.AddLabel(24, 98, 0x3B2, "No matching runes. Drop marked Recall Runes onto this atlas.");
            }
            else
            {
                for (var i = start; i < end; ++i)
                {
                    var idx = matched[i];
                    var rel = i - start;
                    var col = rel / 6;
                    var row = rel % 6;
                    var x = 18 + col * 248;
                    var y = 92 + row * 40;

                    builder.AddButton(x, y, 0xFA5, 0xFA7, RecallBase + idx);
                    builder.AddLabelCropped(x + 32, y, 165, 22, 0x481, _atlas._entryNames[idx]);
                    builder.AddButton(x + 202, y, 0xFB1, 0xFB3, DropBase + idx);
                }
            }

            if (page > 0)
            {
                builder.AddButton(20, 350, 0xFAE, 0xFB0, PrevButton);
                builder.AddLabel(54, 350, 0x481, "Previous");
            }

            if (page + 1 < totalPages)
            {
                builder.AddButton(420, 350, 0xFA5, 0xFA7, NextButton);
                builder.AddLabel(454, 350, 0x481, "Next");
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _atlas.Deleted || info.ButtonID == 0)
            {
                return;
            }

            if (info.ButtonID == SearchButton)
            {
                DisplayTo(_owner, _atlas, 0, info.GetTextEntry(0) ?? string.Empty);
                return;
            }

            if (info.ButtonID == PrevButton)
            {
                DisplayTo(_owner, _atlas, _page - 1, _filter);
                return;
            }

            if (info.ButtonID == NextButton)
            {
                DisplayTo(_owner, _atlas, _page + 1, _filter);
                return;
            }

            if (info.ButtonID >= RecallBase && info.ButtonID < RecallBase + MaxEntries)
            {
                _atlas.TryRecall(_owner, info.ButtonID - RecallBase);
                return;
            }

            if (info.ButtonID >= DropBase && info.ButtonID < DropBase + MaxEntries)
            {
                _atlas.TryRemoveRune(_owner, info.ButtonID - DropBase);
                DisplayTo(_owner, _atlas, _page, _filter);
            }
        }
    }
}

// =========================================================================
// Original #12: Sovereign's Sanctuary Hearthstone (450 BD)
//   5-min wraparound-safe cooldown, binds to house or Trinsic Bank Plaza,
//   teleports player + bonded pets with full heal/cure, strictly routes
//   through SpellHelper.CheckTravel (blocks anti-portal escorts!).
// =========================================================================

[SerializationGenerator(0)]
public sealed partial class SanctuaryHearthstone : Item
{
    public static readonly Point3D DefaultTrinsicPlaza = new(1824, 2823, 0);
    public const long CooldownMs = 5L * 60L * 1000L; // 5 minutes

    [InvalidateProperties]
    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private Point3D _boundLocation;

    [InvalidateProperties]
    [SerializableField(1, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private Map _boundMap;

    [InvalidateProperties]
    [SerializableField(2, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private string _boundName;

    private long _lastUseTick;
    private bool _hasUsed;

    [Constructible]
    public SanctuaryHearthstone() : base(0x0F8B)
    {
        Hue = 0x481;
        LootType = LootType.Blessed;
        _boundLocation = DefaultTrinsicPlaza;
        _boundMap = Map.Trammel;
        _boundName = "Trinsic Bank Plaza";
    }

    public override string DefaultName => "sovereign's sanctuary hearthstone";
    public override double DefaultWeight => 1.0;

    public bool IsOnCooldown(out int remainingSeconds)
    {
        if (!_hasUsed)
        {
            remainingSeconds = 0;
            return false;
        }

        var elapsed = Core.TickCount - _lastUseTick;
        if (elapsed >= CooldownMs)
        {
            remainingSeconds = 0;
            return false;
        }

        remainingSeconds = (int)Math.Max(1, (CooldownMs - elapsed + 999) / 1000);
        return true;
    }

    public bool TryBindToCurrentHouse(Mobile from)
    {
        if (Deleted || from == null || from.Deleted || !IsChildOf(from.Backpack))
        {
            return false;
        }

        var house = BaseHouse.FindHouseAt(from);
        if (house == null || !house.IsCoOwner(from))
        {
            from.SendMessage("Stand inside a house you own or co-own to bind the hearthstone.");
            return false;
        }

        if (!SpellHelper.CheckTravel(from, TravelCheckType.Mark, out var failure))
        {
            failure.SendMessageTo(from);
            return false;
        }

        BoundLocation = from.Location;
        BoundMap = from.Map;
        BoundName = string.IsNullOrWhiteSpace(house.Sign?.Name) ? "Home Sanctuary" : house.Sign.Name;
        from.PlaySound(0x1FA);
        from.SendMessage($"Hearthstone bound to {_boundName}.");
        return true;
    }

    public void ResetToTrinsic(Mobile from)
    {
        BoundLocation = DefaultTrinsicPlaza;
        BoundMap = Map.Trammel;
        BoundName = "Trinsic Bank Plaza";
        from?.SendMessage("Hearthstone destination reset to Trinsic Bank Plaza.");
    }

    public bool TryReturnHome(Mobile from)
    {
        if (Deleted || from == null || from.Deleted || !from.Alive || !IsChildOf(from.Backpack))
        {
            return false;
        }

        if (IsOnCooldown(out var rem))
        {
            from.SendMessage($"Your hearthstone needs {rem} more second(s) to recharge.");
            return false;
        }

        var dest = _boundMap == null || _boundMap == Map.Internal ? DefaultTrinsicPlaza : _boundLocation;
        var map = _boundMap == null || _boundMap == Map.Internal ? Map.Trammel : _boundMap;

        if (!DungeonWaypointCompass.ValidatePortalTravel(from, dest, map, out var err))
        {
            if (err != null)
            {
                from.SendMessage(0x22, err);
            }

            return false;
        }

        BaseCreature.TeleportPets(from, dest, map, true);
        from.PlaySound(0x1FC);
        from.MoveToWorld(dest, map);
        from.PlaySound(0x214);
        from.FixedParticles(0x376A, 9, 20, 5029, 0x481, 0, EffectLayer.Waist);

        // Full restorative heal & cure on arrival for player and bonded pets.
        from.CurePoison(from);
        from.Hits = from.HitsMax;
        from.Stam = from.StamMax;
        from.Mana = from.ManaMax;

        if (from is PlayerMobile { AllFollowers: not null } pm)
        {
            foreach (var follower in pm.AllFollowers)
            {
                if (follower is BaseCreature { Deleted: false, Alive: true, IsBonded: true } bc &&
                    bc.Map == map && bc.InRange(dest, 8))
                {
                    bc.CurePoison(from);
                    bc.Hits = bc.HitsMax;
                }
            }
        }

        _lastUseTick = Core.TickCount;
        _hasUsed = true;
        InvalidateProperties();
        from.SendMessage($"You return safely to {_boundName}, restored in body and spirit.");
        return true;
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

        SanctuaryHearthstoneGump.DisplayTo(from, this);
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Sanctuary"}\t{_boundName ?? "Trinsic Bank Plaza"}");
        list.Add("5-min Cooldown · Full Heal & Cure · Respects Travel Restrictions");
    }

    private sealed class SanctuaryHearthstoneGump : DynamicGump
    {
        private readonly Mobile _owner;
        private readonly SanctuaryHearthstone _stone;

        private SanctuaryHearthstoneGump(Mobile owner, SanctuaryHearthstone stone) : base(110, 90)
        {
            _owner = owner;
            _stone = stone;
        }

        public override bool Singleton => true;

        public static void DisplayTo(Mobile owner, SanctuaryHearthstone stone)
        {
            if (owner == null || owner.Deleted || owner.NetState == null || stone == null || stone.Deleted)
            {
                return;
            }

            owner.SendGump(new SanctuaryHearthstoneGump(owner, stone));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var onCd = _stone.IsOnCooldown(out var rem);
            builder.AddPage();
            builder.AddBackground(0, 0, 380, 210, 0x13BE);
            builder.AddImageTiled(12, 12, 356, 30, 0xA40);
            builder.AddLabel(22, 17, 0x44, $"Sanctuary Hearthstone ({(onCd ? $"{rem}s" : "Ready")})");
            builder.AddLabel(22, 54, 0x481, $"Destination: {_stone.BoundName}");

            builder.AddButton(22, 88, 0xFA5, 0xFA7, 1);
            builder.AddLabel(56, 88, 0x44, "Return to Sanctuary (Heal & Cure)");

            builder.AddButton(22, 124, 0xFA5, 0xFA7, 2);
            builder.AddLabel(56, 124, 0x481, "Bind to Current House");

            builder.AddButton(22, 160, 0xFA5, 0xFA7, 3);
            builder.AddLabel(56, 160, 0x3B2, "Reset to Trinsic Bank Plaza");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _stone.Deleted || info.ButtonID == 0)
            {
                return;
            }

            switch (info.ButtonID)
            {
                case 1:
                    {
                        _stone.TryReturnHome(_owner);
                        break;
                    }
                case 2:
                    {
                        _stone.TryBindToCurrentHouse(_owner);
                        DisplayTo(_owner, _stone);
                        break;
                    }
                case 3:
                    {
                        _stone.ResetToTrinsic(_owner);
                        DisplayTo(_owner, _stone);
                        break;
                    }
            }
        }
    }
}
