using System;
using Server.Collections;
using Server.Engines.DataDriven;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class QuestObjectiveHelpers
{
    public static bool MatchesCreatureType(
        BaseCreature victim,
        Type[] targetTypes,
        bool includeSubclasses,
        string[] dataDrivenIds
    )
    {
        if (victim == null)
        {
            return false;
        }

        var hasTypeFilter = targetTypes is { Length: > 0 };
        var hasDataFilter = dataDrivenIds is { Length: > 0 };

        if (!hasTypeFilter && !hasDataFilter)
        {
            return true;
        }

        if (hasDataFilter && victim is DataDrivenCreature dataDriven && !string.IsNullOrEmpty(dataDriven.DefinitionId))
        {
            for (var i = 0; i < dataDrivenIds.Length; i++)
            {
                if (string.Equals(dataDriven.DefinitionId, dataDrivenIds[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        if (hasTypeFilter)
        {
            var victimType = victim.GetType();
            for (var i = 0; i < targetTypes.Length; i++)
            {
                var targetType = targetTypes[i];
                if (targetType == null)
                {
                    continue;
                }

                if (includeSubclasses)
                {
                    if (targetType.IsAssignableFrom(victimType))
                    {
                        return true;
                    }
                }
                else if (victimType == targetType)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool MatchesRegion(Mobile m, Map requiredMap, string requiredRegion)
    {
        if (m == null)
        {
            return false;
        }

        if (requiredMap != null && m.Map != requiredMap)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(requiredRegion))
        {
            return true;
        }

        return MatchesRegionName(m.Region, requiredRegion);
    }

    public static bool MatchesRegionName(Region region, string requiredRegion)
    {
        if (string.IsNullOrWhiteSpace(requiredRegion))
        {
            return true;
        }

        if (region == null)
        {
            return false;
        }

        if (region.IsPartOf(requiredRegion))
        {
            return true;
        }

        var current = region;
        while (current != null)
        {
            if (!string.IsNullOrEmpty(current.Name) &&
                current.Name.Contains(requiredRegion, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    public static bool WasAssistedByControlledPet(PlayerMobile pm, BaseCreature victim)
    {
        if (pm == null || victim == null)
        {
            return false;
        }

        if (victim.DamageEntries.Count == 0)
        {
            return false;
        }

        foreach (var entry in victim.DamageEntries)
        {
            if (entry.HasExpired || entry.DamageGiven <= 0)
            {
                continue;
            }

            if (entry.Damager is BaseCreature bc &&
                ((bc.Controlled && bc.ControlMaster == pm) || (bc.Summoned && bc.SummonMaster == pm)))
            {
                return true;
            }
        }

        return false;
    }

    public static CraftResource GetItemCraftResource(Item item)
    {
        if (item == null)
        {
            return CraftResource.None;
        }

        return item switch
        {
            BaseWeapon weapon        => weapon.Resource,
            BaseArmor armor          => armor.Resource,
            BaseClothing clothing    => clothing.Resource,
            BaseJewel jewel          => jewel.Resource,
            BaseAddonDeed deed       => deed.Resource,
            BaseRunicTool runic      => runic.Resource,
            BaseOre ore              => ore.Resource,
            BaseIngot ingot          => ingot.Resource,
            BaseGranite granite      => granite.Resource,
            BaseScales scales        => scales.Resource,
            BaseHides hides          => hides.Resource,
            BaseLeather leather      => leather.Resource,
            Log log                  => log.Resource,
            Board board              => board.Resource,
            _                        => CraftResources.GetFromType(item.GetType())
        };
    }

    public static bool IsExceptionalQuality(Item item) => item switch
    {
        BaseWeapon weapon          => weapon.Quality == WeaponQuality.Exceptional,
        BaseArmor armor            => armor.Quality == ArmorQuality.Exceptional,
        BaseClothing clothing      => clothing.Quality == ClothingQuality.Exceptional,
        BaseQuiver quiver          => quiver.Quality == ClothingQuality.Exceptional,
        BaseTool tool              => tool.Quality == ToolQuality.Exceptional,
        BaseInstrument instrument  => instrument.Quality == InstrumentQuality.Exceptional,
        Spellbook spellbook        => spellbook.Quality == BookQuality.Exceptional,
        Runebook runebook          => runebook.Quality == BookQuality.Exceptional,
        _                          => false
    };

    public static bool MatchesCraftResource(
        CraftResource actual,
        CraftResource? requiredResource,
        CraftResource[] allowedResources
    )
    {
        if (requiredResource.HasValue && requiredResource.Value != CraftResource.None)
        {
            if (actual != requiredResource.Value)
            {
                return false;
            }
        }

        if (allowedResources is { Length: > 0 })
        {
            for (var i = 0; i < allowedResources.Length; i++)
            {
                if (actual == allowedResources[i])
                {
                    return true;
                }
            }

            return false;
        }

        return true;
    }

    public static int CountMatchingItems(Container root, Predicate<Item> predicate)
    {
        if (root == null || root.Deleted || predicate == null)
        {
            return 0;
        }

        var matches = PooledRefList<Item>.Create();
        try
        {
            CollectMatchingItems(root, predicate, ref matches, out var total);
            return total;
        }
        finally
        {
            matches.Dispose();
        }
    }

    public static void CollectMatchingItems(
        Container root,
        Predicate<Item> predicate,
        ref PooledRefList<Item> matches,
        out int totalAmount
    )
    {
        totalAmount = 0;
        if (root == null || root.Deleted || predicate == null)
        {
            return;
        }

        using var stack = PooledRefList<Container>.Create();
        stack.Add(root);

        while (stack.Count > 0)
        {
            var lastIdx = stack.Count - 1;
            var current = stack[lastIdx];
            stack.RemoveAt(lastIdx);

            var items = current.Items;
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null || item.Deleted)
                {
                    continue;
                }

                if (predicate(item))
                {
                    matches.Add(item);
                    totalAmount += Math.Max(1, item.Amount);
                }
                else if (item is Container subContainer)
                {
                    stack.Add(subContainer);
                }
            }
        }
    }

    public static bool TryConsumeMatchingItems(Container root, Predicate<Item> predicate, int requiredAmount)
    {
        if (requiredAmount <= 0)
        {
            return true;
        }

        if (root == null || root.Deleted || predicate == null)
        {
            return false;
        }

        var matches = PooledRefList<Item>.Create();
        try
        {
            CollectMatchingItems(root, predicate, ref matches, out var totalAvailable);
            if (totalAvailable < requiredAmount)
            {
                return false;
            }

            var remaining = requiredAmount;
            for (var i = 0; i < matches.Count && remaining > 0; i++)
            {
                var item = matches[i];
                if (item == null || item.Deleted)
                {
                    continue;
                }

                if (item.Stackable && item.Amount > remaining)
                {
                    item.Consume(remaining);
                    remaining = 0;
                }
                else
                {
                    remaining -= Math.Max(1, item.Amount);
                    item.Delete();
                }
            }

            return remaining <= 0;
        }
        finally
        {
            matches.Dispose();
        }
    }

    public static void DeleteMatchingItems(Container root, Predicate<Item> predicate)
    {
        if (root == null || root.Deleted || predicate == null)
        {
            return;
        }

        var matches = PooledRefList<Item>.Create();
        try
        {
            CollectMatchingItems(root, predicate, ref matches, out _);

            for (var i = 0; i < matches.Count; i++)
            {
                var item = matches[i];
                if (item is { Deleted: false })
                {
                    item.Delete();
                }
            }
        }
        finally
        {
            matches.Dispose();
        }
    }
}
