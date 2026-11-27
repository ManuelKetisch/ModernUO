using System;
using System.Collections.Generic;
using Server.Engines.DataDriven;
using Server.Items;

namespace Server.Engines.Craft
{
    public enum CraftECA
    {
        ChanceMinusSixty,
        FiftyPercentChanceMinusTenPercent,
        ChanceMinusSixtyToFortyFive
    }

    public abstract class CraftSystem
    {
        private static readonly List<CraftSystem> _registeredSystems = [];

        private readonly Dictionary<Mobile, CraftContext> m_ContextTable = new();
        private readonly HashSet<CraftGroup> _dataDrivenGroups = [];
        private readonly List<int> m_RareRecipes;
        private readonly List<int> m_Recipes;

        public CraftSystem(int minCraftEffect, int maxCraftEffect, double delay)
        {
            MinCraftEffect = minCraftEffect;
            MaxCraftEffect = maxCraftEffect;
            Delay = delay;

            CraftItems = new List<CraftItem>();
            CraftGroups = new List<CraftGroup>();
            CraftSubRes = new CraftSubResCol();
            CraftSubRes2 = new CraftSubResCol();

            m_Recipes = new List<int>();
            m_RareRecipes = new List<int>();

            InitCraftList();

            RegisterSystem(this);
            ApplyDataDrivenRecipes();
        }

        private static void RegisterSystem(CraftSystem system)
        {
            if (!_registeredSystems.Contains(system))
            {
                _registeredSystems.Add(system);
            }
        }

        public static void ReloadAllDataDrivenRecipes()
        {
            for (var i = 0; i < _registeredSystems.Count; i++)
            {
                var system = _registeredSystems[i];
                system.ClearDataDrivenRecipes();
                system.ApplyDataDrivenRecipes();
                system.ResetContextsForReload();
            }
        }

        public CraftItem SearchForItem(Item item)
        {
            if (item == null)
            {
                return null;
            }

            if (item is IDataDrivenItem dataDriven)
            {
                var recipeId = dataDriven.CraftedRecipeId;
                if (!string.IsNullOrEmpty(recipeId))
                {
                    for (var i = 0; i < CraftItems.Count; i++)
                    {
                        var craftItem = CraftItems[i];
                        if (string.Equals(craftItem.DataDrivenRecipeId, recipeId, StringComparison.Ordinal))
                        {
                            return craftItem;
                        }
                    }

                    // Fail closed when mint-time recipe provenance no longer exists in this system.
                    return null;
                }

                var definitionId = dataDriven.DefinitionId;
                if (!string.IsNullOrEmpty(definitionId))
                {
                    for (var i = 0; i < CraftItems.Count; i++)
                    {
                        var craftItem = CraftItems[i];
                        if (string.Equals(craftItem.DataDrivenDefinitionId, definitionId, StringComparison.Ordinal))
                        {
                            return craftItem;
                        }
                    }
                }

                // Fail closed: never fall back to shared CLR host type matching.
                return null;
            }

            return CraftItems.SearchFor(item.GetType());
        }

        public void ClearDataDrivenRecipes()
        {
            for (var i = CraftItems.Count - 1; i >= 0; i--)
            {
                if (CraftItems[i].IsDataDriven)
                {
                    CraftItems.RemoveAt(i);
                }
            }

            for (var i = CraftGroups.Count - 1; i >= 0; i--)
            {
                var group = CraftGroups[i];
                for (var j = group.CraftItems.Count - 1; j >= 0; j--)
                {
                    if (group.CraftItems[j].IsDataDriven)
                    {
                        group.CraftItems.RemoveAt(j);
                    }
                }

                if (group.CraftItems.Count == 0 && _dataDrivenGroups.Remove(group))
                {
                    CraftGroups.RemoveAt(i);
                }
            }
        }

        public void ApplyDataDrivenRecipes()
        {
            ClearDataDrivenRecipes();

            var recipes = BritanniaDataCatalog.GetRecipesForCraftSystem(this);
            if (recipes.Count == 0)
            {
                return;
            }

            var generation = BritanniaDataCatalog.CatalogGeneration;

            for (var i = 0; i < recipes.Count; i++)
            {
                var recipe = recipes[i];
                var hostType = recipe.HostKind switch
                {
                    RecipeHostKind.Weapon  => typeof(DataDrivenWeapon),
                    RecipeHostKind.Armor   => typeof(DataDrivenArmor),
                    RecipeHostKind.ClrType => recipe.ResolvedClrType,
                    _                      => null
                };

                if (hostType == null || recipe.Resources == null || recipe.Resources.Count == 0)
                {
                    continue;
                }

                var itemId = recipe.ItemId > 0 ? recipe.ItemId : -1;
                var craftItem = new CraftItem(hostType, recipe.Group, recipe.Name, itemId)
                {
                    DataDrivenRecipeId = recipe.Id,
                    DataDrivenDefinitionId = recipe.HostKind == RecipeHostKind.ClrType ? null : recipe.DefinitionId,
                    CatalogGeneration = generation,
                    UseAllRes = recipe.OptionalFlags?.UseAllRes ?? false,
                    NeedHeat = recipe.OptionalFlags?.NeedHeat ?? false,
                    NeedOven = recipe.OptionalFlags?.NeedOven ?? false,
                    ForceNonExceptional = recipe.OptionalFlags?.ForceNonExceptional ?? false,
                    CanEnhance = recipe.OptionalFlags?.CanEnhance ?? false,
                    CanResmelt = recipe.OptionalFlags?.CanResmelt ?? false
                };

                if (recipe.HostKind == RecipeHostKind.Weapon)
                {
                    var defId = recipe.DefinitionId;
                    craftItem.CustomFactory = () => new DataDrivenWeapon(defId);
                }
                else if (recipe.HostKind == RecipeHostKind.Armor)
                {
                    var defId = recipe.DefinitionId;
                    craftItem.CustomFactory = () => new DataDrivenArmor(defId);
                }

                for (var r = 0; r < recipe.Resources.Count; r++)
                {
                    var res = recipe.Resources[r];
                    if (res.ResolvedType == null || res.Amount <= 0)
                    {
                        continue;
                    }

                    var resName = string.IsNullOrEmpty(res.Name) ? res.ResolvedType.Name : res.Name;
                    TextDefinition resMessage = string.IsNullOrEmpty(res.Message) ? "" : res.Message;
                    craftItem.AddRes(res.ResolvedType, resName, res.Amount, resMessage);
                }

                if (craftItem.Resources.Count == 0)
                {
                    continue;
                }

                craftItem.AddSkill(MainSkill, recipe.MinSkill, recipe.MaxSkill);

                DoGroup(recipe.Group, craftItem, trackAsDataDriven: true);
                CraftItems.Add(craftItem);
            }
        }

        public void ResetContextsForReload()
        {
            foreach (var context in m_ContextTable.Values)
            {
                for (var i = context.Items.Count - 1; i >= 0; i--)
                {
                    if (context.Items[i].IsDataDriven)
                    {
                        context.Items.RemoveAt(i);
                    }
                }

                context.LastGroupIndex = -1;
            }
        }

        public int MinCraftEffect { get; }

        public int MaxCraftEffect { get; }

        public double Delay { get; }

        public List<CraftItem> CraftItems { get; }

        public List<CraftGroup> CraftGroups { get; }

        public CraftSubResCol CraftSubRes { get; }

        public CraftSubResCol CraftSubRes2 { get; }

        public abstract SkillName MainSkill { get; }

        public virtual TextDefinition GumpTitle => TextDefinition.Empty;

        public virtual CraftECA ECA => CraftECA.ChanceMinusSixty;

        public virtual bool RequiresTool => true;

        public bool Resmelt { get; set; }

        public bool Repair { get; set; }

        public bool MarkOption { get; set; }

        public bool CanEnhance { get; set; }

        public abstract double GetChanceAtMin(CraftItem item);

        public virtual bool RetainsColorFrom(CraftItem item, Type type) => false;

        public CraftContext GetContext(Mobile m)
        {
            if (m == null)
            {
                return null;
            }

            if (m.Deleted)
            {
                m_ContextTable.Remove(m);
                return null;
            }

            if (!m_ContextTable.TryGetValue(m, out var c))
            {
                m_ContextTable[m] = c = new CraftContext();
            }

            return c;
        }

        public void OnMade(Mobile m, CraftItem item)
        {
            GetContext(m)?.OnMade(item);
        }

        public virtual bool ConsumeOnFailure(Mobile from, Type resourceType, CraftItem craftItem) => true;

        public void CreateItem(Mobile from, Type type, Type typeRes, BaseTool tool, CraftItem realCraftItem)
        {
            if (realCraftItem == null)
            {
                return;
            }

            if (realCraftItem.IsDataDriven)
            {
                if (realCraftItem.IsStaleDataDriven() || !CraftItems.Contains(realCraftItem))
                {
                    from.SendMessage("Crafting recipes were updated. Please reopen the crafting menu.");
                    return;
                }

                realCraftItem.Craft(from, this, typeRes, tool);
                return;
            }

            // Verify if the type is in the list of the craftable item
            if (CraftItems.SearchFor(type) != null)
            {
                realCraftItem.Craft(from, this, typeRes, tool);
            }
        }

        public void CreateItem(
            Mobile from, Type type, Type typeRes, BaseTool tool, CraftItem realCraftItem, int hue
        )
        {
            if (realCraftItem == null)
            {
                return;
            }

            if (realCraftItem.IsDataDriven)
            {
                if (realCraftItem.IsStaleDataDriven() || !CraftItems.Contains(realCraftItem))
                {
                    from.SendMessage("Crafting recipes were updated. Please reopen the crafting menu.");
                    return;
                }

                realCraftItem.Craft(from, this, typeRes, tool, hue);
                return;
            }

            // Verify if the type is in the list of the craftable item
            if (CraftItems.SearchFor(type) != null)
            {
                realCraftItem.Craft(from, this, typeRes, tool, hue);
            }
        }

        public int RandomRecipe()
        {
            if (m_Recipes.Count == 0)
            {
                return -1;
            }

            return m_Recipes.RandomElement();
        }

        public int RandomRareRecipe()
        {
            if (m_RareRecipes.Count == 0)
            {
                return -1;
            }

            return m_RareRecipes.RandomElement();
        }

        public int AddCraft(
            Type typeItem, TextDefinition group, TextDefinition name, double minSkill, double maxSkill,
            Type typeRes, TextDefinition nameRes, int amount
        ) => AddCraft(typeItem, group, name, MainSkill, minSkill, maxSkill, typeRes, nameRes, amount, "");

        public int AddCraft(
            Type typeItem, TextDefinition group, TextDefinition name, int itemId, double minSkill, double maxSkill,
            Type typeRes, TextDefinition nameRes, int amount
        ) => AddCraft(typeItem, group, name, itemId, MainSkill, minSkill, maxSkill, typeRes, nameRes, amount, "");

        public int AddCraft(
            Type typeItem, TextDefinition group, TextDefinition name, double minSkill, double maxSkill,
            Type typeRes, TextDefinition nameRes, int amount, TextDefinition message
        ) => AddCraft(typeItem, group, name, MainSkill, minSkill, maxSkill, typeRes, nameRes, amount, message);

        public int AddCraft(
            Type typeItem, TextDefinition group, TextDefinition name, int itemId, double minSkill, double maxSkill,
            Type typeRes, TextDefinition nameRes, int amount, TextDefinition message
        ) => AddCraft(typeItem, group, name, itemId, MainSkill, minSkill, maxSkill, typeRes, nameRes, amount, message);

        public int AddCraft(
            Type typeItem, TextDefinition group, TextDefinition name, SkillName skillToMake, double minSkill,
            double maxSkill, Type typeRes, TextDefinition nameRes, int amount
        ) => AddCraft(typeItem, group, name, skillToMake, minSkill, maxSkill, typeRes, nameRes, amount, "");

        public int AddCraft(
            Type typeItem, TextDefinition group, TextDefinition name, int itemId, SkillName skillToMake, double minSkill,
            double maxSkill, Type typeRes, TextDefinition nameRes, int amount
        ) => AddCraft(typeItem, group, name, itemId, skillToMake, minSkill, maxSkill, typeRes, nameRes, amount, "");

        public int AddCraft(
            Type typeItem, TextDefinition group, TextDefinition name, SkillName skillToMake, double minSkill,
            double maxSkill, Type typeRes, TextDefinition nameRes, int amount, TextDefinition message
        )
        {
            var craftItem = new CraftItem(typeItem, group, name);
            craftItem.AddRes(typeRes, nameRes, amount, message);
            craftItem.AddSkill(skillToMake, minSkill, maxSkill);

            DoGroup(group, craftItem);
            CraftItems.Add(craftItem);
            return CraftItems.Count - 1;
        }

        public int AddCraft(
            Type typeItem, TextDefinition group, TextDefinition name, int itemId, SkillName skillToMake, double minSkill,
            double maxSkill, Type typeRes, TextDefinition nameRes, int amount, TextDefinition message
        )
        {
            var craftItem = new CraftItem(typeItem, group, name, itemId);
            craftItem.AddRes(typeRes, nameRes, amount, message);
            craftItem.AddSkill(skillToMake, minSkill, maxSkill);

            DoGroup(group, craftItem);
            CraftItems.Add(craftItem);
            return CraftItems.Count - 1;
        }

        private void DoGroup(TextDefinition groupName, CraftItem craftItem, bool trackAsDataDriven = false)
        {
            var index = CraftGroups.SearchFor(groupName);

            if (index == -1)
            {
                var craftGroup = new CraftGroup(groupName);
                craftGroup.AddCraftItem(craftItem);
                CraftGroups.Add(craftGroup);

                if (trackAsDataDriven)
                {
                    _dataDrivenGroups.Add(craftGroup);
                }
            }
            else
            {
                CraftGroups[index].AddCraftItem(craftItem);
            }
        }

        public void SetItemHue(int index, int hue)
        {
            CraftItems[index].ItemHue = hue;
        }

        public void SetManaReq(int index, int mana, int cliloc = 0)
        {
            CraftItems[index].Mana = mana;
            CraftItems[index].NeedManaLabel = TextDefinition.Of(cliloc, "You lack the required mana to make that.");
        }

        public void SetStamReq(int index, int stam, int cliloc = 0)
        {
            CraftItems[index].Stam = stam;
            CraftItems[index].NeedStamLabel = TextDefinition.Of(cliloc, "You lack the required stamina to make that.");
        }

        public void SetHitsReq(int index, int hits, int cliloc = 0)
        {
            CraftItems[index].Hits = hits;
            CraftItems[index].NeedHitsLabel = TextDefinition.Of(cliloc, "You lack the required hit points to make that.");
        }

        public void SetUseAllRes(int index, bool useAll)
        {
            CraftItems[index].UseAllRes = useAll;
        }

        public void SetNeedHeat(int index, bool needHeat)
        {
            CraftItems[index].NeedHeat = needHeat;
        }

        public void SetNeedOven(int index, bool needOven)
        {
            CraftItems[index].NeedOven = needOven;
        }

        public void SetBeverageType(int index, BeverageType requiredBeverage)
        {
            CraftItems[index].RequiredBeverage = requiredBeverage;
        }

        public void SetNeedMill(int index, bool needMill)
        {
            CraftItems[index].NeedMill = needMill;
        }

        public void SetNeededExpansion(int index, Expansion expansion)
        {
            CraftItems[index].RequiredExpansion = expansion;
        }

        public void AddRes(int index, Type type, TextDefinition name, int amount, TextDefinition message)
        {
            CraftItems[index].AddRes(type, name, amount, message);
        }

        public void AddSkill(int index, SkillName skillToMake, double minSkill, double maxSkill)
        {
            CraftItems[index].AddSkill(skillToMake, minSkill, maxSkill);
        }

        public void SetUseSubRes2(int index, bool val)
        {
            CraftItems[index].UseSubRes2 = val;
        }

        private void AddRecipeBase(int index, int id)
        {
            CraftItems[index].AddRecipe(id, this);
        }

        public void AddRecipe(int index, int id)
        {
            AddRecipeBase(index, id);
            m_Recipes.Add(id);
        }

        public void AddRareRecipe(int index, int id)
        {
            AddRecipeBase(index, id);
            m_RareRecipes.Add(id);
        }

        public void AddQuestRecipe(int index, int id)
        {
            AddRecipeBase(index, id);
        }

        public void ForceNonExceptional(int index)
        {
            CraftItems[index].ForceNonExceptional = true;
        }

        public void SetSubRes(Type type, TextDefinition name)
        {
            CraftSubRes.ResType = type;
            CraftSubRes.Name = name;
            CraftSubRes.Init = true;
        }

        public void AddSubRes(Type type, TextDefinition name, double reqSkill, int genericName, TextDefinition message)
        {
            var craftSubRes = new CraftSubRes(type, name, reqSkill, genericName, message);
            CraftSubRes.Add(craftSubRes);
        }

        public void AddSubRes(Type type, TextDefinition name, double reqSkill, TextDefinition message)
        {
            var craftSubRes = new CraftSubRes(type, name, reqSkill, message);
            CraftSubRes.Add(craftSubRes);
        }

        public void SetSubRes2(Type type, TextDefinition name)
        {
            CraftSubRes2.ResType = type;
            CraftSubRes2.Name = name;
            CraftSubRes2.Init = true;
        }

        public void AddSubRes2(Type type, TextDefinition name, double reqSkill, int genericName, TextDefinition message)
        {
            var craftSubRes = new CraftSubRes(type, name, reqSkill, genericName, message);
            CraftSubRes2.Add(craftSubRes);
        }

        public void AddSubRes2(Type type, TextDefinition name, double reqSkill, TextDefinition message)
        {
            var craftSubRes = new CraftSubRes(type, name, reqSkill, message);
            CraftSubRes2.Add(craftSubRes);
        }

        public abstract void InitCraftList();

        public abstract void PlayCraftEffect(Mobile from);

        public abstract int PlayEndingEffect(
            Mobile from, bool failed, bool lostMaterial, bool toolBroken, int quality,
            bool makersMark, CraftItem item
        );

        public abstract int CanCraft(Mobile from, BaseTool tool, Type itemType);
    }
}
