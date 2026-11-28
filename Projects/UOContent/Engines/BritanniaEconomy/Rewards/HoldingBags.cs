using System;
using ModernUO.Serialization;

namespace Server.Items;

[SerializationGenerator(0)]
public abstract partial class BaseHoldingBag : Bag
{
    protected BaseHoldingBag(int hue)
    {
        Hue = hue;
        LootType = LootType.Blessed;
    }

    public virtual bool WeightlessContents => true;
    public virtual int Capacity => 20;

    public override int DefaultMaxItems => Capacity;
    public override int DefaultMaxWeight => WeightlessContents ? 0 : base.DefaultMaxWeight;
    public override double DefaultWeight => 1.0;

    public virtual bool AcceptsItem(Item item) => item is not BaseHoldingBag;

    public override DeathMoveResult OnParentDeath(Mobile parent) => DeathMoveResult.MoveToBackpack;
    public override DeathMoveResult OnInventoryDeath(Mobile parent) => DeathMoveResult.MoveToBackpack;

    public override bool CheckHold(Mobile m, Item item, bool message, bool checkItems, int plusItems, int plusWeight)
    {
        if (item == null || item == this || item is BaseHoldingBag)
        {
            if (message)
            {
                m?.SendMessage("You cannot place a holding bag inside another holding bag.");
            }

            return false;
        }

        if (!AcceptsItem(item))
        {
            if (message)
            {
                m?.SendMessage("That item cannot be stored in this bag.");
            }

            return false;
        }

        if (checkItems && TotalItems + plusItems > MaxItems)
        {
            if (message)
            {
                m?.SendLocalizedMessage(1008149); // That container cannot hold more items.
            }

            return false;
        }

        var adjustedWeight = WeightlessContents ? plusWeight - item.PileWeight : plusWeight;
        return base.CheckHold(m, item, message, checkItems, plusItems, adjustedWeight);
    }

    public override int GetTotal(TotalType type) =>
        WeightlessContents && type == TotalType.Weight ? 0 : base.GetTotal(type);

    public override void UpdateTotal(Item sender, TotalType type, int delta)
    {
        if (WeightlessContents && type == TotalType.Weight)
        {
            return;
        }

        base.UpdateTotal(sender, type, delta);
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Capacity"}\t{TotalItems}/{MaxItems}");
        list.Add(WeightlessContents ? "Weightless Contents (Death-Safe)" : "Blessed Keeping Bag (Death-Safe)");
    }
}

[SerializationGenerator(0)]
public sealed partial class HugeBagOfHolding : BaseHoldingBag
{
    [Constructible]
    public HugeBagOfHolding() : base(0x489)
    {
    }

    public override string DefaultName => "huge bag of holding";
    public override int Capacity => 40;
    public override bool WeightlessContents => true;
}

[SerializationGenerator(0)]
public sealed partial class LargeBagOfHolding : BaseHoldingBag
{
    [Constructible]
    public LargeBagOfHolding() : base(0x482)
    {
    }

    public override string DefaultName => "large bag of holding";
    public override int Capacity => 20;
    public override bool WeightlessContents => true;
}

[SerializationGenerator(0)]
public sealed partial class SmallBagOfKeeping : BaseHoldingBag
{
    [Constructible]
    public SmallBagOfKeeping() : base(0x59)
    {
    }

    public override string DefaultName => "small bag of keeping";
    public override int Capacity => 10;
    public override bool WeightlessContents => false;
}

[SerializationGenerator(0)]
public sealed partial class PowerScrollBag : BaseHoldingBag
{
    [Constructible]
    public PowerScrollBag() : base(0x481)
    {
    }

    public override string DefaultName => "power scroll bag";
    public override int Capacity => 125;
    public override bool WeightlessContents => true;

    public override bool AcceptsItem(Item item) => item is PowerScroll or StatCapScroll;

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add("Stores Power Scrolls & Stat Cap Scrolls");
    }
}
