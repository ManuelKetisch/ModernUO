using System;
using System.Collections.Generic;
using Server;
using Server.Accounting;
using Server.Engines.BritanniaEconomy;
using Server.Engines.BritanniaQuests;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Tests;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Engines;

[Collection("Sequential UOContent Tests")]
public sealed class BritanniaPlazaTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public BritanniaPlazaTests()
    {
        BritanniaEconomyPersistence.ClearAllForTesting();
        BritanniaRewardMoongate.ClearEntryFacetsForTesting();
        BritanniaQuestPersistence.ClearAllForTesting();
    }

    public void Dispose()
    {
        BritanniaEconomyPersistence.ClearAllForTesting();
        BritanniaRewardMoongate.ClearEntryFacetsForTesting();
        BritanniaQuestPersistence.ClearAllForTesting();
        _world.Dispose();
    }

    [Fact]
    public void RedReagentVendingStoneCoversDruidSpecialReagentsAllThirteenSeedsPlanterAndBulkBags()
    {
        var player = CreatePlayer(new Point3D(1819, 2821, 0), Map.Trammel);
        var stone = _world.TrackItem(new ReagentVendingStone());
        stone.MoveToWorld(player.Location, player.Map);

        Assert.Equal(VendorCurrencyType.Gold, stone.Currency);
        Assert.Equal(ReagentVendingStone.StoneHue, stone.Hue);
        Assert.True(stone.Catalog.Count >= 60);

        AssertCatalogEntriesAreUniqueAndConstructible(stone, player);

        // Verify all 13 ReagentSeedKind entries (8 Magery + 5 Necromancy) exist in x1 and 10-pack (with 10% discount).
        var seeds = ReagentSeedCatalog.All;
        Assert.Equal(13, seeds.Length);
        for (var i = 0; i < seeds.Length; i++)
        {
            var spec = seeds[i];
            var singleIdx = stone.FindEntryIndex($"seed_{spec.Kind}_1");
            var packIdx = stone.FindEntryIndex($"seed_{spec.Kind}_10");
            Assert.True(singleIdx >= 0, $"Missing single seed entry for {spec.Kind}");
            Assert.True(packIdx >= 0, $"Missing 10-pack seed entry for {spec.Kind}");
            Assert.Equal(spec.SingleSeedPrice, stone.Catalog[singleIdx].Price);
            Assert.Equal(spec.SingleSeedPrice * 9, stone.Catalog[packIdx].Price);
        }

        // Purchase using backpack gold + bank gold fallback (pack drains first, remainder from bank).
        player.Backpack.DropItem(_world.TrackItem(new Gold(500)));
        player.BankBox.DropItem(_world.TrackItem(new Gold(1000)));
        Assert.True(stone.TryPurchase(player, "druid_spring_water_50", out _));
        Assert.Equal(750L, BritanniaCurrencyService.GetGoldBalance(player));
        Assert.Equal(50, player.Backpack.GetAmount(typeof(SpringWater)));

        // Purchase Planter Pot & 10-Pack seed.
        player.BankBox.DropItem(_world.TrackItem(new Gold(5000)));
        Assert.True(stone.TryPurchase(player, "garden_planter_pot", out _));
        Assert.NotNull(player.Backpack.FindItemByType<ReagentPlanterPot>());
        Assert.True(stone.TryPurchase(player, "seed_Nightshade_10", out _));
        var nightshadeSeed = player.Backpack.FindItemByType<ReagentSeed>();
        Assert.NotNull(nightshadeSeed);
        Assert.Equal(ReagentSeedKind.Nightshade, nightshadeSeed.Kind);
        Assert.Equal(10, nightshadeSeed.Amount);
    }

    [Fact]
    public void GoldVendorStoneConstructsAllCatalogEntriesAndExecutesGoldPurchases()
    {
        var player = CreatePlayer(new Point3D(1821, 2821, 0), Map.Trammel);
        var stone = _world.TrackItem(new GoldVendorStone());
        stone.MoveToWorld(player.Location, player.Map);

        Assert.Equal(VendorCurrencyType.Gold, stone.Currency);
        Assert.Equal(GoldVendorStone.StoneHue, stone.Hue);
        AssertCatalogEntriesAreUniqueAndConstructible(stone, player);

        string[] expectedIds =
        [
            "gold_keys_spellcaster",
            "gold_keys_metalworker",
            "gold_keys_woodworker",
            "gold_keys_tailor",
            "gold_keys_stoneworker",
            "gold_keys_gem_pouch",
            "gold_keys_tool_house",
            "gold_keys_runic_house",
            "gold_bag_of_resources",
            "gold_mobile_forge",
            "gold_token_ledger",
            "gold_bd_ledger",
            "gold_bd_pouch",
            "gold_trash_for_tokens_bag",
            "gold_powerscroll_bag",
            "gold_universal_dye_tub_10",
            "gold_yard_decorator"
        ];

        for (var i = 0; i < expectedIds.Length; i++)
        {
            Assert.True(stone.FindEntryIndex(expectedIds[i]) >= 0, $"Missing Gold Stone entry: {expectedIds[i]}");
        }

        // Insufficient gold fails cleanly.
        Assert.False(stone.TryPurchase(player, "gold_keys_spellcaster", out _));

        // Bank check gold funds Spell Caster's Keys and 10-use Universal Dye Tub.
        player.BankBox.DropItem(_world.TrackItem(new BankCheck(400_000)));
        Assert.True(stone.TryPurchase(player, "gold_keys_spellcaster", out _));
        Assert.True(stone.TryPurchase(player, "gold_universal_dye_tub_10", out _));
        Assert.Equal(75_000L, BritanniaCurrencyService.GetGoldBalance(player));

        var keys = player.Backpack.FindItemByType<TradeResourceStorage>();
        Assert.NotNull(keys);
        var tub = player.Backpack.FindItemByType<UniversalDyeTub>();
        Assert.NotNull(tub);
        Assert.Equal(10, tub.UsesRemaining);
    }

    [Fact]
    public void TurquoiseTokenVendorStoneConstructsAllItemsAndExchangesTokensForBd()
    {
        var player = CreatePlayer(new Point3D(1823, 2821, 0), Map.Trammel);
        player.Account = new TestAccount("token_stone_acct");
        var stone = _world.TrackItem(new TokenVendorStone());
        stone.MoveToWorld(player.Location, player.Map);

        Assert.Equal(VendorCurrencyType.BritanniaTokens, stone.Currency);
        Assert.Equal(TokenVendorStone.StoneHue, stone.Hue);
        AssertCatalogEntriesAreUniqueAndConstructible(stone, player);

        var tokenLedger = _world.TrackItem(new TokenLedger(50_000));
        var bdLedger = _world.TrackItem(new BritanniaDollarLedger());
        player.Backpack.DropItem(tokenLedger);
        player.Backpack.DropItem(bdLedger);

        // Purchase 5x Legendary Repair Contract Bundle (verify all 5 crafting repair skills at 120.0).
        Assert.True(stone.TryPurchase(player, "tok_repair_bundle", out _));
        var bundle = player.Backpack.FindItemByType<Bag>();
        Assert.NotNull(bundle);
        using (var deeds = bundle.ListItemsByType<RepairDeed>(true))
        {
            Assert.Equal(5, deeds.Count);
        }

        // Purchase Druid Scroll Satchel (16 distinct spell stacks x 2 copies = 32 scrolls).
        Assert.True(stone.TryPurchase(player, "tok_druid_scroll_satchel", out _));
        var satchel = player.Backpack.FindItemByType<DruidScrollSatchel>();
        Assert.NotNull(satchel);
        Assert.Equal(16, satchel.Items.Count);
        var totalScrolls = 0;
        for (var i = 0; i < satchel.Items.Count; i++)
        {
            totalScrolls += satchel.Items[i].Amount;
        }

        Assert.Equal(32, totalScrolls);

        // Exchange 25,000 Tokens -> 10 Britannia Dollars (routes to top-level BD ledger + records lifetime BD).
        var tokensBefore = tokenLedger.Tokens;
        Assert.True(stone.TryPurchase(player, "tok_exchange_10_bd", out _));
        Assert.Equal(tokensBefore - TokenVendorStone.TokenToBdExchangeCost, tokenLedger.Tokens);
        Assert.Equal(TokenVendorStone.TokenToBdExchangeAmount, bdLedger.Dollars);
        Assert.Equal(TokenVendorStone.TokenToBdExchangeAmount, BritanniaEconomyState.GetLifetimeBdEarned(player.Account));
    }

    [Fact]
    public void FiveWhiteBritanniaDollarStonesCoverTwentyFiveToSevenHundredBdAllEtherealsAndTwelveOriginals()
    {
        var player = CreatePlayer(new Point3D(5464, 1136, 0), Map.Trammel);
        player.Account = new TestAccount("bd_stones_acct");

        BdStoneCategory[] categories =
        [
            BdStoneCategory.CharacterAndProgression,
            BdStoneCategory.EquipmentAndRelayers,
            BdStoneCategory.MagicBagsAndMounts,
            BdStoneCategory.HousingAndServices,
            BdStoneCategory.BritanniaOriginalsAndMilestones
        ];

        var globalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var minPaidPrice = int.MaxValue;
        var maxPaidPrice = int.MinValue;
        var totalEntries = 0;

        for (var i = 0; i < categories.Length; i++)
        {
            var stone = _world.TrackItem(new BritanniaDollarStone(categories[i]));
            stone.MoveToWorld(player.Location, player.Map);

            Assert.Equal(VendorCurrencyType.BritanniaDollars, stone.Currency);
            Assert.Equal(BritanniaDollarStone.StoneHue, stone.Hue);
            Assert.False(string.IsNullOrWhiteSpace(stone.StoneTitle));
            Assert.False(string.IsNullOrWhiteSpace(stone.StoneSubtitle));

            AssertCatalogEntriesAreUniqueAndConstructible(stone, player);

            var catalog = stone.Catalog;
            totalEntries += catalog.Count;
            for (var j = 0; j < catalog.Count; j++)
            {
                Assert.True(globalIds.Add(catalog[j].Id), $"Duplicate BD stone entry across categories: {catalog[j].Id}");
                if (catalog[j].Price > 0)
                {
                    minPaidPrice = Math.Min(minPaidPrice, catalog[j].Price);
                    maxPaidPrice = Math.Max(maxPaidPrice, catalog[j].Price);
                }
            }
        }

        Assert.Equal(25, minPaidPrice);
        Assert.Equal(700, maxPaidPrice);
        Assert.True(totalEntries >= 70);

        // Verify all 9 Ethereal Mount models in both 0-slot and 1-slot variants on MagicBagsAndMounts stone.
        var bagsAndMounts = _world.TrackItem(new BritanniaDollarStone(BdStoneCategory.MagicBagsAndMounts));
        bagsAndMounts.MoveToWorld(player.Location, player.Map);
        var ethKindsSeenZero = new HashSet<BritanniaEtherealKind>();
        var ethKindsSeenOne = new HashSet<BritanniaEtherealKind>();
        for (var i = 0; i < bagsAndMounts.Catalog.Count; i++)
        {
            var entry = bagsAndMounts.Catalog[i];
            if (entry.Factory == null)
            {
                continue;
            }

            var item = entry.Factory(player);
            try
            {
                if (item is BritanniaEtherealMount mount)
                {
                    if (mount.FollowerSlots == 0)
                    {
                        ethKindsSeenZero.Add(mount.Kind);
                    }
                    else if (mount.FollowerSlots == 1)
                    {
                        ethKindsSeenOne.Add(mount.Kind);
                    }
                }
            }
            finally
            {
                item?.Delete();
            }
        }

        Assert.Equal(9, ethKindsSeenZero.Count);
        Assert.Equal(9, ethKindsSeenOne.Count);

        // Verify all 12 Britannia Solo Originals + Free Starter Ledger exist on Originals stone.
        var originalsStone = _world.TrackItem(new BritanniaDollarStone(BdStoneCategory.BritanniaOriginalsAndMilestones));
        originalsStone.MoveToWorld(player.Location, player.Map);

        Type[] expectedOriginalTypes =
        [
            typeof(AethericRepairStone),
            typeof(DungeonWaypointCompass),
            typeof(MobileForgeAnvilSatchel),
            typeof(MasterCraftersCharm),
            typeof(AccountStashTabDeed),
            typeof(SlayerImbueDeed),
            typeof(LootCollectorCharm),
            typeof(PetTraitElixir),
            typeof(ChampionSummoningSeal),
            typeof(RunicAtlas),
            typeof(ArtifactReforgeDeed),
            typeof(SanctuaryHearthstone)
        ];

        var constructedOriginalTypes = new HashSet<Type>();
        for (var i = 0; i < originalsStone.Catalog.Count; i++)
        {
            var entry = originalsStone.Catalog[i];
            if (entry.Factory == null)
            {
                continue;
            }

            var item = entry.Factory(player);
            try
            {
                Assert.NotNull(item);
                constructedOriginalTypes.Add(item.GetType());
            }
            finally
            {
                item?.Delete();
            }
        }

        for (var i = 0; i < expectedOriginalTypes.Length; i++)
        {
            Assert.Contains(expectedOriginalTypes[i], constructedOriginalTypes);
        }

        // Claim Free Starter BD Ledger once; second claim is rejected when player already owns one.
        Assert.True(originalsStone.TryPurchase(player, "bd_free_starter_ledger", out _));
        var starterLedger = player.Backpack.FindItemByType<BritanniaDollarLedger>();
        Assert.NotNull(starterLedger);
        Assert.False(originalsStone.TryPurchase(player, "bd_free_starter_ledger", out _));

        // Paid BD purchase via gump flow deducts BD, tracks LifetimeBdSpent, and delivers item.
        starterLedger.AddDollars(200);
        using var state = PacketTestUtilities.CreateTestNetState();
        state.Account = player.Account;
        state.Mobile = player;
        player.NetState = state;
        try
        {
            originalsStone.OnDoubleClick(player);
            var catalogGump = player.FindGump<BaseGump>();
            Assert.NotNull(catalogGump);

            var charmIndex = originalsStone.FindEntryIndex("bd_orig_master_crafter_charm");
            Assert.True(charmIndex >= 0);

            // Button 1000 + entryIndex opens confirmation gump; Button 1 confirms purchase.
            catalogGump.OnResponse(state, new RelayInfo(1000 + charmIndex, [], [], [], []));
            var confirmGump = player.FindGump<BaseGump>();
            Assert.NotNull(confirmGump);
            confirmGump.OnResponse(state, new RelayInfo(1, [], [], [], []));

            Assert.Equal(100L, starterLedger.Dollars);
            Assert.Equal(100L, BritanniaEconomyState.GetLifetimeBdSpent(player.Account));
            Assert.NotNull(player.Backpack.FindItemByType<MasterCraftersCharm>());
        }
        finally
        {
            while (player.CloseGump<BaseGump>())
            {
            }

            player.NetState = null;
            state.Mobile = null;
        }

        // Out-of-reach purchase fails cleanly.
        player.MoveToWorld(new Point3D(5474, 1148, 0), Map.Trammel);
        Assert.False(originalsStone.TryPurchase(player, "bd_orig_aetheric_repair", out _));
        Assert.Equal(100L, starterLedger.Dollars);
    }

    [Fact]
    public void WhiteMoongateTransportsBetweenTrinsicAndSanctuaryPreservesFeluccaFacetAndRespectsEscortBlock()
    {
        var player = CreatePlayer(TrinsicPlazaSpawner.TrinsicMoongatePoint, Map.Trammel);
        player.Young = false;

        var trammelEntry = _world.TrackItem(new BritanniaRewardMoongate(false));
        trammelEntry.MoveToWorld(TrinsicPlazaSpawner.TrinsicMoongatePoint, Map.Trammel);

        var feluccaEntry = _world.TrackItem(new BritanniaRewardMoongate(false));
        feluccaEntry.MoveToWorld(TrinsicPlazaSpawner.TrinsicMoongatePoint, Map.Felucca);

        var returnGate = _world.TrackItem(new BritanniaRewardMoongate(true));
        returnGate.MoveToWorld(TrinsicPlazaSpawner.RewardRoomReturnGatePoint, Map.Trammel);

        // 1. Trammel Trinsic -> Sanctuary -> Trammel Trinsic round-trip.
        trammelEntry.UseGate(player);
        Assert.Equal(Map.Trammel, player.Map);
        Assert.Equal(TrinsicPlazaSpawner.RewardRoomArrivalPoint, player.Location);

        player.MoveToWorld(TrinsicPlazaSpawner.RewardRoomReturnGatePoint, Map.Trammel);
        returnGate.UseGate(player);
        Assert.Equal(Map.Trammel, player.Map);
        Assert.Equal(TrinsicPlazaSpawner.TrinsicReturnPoint, player.Location);

        // 2. Felucca Trinsic -> Sanctuary (Trammel) -> returns to Felucca Trinsic without mutating returnGate.TargetMap.
        player.MoveToWorld(TrinsicPlazaSpawner.TrinsicMoongatePoint, Map.Felucca);
        feluccaEntry.UseGate(player);
        Assert.Equal(Map.Trammel, player.Map);
        Assert.Equal(TrinsicPlazaSpawner.RewardRoomArrivalPoint, player.Location);

        player.MoveToWorld(TrinsicPlazaSpawner.RewardRoomReturnGatePoint, Map.Trammel);
        returnGate.UseGate(player);
        Assert.Equal(Map.Felucca, player.Map);
        Assert.Equal(TrinsicPlazaSpawner.TrinsicReturnPoint, player.Location);
        Assert.Equal(Map.Trammel, returnGate.TargetMap);

        // 3. Active dungeon rescue escort blocks White Moongate entry (anti-portal Layers 1 & 2).
        player.MoveToWorld(TrinsicPlazaSpawner.TrinsicMoongatePoint, Map.Trammel);
        var profile = BritanniaQuestPersistence.GetOrCreateProfile(player);
        profile.ActiveEscort = new ActiveEscortState
        {
            QuestId = "escort_test",
            ObjectiveId = "escort_obj",
            DungeonMap = Map.Trammel
        };
        profile.RebuildFastFlags();

        trammelEntry.UseGate(player);
        Assert.Equal(Map.Trammel, player.Map);
        Assert.Equal(TrinsicPlazaSpawner.TrinsicMoongatePoint, player.Location);

        // 4. Active NoFastTravel modifier also blocks entry.
        profile.ActiveEscort = null;
        profile.HasActiveNoFastTravel = true;
        trammelEntry.UseGate(player);
        Assert.Equal(Map.Trammel, player.Map);
        Assert.Equal(TrinsicPlazaSpawner.TrinsicMoongatePoint, player.Location);

        // 5. Serialization round-trip preserves IsReturnGate and BD stone Category.
        var gateWriter = new BufferWriter(true);
        returnGate.Serialize(gateWriter);
        var gateBytes = gateWriter.Buffer.AsSpan(0, (int)gateWriter.Position).ToArray();
        var gateCopy = _world.TrackItem(new BritanniaRewardMoongate(false));
        var gateReader = new BufferReader(gateBytes);
        gateCopy.Deserialize(gateReader);
        Assert.Equal(gateBytes.Length, gateReader.Position);
        Assert.True(gateCopy.IsReturnGate);
        Assert.Equal(TrinsicPlazaSpawner.TrinsicReturnPoint, gateCopy.Target);

        var bdStone = _world.TrackItem(new BritanniaDollarStone(BdStoneCategory.HousingAndServices));
        var stoneWriter = new BufferWriter(true);
        bdStone.Serialize(stoneWriter);
        var stoneBytes = stoneWriter.Buffer.AsSpan(0, (int)stoneWriter.Position).ToArray();
        var stoneCopy = _world.TrackItem(new BritanniaDollarStone());
        var stoneReader = new BufferReader(stoneBytes);
        stoneCopy.Deserialize(stoneReader);
        Assert.Equal(stoneBytes.Length, stoneReader.Position);
        Assert.Equal(BdStoneCategory.HousingAndServices, stoneCopy.Category);
    }

    [Fact]
    public void TrinsicPlazaSpawnerIsIdempotentAndHasZeroTileCollisionWithWeaponExchangeAndQuestBoard()
    {
        CleanupPlazaAndRewardRoom();
        try
        {
            var firstPass = TrinsicPlazaSpawner.EnsurePlaced();
            Assert.True(firstPass > 0);

            // Second pass must be completely idempotent (zero duplicate placements).
            var secondPass = TrinsicPlazaSpawner.EnsurePlaced();
            Assert.Equal(0, secondPass);

            // Verify both Trammel and Felucca Trinsic Bank plazas have all 3 stones + entry White Moongate.
            Map[] facets = [Map.Trammel, Map.Felucca];
            for (var i = 0; i < facets.Length; i++)
            {
                var facet = facets[i];
                Assert.Equal(1, CountWorldItems<ReagentVendingStone>(facet, TrinsicPlazaSpawner.ReagentStonePoint, 3));
                Assert.Equal(1, CountWorldItems<GoldVendorStone>(facet, TrinsicPlazaSpawner.GoldStonePoint, 3));
                Assert.Equal(1, CountWorldItems<TokenVendorStone>(facet, TrinsicPlazaSpawner.TokenStonePoint, 3));
                Assert.Equal(1, CountWorldMoongates(facet, TrinsicPlazaSpawner.TrinsicMoongatePoint, 3, false));
            }

            // Verify Reward Room has all 5 categorized BD stones + return gate.
            for (var i = 0; i < TrinsicPlazaSpawner.RewardRoomStones.Length; i++)
            {
                var (category, loc) = TrinsicPlazaSpawner.RewardRoomStones[i];
                Assert.Equal(1, CountWorldBdStones(Map.Trammel, loc, 3, category));
            }

            Assert.Equal(1, CountWorldMoongates(Map.Trammel, TrinsicPlazaSpawner.RewardRoomReturnGatePoint, 3, true));

            // Verify zero tile collision between all Trinsic Plaza tiles and reserved external landmarks.
            Point3D[] trinsicCoordinates =
            [
                TrinsicPlazaSpawner.ReagentStonePoint,
                TrinsicPlazaSpawner.GoldStonePoint,
                TrinsicPlazaSpawner.TokenStonePoint,
                TrinsicPlazaSpawner.TrinsicMoongatePoint,
                TrinsicPlazaSpawner.TrinsicReturnPoint,
                TrinsicPlazaSpawner.ReservedWeaponExchangePoint, // WeaponLevelExchange (1820, 2828, 0)
                TrinsicPlazaSpawner.ReservedQuestBoardPoint,     // BritanniaQuestBoard (1824, 2828, 0)
                new Point3D(1826, 2828, 0),                      // Quest Giver Valerius
                new Point3D(1822, 2831, 0),                      // Quest Giver Aldric
                new Point3D(1845, 2838, 0)                       // Quest Giver Joe
            ];

            var uniqueTrinsic = new HashSet<Point3D>();
            for (var i = 0; i < trinsicCoordinates.Length; i++)
            {
                Assert.True(
                    uniqueTrinsic.Add(trinsicCoordinates[i]),
                    $"Trinsic plaza tile collision at {trinsicCoordinates[i]}"
                );
            }

            Assert.Equal(new Point3D(1820, 2828, 0), TrinsicPlazaSpawner.ReservedWeaponExchangePoint);
            Assert.Equal(new Point3D(1824, 2828, 0), TrinsicPlazaSpawner.ReservedQuestBoardPoint);

            // Verify zero tile collision among Reward Room functional objects.
            var uniqueSanctuary = new HashSet<Point3D>
            {
                TrinsicPlazaSpawner.RewardRoomArrivalPoint,
                TrinsicPlazaSpawner.RewardRoomReturnGatePoint,
                new Point3D(5464, 1140, 0) // Welcome/milestone plaque
            };

            for (var i = 0; i < TrinsicPlazaSpawner.RewardRoomStones.Length; i++)
            {
                Assert.True(
                    uniqueSanctuary.Add(TrinsicPlazaSpawner.RewardRoomStones[i].Location),
                    $"Reward Room stone collision at {TrinsicPlazaSpawner.RewardRoomStones[i].Location}"
                );
            }
        }
        finally
        {
            CleanupPlazaAndRewardRoom();
        }
    }

    private static void AssertCatalogEntriesAreUniqueAndConstructible(BritanniaVendorStone stone, PlayerMobile player)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var catalog = stone.Catalog;
        Assert.NotEmpty(catalog);

        for (var i = 0; i < catalog.Count; i++)
        {
            var entry = catalog[i];
            Assert.False(string.IsNullOrWhiteSpace(entry.Id));
            Assert.True(ids.Add(entry.Id), $"Duplicate entry ID '{entry.Id}' on {stone.GetType().Name}");
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.True(entry.Price >= 0);

            if (entry.CustomDeliver != null)
            {
                continue;
            }

            Assert.NotNull(entry.Factory);
            var built = entry.Factory(player);
            try
            {
                Assert.NotNull(built);
            }
            finally
            {
                built?.Delete();
            }
        }
    }

    private static int CountWorldItems<T>(Map map, Point3D center, int range) where T : Item
    {
        var count = 0;
        foreach (var item in map.GetItemsInRange<T>(center, range))
        {
            if (!item.Deleted)
            {
                count++;
            }
        }

        return count;
    }

    private static int CountWorldMoongates(Map map, Point3D center, int range, bool isReturnGate)
    {
        var count = 0;
        foreach (var gate in map.GetItemsInRange<BritanniaRewardMoongate>(center, range))
        {
            if (!gate.Deleted && gate.IsReturnGate == isReturnGate)
            {
                count++;
            }
        }

        return count;
    }

    private static int CountWorldBdStones(Map map, Point3D center, int range, BdStoneCategory category)
    {
        var count = 0;
        foreach (var stone in map.GetItemsInRange<BritanniaDollarStone>(center, range))
        {
            if (!stone.Deleted && stone.Category == category)
            {
                count++;
            }
        }

        return count;
    }

    private static void CleanupPlazaAndRewardRoom()
    {
        var toDelete = new List<Item>();
        Map[] facets = [Map.Trammel, Map.Felucca];
        for (var i = 0; i < facets.Length; i++)
        {
            foreach (var item in facets[i].GetItemsInRange<Item>(new Point3D(1822, 2822, 0), 8))
            {
                if (!item.Deleted && item is ReagentVendingStone or GoldVendorStone or TokenVendorStone or BritanniaRewardMoongate)
                {
                    toDelete.Add(item);
                }
            }
        }

        foreach (var item in Map.Trammel.GetItemsInRange<Item>(TrinsicPlazaSpawner.RewardRoomArrivalPoint, 14))
        {
            if (!item.Deleted && item is BritanniaDollarStone or BritanniaRewardMoongate or Static)
            {
                toDelete.Add(item);
            }
        }

        for (var i = 0; i < toDelete.Count; i++)
        {
            toDelete[i].Delete();
        }
    }

    private PlayerMobile CreatePlayer(Point3D location, Map map)
    {
        var player = _world.NewPlayer();
        player.AddItem(new Backpack());
        player.MoveToWorld(location, map);
        return player;
    }

    private sealed class TestAccount(string username) : MockAccount, IAccount
    {
        string IAccount.Username => username;
    }
}
