using System;
using ModernUO.Serialization;
using Server.Commands;
using Server.Engines.Craft;
using Server.Mobiles;
using Server.Targeting;

namespace Server.Items;

[SerializationGenerator(2, false)]
public abstract partial class BaseOre : Item
{
    public BaseOre(CraftResource resource, int amount = 1) : base(RandomSize())
    {
        Stackable = true;
        Amount = amount;
        Hue = CraftResources.GetHue(resource);

        _resource = resource;
    }

    [SerializableField(0, fieldChanged: nameof(OnResourceChanged))]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    [InvalidateProperties]
    private CraftResource _resource;

    private void OnResourceChanged(CraftResource oldValue, CraftResource newValue)
    {
        Hue = CraftResources.GetHue(newValue);
    }

    public override int LabelNumber
    {
        get
        {
            if (_resource is >= CraftResource.DullCopper and <= CraftResource.Valorite)
            {
                return 1042845 + (_resource - CraftResource.DullCopper);
            }

            return 1042853; // iron ore;
        }
    }

    public override double DefaultWeight => ItemID switch
    {
        0x19B7 => 0.5,
        0x19B8 or 0x19BA => 1.75,
        0x19B9 => 3.0,
        _ => base.DefaultWeight / 4.0
    };

    public abstract BaseIngot GetIngot();

    private void Deserialize(IGenericReader reader, int version)
    {
        // Use this line instead if you are getting world loading issues
        _resource = (CraftResource)reader.ReadByte();
        // _resource = (CraftResource)reader.ReadInt();
    }

    private static int RandomSize() =>
        Utility.RandomDouble() switch
        {
            < 0.125  => 0x19B7, // Small
            < 0.1875 => 0x19B8, // Medium clump
            < 0.25   => 0x19BA, // Medium
            _        => 0x19B9  // Large
        };

    public override bool CanStackWith(Item dropped) =>
        base.CanStackWith(dropped) &&
        (dropped as BaseOre)?._resource == _resource;

    public override void AddNameProperty(IPropertyList list)
    {
        if (Amount > 1)
        {
            list.Add(1050039, $"{Amount}\t{1026583:#}"); // ~1_NUMBER~ ~2_ITEMNAME~
        }
        else
        {
            list.Add(1026583); // ore
        }
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);

        if (!CraftResources.IsStandard(_resource))
        {
            var num = CraftResources.GetLocalizationNumber(_resource);

            if (num > 0)
            {
                list.Add(num);
            }
            else
            {
                list.Add(CraftResources.GetName(_resource));
            }
        }
    }

    public static void Configure()
    {
        CommandSystem.Register("SmeltOne", AccessLevel.Player, SmeltOne_OnCommand);
        CommandSystem.Register("SmeltBackpack", AccessLevel.Player, SmeltBackpack_OnCommand);
        CommandSystem.Register("StopSmelting", AccessLevel.Player, StopSmelting_OnCommand);
    }

    [Usage("SmeltOne")]
    [Description("Smelt one piece of ore from a pile in your backpack.")]
    private static void SmeltOne_OnCommand(CommandEventArgs e)
    {
        var from = e.Mobile;
        if (!from.CheckAlive())
        {
            return;
        }

        if (from.Target != null)
        {
            from.SendMessage("Finish the current target before smelting.");
            return;
        }

        from.SendMessage("Select an ore pile in your backpack.");
        from.BeginTarget(2, false, TargetFlags.None, SelectOreForSingleSmelt);
    }

    private static void SelectOreForSingleSmelt(Mobile from, object targeted)
    {
        if (targeted is not BaseOre ore)
        {
            from.SendMessage("Select an ore pile in your backpack.");
            return;
        }

        if (CanSmeltOne(from, ore))
        {
            from.SendMessage("Select a forge to smelt one piece of ore.");
            from.Target = new InternalTarget(ore, singlePiece: true);
        }
    }

    private static bool CanSmeltOne(Mobile from, BaseOre ore)
    {
        if (!TradeToolAccess.InBackpack(from, ore) || ore.Amount <= 0)
        {
            from.SendMessage("Keep the ore in your backpack to smelt one piece.");
            return false;
        }

        if (ore.ItemID == 0x19B7)
        {
            from.SendMessage("One small ore piece cannot make an ingot. Smelt small ore in pairs.");
            return false;
        }

        return true;
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (!Movable)
        {
            return;
        }

        if (RootParent is BaseCreature)
        {
            from.SendLocalizedMessage(500447); // That is not accessible
        }
        else if (from.InRange(GetWorldLocation(), 2))
        {
            // Select the forge on which to smelt the ore, or another pile of ore with which to combine it.
            from.SendLocalizedMessage(501971);
            from.Target = new InternalTarget(this);
        }
        else
        {
            from.SendLocalizedMessage(501976); // The ore is too far away.
        }
    }

    private static bool IsForge(object obj)
    {
        if (Core.ML && obj is Mobile { IsDeadBondedPet: true })
        {
            return false;
        }

        if (obj.GetType().IsDefined(typeof(ForgeAttribute), false))
        {
            return true;
        }

        var itemID = obj switch
        {
            Item item           => item.ItemID,
            StaticTarget target => target.ItemID,
            _                   => 0
        };

        return itemID is 4017 or >= 6522 and <= 6569 or 11736;
    }

    private double SmeltingDifficulty => _resource switch
    {
        CraftResource.DullCopper => 65.0,
        CraftResource.ShadowIron => 70.0,
        CraftResource.Copper     => 75.0,
        CraftResource.Bronze     => 80.0,
        CraftResource.Gold       => 85.0,
        CraftResource.Agapite    => 90.0,
        CraftResource.Verite     => 95.0,
        CraftResource.Valorite   => 99.0,
        _                        => Math.Max(50, ExcelsiorMaterials.RequiredSkill(_resource))
    };

    private bool TrySmeltAtForge(
        Mobile from, object forge, int batchSize = 0, BaseOre pairedOre = null, Container destination = null
    )
    {
        if (forge is MobileForge { Parent: not null } portable && !portable.CanSmelt(from, this))
        {
            return false;
        }

        var difficulty = SmeltingDifficulty;
        if (difficulty > 50.0 && difficulty > from.Skills.Mining.Value)
        {
            from.SendLocalizedMessage(501986); // You have no idea how to smelt this strange ore!
            return false;
        }

        var count = batchSize > 0 ? batchSize : Math.Min(Amount, 30000);
        if (count <= 0 || ItemID == 0x19B7 && count < 2)
        {
            from.SendLocalizedMessage(501987); // There is not enough metal-bearing ore to make an ingot.
            return false;
        }

        if (!from.CheckTargetSkill(SkillName.Mining, forge, difficulty - 25.0, difficulty + 25.0))
        {
            if (batchSize > 0)
            {
                ConsumeSmeltingBatch(count, pairedOre);
                if (count == 1)
                {
                    from.SendMessage("You fail to smelt the ore and lose one piece.");
                }
                else
                {
                    from.SendMessage("You fail to smelt the two small ore pieces.");
                }
            }
            else
            {
                if (Amount < 2)
                {
                    ItemID = ItemID == 0x19B9 ? 0x19B8 : 0x19B7;
                }
                else
                {
                    Amount /= 2;
                }

                from.SendLocalizedMessage(501990); // You burn away the impurities but are left with less useable metal.
            }

            return true;
        }

        var ingotAmount = count;
        if (ItemID == 0x19B7)
        {
            ingotAmount = count / 2;
            count = ingotAmount * 2;
        }
        else if (ItemID == 0x19B9)
        {
            ingotAmount = count * 2;
        }

        var ingot = GetIngot();
        ingot.Amount = ingotAmount;
        if (destination != null)
        {
            if (!StorePackAnimalIngots(from, destination, ingot, count, pairedOre))
            {
                ingot.Delete();
                from.SendMessage("Your pack animal has no room for the ingots.");
                return false;
            }

            ConsumeSmeltingBatch(count, pairedOre);
            from.SendMessage("You smelt the ore and put the ingots in your pack animal's backpack.");
            return true;
        }

        ConsumeSmeltingBatch(count, pairedOre);
        var packed = from.AddToBackpack(ingot);
        from.SendLocalizedMessage(501988); // You smelt the ore and put the metal in your backpack.
        if (!packed && batchSize > 0)
        {
            from.SendMessage("Your backpack is full. The last ingots are at your feet.");
        }

        return packed;
    }

    private bool StorePackAnimalIngots(Mobile from, Container pack, Item ingot, int count, BaseOre pairedOre)
    {
        // The input is still in the pack. Check the capacity it will free upon consumption.
        var remaining = Amount - (pairedOre == null ? count : 1);
        var weightDelta = (int)Math.Ceiling(Weight * remaining) - PileWeight;
        var itemDelta = remaining == 0 ? -1 : 0;
        if (pairedOre != null)
        {
            weightDelta += (int)Math.Ceiling(pairedOre.Weight * (pairedOre.Amount - 1)) - pairedOre.PileWeight;
            itemDelta -= pairedOre.Amount == 1 ? 1 : 0;
        }

        if (pack.CheckHold(from, ingot, false, false, 0, weightDelta))
        {
            foreach (var stack in pack.Items)
            {
                if (stack.StackWith(from, ingot, false))
                {
                    return true;
                }
            }
        }

        if (!pack.CheckHold(from, ingot, false, true, itemDelta, weightDelta))
        {
            return false;
        }

        pack.DropItem(ingot);
        return true;
    }

    private void ConsumeSmeltingBatch(int count, BaseOre pairedOre)
    {
        if (pairedOre == null)
        {
            Consume(count);
            return;
        }

        Consume(1);
        pairedOre.Consume(1);
    }

    private class InternalTarget : Target
    {
        private readonly BaseOre m_Ore;
        private readonly bool _singlePiece;

        public InternalTarget(BaseOre ore, bool singlePiece = false) : base(2, false, TargetFlags.None)
        {
            m_Ore = ore;
            _singlePiece = singlePiece;
        }

        protected override void OnTarget(Mobile from, object targeted)
        {
            if (m_Ore.Deleted)
            {
                return;
            }

            if (_singlePiece && !CanSmeltOne(from, m_Ore))
            {
                return;
            }

            if (!from.InRange(m_Ore.GetWorldLocation(), 2))
            {
                from.SendLocalizedMessage(501976); // The ore is too far away.
                return;
            }

            if (!_singlePiece && targeted is BaseOre ore)
            {
                OnTargetOre(from, ore);
                return;
            }

            if (IsForge(targeted))
            {
                m_Ore.TrySmeltAtForge(from, targeted, _singlePiece ? 1 : 0);
            }
            else if (_singlePiece)
            {
                from.SendMessage("Select a forge to smelt ore.");
            }
        }

        private static int OreUnitsPerPile(int itemId) => itemId switch
        {
            0x19B7 => 2,
            0x19B9 => 8,
            _ => 4
        };

        private void OnTargetOre(Mobile from, BaseOre ore)
        {
            if (!ore.Movable)
            {
                return;
            }

            if (m_Ore == ore)
            {
                from.SendLocalizedMessage(501972); // Select another pile or ore with which to combine this.
                from.Target = new InternalTarget(ore);
                return;
            }

            if (ore._resource != m_Ore._resource)
            {
                from.SendLocalizedMessage(501979); // You cannot combine ores of different metals.
                return;
            }

            var targetUnits = OreUnitsPerPile(ore.ItemID);
            var sourceUnits = OreUnitsPerPile(m_Ore.ItemID);
            var worth = ore.Amount * targetUnits + m_Ore.Amount * sourceUnits;
            if (worth > 15000 * targetUnits)
            {
                from.SendLocalizedMessage(1062844); // There is too much ore to combine.
                return;
            }

            var useSourceSize = sourceUnits < targetUnits;
            var newAmount = worth / Math.Min(targetUnits, sourceUnits);

            if (ore.RootParent is Mobile { Backpack: { MaxWeight: > 0 } backpack } && ore.IsChildOf(backpack))
            {
                var unitWeight = (ore.GetExpandFlags() & ExpandFlag.Weight) != 0
                    ? ore.Weight
                    : useSourceSize ? m_Ore.DefaultWeight : ore.DefaultWeight;
                var addedWeight = (int)Math.Ceiling(unitWeight * newAmount) - ore.PileWeight;
                if (m_Ore.IsChildOf(backpack))
                {
                    addedWeight -= m_Ore.PileWeight;
                }

                if (addedWeight > 0 && backpack.TotalWeight + addedWeight > backpack.MaxWeight)
                {
                    from.SendLocalizedMessage(501978); // The weight is too great to combine in a container.
                    return;
                }
            }

            if (useSourceSize)
            {
                ore.ItemID = m_Ore.ItemID;
            }

            ore.Amount = newAmount;
            m_Ore.Delete();
        }
    }
}

[SerializationGenerator(0, false)]
public partial class IronOre : BaseOre
{
    [Constructible]
    public IronOre(int amount = 1) : base(CraftResource.Iron, amount)
    {
    }

    public IronOre(bool fixedSize) : this()
    {
        if (fixedSize)
        {
            ItemID = 0x19B8;
        }
    }

    public override BaseIngot GetIngot() => new IronIngot();
}

[SerializationGenerator(0, false)]
public partial class DullCopperOre : BaseOre
{
    [Constructible]
    public DullCopperOre(int amount = 1) : base(CraftResource.DullCopper, amount)
    {
    }

    public override BaseIngot GetIngot() => new DullCopperIngot();
}

[SerializationGenerator(0, false)]
public partial class ShadowIronOre : BaseOre
{
    [Constructible]
    public ShadowIronOre(int amount = 1) : base(CraftResource.ShadowIron, amount)
    {
    }

    public override BaseIngot GetIngot() => new ShadowIronIngot();
}

[SerializationGenerator(0, false)]
public partial class CopperOre : BaseOre
{
    [Constructible]
    public CopperOre(int amount = 1) : base(CraftResource.Copper, amount)
    {
    }

    public override BaseIngot GetIngot() => new CopperIngot();
}

[SerializationGenerator(0, false)]
public partial class BronzeOre : BaseOre
{
    [Constructible]
    public BronzeOre(int amount = 1) : base(CraftResource.Bronze, amount)
    {
    }

    public override BaseIngot GetIngot() => new BronzeIngot();
}

[SerializationGenerator(0, false)]
public partial class GoldOre : BaseOre
{
    [Constructible]
    public GoldOre(int amount = 1) : base(CraftResource.Gold, amount)
    {
    }

    public override BaseIngot GetIngot() => new GoldIngot();
}

[SerializationGenerator(0, false)]
public partial class AgapiteOre : BaseOre
{
    [Constructible]
    public AgapiteOre(int amount = 1) : base(CraftResource.Agapite, amount)
    {
    }

    public override BaseIngot GetIngot() => new AgapiteIngot();
}

[SerializationGenerator(0, false)]
public partial class VeriteOre : BaseOre
{
    [Constructible]
    public VeriteOre(int amount = 1) : base(CraftResource.Verite, amount)
    {
    }

    public override BaseIngot GetIngot() => new VeriteIngot();
}

[SerializationGenerator(0, false)]
public partial class ValoriteOre : BaseOre
{
    [Constructible]
    public ValoriteOre(int amount = 1) : base(CraftResource.Valorite, amount)
    {
    }

    public override BaseIngot GetIngot() => new ValoriteIngot();
}
