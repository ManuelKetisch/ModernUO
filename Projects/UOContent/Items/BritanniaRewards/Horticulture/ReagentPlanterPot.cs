using System;
using ModernUO.Serialization;
using Server.Gumps;
using Server.Mobiles;
using Server.Multis;
using Server.Network;
using Server.Targeting;

namespace Server.Items;

public enum ReagentGrowthStage
{
    Empty = 0,
    Seedling = 1,
    Sprout = 2,
    Budding = 3,
    Mature = 4
}

[SerializationGenerator(0)]
public partial class ReagentPlanterPot : Item
{
    public const int TotalHarvestsPerPlanting = 10;
    public const int MinBaseYield = 15;
    public const int MaxBaseYield = 30;
    public const int MaxFertileDirt = 10;
    public const double BonusSeedChance = 0.25;

    public static readonly TimeSpan BaseGrowthDuration = TimeSpan.FromMinutes(60.0);
    public static readonly TimeSpan HarvestCooldown = TimeSpan.FromHours(2.0);

    [SerializableField(0)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private bool _hasSeed;

    [SerializableField(1)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private ReagentSeedKind _seedKind;

    [AnchoredDateTime]
    [SerializableField(2)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private DateTime _plantedAt;

    [AnchoredDateTime]
    [SerializableField(3)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private DateTime _lastHarvestAt;

    [SerializableField(4)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private int _harvestsRemaining;

    [SerializableField(5)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private bool _watered;

    [SerializableField(6)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private int _fertileDirtCharges;

    [Constructible]
    public ReagentPlanterPot() : base(0x1602)
    {
        Hue = 0;
    }

    public override string DefaultName => _hasSeed
        ? $"{ReagentSeedCatalog.GetSpec(_seedKind).DisplayName} planter pot"
        : "reagent planter pot";

    public override double DefaultWeight => 5.0;

    public TimeSpan EffectiveGrowthDuration
    {
        get
        {
            var seconds = BaseGrowthDuration.TotalSeconds;
            if (_watered)
            {
                seconds *= 0.65;
            }

            if (_fertileDirtCharges > 0)
            {
                seconds *= 0.75;
            }

            return TimeSpan.FromSeconds(Math.Max(60.0, seconds));
        }
    }

    public ReagentGrowthStage GetStage(DateTime now)
    {
        if (!_hasSeed)
        {
            return ReagentGrowthStage.Empty;
        }

        var elapsed = now - _plantedAt;
        var duration = EffectiveGrowthDuration;
        if (elapsed >= duration)
        {
            return ReagentGrowthStage.Mature;
        }

        var ratio = Math.Clamp(elapsed.TotalSeconds / duration.TotalSeconds, 0.0, 0.999);
        return ratio switch
        {
            < 0.33 => ReagentGrowthStage.Seedling,
            < 0.66 => ReagentGrowthStage.Sprout,
            _      => ReagentGrowthStage.Budding
        };
    }

    public TimeSpan GetTimeUntilMature(DateTime now)
    {
        if (!_hasSeed)
        {
            return TimeSpan.Zero;
        }

        var remaining = _plantedAt + EffectiveGrowthDuration - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public TimeSpan GetTimeUntilNextHarvest(DateTime now)
    {
        if (!_hasSeed)
        {
            return TimeSpan.Zero;
        }

        var matureRemaining = GetTimeUntilMature(now);
        if (matureRemaining > TimeSpan.Zero)
        {
            return matureRemaining;
        }

        if (_lastHarvestAt == DateTime.MinValue)
        {
            return TimeSpan.Zero;
        }

        var cooldownRemaining = _lastHarvestAt + HarvestCooldown - now;
        return cooldownRemaining > TimeSpan.Zero ? cooldownRemaining : TimeSpan.Zero;
    }

    public bool CanHarvest(DateTime now) =>
        _hasSeed && _harvestsRemaining > 0 && GetStage(now) == ReagentGrowthStage.Mature &&
        GetTimeUntilNextHarvest(now) <= TimeSpan.Zero;

    public bool TryPlant(PlayerMobile player, ReagentSeed seed) => TryPlant(player, seed, Core.Now);

    public bool TryPlant(PlayerMobile player, ReagentSeed seed, DateTime now)
    {
        if (!CheckAccess(player) || seed == null || seed.Deleted || !seed.IsChildOf(player.Backpack))
        {
            return false;
        }

        if (_hasSeed)
        {
            player.SendMessage("This planter pot already has a reagent plant growing.");
            return false;
        }

        _seedKind = seed.Kind;
        _hasSeed = true;
        _plantedAt = now;
        _lastHarvestAt = DateTime.MinValue;
        _harvestsRemaining = TotalHarvestsPerPlanting;
        _watered = false;
        seed.Consume(1);

        RefreshVisual(now);
        this.MarkDirty();
        InvalidateProperties();
        player.PlaySound(0x12D);
        player.SendMessage($"You plant {ReagentSeedCatalog.GetSpec(_seedKind).DisplayName} in the planter pot.");
        return true;
    }

    public bool TryWater(PlayerMobile player, BaseBeverage beverage = null) => TryWater(player, beverage, Core.Now);

    public bool TryWater(PlayerMobile player, BaseBeverage beverage, DateTime now)
    {
        if (!CheckAccess(player))
        {
            return false;
        }

        if (!_hasSeed)
        {
            player.SendMessage("Plant a reagent seed before watering the pot.");
            return false;
        }

        if (_watered)
        {
            player.SendMessage("This planter pot is already well-watered.");
            return false;
        }

        var source = beverage;
        if (source == null && player.Backpack != null)
        {
            source = player.Backpack.FindItemByType<BaseBeverage>(
                predicate: b => !b.Deleted && !b.IsEmpty && b.Content == BeverageType.Water
            );
        }

        if (source == null || source.Deleted || source.IsEmpty || source.Content != BeverageType.Water ||
            !source.IsChildOf(player.Backpack))
        {
            player.SendMessage("You need a pitcher or container of water in your backpack.");
            return false;
        }

        source.Quantity--;
        _watered = true;
        RefreshVisual(now);
        this.MarkDirty();
        InvalidateProperties();
        player.PlaySound(0x04E);
        player.SendMessage("You water the reagent plant, accelerating its growth.");
        return true;
    }

    public bool TryApplyFertileDirt(PlayerMobile player, FertileDirt dirt = null) =>
        TryApplyFertileDirt(player, dirt, Core.Now);

    public bool TryApplyFertileDirt(PlayerMobile player, FertileDirt dirt, DateTime now)
    {
        if (!CheckAccess(player))
        {
            return false;
        }

        if (_fertileDirtCharges >= MaxFertileDirt)
        {
            player.SendMessage("This planter pot is already enriched with maximum fertile dirt.");
            return false;
        }

        var source = dirt ?? player.Backpack?.FindItemByType<FertileDirt>();
        if (source == null || source.Deleted || source.Amount < 1 || !source.IsChildOf(player.Backpack))
        {
            player.SendMessage("You need fertile dirt in your backpack.");
            return false;
        }

        var toAdd = Math.Min(MaxFertileDirt - _fertileDirtCharges, source.Amount);
        source.Consume(toAdd);
        _fertileDirtCharges += toAdd;
        RefreshVisual(now);
        this.MarkDirty();
        InvalidateProperties();
        player.PlaySound(0x12E);
        player.SendMessage($"You enrich the planter pot with {toAdd} fertile dirt ({_fertileDirtCharges}/{MaxFertileDirt}).");
        return true;
    }

    public int TryHarvest(PlayerMobile player, out bool receivedBonusSeed) =>
        TryHarvest(player, Core.Now, out receivedBonusSeed);

    public int TryHarvest(PlayerMobile player, DateTime now, out bool receivedBonusSeed)
    {
        receivedBonusSeed = false;

        if (!CheckAccess(player) || player.Backpack == null)
        {
            return 0;
        }

        if (!_hasSeed)
        {
            player.SendMessage("This planter pot is empty.");
            return 0;
        }

        if (!CanHarvest(now))
        {
            var wait = GetTimeUntilNextHarvest(now);
            player.SendMessage($"Not ready to harvest yet ({Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes))} min remaining).");
            return 0;
        }

        var hasFertileBoost = _fertileDirtCharges > 0;
        var baseAmount = Utility.RandomMinMax(MinBaseYield, MaxBaseYield);
        var yieldAmount = hasFertileBoost ? (int)Math.Round(baseAmount * 1.25) : baseAmount;
        var kind = _seedKind;

        var reagent = ReagentSeedCatalog.CreateReagent(kind, yieldAmount);
        if (!player.Backpack.TryDropItem(player, reagent, false))
        {
            reagent.MoveToWorld(player.Location, player.Map);
        }

        if (Utility.RandomDouble() < BonusSeedChance)
        {
            receivedBonusSeed = true;
            var bonusSeed = new ReagentSeed(kind, 1);
            if (!player.Backpack.TryDropItem(player, bonusSeed, false))
            {
                bonusSeed.MoveToWorld(player.Location, player.Map);
            }
        }

        if (hasFertileBoost)
        {
            _fertileDirtCharges--;
        }

        _lastHarvestAt = now;
        _harvestsRemaining--;

        var spec = ReagentSeedCatalog.GetSpec(kind);
        if (_harvestsRemaining <= 0)
        {
            _hasSeed = false;
            _watered = false;
            _plantedAt = DateTime.MinValue;
            _lastHarvestAt = DateTime.MinValue;
            player.SendMessage($"You harvest {yieldAmount} {spec.DisplayName}. The plant has finished its cycle and the pot is ready to replant.");
        }
        else
        {
            player.SendMessage($"You harvest {yieldAmount} {spec.DisplayName} ({_harvestsRemaining} harvests remaining).");
        }

        if (receivedBonusSeed)
        {
            player.SendMessage($"You also recover a bonus {spec.DisplayName} reagent seed!");
        }

        RefreshVisual(now);
        this.MarkDirty();
        InvalidateProperties();
        player.PlaySound(0x057);
        return yieldAmount;
    }

    public override bool OnDragDrop(Mobile from, Item dropped)
    {
        if (from is PlayerMobile player)
        {
            if (dropped is ReagentSeed seed)
            {
                return TryPlant(player, seed);
            }

            if (dropped is FertileDirt dirt)
            {
                return TryApplyFertileDirt(player, dirt);
            }
        }

        return base.OnDragDrop(from, dropped);
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile player || !CheckAccess(player))
        {
            return;
        }

        RefreshVisual(Core.Now);
        ReagentPlanterGump.DisplayTo(player, this);
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);

        if (!_hasSeed)
        {
            list.Add("Empty · Double-click or drop a Reagent Seed to plant.");
            if (_fertileDirtCharges > 0)
            {
                list.Add($"Fertile Dirt: {_fertileDirtCharges}/{MaxFertileDirt}");
            }

            return;
        }

        var now = Core.Now;
        var stage = GetStage(now);
        var spec = ReagentSeedCatalog.GetSpec(_seedKind);
        list.Add($"Crop: {spec.DisplayName} · Stage: {stage}");

        if (CanHarvest(now))
        {
            list.Add($"Ready to harvest ({_harvestsRemaining}/{TotalHarvestsPerPlanting} left)");
        }
        else
        {
            var wait = GetTimeUntilNextHarvest(now);
            list.Add($"Next harvest in {Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes))} min ({_harvestsRemaining}/{TotalHarvestsPerPlanting} left)");
        }

        if (_watered || _fertileDirtCharges > 0)
        {
            var waterStatus = _watered ? "Watered" : "Dry";
            list.Add($"{waterStatus} · Fertile Dirt {_fertileDirtCharges}/{MaxFertileDirt}");
        }
    }

    private void RefreshVisual(DateTime now)
    {
        var stage = GetStage(now);
        ItemID = stage switch
        {
            ReagentGrowthStage.Empty    => 0x1602,
            ReagentGrowthStage.Seedling => 0x1600,
            ReagentGrowthStage.Sprout   => 0x0C8E,
            ReagentGrowthStage.Budding  => 0x0C8B,
            _                           => 0x0C86
        };
        Hue = _hasSeed ? ReagentSeedCatalog.GetSpec(_seedKind).Hue : 0;
    }

    internal bool CheckAccess(PlayerMobile player)
    {
        if (player == null || player.Deleted || !player.CheckAlive() || Deleted)
        {
            return false;
        }

        if (IsChildOf(player.Backpack))
        {
            return true;
        }

        if (Parent == null && Map == player.Map && player.InRange(Location, 3))
        {
            var house = BaseHouse.FindHouseAt(this);
            if (house == null || house.IsFriend(player))
            {
                return true;
            }

            player.SendLocalizedMessage(502092); // You must be in your house to do this.
            return false;
        }

        player.SendMessage("Keep the planter pot in your backpack or stand within 3 tiles of it.");
        return false;
    }

    private sealed class ReagentPlanterGump : DynamicGump
    {
        private const int PlantButton = 1;
        private const int WaterButton = 2;
        private const int FertileButton = 3;
        private const int HarvestButton = 4;
        private const int TextHue = 0x481;
        private const int AccentHue = 0x44;
        private const int MutedHue = 0x3B2;

        private readonly PlayerMobile _player;
        private readonly ReagentPlanterPot _pot;

        private ReagentPlanterGump(PlayerMobile player, ReagentPlanterPot pot) : base(90, 90)
        {
            _player = player;
            _pot = pot;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, ReagentPlanterPot pot)
        {
            if (player == null || player.Deleted || player.NetState == null || pot == null || pot.Deleted)
            {
                return;
            }

            player.SendGump(new ReagentPlanterGump(player, pot));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var now = Core.Now;
            var stage = _pot.GetStage(now);

            builder.AddPage();
            builder.AddBackground(0, 0, 390, 275, 0x13BE);
            builder.AddLabel(22, 16, AccentHue, "Reagent Planter Pot");

            if (!_pot.HasSeed)
            {
                builder.AddLabel(22, 48, TextHue, "Status: Empty");
                builder.AddLabel(22, 72, MutedHue, "Plant any Magery or Necromancy Reagent Seed.");
                builder.AddButton(22, 112, 0xFA5, 0xFA7, PlantButton);
                builder.AddLabel(58, 112, TextHue, "Plant Seed from Backpack");
            }
            else
            {
                var spec = ReagentSeedCatalog.GetSpec(_pot.SeedKind);
                builder.AddLabel(22, 48, TextHue, $"Crop: {spec.DisplayName}  ({stage})");
                builder.AddLabel(22, 72, TextHue, $"Harvests left: {_pot.HarvestsRemaining} / {TotalHarvestsPerPlanting}");
                var wait = _pot.GetTimeUntilNextHarvest(now);
                if (_pot.CanHarvest(now))
                {
                    builder.AddLabel(22, 96, AccentHue, "Ready to harvest now!");
                }
                else
                {
                    builder.AddLabel(22, 96, MutedHue, $"Next harvest in {Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes))} min");
                }

                builder.AddButton(22, 130, 0xFA5, 0xFA7, HarvestButton);
                builder.AddLabel(58, 130, TextHue, "Harvest Reagents");

                builder.AddButton(22, 164, 0xFA5, 0xFA7, WaterButton);
                builder.AddLabel(58, 164, TextHue, _pot.Watered ? "Watered (Growth Boosted)" : "Water Plant (+35% speed)");
            }

            builder.AddButton(22, 198, 0xFA5, 0xFA7, FertileButton);
            builder.AddLabel(58, 198, TextHue, $"Add Fertile Dirt ({_pot.FertileDirtCharges}/{MaxFertileDirt})");
            builder.AddLabel(22, 236, MutedHue, "Yields 15-30 regs (+25% w/ fertile dirt) + 25% seed chance.");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || info.ButtonID == 0 || !_pot.CheckAccess(_player))
            {
                return;
            }

            switch (info.ButtonID)
            {
                case PlantButton:
                    _player.SendMessage("Choose a Reagent Seed in your backpack.");
                    _player.BeginTarget(1, false, TargetFlags.None, (user, target) =>
                    {
                        if (user is PlayerMobile pm && target is ReagentSeed seed)
                        {
                            _pot.TryPlant(pm, seed);
                        }

                        if (_pot.CheckAccess(_player))
                        {
                            DisplayTo(_player, _pot);
                        }
                    });
                    return;

                case WaterButton:
                    _pot.TryWater(_player);
                    DisplayTo(_player, _pot);
                    return;

                case FertileButton:
                    _pot.TryApplyFertileDirt(_player);
                    DisplayTo(_player, _pot);
                    return;

                case HarvestButton:
                    _pot.TryHarvest(_player, out _);
                    DisplayTo(_player, _pot);
                    return;
            }
        }
    }
}
