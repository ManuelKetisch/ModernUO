using System;
using ModernUO.Serialization;
using Server.Collections;
using Server.ContextMenus;
using Server.Engines.BritanniaEconomy;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;

namespace Server.Items;

[SerializationGenerator(0)]
public partial class TrashForTokensBag : Bag
{
    public const int HourlySoftCap = 10_000;
    public const double PostCapMultiplier = 0.20;
    public const long HourlyWindowMs = 3_600_000L;
    public const int NonMagicEquipmentTokens = 2;
    public const int MinMagicEquipmentTokens = 10;
    public const int MaxBaseMagicEquipmentTokens = 120;
    public const int HardCapPerItem = 250;

    public static readonly TimeSpan GraceDuration = TimeSpan.FromMinutes(3.0);

    private static readonly AosAttribute[] _aosAttributeFlags = Enum.GetValues<AosAttribute>();
    private static readonly AosWeaponAttribute[] _weaponAttributeFlags = Enum.GetValues<AosWeaponAttribute>();
    private static readonly AosArmorAttribute[] _armorAttributeFlags = Enum.GetValues<AosArmorAttribute>();
    private static readonly AosElementAttribute[] _elementAttributeFlags = Enum.GetValues<AosElementAttribute>();

    private TimerExecutionToken _emptyToken;
    private PlayerMobile _lastDepositor;

    [Constructible]
    public TrashForTokensBag()
    {
        Hue = BritanniaToken.TokenHue;
        LootType = LootType.Blessed;
    }

    public override string DefaultName => "trash for tokens bag";
    public override double DefaultWeight => 1.0;
    public override int DefaultMaxWeight => 0;
    public override int DefaultMaxItems => 125;
    public override bool DisplaysContent => true;
    public override bool IsDecoContainer => false;

    public bool IsGraceTimerRunning => _emptyToken.Running;

    [AfterDeserialization(false)]
    private void AfterDeserialization()
    {
        if (Items.Count > 0)
        {
            StartOrResetGraceTimer();
        }
    }

    public override void OnDelete()
    {
        _emptyToken.Cancel();
        _lastDepositor = null;
        base.OnDelete();
    }

    public override void OnAfterDelete()
    {
        _emptyToken.Cancel();
        _lastDepositor = null;
        base.OnAfterDelete();
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Salvage"}\t{"Looted gear -> Britannia Tokens"}");
        list.Add(1060658, $"{"Grace Timer"}\t{"3 minutes (or convert manually)"}");
    }

    public override void GetContextMenuEntries(Mobile from, ref PooledRefList<ContextMenuEntry> list)
    {
        base.GetContextMenuEntries(from, ref list);

        if (from is PlayerMobile { Alive: true } player && IsChildOf(player.Backpack))
        {
            list.Add(new EmptyTrashForTokensEntry(Items.Count > 0));
        }
    }

    public override void OnDoubleClick(Mobile from)
    {
        base.OnDoubleClick(from);

        if (from is PlayerMobile { Alive: true } player && IsChildOf(player.Backpack) && Items.Count > 0)
        {
            TrashForTokensGump.DisplayTo(player, this);
        }
    }

    public override bool OnDragDrop(Mobile from, Item dropped)
    {
        if (!ValidateDrop(from, dropped))
        {
            return false;
        }

        if (!base.OnDragDrop(from, dropped))
        {
            return false;
        }

        OnItemAccepted(from);
        return true;
    }

    public override bool OnDragDropInto(Mobile from, Item item, Point3D p)
    {
        if (!ValidateDrop(from, item))
        {
            return false;
        }

        if (!base.OnDragDropInto(from, item, p))
        {
            return false;
        }

        OnItemAccepted(from);
        return true;
    }

    public override void OnItemRemoved(Item item)
    {
        base.OnItemRemoved(item);

        if (Items.Count == 0 && _emptyToken.Running)
        {
            _emptyToken.Cancel();
        }
    }

    public static bool CanAcceptTrash(Item item, out string rejectReason)
    {
        if (item is not { Deleted: false })
        {
            rejectReason = "That item cannot be trashed.";
            return false;
        }

        if (IsProtectedEconomyItem(item))
        {
            rejectReason = "Currencies, ledgers, and special bags cannot be placed in a trash for tokens bag.";
            return false;
        }

        if (item.LootType != LootType.Regular || item.Insured || item.BlessedFor != null ||
            item.QuestItem || item.Nontransferable)
        {
            rejectReason = "Blessed, insured, cursed, quest, or bound items cannot be trashed.";
            return false;
        }

        if (item is Container container && container.Items.Count > 0)
        {
            rejectReason = "Empty containers before placing them in the trash bag.";
            return false;
        }

        if (item.PlayerConstructed)
        {
            rejectReason = "Crafted items earn rewards through crafting and NPC vendor sales, not the trash bag.";
            return false;
        }

        if (EvaluateTokenValue(item) <= 0)
        {
            rejectReason = "That item has no token salvage value.";
            return false;
        }

        rejectReason = null;
        return true;
    }

    public static int EvaluateTokenValue(Item item)
    {
        if (item is not { Deleted: false } || IsProtectedEconomyItem(item))
        {
            return 0;
        }

        if (item.LootType != LootType.Regular || item.Insured || item.BlessedFor != null ||
            item.QuestItem || item.Nontransferable || item.PlayerConstructed)
        {
            return 0;
        }

        if (item is Container container && container.Items.Count > 0)
        {
            return 0;
        }

        // Block stackables and cheap vendor-buyable consumables/tools from buy-and-trash loops.
        if (item.Stackable || item is BasePotion or Food or BaseBeverage or BaseTool or BaseHarvestTool or
            BaseReagent or SpellScroll or RecallRune or Key or BaseLight or Lockpick or Bandage)
        {
            return 0;
        }

        switch (item)
        {
            case BaseWeapon weapon:
                {
                    var props = CountAttributes(weapon.Attributes)
                        + CountWeaponAttributes(weapon.WeaponAttributes)
                        + CountSkillBonuses(weapon.SkillBonuses)
                        + (weapon.Slayer != SlayerName.None ? 1 : 0)
                        + (weapon.Slayer2 != SlayerName.None ? 1 : 0);

                    return ScoreEquipment(props, weapon.ArtifactRarity);
                }
            case BaseArmor armor:
                {
                    var props = CountAttributes(armor.Attributes)
                        + CountArmorAttributes(armor.ArmorAttributes)
                        + CountSkillBonuses(armor.SkillBonuses)
                        + CountArmorResistBonuses(armor);

                    return ScoreEquipment(props, armor.ArtifactRarity);
                }
            case BaseClothing clothing:
                {
                    var props = CountAttributes(clothing.Attributes)
                        + CountArmorAttributes(clothing.ClothingAttributes)
                        + CountElementAttributes(clothing.Resistances)
                        + CountSkillBonuses(clothing.SkillBonuses);

                    return ScoreEquipment(props, clothing.ArtifactRarity);
                }
            case BaseJewel jewel:
                {
                    var props = CountAttributes(jewel.Attributes)
                        + CountElementAttributes(jewel.Resistances)
                        + CountSkillBonuses(jewel.SkillBonuses);

                    return ScoreEquipment(props, jewel.ArtifactRarity);
                }
            case BaseQuiver quiver:
                {
                    var props = CountAttributes(quiver.Attributes);
                    return props > 0 ? ScoreEquipment(props, 0) : 0;
                }
            case BaseTalisman talisman:
                {
                    var props = CountAttributes(talisman.Attributes)
                        + (talisman.Slayer != TalismanSlayerName.None ? 1 : 0);
                    return props > 0 ? ScoreEquipment(props, 0) : 0;
                }
            case Spellbook book:
                {
                    var props = CountAttributes(book.Attributes)
                        + CountSkillBonuses(book.SkillBonuses)
                        + (book.Slayer != SlayerName.None ? 1 : 0)
                        + (book.Slayer2 != SlayerName.None ? 1 : 0);
                    return props > 0 ? ScoreEquipment(props, 0) : 0;
                }
            case BaseInstrument instrument:
                {
                    var props = (instrument.Slayer != SlayerName.None ? 1 : 0)
                        + (instrument.Slayer2 != SlayerName.None ? 1 : 0);
                    return props > 0 ? ScoreEquipment(props, 0) : 0;
                }
            default:
                {
                    return 0;
                }
        }
    }

    public int EstimateTotalTokens()
    {
        var total = 0;
        for (var i = 0; i < Items.Count; i++)
        {
            var value = EvaluateTokenValue(Items[i]);
            if (value > 0)
            {
                total += value;
            }
        }

        return total;
    }

    public int EmptyForTokens(PlayerMobile player)
    {
        _emptyToken.Cancel();

        if (Deleted || Items.Count == 0)
        {
            return 0;
        }

        player ??= ResolveOwner();
        if (player is not { Deleted: false })
        {
            return 0;
        }

        var rawTokens = 0;
        var convertedCount = 0;
        var skippedCount = 0;

        using var snapshot = PooledRefList<Item>.Create(Items.Count);
        for (var i = 0; i < Items.Count; i++)
        {
            snapshot.Add(Items[i]);
        }

        for (var i = 0; i < snapshot.Count; i++)
        {
            var item = snapshot[i];
            if (item.Deleted || item.Parent != this)
            {
                continue;
            }

            var value = EvaluateTokenValue(item);
            if (value <= 0)
            {
                skippedCount++;
                if (player.Backpack != null && item.Movable)
                {
                    player.Backpack.TryDropItem(player, item, false);
                }

                continue;
            }

            item.Delete();
            rawTokens += value;
            convertedCount++;
        }

        if (rawTokens <= 0)
        {
            if (skippedCount > 0)
            {
                player.SendMessage("No eligible items were found to salvage. Protected items were returned.");
            }

            return 0;
        }

        var finalTokens = ApplyHourlySoftCap(player, rawTokens, out var diminished);
        var delivered = BritanniaCurrencyService.AwardTokens(
            player,
            finalTokens,
            "Trash for Tokens",
            CurrencySource.TrashBag
        );

        player.PlaySound(0x2E6);

        if (diminished)
        {
            player.SendMessage(
                BritanniaToken.TokenHue,
                $"Salvaged {convertedCount:N0} item(s) for {delivered:N0} Britannia tokens (hourly soft cap active)."
            );
        }
        else
        {
            player.SendMessage(
                BritanniaToken.TokenHue,
                $"Salvaged {convertedCount:N0} item(s) for {delivered:N0} Britannia tokens."
            );
        }

        return delivered;
    }

    public int ReturnAllToBackpack(PlayerMobile player)
    {
        _emptyToken.Cancel();

        if (Deleted || player?.Backpack == null || Items.Count == 0)
        {
            return 0;
        }

        var returned = 0;
        using var snapshot = PooledRefList<Item>.Create(Items.Count);
        for (var i = 0; i < Items.Count; i++)
        {
            snapshot.Add(Items[i]);
        }

        for (var i = 0; i < snapshot.Count; i++)
        {
            var item = snapshot[i];
            if (item.Deleted || item.Parent != this)
            {
                continue;
            }

            if (player.Backpack.TryDropItem(player, item, false))
            {
                returned++;
            }
        }

        if (returned > 0)
        {
            player.SendMessage($"Returned {returned:N0} item(s) to your backpack and canceled the trash timer.");
        }

        return returned;
    }

    private bool ValidateDrop(Mobile from, Item item)
    {
        if (item == this)
        {
            return false;
        }

        if (!CanAcceptTrash(item, out var rejectReason))
        {
            if (!string.IsNullOrEmpty(rejectReason))
            {
                from.SendMessage(0x22, rejectReason);
            }

            return false;
        }

        return true;
    }

    private void OnItemAccepted(Mobile from)
    {
        if (from is PlayerMobile player)
        {
            _lastDepositor = player;
        }

        StartOrResetGraceTimer();
        from.SendMessage(
            BritanniaToken.TokenHue,
            "Item added to Trash for Tokens bag. Converts in 3 minutes (retrieve anytime or double-click to convert now)."
        );
    }

    private void StartOrResetGraceTimer()
    {
        _emptyToken.Cancel();
        Timer.StartTimer(GraceDuration, OnGraceTimerExpired, out _emptyToken);
    }

    private void OnGraceTimerExpired()
    {
        if (Deleted || Items.Count == 0)
        {
            return;
        }

        var owner = ResolveOwner();
        if (owner != null)
        {
            EmptyForTokens(owner);
        }
    }

    private PlayerMobile ResolveOwner()
    {
        if (RootParent is PlayerMobile rootPlayer && !rootPlayer.Deleted)
        {
            return rootPlayer;
        }

        if (_lastDepositor is { Deleted: false })
        {
            return _lastDepositor;
        }

        return null;
    }

    private static bool IsProtectedEconomyItem(Item item) =>
        item is Gold or BankCheck or BritanniaToken or BritanniaDollar or WeaponRecyclingToken or
            TokenLedger or BritanniaDollarLedger or TrashForTokensBag or BaseHoldingBag;

    private static int ScoreEquipment(int nonZeroPropertyCount, int artifactRarity)
    {
        if (nonZeroPropertyCount <= 0 && artifactRarity <= 0)
        {
            return NonMagicEquipmentTokens;
        }

        var score = Math.Clamp(5 + 8 * nonZeroPropertyCount, MinMagicEquipmentTokens, MaxBaseMagicEquipmentTokens);
        if (artifactRarity > 0)
        {
            score = (int)Math.Round(score * 1.5);
        }

        return Math.Min(HardCapPerItem, score);
    }

    private static int ApplyHourlySoftCap(PlayerMobile player, int rawTokens, out bool diminished)
    {
        diminished = false;
        var record = BritanniaEconomyPersistence.GetOrCreateCharacter(player);
        if (record == null)
        {
            return rawTokens;
        }

        var now = Core.TickCount;
        if (!record.TrashWindowInitialized || now - record.TrashWindowStartTick >= HourlyWindowMs)
        {
            record.TrashWindowInitialized = true;
            record.TrashWindowStartTick = now;
            record.HourlyTrashTokens = 0;
        }

        var remainingFull = Math.Max(0, HourlySoftCap - record.HourlyTrashTokens);
        int finalTokens;

        if (rawTokens <= remainingFull)
        {
            finalTokens = rawTokens;
        }
        else
        {
            diminished = true;
            var overflow = rawTokens - remainingFull;
            var scaledOverflow = Math.Max(1, (int)Math.Round(overflow * PostCapMultiplier));
            finalTokens = remainingFull + scaledOverflow;
        }

        record.HourlyTrashTokens += finalTokens;
        return finalTokens;
    }

    private static int CountAttributes(AosAttributes attributes)
    {
        if (attributes == null || attributes.IsEmpty)
        {
            return 0;
        }

        var count = 0;
        for (var i = 0; i < _aosAttributeFlags.Length; i++)
        {
            if (attributes[_aosAttributeFlags[i]] != 0)
            {
                count++;
            }
        }

        return count;
    }

    private static int CountWeaponAttributes(AosWeaponAttributes attributes)
    {
        if (attributes == null || attributes.IsEmpty)
        {
            return 0;
        }

        var count = 0;
        for (var i = 0; i < _weaponAttributeFlags.Length; i++)
        {
            if (attributes[_weaponAttributeFlags[i]] != 0)
            {
                count++;
            }
        }

        return count;
    }

    private static int CountArmorAttributes(AosArmorAttributes attributes)
    {
        if (attributes == null || attributes.IsEmpty)
        {
            return 0;
        }

        var count = 0;
        for (var i = 0; i < _armorAttributeFlags.Length; i++)
        {
            if (attributes[_armorAttributeFlags[i]] != 0)
            {
                count++;
            }
        }

        return count;
    }

    private static int CountElementAttributes(AosElementAttributes attributes)
    {
        if (attributes == null || attributes.IsEmpty)
        {
            return 0;
        }

        var count = 0;
        for (var i = 0; i < _elementAttributeFlags.Length; i++)
        {
            if (attributes[_elementAttributeFlags[i]] != 0)
            {
                count++;
            }
        }

        return count;
    }

    private static int CountSkillBonuses(AosSkillBonuses bonuses)
    {
        if (bonuses == null || bonuses.IsEmpty)
        {
            return 0;
        }

        var count = 0;
        for (var i = 0; i < 5; i++)
        {
            if (bonuses.GetValues(i, out _, out var bonus) && bonus > 0)
            {
                count++;
            }
        }

        return count;
    }

    private static int CountArmorResistBonuses(BaseArmor armor)
    {
        var count = 0;
        if (armor.PhysicalBonus != 0)
        {
            count++;
        }

        if (armor.FireBonus != 0)
        {
            count++;
        }

        if (armor.ColdBonus != 0)
        {
            count++;
        }

        if (armor.PoisonBonus != 0)
        {
            count++;
        }

        if (armor.EnergyBonus != 0)
        {
            count++;
        }

        return count;
    }

    private sealed class EmptyTrashForTokensEntry : ContextMenuEntry
    {
        public EmptyTrashForTokensEntry(bool enabled) : base(6276) => Enabled = enabled; // Salvage All

        public override void OnClick(Mobile from, IEntity target)
        {
            if (from is PlayerMobile { Alive: true } player && target is TrashForTokensBag { Deleted: false } bag)
            {
                if (!bag.IsChildOf(player.Backpack))
                {
                    player.SendLocalizedMessage(1042001); // That must be in your pack for you to use it.
                    return;
                }

                bag.EmptyForTokens(player);
            }
        }
    }

    private sealed class TrashForTokensGump : DynamicGump
    {
        private const int LabelHue = 0x481;
        private const int AccentHue = 0x59;

        private readonly PlayerMobile _player;
        private readonly TrashForTokensBag _bag;

        private TrashForTokensGump(PlayerMobile player, TrashForTokensBag bag) : base(100, 100)
        {
            _player = player;
            _bag = bag;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, TrashForTokensBag bag)
        {
            if (player is not { Deleted: false, NetState: not null } || bag is not { Deleted: false })
            {
                return;
            }

            player.CloseGump<TrashForTokensGump>();
            player.SendGump(new TrashForTokensGump(player, bag));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var estimate = _bag.EstimateTotalTokens();
            var count = _bag.Items.Count;

            builder.AddPage();
            builder.AddBackground(0, 0, 360, 195, 0x13BE);
            builder.AddAlphaRegion(10, 10, 340, 175);

            builder.AddLabel(22, 16, AccentHue, "Trash for Tokens Bag");
            builder.AddLabel(22, 46, LabelHue, $"Items waiting: {count:N0}");
            builder.AddLabel(22, 68, AccentHue, $"Estimated salvage: {estimate:N0} Britannia Tokens");
            builder.AddLabel(22, 92, 0x3B2, "Auto-converts 3 minutes after your last drop.");

            builder.AddButton(22, 122, 4005, 4007, 1);
            builder.AddLabel(58, 124, LabelHue, "Empty Trash for Tokens Now");

            builder.AddButton(22, 152, 4017, 4019, 2);
            builder.AddLabel(58, 154, LabelHue, "Return All Items & Cancel Timer");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _bag.Deleted || !_player.CheckAlive() || info.ButtonID == 0)
            {
                return;
            }

            if (!_bag.IsChildOf(_player.Backpack))
            {
                _player.SendLocalizedMessage(1042001);
                return;
            }

            if (info.ButtonID == 1)
            {
                _bag.EmptyForTokens(_player);
            }
            else if (info.ButtonID == 2)
            {
                _bag.ReturnAllToBackpack(_player);
            }
        }
    }
}
