using System;
using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Collections;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.BritanniaEconomy;

public enum VendorCurrencyType
{
    Gold,
    BritanniaTokens,
    BritanniaDollars
}

public sealed class VendorStoneEntry
{
    public VendorStoneEntry(
        string id,
        string category,
        string name,
        string description,
        int price,
        int previewItemId,
        int previewHue,
        Func<PlayerMobile, Item> factory,
        Func<PlayerMobile, (bool Success, string Message)> customDeliver = null
    )
    {
        Id = id;
        Category = category;
        Name = name;
        Description = description;
        Price = price;
        PreviewItemId = previewItemId;
        PreviewHue = previewHue;
        Factory = factory;
        CustomDeliver = customDeliver;
    }

    public string Id { get; }
    public string Category { get; }
    public string Name { get; }
    public string Description { get; }
    public int Price { get; }
    public int PreviewItemId { get; }
    public int PreviewHue { get; }
    public Func<PlayerMobile, Item> Factory { get; }
    public Func<PlayerMobile, (bool Success, string Message)> CustomDeliver { get; }
}

[SerializationGenerator(0)]
public abstract partial class BritanniaVendorStone : Item
{
    public const int Reach = 3;

    protected BritanniaVendorStone(int itemId, int hue) : base(itemId)
    {
        Hue = hue;
        Movable = false;
    }

    public abstract VendorCurrencyType Currency { get; }
    public abstract string StoneTitle { get; }
    public abstract string StoneSubtitle { get; }
    public abstract IReadOnlyList<VendorStoneEntry> Catalog { get; }

    public virtual string FooterNote => null;

    public string CurrencyUnit => Currency switch
    {
        VendorCurrencyType.Gold             => "gp",
        VendorCurrencyType.BritanniaTokens  => "Tokens",
        VendorCurrencyType.BritanniaDollars => "BD",
        _                                   => string.Empty
    };

    public int AccentHue => Currency switch
    {
        VendorCurrencyType.Gold             => 0x8A5,
        VendorCurrencyType.BritanniaTokens  => BritanniaToken.TokenHue,
        VendorCurrencyType.BritanniaDollars => BritanniaDollar.DollarHue,
        _                                   => 0x481
    };

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Currency"}\t{GetCurrencyLabel(Currency)}");
        list.Add(1060658, $"{"Items"}\t{Catalog.Count:N0}");
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is PlayerMobile player && CheckReach(player))
        {
            ShowCatalog(player);
        }
    }

    public void ShowCatalog(PlayerMobile player, int categoryIndex = 0, int page = 0)
    {
        VendorStoneCatalogGump.DisplayTo(player, this, categoryIndex, page);
    }

    public bool CheckReach(PlayerMobile player)
    {
        if (player == null || !player.CheckAlive())
        {
            return false;
        }

        if (!Deleted && Parent == null && Map != null && Map != Map.Internal &&
            player.Map == Map && player.InRange(Location, Reach) &&
            player.CanSee(this) && player.InLOS(this) && IsAccessibleTo(player))
        {
            return true;
        }

        player.SendMessage($"Move closer to the {StoneTitle}.");
        return false;
    }

    public long GetPlayerBalance(PlayerMobile player) => Currency switch
    {
        VendorCurrencyType.Gold             => BritanniaCurrencyService.GetGoldBalance(player),
        VendorCurrencyType.BritanniaTokens  => BritanniaCurrencyService.GetTokenBalance(player),
        VendorCurrencyType.BritanniaDollars => BritanniaCurrencyService.GetBritanniaDollarBalance(player),
        _                                   => 0
    };

    public int FindEntryIndex(string entryId)
    {
        if (string.IsNullOrEmpty(entryId))
        {
            return -1;
        }

        var catalog = Catalog;
        for (var i = 0; i < catalog.Count; i++)
        {
            if (string.Equals(catalog[i].Id, entryId, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public bool TryPurchase(PlayerMobile player, string entryId, out string resultMessage)
    {
        var index = FindEntryIndex(entryId);
        if (index < 0)
        {
            resultMessage = "That reward entry could not be found.";
            return false;
        }

        return TryPurchase(player, index, out resultMessage);
    }

    public bool TryPurchase(PlayerMobile player, int entryIndex, out string resultMessage)
    {
        if (!CheckReach(player))
        {
            resultMessage = $"Move closer to the {StoneTitle}.";
            return false;
        }

        if (player.Backpack is not { } pack)
        {
            resultMessage = "You need a backpack to receive purchases.";
            player.SendMessage(resultMessage);
            return false;
        }

        var catalog = Catalog;
        if ((uint)entryIndex >= (uint)catalog.Count)
        {
            resultMessage = "Invalid vendor stone selection.";
            return false;
        }

        var entry = catalog[entryIndex];
        if (entry.Price > 0 && GetPlayerBalance(player) < entry.Price)
        {
            resultMessage = $"You need {entry.Price:N0} {CurrencyUnit} to purchase {entry.Name}.";
            player.SendMessage(0x22, resultMessage);
            return false;
        }

        if (entry.CustomDeliver != null)
        {
            if (entry.Price > 0 && !ConsumeCurrency(player, entry.Price))
            {
                resultMessage = $"You need {entry.Price:N0} {CurrencyUnit} to purchase {entry.Name}.";
                player.SendMessage(0x22, resultMessage);
                return false;
            }

            var (success, customMessage) = entry.CustomDeliver(player);
            if (!success)
            {
                if (entry.Price > 0)
                {
                    RefundCurrency(player, entry.Price);
                }

                resultMessage = string.IsNullOrEmpty(customMessage)
                    ? $"Unable to deliver {entry.Name}."
                    : customMessage;
                player.SendMessage(0x22, resultMessage);
                return false;
            }

            player.PlaySound(0x2E6);
            resultMessage = string.IsNullOrEmpty(customMessage)
                ? $"Purchased {entry.Name} for {entry.Price:N0} {CurrencyUnit}."
                : customMessage;
            player.SendMessage(AccentHue, resultMessage);
            return true;
        }

        if (entry.Factory == null)
        {
            resultMessage = "This reward entry is not configured.";
            return false;
        }

        var item = entry.Factory(player);
        if (item == null)
        {
            resultMessage = $"Unable to create {entry.Name}.";
            return false;
        }

        if (!pack.CheckHold(player, item, true))
        {
            item.Delete();
            resultMessage = "Your backpack cannot hold that item.";
            player.SendMessage(0x22, resultMessage);
            return false;
        }

        if (entry.Price > 0 && !ConsumeCurrency(player, entry.Price))
        {
            item.Delete();
            resultMessage = $"You need {entry.Price:N0} {CurrencyUnit} to purchase {entry.Name}.";
            player.SendMessage(0x22, resultMessage);
            return false;
        }

        if (!pack.TryDropItem(player, item, false))
        {
            pack.DropItem(item);
        }

        player.PlaySound(0x2E6);
        if (entry.Price > 0)
        {
            resultMessage = $"Purchased {entry.Name} for {entry.Price:N0} {CurrencyUnit}.";
        }
        else
        {
            resultMessage = $"Claimed {entry.Name}.";
        }

        player.SendMessage(AccentHue, resultMessage);
        return true;
    }

    private bool ConsumeCurrency(PlayerMobile player, int amount) => Currency switch
    {
        VendorCurrencyType.Gold             => BritanniaCurrencyService.TryConsumeGold(player, amount),
        VendorCurrencyType.BritanniaTokens  => BritanniaCurrencyService.TryConsumeTokens(player, amount),
        VendorCurrencyType.BritanniaDollars => BritanniaCurrencyService.TryConsumeBritanniaDollars(player, amount),
        _                                   => false
    };

    private void RefundCurrency(PlayerMobile player, int amount)
    {
        switch (Currency)
        {
            case VendorCurrencyType.Gold:
                {
                    BritanniaCurrencyService.AwardGold(player, amount, "purchase refund");
                    break;
                }
            case VendorCurrencyType.BritanniaTokens:
                {
                    BritanniaCurrencyService.AwardTokens(player, amount, "purchase refund", CurrencySource.AdminGrant);
                    break;
                }
            case VendorCurrencyType.BritanniaDollars:
                {
                    BritanniaCurrencyService.AwardBritanniaDollars(
                        player,
                        amount,
                        "purchase refund",
                        CurrencySource.MilestoneRebate
                    );
                    break;
                }
        }
    }

    private static string GetCurrencyLabel(VendorCurrencyType currency) => currency switch
    {
        VendorCurrencyType.Gold             => "Gold (Pack + Bank)",
        VendorCurrencyType.BritanniaTokens  => "Britannia Tokens",
        VendorCurrencyType.BritanniaDollars => "Britannia Dollars (BD)",
        _                                   => "Gold"
    };

    private sealed class VendorStoneCatalogGump : DynamicGump
    {
        private const int ItemsPerPage = 10;
        private const int LabelHue = 0x481;
        private const int MutedHue = 0x3B2;
        private const int AffordableHue = 0x44;
        private const int UnaffordableHue = 0x22;

        private const int PrevPageButton = 1;
        private const int NextPageButton = 2;
        private const int CategoryButtonBase = 100;
        private const int SelectEntryButtonBase = 1000;

        private readonly PlayerMobile _player;
        private readonly BritanniaVendorStone _stone;
        private readonly int _categoryIndex;
        private readonly int _page;
        private readonly List<string> _categories;
        private readonly List<int> _filteredIndices;

        private VendorStoneCatalogGump(
            PlayerMobile player,
            BritanniaVendorStone stone,
            int categoryIndex,
            int page,
            List<string> categories,
            List<int> filteredIndices
        ) : base(50, 45)
        {
            _player = player;
            _stone = stone;
            _categoryIndex = categoryIndex;
            _page = page;
            _categories = categories;
            _filteredIndices = filteredIndices;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, BritanniaVendorStone stone, int categoryIndex = 0, int page = 0)
        {
            if (player is not { Deleted: false, NetState: not null } || stone is not { Deleted: false })
            {
                return;
            }

            var catalog = stone.Catalog;
            if (catalog == null || catalog.Count == 0)
            {
                player.SendMessage("This vendor stone currently has no items listed.");
                return;
            }

            var categories = BuildCategories(catalog);
            var safeCat = (uint)categoryIndex < (uint)categories.Count ? categoryIndex : 0;
            var filtered = FilterEntries(catalog, categories[safeCat]);
            var maxPage = Math.Max(0, (filtered.Count - 1) / ItemsPerPage);
            var safePage = Math.Clamp(page, 0, maxPage);

            player.CloseGump<VendorStoneConfirmGump>();
            player.CloseGump<VendorStoneCatalogGump>();
            player.SendGump(new VendorStoneCatalogGump(player, stone, safeCat, safePage, categories, filtered));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var balance = _stone.GetPlayerBalance(_player);
            var catalog = _stone.Catalog;
            var hasCategoryTabs = _categories.Count > 2; // "All" + at least 2 distinct categories
            var totalPages = Math.Max(1, (_filteredIndices.Count + ItemsPerPage - 1) / ItemsPerPage);

            builder.AddPage();
            builder.AddBackground(0, 0, 620, 520, 0x13BE);
            builder.AddAlphaRegion(10, 10, 600, 500);

            builder.AddLabel(22, 16, _stone.AccentHue, _stone.StoneTitle);
            builder.AddLabel(22, 38, MutedHue, _stone.StoneSubtitle);
            builder.AddLabel(385, 16, _stone.AccentHue, $"Balance: {balance:N0} {_stone.CurrencyUnit}");

            if (_stone.Currency == VendorCurrencyType.BritanniaDollars)
            {
                var earned = BritanniaEconomyState.GetLifetimeBdEarned(_player.Account);
                var next100 = (earned / BritanniaCurrencyService.UniDyeMilestoneStep + 1) *
                    BritanniaCurrencyService.UniDyeMilestoneStep;
                builder.AddLabel(385, 38, 0x35, $"Lifetime BD: {earned:N0} (Next: {next100:N0})");
            }

            var listStartY = 72;
            if (hasCategoryTabs)
            {
                var tabX = 22;
                var tabY = 66;
                for (var i = 0; i < _categories.Count; i++)
                {
                    if (tabX > 480)
                    {
                        tabX = 22;
                        tabY += 24;
                    }

                    builder.AddButton(tabX, tabY, 0xFA5, 0xFA7, CategoryButtonBase + i);
                    builder.AddLabelCropped(
                        tabX + 32,
                        tabY,
                        120,
                        20,
                        i == _categoryIndex ? AffordableHue : LabelHue,
                        _categories[i]
                    );
                    tabX += 148;
                }

                listStartY = tabY + 32;
            }

            var start = _page * ItemsPerPage;
            var end = Math.Min(_filteredIndices.Count, start + ItemsPerPage);
            var rowY = listStartY;

            for (var i = start; i < end; i++)
            {
                var entryIndex = _filteredIndices[i];
                var entry = catalog[entryIndex];
                var canAfford = entry.Price == 0 || balance >= entry.Price;

                builder.AddButton(22, rowY, 4005, 4007, SelectEntryButtonBase + entryIndex);
                builder.AddLabelCropped(58, rowY + 1, 320, 20, LabelHue, entry.Name);
                builder.AddLabelCropped(382, rowY + 1, 105, 20, MutedHue, entry.Category);

                if (entry.Price == 0)
                {
                    builder.AddLabel(495, rowY + 1, AffordableHue, "FREE");
                }
                else
                {
                    builder.AddLabel(
                        495,
                        rowY + 1,
                        canAfford ? AffordableHue : UnaffordableHue,
                        $"{entry.Price:N0} {_stone.CurrencyUnit}"
                    );
                }

                rowY += 32;
            }

            var navY = 466;
            if (_page > 0)
            {
                builder.AddButton(22, navY, 4014, 4016, PrevPageButton);
                builder.AddLabel(58, navY + 1, LabelHue, "Previous");
            }

            builder.AddLabel(265, navY + 1, LabelHue, $"Page {_page + 1} / {totalPages}");

            if (_page + 1 < totalPages)
            {
                builder.AddButton(525, navY, 4005, 4007, NextPageButton);
                builder.AddLabel(560, navY + 1, LabelHue, "Next");
            }

            if (!string.IsNullOrEmpty(_stone.FooterNote))
            {
                builder.AddLabelCropped(22, 492, 576, 20, MutedHue, _stone.FooterNote);
            }
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || info.ButtonID == 0 || !_stone.CheckReach(_player))
            {
                return;
            }

            if (info.ButtonID == PrevPageButton)
            {
                DisplayTo(_player, _stone, _categoryIndex, _page - 1);
                return;
            }

            if (info.ButtonID == NextPageButton)
            {
                DisplayTo(_player, _stone, _categoryIndex, _page + 1);
                return;
            }

            if (info.ButtonID >= CategoryButtonBase && info.ButtonID < CategoryButtonBase + _categories.Count)
            {
                DisplayTo(_player, _stone, info.ButtonID - CategoryButtonBase, 0);
                return;
            }

            if (info.ButtonID >= SelectEntryButtonBase)
            {
                var entryIndex = info.ButtonID - SelectEntryButtonBase;
                if ((uint)entryIndex < (uint)_stone.Catalog.Count)
                {
                    VendorStoneConfirmGump.DisplayTo(_player, _stone, entryIndex, _categoryIndex, _page);
                }
            }
        }

        private static List<string> BuildCategories(IReadOnlyList<VendorStoneEntry> catalog)
        {
            var categories = new List<string> { "All" };
            for (var i = 0; i < catalog.Count; i++)
            {
                var cat = catalog[i].Category;
                if (!string.IsNullOrEmpty(cat) && !categories.Contains(cat))
                {
                    categories.Add(cat);
                }
            }

            return categories;
        }

        private static List<int> FilterEntries(IReadOnlyList<VendorStoneEntry> catalog, string category)
        {
            var indices = new List<int>(catalog.Count);
            var showAll = string.Equals(category, "All", StringComparison.Ordinal);

            for (var i = 0; i < catalog.Count; i++)
            {
                if (showAll || string.Equals(catalog[i].Category, category, StringComparison.Ordinal))
                {
                    indices.Add(i);
                }
            }

            return indices;
        }
    }

    private sealed class VendorStoneConfirmGump : DynamicGump
    {
        private const int LabelHue = 0x481;
        private const int MutedHue = 0x3B2;
        private const int ConfirmButton = 1;
        private const int BackButton = 2;

        private readonly PlayerMobile _player;
        private readonly BritanniaVendorStone _stone;
        private readonly int _entryIndex;
        private readonly int _returnCategory;
        private readonly int _returnPage;

        private VendorStoneConfirmGump(
            PlayerMobile player,
            BritanniaVendorStone stone,
            int entryIndex,
            int returnCategory,
            int returnPage
        ) : base(95, 95)
        {
            _player = player;
            _stone = stone;
            _entryIndex = entryIndex;
            _returnCategory = returnCategory;
            _returnPage = returnPage;
        }

        public override bool Singleton => true;

        public static void DisplayTo(
            PlayerMobile player,
            BritanniaVendorStone stone,
            int entryIndex,
            int returnCategory,
            int returnPage
        )
        {
            if (player is not { Deleted: false, NetState: not null } || stone is not { Deleted: false })
            {
                return;
            }

            if ((uint)entryIndex >= (uint)stone.Catalog.Count)
            {
                return;
            }

            player.CloseGump<VendorStoneCatalogGump>();
            player.CloseGump<VendorStoneConfirmGump>();
            player.SendGump(new VendorStoneConfirmGump(player, stone, entryIndex, returnCategory, returnPage));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var entry = _stone.Catalog[_entryIndex];
            var balance = _stone.GetPlayerBalance(_player);
            var canAfford = entry.Price == 0 || balance >= entry.Price;
            var remaining = Math.Max(0L, balance - entry.Price);

            builder.AddPage();
            builder.AddBackground(0, 0, 440, 275, 0x13BE);
            builder.AddAlphaRegion(10, 10, 420, 255);

            builder.AddLabel(22, 16, _stone.AccentHue, "Confirm Purchase");
            builder.AddLabelCropped(22, 44, 315, 22, LabelHue, entry.Name);
            builder.AddLabelCropped(22, 66, 315, 20, MutedHue, entry.Category);

            if (entry.PreviewItemId > 0)
            {
                builder.AddItem(356, 36, entry.PreviewItemId, entry.PreviewHue);
            }

            builder.AddHtml(22, 92, 396, 68, entry.Description, background: true, scrollbar: true);

            if (entry.Price == 0)
            {
                builder.AddLabel(22, 172, 0x44, "Cost: FREE (Starter Claim)");
            }
            else
            {
                builder.AddLabel(22, 172, canAfford ? 0x44 : 0x22, $"Cost: {entry.Price:N0} {_stone.CurrencyUnit}");
            }

            builder.AddLabel(22, 194, LabelHue, $"Current Balance: {balance:N0} {_stone.CurrencyUnit}");
            if (canAfford && entry.Price > 0)
            {
                builder.AddLabel(22, 214, MutedHue, $"Balance After Purchase: {remaining:N0} {_stone.CurrencyUnit}");
            }
            else if (!canAfford)
            {
                builder.AddLabel(22, 214, 0x22, "Insufficient funds for this purchase.");
            }

            if (canAfford)
            {
                builder.AddButton(22, 240, 4005, 4007, ConfirmButton);
                builder.AddLabel(58, 242, 0x44, "Confirm Purchase");
            }

            builder.AddButton(270, 240, 4014, 4016, BackButton);
            builder.AddLabel(306, 242, LabelHue, "Back to Stone");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || info.ButtonID == 0 || !_stone.CheckReach(_player))
            {
                return;
            }

            if (info.ButtonID == BackButton)
            {
                _stone.ShowCatalog(_player, _returnCategory, _returnPage);
                return;
            }

            if (info.ButtonID == ConfirmButton)
            {
                _stone.TryPurchase(_player, _entryIndex, out _);
                _stone.ShowCatalog(_player, _returnCategory, _returnPage);
            }
        }
    }
}
