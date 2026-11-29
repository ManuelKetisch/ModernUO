using System;
using System.IO;
using System.Text;
using Server;
using Server.Accounting;
using Server.Accounting.Security;
using Server.Engines.BritanniaEconomy;
using Server.Engines.BulkOrders;
using Server.Engines.Craft;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Tests;
using Server.Tests.Network;
using Xunit;

namespace UOContent.Tests.Engines;

[Collection("Sequential UOContent Tests")]
public sealed class BritanniaEconomyCoreTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public BritanniaEconomyCoreTests()
    {
        BritanniaEconomyPersistence.ClearAllForTesting();
    }

    public void Dispose()
    {
        BritanniaEconomyPersistence.ClearAllForTesting();
        _world.Dispose();
    }

    [Fact]
    public void BritanniaTokensAndDollarsAreWeightlessStackableAndClamped()
    {
        var player = CreatePlayer();

        var tokenMin = _world.TrackItem(new BritanniaToken(0));
        var tokenMax = _world.TrackItem(new BritanniaToken(999_999));
        var dollarMin = _world.TrackItem(new BritanniaDollar(-5));
        var dollarMax = _world.TrackItem(new BritanniaDollar(999_999));

        Assert.Equal(1, tokenMin.Amount);
        Assert.Equal(BritanniaToken.MaxStack, tokenMax.Amount);
        Assert.True(tokenMax.Stackable);
        Assert.Equal(0.0, tokenMax.DefaultWeight);
        Assert.Equal(0, tokenMax.TotalWeight);
        Assert.Equal(BritanniaToken.TokenHue, tokenMax.Hue);

        Assert.Equal(1, dollarMin.Amount);
        Assert.Equal(BritanniaDollar.MaxStack, dollarMax.Amount);
        Assert.True(dollarMax.Stackable);
        Assert.Equal(0.0, dollarMax.DefaultWeight);
        Assert.Equal(0, dollarMax.TotalWeight);
        Assert.Equal(BritanniaDollar.DollarHue, dollarMax.Hue);

        var weightBefore = player.Backpack.TotalWeight;
        player.Backpack.DropItem(tokenMax);
        player.Backpack.DropItem(dollarMax);
        Assert.Equal(weightBefore, player.Backpack.TotalWeight);
    }

    [Fact]
    public void TopLevelBackpackLedgersAutoCollectWhileNestedLedgersFallBackToPhysicalStacks()
    {
        var player = CreatePlayer();
        player.Account = new TestAccount("ledger_routing_acct");

        var tokenLedger = _world.TrackItem(new TokenLedger());
        var dollarLedger = _world.TrackItem(new BritanniaDollarLedger());
        var subBag = _world.TrackItem(new Bag());
        player.Backpack.DropItem(subBag);

        // Nested ledgers are NOT auto-collect targets; awards drop physical stacks in backpack.
        subBag.DropItem(tokenLedger);
        subBag.DropItem(dollarLedger);
        Assert.False(tokenLedger.IsActiveFor(player));
        Assert.False(dollarLedger.IsActiveFor(player));

        var nestedTokenAward = BritanniaCurrencyService.AwardTokensDetailed(player, 350, "nested test");
        Assert.Equal(350, nestedTokenAward.DeliveredAmount);
        Assert.False(nestedTokenAward.DeliveredToLedger);
        Assert.Equal(0L, tokenLedger.Tokens);
        Assert.Equal(350, player.Backpack.GetAmount(typeof(BritanniaToken), false));

        var nestedBdAward = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(player, 25, "nested bd test");
        Assert.Equal(25, nestedBdAward.DeliveredAmount);
        Assert.False(nestedBdAward.DeliveredToLedger);
        Assert.Equal(0L, dollarLedger.Dollars);
        Assert.Equal(25, player.Backpack.GetAmount(typeof(BritanniaDollar), false));

        // Moving ledgers to top-level backpack activates auto-collection and manual deposit sweeps pack stacks.
        player.Backpack.DropItem(tokenLedger);
        player.Backpack.DropItem(dollarLedger);
        Assert.True(tokenLedger.IsActiveFor(player));
        Assert.True(dollarLedger.IsActiveFor(player));

        Assert.Equal(350L, tokenLedger.DepositAllFromBackpack(player));
        Assert.Equal(25L, dollarLedger.DepositAllFromBackpack(player));
        Assert.Equal(0, player.Backpack.GetAmount(typeof(BritanniaToken)));
        Assert.Equal(0, player.Backpack.GetAmount(typeof(BritanniaDollar)));

        var activeTokenAward = BritanniaCurrencyService.AwardTokensDetailed(player, 500, "top-level test");
        Assert.True(activeTokenAward.DeliveredToLedger);
        Assert.Equal(850L, tokenLedger.Tokens);

        var activeBdAward = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(player, 40, "top-level bd test");
        Assert.True(activeBdAward.DeliveredToLedger);
        Assert.Equal(65L, dollarLedger.Dollars);

        // BritanniaDollarPouch is a weightless subclass of BritanniaDollarLedger that also auto-collects.
        dollarLedger.Delete();
        var pouch = _world.TrackItem(new BritanniaDollarPouch(10));
        Assert.Equal(0.0, pouch.DefaultWeight);
        Assert.Equal(LootType.Blessed, pouch.LootType);
        player.Backpack.DropItem(pouch);
        Assert.True(pouch.IsActiveFor(player));

        var pouchAward = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(player, 15, "pouch test");
        Assert.True(pouchAward.DeliveredToLedger);
        Assert.Equal(25L, pouch.Dollars);

        // Withdraw creates physical stack and reduces ledger balance.
        Assert.True(pouch.TryWithdrawStack(player, 10));
        Assert.Equal(15L, pouch.Dollars);
        Assert.Equal(10, player.Backpack.GetAmount(typeof(BritanniaDollar)));

        // Drag-drop deposits physical BD back into pouch and rejects non-currency items.
        var bdStack = player.Backpack.FindItemByType<BritanniaDollar>();
        Assert.NotNull(bdStack);
        Assert.True(pouch.OnDragDrop(player, bdStack));
        Assert.Equal(25L, pouch.Dollars);

        var sword = _world.TrackItem(new Longsword());
        player.Backpack.DropItem(sword);
        Assert.False(pouch.OnDragDrop(player, sword));
        Assert.False(tokenLedger.OnDragDrop(player, sword));
    }

    [Fact]
    public void CurrencyConsumptionFollowsPriorityOrderAndOverflowsToBankWhenBackpackIsFull()
    {
        var player = CreatePlayer();
        player.Account = new TestAccount("consume_priority_acct");

        var topLedger = _world.TrackItem(new TokenLedger(100));
        var nestedBag = _world.TrackItem(new Bag());
        var nestedLedger = _world.TrackItem(new TokenLedger(150));
        var packStack = _world.TrackItem(new BritanniaToken(200));
        var bankLedger = _world.TrackItem(new TokenLedger(300));
        var bankStack = _world.TrackItem(new BritanniaToken(400));

        player.Backpack.DropItem(topLedger);
        player.Backpack.DropItem(packStack);
        nestedBag.DropItem(nestedLedger);
        player.Backpack.DropItem(nestedBag);
        player.BankBox.DropItem(bankLedger);
        player.BankBox.DropItem(bankStack);

        Assert.Equal(1150L, BritanniaCurrencyService.GetTokenBalance(player));

        // Insufficient amount fails atomically without draining any source.
        Assert.False(BritanniaCurrencyService.TryConsumeTokens(player, 1151));
        Assert.Equal(1150L, BritanniaCurrencyService.GetTokenBalance(player));

        // Consume 500: drains top-level ledger (100) -> pack stack (200) -> nested ledger (150) -> bank ledger (50).
        Assert.True(BritanniaCurrencyService.TryConsumeTokens(player, 500));
        Assert.Equal(0L, topLedger.Tokens);
        Assert.True(packStack.Deleted);
        Assert.Equal(0L, nestedLedger.Tokens);
        Assert.Equal(250L, bankLedger.Tokens);
        Assert.Equal(400, bankStack.Amount);
        Assert.Equal(650L, BritanniaCurrencyService.GetTokenBalance(player));

        // Full backpack with no top-level BD ledger overflows awarded BD cleanly into BankBox.
        player.Backpack.MaxItems = player.Backpack.TotalItems;
        var overflow = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(player, 30, "full pack overflow");
        Assert.Equal(30, overflow.DeliveredAmount);
        Assert.True(overflow.DeliveredToBankOverflow);
        Assert.Equal(30, player.BankBox.GetAmount(typeof(BritanniaDollar)));
        Assert.Equal(30L, BritanniaCurrencyService.GetBritanniaDollarBalance(player));
    }

    [Fact]
    public void LedgerGumpsRespondToDepositAndWithdrawButtons()
    {
        var player = CreatePlayer();
        player.Account = new TestAccount("ledger_gump_acct");

        var tokenLedger = _world.TrackItem(new TokenLedger(500));
        var bdLedger = _world.TrackItem(new BritanniaDollarLedger(100));
        player.Backpack.DropItem(tokenLedger);
        player.Backpack.DropItem(bdLedger);
        player.Backpack.DropItem(_world.TrackItem(new BritanniaToken(250)));
        player.Backpack.DropItem(_world.TrackItem(new BritanniaDollar(25)));

        using var state = PacketTestUtilities.CreateTestNetState();
        state.Account = player.Account;
        state.Mobile = player;
        player.NetState = state;
        try
        {
            tokenLedger.OnDoubleClick(player);
            var tokenGump = player.FindGump<BaseGump>();
            Assert.NotNull(tokenGump);

            // Button 1: Deposit all tokens from backpack.
            tokenGump.OnResponse(state, new RelayInfo(1, [], [], [], []));
            Assert.Equal(750L, tokenLedger.Tokens);

            // Button 2: Withdraw 100 tokens.
            tokenGump = player.FindGump<BaseGump>();
            Assert.NotNull(tokenGump);
            tokenGump.OnResponse(state, new RelayInfo(2, [], [], [], []));
            Assert.Equal(650L, tokenLedger.Tokens);
            Assert.Equal(100, player.Backpack.GetAmount(typeof(BritanniaToken)));

            player.CloseGump<BaseGump>();

            bdLedger.OnDoubleClick(player);
            var bdGump = player.FindGump<BaseGump>();
            Assert.NotNull(bdGump);

            // Button 1: Deposit all BD from backpack.
            bdGump.OnResponse(state, new RelayInfo(1, [], [], [], []));
            Assert.Equal(125L, bdLedger.Dollars);

            // Button 6: Custom withdraw of 15 BD.
            bdGump = player.FindGump<BaseGump>();
            Assert.NotNull(bdGump);
            var withdrawBytes = Encoding.BigEndianUnicode.GetBytes("15");
            bdGump.OnResponse(state, new RelayInfo(6, [], [1], [new Range(0, withdrawBytes.Length)], withdrawBytes));
            Assert.Equal(110L, bdLedger.Dollars);
            Assert.Equal(15, player.Backpack.GetAmount(typeof(BritanniaDollar)));
        }
        finally
        {
            while (player.CloseGump<BaseGump>())
            {
            }

            player.NetState = null;
            state.Mobile = null;
        }
    }

    [Fact]
    public void TrashForTokensBagRejectsProtectedCraftedCurrencyAndConsumableItems()
    {
        var player = CreatePlayer();
        var bag = _world.TrackItem(new TrashForTokensBag());
        player.Backpack.DropItem(bag);

        var blessed = _world.TrackItem(new Longsword { LootType = LootType.Blessed });
        var newbied = _world.TrackItem(new Longsword { LootType = LootType.Newbied });
        var cursed = _world.TrackItem(new Longsword { LootType = LootType.Cursed });
        var insured = _world.TrackItem(new Longsword { Insured = true });
        var blessedFor = _world.TrackItem(new Longsword { BlessedFor = player });
        var questItem = _world.TrackItem(new Longsword { QuestItem = true });
        var crafted = _world.TrackItem(new Longsword { PlayerConstructed = true });
        crafted.Attributes.WeaponDamage = 35;

        var gold = _world.TrackItem(new Gold(500));
        var check = _world.TrackItem(new BankCheck(5000));
        var token = _world.TrackItem(new BritanniaToken(50));
        var dollar = _world.TrackItem(new BritanniaDollar(5));
        var recyclingToken = _world.TrackItem(new WeaponRecyclingToken(100));
        var tokenLedger = _world.TrackItem(new TokenLedger());
        var bdLedger = _world.TrackItem(new BritanniaDollarLedger());
        var bdPouch = _world.TrackItem(new BritanniaDollarPouch());
        var holdingBag = _world.TrackItem(new HugeBagOfHolding());
        var nestedBag = _world.TrackItem(new Bag());
        nestedBag.DropItem(_world.TrackItem(new Longsword()));

        var ingots = _world.TrackItem(new IronIngot(20));
        var reagent = _world.TrackItem(new BlackPearl(10));
        var bandage = _world.TrackItem(new Bandage(10));
        var lockpick = _world.TrackItem(new Lockpick(5));
        var rune = _world.TrackItem(new RecallRune());

        Item[] rejected =
        [
            blessed, newbied, cursed, insured, blessedFor, questItem, crafted,
            gold, check, token, dollar, recyclingToken, tokenLedger, bdLedger, bdPouch, holdingBag, nestedBag,
            ingots, reagent, bandage, lockpick, rune
        ];

        for (var i = 0; i < rejected.Length; i++)
        {
            var item = rejected[i];
            Assert.False(TrashForTokensBag.CanAcceptTrash(item, out var reason), $"Expected rejection for {item.GetType().Name}");
            Assert.False(string.IsNullOrEmpty(reason));
            Assert.Equal(0, TrashForTokensBag.EvaluateTokenValue(item));
            Assert.False(bag.OnDragDrop(player, item));
        }

        // Cannot drop the bag into itself.
        Assert.False(bag.OnDragDrop(player, bag));
        Assert.Empty(bag.Items);
        Assert.False(bag.IsGraceTimerRunning);
    }

    [Fact]
    public void TrashForTokensBagScoresSalvageEnforcesGraceTimerAndHourlySoftCap()
    {
        var player = CreatePlayer();
        var ledger = _world.TrackItem(new TokenLedger());
        var bag = _world.TrackItem(new TrashForTokensBag());
        player.Backpack.DropItem(ledger);
        player.Backpack.DropItem(bag);

        // Plain looted weapon -> 2 tokens; magic armor/jewel/weapon/instrument/quiver/talisman/spellbook scale higher.
        var plainSword = _world.TrackItem(new Longsword());
        Assert.Equal(TrashForTokensBag.NonMagicEquipmentTokens, TrashForTokensBag.EvaluateTokenValue(plainSword));

        var magicSword = _world.TrackItem(new Longsword());
        magicSword.Attributes.WeaponDamage = 40;
        magicSword.Attributes.WeaponSpeed = 25;
        magicSword.WeaponAttributes.HitLightning = 40;
        magicSword.Slayer = SlayerName.Silver;
        var magicValue = TrashForTokensBag.EvaluateTokenValue(magicSword);
        Assert.InRange(magicValue, TrashForTokensBag.MinMagicEquipmentTokens, TrashForTokensBag.MaxBaseMagicEquipmentTokens);
        Assert.Equal(5 + 8 * 4, magicValue);

        var magicArmor = _world.TrackItem(new PlateChest { PhysicalBonus = 8, FireBonus = 7 });
        magicArmor.Attributes.LowerManaCost = 6;
        Assert.Equal(5 + 8 * 3, TrashForTokensBag.EvaluateTokenValue(magicArmor));

        var magicRobe = _world.TrackItem(new Robe());
        magicRobe.Attributes.Luck = 50;
        Assert.Equal(5 + 8 * 1, TrashForTokensBag.EvaluateTokenValue(magicRobe));

        var magicRing = _world.TrackItem(new GoldRing());
        magicRing.Attributes.CastSpeed = 1;
        magicRing.Attributes.CastRecovery = 2;
        Assert.Equal(5 + 8 * 2, TrashForTokensBag.EvaluateTokenValue(magicRing));

        var magicQuiver = _world.TrackItem(new ElvenQuiver());
        magicQuiver.Attributes.WeaponDamage = 10;
        Assert.Equal(5 + 8 * 1, TrashForTokensBag.EvaluateTokenValue(magicQuiver));

        var magicTalisman = _world.TrackItem(new BaseTalisman { Slayer = TalismanSlayerName.Mage });
        Assert.Equal(5 + 8 * 1, TrashForTokensBag.EvaluateTokenValue(magicTalisman));

        var magicBook = _world.TrackItem(new Spellbook { LootType = LootType.Regular, Slayer = SlayerName.Exorcism });
        magicBook.Attributes.SpellDamage = 12;
        Assert.Equal(5 + 8 * 2, TrashForTokensBag.EvaluateTokenValue(magicBook));

        var slayerLute = _world.TrackItem(new Lute { Slayer = SlayerName.ReptilianDeath });
        Assert.Equal(5 + 8 * 1, TrashForTokensBag.EvaluateTokenValue(slayerLute));

        // Dropping starts the 3-minute grace timer; ReturnAllToBackpack cancels it cleanly.
        Assert.True(bag.OnDragDrop(player, plainSword));
        Assert.True(bag.OnDragDrop(player, magicSword));
        Assert.True(bag.IsGraceTimerRunning);
        Assert.Equal(TrashForTokensBag.NonMagicEquipmentTokens + magicValue, bag.EstimateTotalTokens());

        Assert.Equal(2, bag.ReturnAllToBackpack(player));
        Assert.Empty(bag.Items);
        Assert.False(bag.IsGraceTimerRunning);

        // Salvaging deletes items and auto-routes tokens into top-level TokenLedger.
        Assert.True(bag.OnDragDrop(player, plainSword));
        Assert.True(bag.OnDragDrop(player, magicSword));
        var expectedFirst = TrashForTokensBag.NonMagicEquipmentTokens + magicValue;
        Assert.Equal(expectedFirst, bag.EmptyForTokens(player));
        Assert.True(plainSword.Deleted);
        Assert.True(magicSword.Deleted);
        Assert.Equal(expectedFirst, ledger.Tokens);
        Assert.False(bag.IsGraceTimerRunning);

        // Verify hourly soft cap (10,000/hr -> 20% beyond cap).
        var record = BritanniaEconomyPersistence.GetOrCreateCharacter(player);
        Assert.NotNull(record);
        record.HourlyTrashTokens = TrashForTokensBag.HourlySoftCap - 10;

        var cappedWeapon = _world.TrackItem(new Longsword());
        cappedWeapon.Attributes.WeaponDamage = 40;
        cappedWeapon.Attributes.WeaponSpeed = 25;
        cappedWeapon.Attributes.AttackChance = 15;
        cappedWeapon.Attributes.DefendChance = 15;
        cappedWeapon.WeaponAttributes.HitFireball = 40;
        // 5 properties -> raw 45 tokens: 10 full + round(35 * 0.20) = 10 + 7 = 17 tokens.
        Assert.Equal(45, TrashForTokensBag.EvaluateTokenValue(cappedWeapon));
        Assert.True(bag.OnDragDrop(player, cappedWeapon));
        var diminished = bag.EmptyForTokens(player);
        Assert.Equal(17, diminished);
    }

    [Fact]
    public void WorldWideMonsterKillScalingHandlesIneligibleCreaturesThreatTiersParagonsChampionsAndPeerless()
    {
        var player = CreatePlayer();
        player.Account = new TestAccount("mob_kill_scaling_acct");
        var tokenLedger = _world.TrackItem(new TokenLedger());
        var bdLedger = _world.TrackItem(new BritanniaDollarLedger());
        player.Backpack.DropItem(tokenLedger);
        player.Backpack.DropItem(bdLedger);

        // Peaceful creature (Karma >= 0, non-paragon/boss) is ineligible.
        var peaceful = _world.NewCreature();
        peaceful.Karma = 500;
        peaceful.Fame = 1000;
        peaceful.SetHits(200);
        peaceful.MoveToWorld(new Point3D(player.X + 1, player.Y, player.Z), player.Map);
        Assert.False(BritanniaCurrencyService.EvaluateCreatureKillReward(peaceful).Eligible);
        BritanniaCurrencyService.OnCreatureKilled(peaceful, player);
        Assert.Equal(0L, tokenLedger.Tokens);
        Assert.Equal(0L, bdLedger.Dollars);

        // Controlled, Summoned, NoKillAwards, IsBonded, LastOwner != null are all ineligible.
        var controlled = _world.NewCreature();
        controlled.Karma = -5000;
        controlled.Controlled = true;
        Assert.False(BritanniaCurrencyService.EvaluateCreatureKillReward(controlled).Eligible);

        var summoned = _world.NewCreature();
        summoned.Karma = -5000;
        summoned.Summoned = true;
        Assert.False(BritanniaCurrencyService.EvaluateCreatureKillReward(summoned).Eligible);

        var noKill = _world.NewCreature();
        noKill.Karma = -5000;
        noKill.NoKillAwards = true;
        Assert.False(BritanniaCurrencyService.EvaluateCreatureKillReward(noKill).Eligible);

        var bonded = _world.NewCreature();
        bonded.Karma = -5000;
        bonded.IsBonded = true;
        Assert.False(BritanniaCurrencyService.EvaluateCreatureKillReward(bonded).Eligible);

        var formerPet = _world.NewCreature();
        formerPet.Karma = -5000;
        formerPet.Owners.Add(player);
        Assert.Same(player, formerPet.LastOwner);
        Assert.False(BritanniaCurrencyService.EvaluateCreatureKillReward(formerPet).Eligible);

        // Scaling progression: weak < mid < paragon < champion < peerless boss.
        var weak = _world.NewCreature();
        weak.Karma = -500;
        weak.Fame = 500;
        weak.SetHits(100);

        var mid = _world.NewCreature();
        mid.Karma = -5000;
        mid.Fame = 5000;
        mid.SetHits(600);

        var paragon = _world.NewCreature();
        paragon.Karma = -5000;
        paragon.Fame = 5000;
        paragon.SetHits(600);
        paragon.IsParagon = true;

        var champion = _world.Track(new Barracoon());
        champion.MoveToWorld(new Point3D(player.X + 2, player.Y, player.Z), player.Map);

        var peerless = _world.NewCreature();
        peerless.Karma = -20000;
        peerless.Fame = 25000;
        peerless.SetHits(30000);

        var weakPreview = BritanniaCurrencyService.EvaluateCreatureKillReward(weak);
        var midPreview = BritanniaCurrencyService.EvaluateCreatureKillReward(mid);
        var paragonPreview = BritanniaCurrencyService.EvaluateCreatureKillReward(paragon);
        var champPreview = BritanniaCurrencyService.EvaluateCreatureKillReward(champion);
        var peerlessPreview = BritanniaCurrencyService.EvaluateCreatureKillReward(peerless);

        Assert.True(weakPreview.Eligible);
        Assert.True(midPreview.Eligible);
        Assert.True(paragonPreview.Eligible);
        Assert.True(champPreview.Eligible);
        Assert.True(peerlessPreview.Eligible);

        Assert.True(weakPreview.ThreatScore < midPreview.ThreatScore);
        Assert.True(midPreview.ThreatScore < paragonPreview.ThreatScore);
        Assert.True(paragonPreview.ThreatScore < champPreview.ThreatScore);
        Assert.True(champPreview.ThreatScore < peerlessPreview.ThreatScore);

        Assert.True(weakPreview.Tokens < midPreview.Tokens);
        Assert.True(midPreview.Tokens < paragonPreview.Tokens);
        Assert.True(paragonPreview.Tokens < champPreview.Tokens);

        Assert.True(paragonPreview.MinBd >= 3 && paragonPreview.MaxBd >= 6);
        Assert.Equal(1.0, champPreview.BdChance);
        Assert.True(champPreview.MinBd >= 25 && champPreview.MaxBd >= 40);
        Assert.Equal(1.0, peerlessPreview.BdChance);
        Assert.True(peerlessPreview.MinBd >= 35 && peerlessPreview.MaxBd >= 55 && peerlessPreview.MaxBd <= 75);

        // Out-of-range champion grants nothing.
        champion.MoveToWorld(new Point3D(player.X + 40, player.Y, player.Z), player.Map);
        BritanniaCurrencyService.OnCreatureKilled(champion, player);
        Assert.Equal(0L, tokenLedger.Tokens);
        Assert.Equal(0L, bdLedger.Dollars);

        // In-range champion kill guarantees both tokens and BD in [MinBd, MaxBd].
        champion.MoveToWorld(new Point3D(player.X + 2, player.Y, player.Z), player.Map);
        BritanniaCurrencyService.OnCreatureKilled(champion, player);
        Assert.Equal(champPreview.Tokens, tokenLedger.Tokens);
        Assert.InRange(bdLedger.Dollars, champPreview.MinBd, champPreview.MaxBd);
    }

    [Fact]
    public void CraftingAntiExploitRejectsCheapRecipesAccumulatesFractionalBdAndAppliesCharmAndSoftCap()
    {
        if (DefBlacksmithy.CraftSystem == null)
        {
            DefBlacksmithy.Initialize();
        }

        var player = CreatePlayer();
        player.Account = new TestAccount("crafting_econ_acct");
        var tokenLedger = _world.TrackItem(new TokenLedger());
        var bdLedger = _world.TrackItem(new BritanniaDollarLedger());
        player.Backpack.DropItem(tokenLedger);
        player.Backpack.DropItem(bdLedger);

        var daggerRecipe = DefBlacksmithy.CraftSystem.CraftItems.SearchFor(typeof(Dagger));
        var plateRecipe = DefBlacksmithy.CraftSystem.CraftItems.SearchFor(typeof(PlateChest));
        Assert.NotNull(daggerRecipe);
        Assert.NotNull(plateRecipe);

        // Dagger requires 3 ingots (< 4) and MinSkill < 50.0 -> blocked from crafting BD/Token spam.
        var dagger = _world.TrackItem(new Dagger());
        BritanniaCurrencyService.OnItemCrafted(player, daggerRecipe, dagger, 1, typeof(IronIngot));
        Assert.Equal(0L, tokenLedger.Tokens);
        Assert.Equal(0L, bdLedger.Dollars);
        Assert.Null(BritanniaEconomyState.GetCharacterRecord(player));

        // Material tier multipliers scale monotonically across tiers.
        Assert.Equal(1.0, BritanniaCurrencyService.GetCraftMaterialTierMultiplier(CraftResource.Iron));
        Assert.Equal(1.3, BritanniaCurrencyService.GetCraftMaterialTierMultiplier(CraftResource.DullCopper));
        Assert.Equal(1.7, BritanniaCurrencyService.GetCraftMaterialTierMultiplier(CraftResource.Copper));
        Assert.Equal(2.2, BritanniaCurrencyService.GetCraftMaterialTierMultiplier(CraftResource.Gold));
        Assert.Equal(2.8, BritanniaCurrencyService.GetCraftMaterialTierMultiplier(CraftResource.Valorite));
        Assert.Equal(3.5, BritanniaCurrencyService.GetCraftMaterialTierMultiplier(CraftResource.Platinum));

        // PlateChest (25 ingots, MinSkill 75.0) with Iron, Regular quality:
        // skillFactor = 3.0, materialTier = 1.0, qtyFactor = 3.125 -> 6 * 3 * 1 * 3.125 = 56.25 -> 56 points.
        var plate = _world.TrackItem(new PlateChest());
        BritanniaCurrencyService.OnItemCrafted(player, plateRecipe, plate, 1, typeof(IronIngot));
        var record = BritanniaEconomyState.GetCharacterRecord(player);
        Assert.NotNull(record);
        Assert.Equal(56, record.CraftBdPoints);
        Assert.Equal(0L, bdLedger.Dollars);
        Assert.Equal(28L, tokenLedger.Tokens);

        // Second craft adds 56 -> 112 points -> mints 1 BD and carries remainder 12.
        BritanniaCurrencyService.OnItemCrafted(player, plateRecipe, plate, 1, typeof(IronIngot));
        Assert.Equal(12, record.CraftBdPoints);
        Assert.Equal(1L, bdLedger.Dollars);
        Assert.Equal(1, record.HourlyCraftBd);
        Assert.Equal(56L, tokenLedger.Tokens);

        // MasterCraftersCharm in backpack adds +15% craft points (56.25 * 1.15 = 64.6875 -> 65 points).
        var charm = _world.TrackItem(new MasterCraftersCharm());
        player.Backpack.DropItem(charm);
        BritanniaCurrencyService.OnItemCrafted(player, plateRecipe, plate, 1, typeof(IronIngot));
        Assert.Equal(77, record.CraftBdPoints);

        // Hourly soft cap (>= 60 BD/hr) scales points by 0.25x (65 * 0.25 = 16.25 -> 16 points).
        record.HourlyCraftBd = BritanniaCurrencyService.CraftHourlySoftCapBd;
        record.CraftBdPoints = 0;
        BritanniaCurrencyService.OnItemCrafted(player, plateRecipe, plate, 1, typeof(IronIngot));
        Assert.Equal(16, record.CraftBdPoints);
    }

    [Fact]
    public void VendorSellRewardsOnlyPlayerConstructedItemsAndClearsFlagAgainstBuybackExploit()
    {
        var player = CreatePlayer();
        player.Account = new TestAccount("vendor_sell_acct");
        var tokenLedger = _world.TrackItem(new TokenLedger());
        var bdLedger = _world.TrackItem(new BritanniaDollarLedger());
        player.Backpack.DropItem(tokenLedger);
        player.Backpack.DropItem(bdLedger);

        // Looted (non-PlayerConstructed) item earns zero.
        var looted = _world.TrackItem(new PlateChest { PlayerConstructed = false });
        BritanniaCurrencyService.OnCraftedItemSold(player, looted, 1, 5000);
        Assert.Equal(0L, bdLedger.Dollars);
        Assert.Equal(0L, tokenLedger.Tokens);

        // Crafted Exceptional Valorite PlateChest gets +0.25 exceptional + 0.25 non-standard = 1.5x effective gold.
        var crafted = _world.TrackItem(
            new PlateChest
            {
                PlayerConstructed = true,
                Quality = ArmorQuality.Exceptional,
                Resource = CraftResource.Valorite
            }
        );

        // 2,000 gp * 1.5 = 3,000 effective gold -> 1 BD + 25 Tokens + 500 remainder points.
        BritanniaCurrencyService.OnCraftedItemSold(player, crafted, 1, 2000);
        Assert.False(crafted.PlayerConstructed);
        Assert.Equal(1L, bdLedger.Dollars);
        Assert.Equal(BritanniaCurrencyService.VendorSellTokensPerBd, tokenLedger.Tokens);

        var record = BritanniaEconomyState.GetCharacterRecord(player);
        Assert.NotNull(record);
        Assert.Equal(500, record.VendorSellBdPoints);
        Assert.Equal(1, record.HourlySellBd);

        // Reselling the same item after buyback earns zero because PlayerConstructed was cleared immediately.
        BritanniaCurrencyService.OnCraftedItemSold(player, crafted, 1, 5000);
        Assert.Equal(1L, bdLedger.Dollars);
        Assert.Equal(500, record.VendorSellBdPoints);

        // Post-cap vendor selling (>= 35 BD/hr) applies 0.20x multiplier.
        record.HourlySellBd = BritanniaCurrencyService.VendorSellHourlySoftCapBd;
        record.VendorSellBdPoints = 0;
        var postCapItem = _world.TrackItem(new Longsword { PlayerConstructed = true });
        BritanniaCurrencyService.OnCraftedItemSold(player, postCapItem, 1, 2500);
        Assert.Equal(500, record.VendorSellBdPoints);
        Assert.Equal(1L, bdLedger.Dollars);
    }

    [Fact]
    public void BulkOrderTurnInsAwardTokensAndBdAcrossAllProfessions()
    {
        var player = CreatePlayer();
        player.Account = new TestAccount("bod_professions_acct");
        var tokenLedger = _world.TrackItem(new TokenLedger());
        var bdLedger = _world.TrackItem(new BritanniaDollarLedger());
        player.Backpack.DropItem(tokenLedger);
        player.Backpack.DropItem(bdLedger);

        BaseBOD[] smallDeeds =
        [
            _world.TrackItem(new SmallSmithBOD(10, 10, typeof(PlateChest), 1046431, 0x1415, false, BulkMaterialType.None)),
            _world.TrackItem(new SmallTailorBOD(10, 10, typeof(Robe), 1027939, 0x1F03, true, BulkMaterialType.Spined)),
            _world.TrackItem(new TamingSmallBOD(10, 10, typeof(Sheep))),
            _world.TrackItem(new WoodworkSmallBOD())
        ];

        for (var i = 0; i < smallDeeds.Length; i++)
        {
            var tokensBefore = tokenLedger.Tokens;
            var bdBefore = bdLedger.Dollars;
            BritanniaCurrencyService.OnBulkOrderRedeemed(player, smallDeeds[i], 2800, 500);

            var tokenDelta = tokenLedger.Tokens - tokensBefore;
            var bdDelta = bdLedger.Dollars - bdBefore;
            Assert.InRange(tokenDelta, 150L, 4000L);
            Assert.InRange(bdDelta, 3L, 60L);
        }

        // Large exceptional BOD yields substantially more tokens and BD than an ordinary small BOD.
        var smallRegular = _world.TrackItem(
            new SmallSmithBOD(10, 10, typeof(PlateChest), 1046431, 0x1415, false, BulkMaterialType.None)
        );
        var largeExceptionalSmith = _world.TrackItem(new LargeSmithBOD { RequireExceptional = true });
        var largeTailor = _world.TrackItem(new LargeTailorBOD { RequireExceptional = true });
        var largeTaming = _world.TrackItem(new TamingLargeBOD());
        var largeWoodwork = _world.TrackItem(new WoodworkLargeBOD());

        var t0 = tokenLedger.Tokens;
        var b0 = bdLedger.Dollars;
        BritanniaCurrencyService.OnBulkOrderRedeemed(player, smallRegular, 3600, 500);
        var smallTokens = tokenLedger.Tokens - t0;
        var smallBd = bdLedger.Dollars - b0;

        BaseBOD[] largeDeeds = [largeExceptionalSmith, largeTailor, largeTaming, largeWoodwork];
        for (var i = 0; i < largeDeeds.Length; i++)
        {
            var tb = tokenLedger.Tokens;
            var bb = bdLedger.Dollars;
            BritanniaCurrencyService.OnBulkOrderRedeemed(player, largeDeeds[i], 3600, 1000);
            Assert.True(tokenLedger.Tokens - tb > smallTokens);
            Assert.True(bdLedger.Dollars - bb > smallBd);
        }
    }

    [Fact]
    public void LifetimeBdMilestonesDeliverUniDyeBlessDeedAndTenPercentRebateWithoutRecursion()
    {
        var player = CreatePlayer();
        player.Account = new TestAccount("milestones_acct");
        var bdLedger = _world.TrackItem(new BritanniaDollarLedger());
        player.Backpack.DropItem(bdLedger);

        // 99 BD -> 0 milestones.
        var r99 = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(player, 99, "quest chain");
        Assert.Equal(0, r99.MilestonesTriggered);
        Assert.Equal(99L, BritanniaEconomyState.GetLifetimeBdEarned(player.Account));
        Assert.Equal(0, CountItemsInBank<UniversalDyeTub>(player));

        // +1 BD -> crosses 100 BD -> 1 Universal Dye Tub (unlimited) delivered to BankBox.
        var r100 = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(player, 1, "quest chain");
        Assert.Equal(1, r100.MilestonesTriggered);
        Assert.Equal(100L, BritanniaEconomyState.GetLifetimeBdEarned(player.Account));
        Assert.Equal(1, CountItemsInBank<UniversalDyeTub>(player));
        var tub = player.BankBox.FindItemByType<UniversalDyeTub>();
        Assert.NotNull(tub);
        Assert.True(tub.IsUnlimited);

        // +400 BD -> crosses 500 BD -> 4 more Uni-Dyes (200/300/400/500) + 1 Item Bless Deed = 5 milestones.
        var r500 = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(player, 400, "boss farm");
        Assert.Equal(5, r500.MilestonesTriggered);
        Assert.Equal(500L, BritanniaEconomyState.GetLifetimeBdEarned(player.Account));
        Assert.Equal(5, CountItemsInBank<UniversalDyeTub>(player));
        Assert.Equal(1, CountItemsInBank<ItemBlessDeed>(player));

        // +500 BD -> crosses 1,000 BD -> 5 Uni-Dyes + 1 Item Bless Deed + 1 (+100 BD Rebate) = 7 milestones.
        var r1000 = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(player, 500, "champion hunt");
        Assert.Equal(7, r1000.MilestonesTriggered);
        Assert.Equal(10, CountItemsInBank<UniversalDyeTub>(player));
        Assert.Equal(2, CountItemsInBank<ItemBlessDeed>(player));

        // Rebate grants +100 spendable BD (total 1,100 BD) but MUST NOT inflate LifetimeBdEarned or recurse milestones.
        Assert.Equal(1000L, BritanniaEconomyState.GetLifetimeBdEarned(player.Account));
        Assert.Equal(1100L, bdLedger.Dollars);
    }

    [Fact]
    public void CurrencyItemsLedgersAndTrashBagRoundTripSerialization()
    {
        var token = _world.TrackItem(new BritanniaToken(12345));
        var tokenCopy = RoundTripItem(token, () => new BritanniaToken());
        Assert.Equal(12345, tokenCopy.Amount);
        Assert.Equal(0.0, tokenCopy.DefaultWeight);

        var dollar = _world.TrackItem(new BritanniaDollar(678));
        var dollarCopy = RoundTripItem(dollar, () => new BritanniaDollar());
        Assert.Equal(678, dollarCopy.Amount);
        Assert.Equal(0.0, dollarCopy.DefaultWeight);

        var tokenLedger = _world.TrackItem(new TokenLedger(987_654));
        var tokenLedgerCopy = RoundTripItem(tokenLedger, () => new TokenLedger());
        Assert.Equal(987_654L, tokenLedgerCopy.Tokens);

        var bdLedger = _world.TrackItem(new BritanniaDollarLedger(43_210));
        var bdLedgerCopy = RoundTripItem(bdLedger, () => new BritanniaDollarLedger());
        Assert.Equal(43_210L, bdLedgerCopy.Dollars);

        var bdPouch = _world.TrackItem(new BritanniaDollarPouch(555));
        var bdPouchCopy = RoundTripItem(bdPouch, () => new BritanniaDollarPouch());
        Assert.Equal(555L, bdPouchCopy.Dollars);
        Assert.Equal(0.0, bdPouchCopy.DefaultWeight);

        var trashBag = _world.TrackItem(new TrashForTokensBag());
        var trashBagCopy = RoundTripItem(trashBag, () => new TrashForTokensBag());
        Assert.Equal(LootType.Blessed, trashBagCopy.LootType);
        Assert.Equal(BritanniaToken.TokenHue, trashBagCopy.Hue);
    }

    [Fact]
    public void BritanniaEconomyPersistenceRoundTripsValidRecordsPrunesOrphansAndRejectsCorruptStreams()
    {
        AccountSecurity.Configure();
        var liveAccount = new Account($"econ-live-{Guid.NewGuid():N}", "test-pass");
        var persistence = new BritanniaEconomyPersistence();
        try
        {
            var livePlayer = CreatePlayer();
            livePlayer.Account = liveAccount;

            var stalePlayer = CreatePlayer();
            stalePlayer.Account = new TestAccount("econ_orphan_unregistered_acct");

            // Populate account & character progression state.
            var bdLedger = _world.TrackItem(new BritanniaDollarLedger());
            livePlayer.Backpack.DropItem(bdLedger);
            BritanniaCurrencyService.AwardBritanniaDollars(livePlayer, 120, "persistence test");
            Assert.True(BritanniaCurrencyService.TryConsumeBritanniaDollars(livePlayer, 20));
            Assert.True(BritanniaEconomyState.TryAddBonusHouseSlot(liveAccount));
            Assert.True(BritanniaEconomyState.TryAddBonusStashTab(liveAccount));
            Assert.True(BritanniaEconomyState.TryAddBonusIndividualStatCap(livePlayer, Stat.Str, 10));
            Assert.True(BritanniaEconomyState.TryAddBonusStatTotalCap(livePlayer, 50));
            Assert.True(BritanniaEconomyState.TryAddBonusPetSlot(livePlayer));
            Assert.True(BritanniaEconomyState.TryAddBonusBackpackWeight(livePlayer, 50));

            var liveCharRecord = BritanniaEconomyPersistence.GetOrCreateCharacter(livePlayer);
            liveCharRecord.SoloStatScrollBonus = 20;
            liveCharRecord.CraftBdPoints = 42;
            liveCharRecord.VendorSellBdPoints = 1234;

            // Populate stale character (will be deleted before PostDeserialize) and mismatched identity record.
            Assert.True(BritanniaEconomyState.TryAddBonusBackpackWeight(stalePlayer, 25));
            BritanniaCurrencyService.AwardBritanniaDollars(stalePlayer, 10, "orphan account");

            var mismatchedSerial = _world.NewPlayer();
            BritanniaEconomyPersistence.InjectRawCharacterForTesting(
                mismatchedSerial.Serial,
                new CharacterEconomyRecord
                {
                    TypeHash = AssemblyHandler.GetTypeHash(typeof(PlayerMobile)),
                    CreatedTicks = mismatchedSerial.Created.Ticks + 999,
                    BonusPetSlots = 2
                }
            );

            // Serialize snapshot.
            var writer = new BufferWriter(true);
            persistence.Serialize(writer);
            var payload = writer.Buffer.AsSpan(0, (int)writer.Position).ToArray();

            // Simulate restart: delete stalePlayer, wipe tables, deserialize, and run PostDeserialize pruning.
            stalePlayer.Delete();
            BritanniaEconomyPersistence.ClearAllForTesting();
            Assert.Equal(0, BritanniaEconomyPersistence.AccountCountForTesting);
            Assert.Equal(0, BritanniaEconomyPersistence.CharacterCountForTesting);

            var reader = new BufferReader(payload);
            persistence.Deserialize(reader);
            Assert.Equal(payload.Length, reader.Position);

            persistence.PostDeserialize();

            // Live account & character survive intact; deleted, mismatched, and unregistered entries are pruned.
            Assert.Equal(1, BritanniaEconomyPersistence.AccountCountForTesting);
            Assert.Equal(1, BritanniaEconomyPersistence.CharacterCountForTesting);
            Assert.Equal(120L, BritanniaEconomyState.GetLifetimeBdEarned(liveAccount));
            Assert.Equal(20L, BritanniaEconomyState.GetLifetimeBdSpent(liveAccount));
            Assert.Equal(1, BritanniaEconomyState.GetBonusHouseSlots(liveAccount));
            Assert.Equal(1, BritanniaEconomyState.GetBonusStashTabs(liveAccount));
            Assert.Equal(10, BritanniaEconomyState.GetBonusIndividualStatCap(livePlayer, Stat.Str));
            Assert.Equal(50, BritanniaEconomyState.GetBonusStatTotalCap(livePlayer));
            Assert.Equal(1, BritanniaEconomyState.GetBonusPetSlots(livePlayer));
            Assert.Equal(50, BritanniaEconomyState.GetBonusBackpackWeight(livePlayer));

            var restoredChar = BritanniaEconomyState.GetCharacterRecord(livePlayer);
            Assert.NotNull(restoredChar);
            Assert.Equal(20, restoredChar.SoloStatScrollBonus);
            Assert.Equal(42, restoredChar.CraftBdPoints);
            Assert.Equal(1234, restoredChar.VendorSellBdPoints);
            Assert.Null(BritanniaEconomyState.GetCharacterRecord(mismatchedSerial));

            // Corrupt magic header throws InvalidDataException and clears tables cleanly.
            var badWriter = new BufferWriter(true);
            badWriter.Write(0xDEADBEEFu);
            badWriter.Write(BritanniaEconomyPersistence.CurrentVersion);
            var badBytes = badWriter.Buffer.AsSpan(0, (int)badWriter.Position).ToArray();
            Assert.Throws<InvalidDataException>(() => persistence.Deserialize(new BufferReader(badBytes)));
            Assert.Equal(0, BritanniaEconomyPersistence.AccountCountForTesting);
            Assert.Equal(0, BritanniaEconomyPersistence.CharacterCountForTesting);
        }
        finally
        {
            persistence.Unregister();
            BritanniaEconomyPersistence.ClearAllForTesting();
            liveAccount.Delete();
        }
    }

    private T RoundTripItem<T>(T source, Func<T> createBlank) where T : Item
    {
        var writer = new BufferWriter(true);
        source.Serialize(writer);
        var bytes = writer.Buffer.AsSpan(0, (int)writer.Position).ToArray();

        var copy = _world.TrackItem(createBlank());
        var reader = new BufferReader(bytes);
        copy.Deserialize(reader);
        Assert.Equal(bytes.Length, reader.Position);
        return copy;
    }

    private static int CountItemsInBank<T>(PlayerMobile player) where T : Item
    {
        using var items = player.BankBox.ListItemsByType<T>(true);
        return items.Count;
    }

    private PlayerMobile CreatePlayer()
    {
        var player = _world.NewPlayer();
        player.AddItem(new Backpack());
        player.MoveToWorld(new Point3D(1824, 2823, 0), Map.Trammel);
        return player;
    }

    private sealed class TestAccount(string username) : MockAccount, IAccount
    {
        string IAccount.Username => username;
    }
}
