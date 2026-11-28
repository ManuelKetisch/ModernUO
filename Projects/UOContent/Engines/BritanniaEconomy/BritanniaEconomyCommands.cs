using System;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Targeting;

namespace Server.Engines.BritanniaEconomy;

public static class BritanniaEconomyCommands
{
    public static void Initialize()
    {
        CommandSystem.Register("Currencies", AccessLevel.Player, OnCurrenciesCommand);
        CommandSystem.Register("BD", AccessLevel.Player, OnBritanniaDollarsCommand);
        CommandSystem.Register("Tokens", AccessLevel.Player, OnTokensCommand);

        CommandSystem.Register("GrantBD", AccessLevel.GameMaster, OnGrantBdCommand);
        CommandSystem.Register("GrantTokens", AccessLevel.GameMaster, OnGrantTokensCommand);
    }

    [Usage("Currencies")]
    [Description("Displays your Gold, Britannia Tokens, Britannia Dollars, and lifetime milestone progress.")]
    private static void OnCurrenciesCommand(CommandEventArgs args)
    {
        if (args.Mobile is not PlayerMobile { Deleted: false } player)
        {
            return;
        }

        var gold = BritanniaCurrencyService.GetGoldBalance(player);
        var tokens = BritanniaCurrencyService.GetTokenBalance(player);
        var bd = BritanniaCurrencyService.GetBritanniaDollarBalance(player);
        var earned = BritanniaEconomyState.GetLifetimeBdEarned(player.Account);
        var spent = BritanniaEconomyState.GetLifetimeBdSpent(player.Account);

        player.SendMessage(0x481, "=== Britannia Currencies ===");
        player.SendMessage(0x8A5, $"Gold (Pack + Bank): {gold:N0} gp");
        player.SendMessage(BritanniaToken.TokenHue, $"Britannia Tokens: {tokens:N0}");
        player.SendMessage(BritanniaDollar.DollarHue, $"Britannia Dollars: {bd:N0} BD");
        player.SendMessage(0x35, $"Account Lifetime BD: {earned:N0} earned | {spent:N0} spent");

        CurrencyOverviewGump.DisplayTo(player);
    }

    [Usage("BD")]
    [Description("Displays your Britannia Dollar balance and next lifetime milestone.")]
    private static void OnBritanniaDollarsCommand(CommandEventArgs args)
    {
        if (args.Mobile is not PlayerMobile { Deleted: false } player)
        {
            return;
        }

        var bd = BritanniaCurrencyService.GetBritanniaDollarBalance(player);
        var earned = BritanniaEconomyState.GetLifetimeBdEarned(player.Account);
        var next100 = (earned / BritanniaCurrencyService.UniDyeMilestoneStep + 1) *
            BritanniaCurrencyService.UniDyeMilestoneStep;

        player.SendMessage(
            BritanniaDollar.DollarHue,
            $"Britannia Dollars: {bd:N0} BD (Lifetime Earned: {earned:N0} BD | Next 100 BD Milestone: {next100:N0} BD)"
        );
    }

    [Usage("Tokens")]
    [Description("Displays your Britannia Token balance.")]
    private static void OnTokensCommand(CommandEventArgs args)
    {
        if (args.Mobile is not PlayerMobile { Deleted: false } player)
        {
            return;
        }

        var tokens = BritanniaCurrencyService.GetTokenBalance(player);
        player.SendMessage(BritanniaToken.TokenHue, $"Britannia Tokens: {tokens:N0}");
    }

    [Usage("GrantBD <amount>")]
    [Description("Grants Britannia Dollars to yourself or a targeted player.")]
    private static void OnGrantBdCommand(CommandEventArgs args)
    {
        if (args.Length < 1 || !int.TryParse(args.GetString(0), out var amount) || amount <= 0)
        {
            args.Mobile.SendMessage("Usage: [GrantBD <positive amount>");
            return;
        }

        args.Mobile.SendMessage($"Target a player to grant {amount:N0} Britannia Dollars.");
        args.Mobile.BeginTarget(
            18,
            false,
            TargetFlags.None,
            (from, targeted) =>
            {
                if (targeted is not PlayerMobile { Deleted: false } targetPlayer)
                {
                    from.SendMessage("Target must be a player.");
                    return;
                }

                var result = BritanniaCurrencyService.AwardBritanniaDollarsDetailed(
                    targetPlayer,
                    amount,
                    "staff grant",
                    CurrencySource.AdminGrant
                );
                from.SendMessage(
                    $"Granted {result.DeliveredAmount:N0} Britannia Dollars to {targetPlayer.Name} (Milestones: {result.MilestonesTriggered})."
                );
            }
        );
    }

    [Usage("GrantTokens <amount>")]
    [Description("Grants Britannia Tokens to yourself or a targeted player.")]
    private static void OnGrantTokensCommand(CommandEventArgs args)
    {
        if (args.Length < 1 || !int.TryParse(args.GetString(0), out var amount) || amount <= 0)
        {
            args.Mobile.SendMessage("Usage: [GrantTokens <positive amount>");
            return;
        }

        args.Mobile.SendMessage($"Target a player to grant {amount:N0} Britannia Tokens.");
        args.Mobile.BeginTarget(
            18,
            false,
            TargetFlags.None,
            (from, targeted) =>
            {
                if (targeted is not PlayerMobile { Deleted: false } targetPlayer)
                {
                    from.SendMessage("Target must be a player.");
                    return;
                }

                var result = BritanniaCurrencyService.AwardTokensDetailed(
                    targetPlayer,
                    amount,
                    "staff grant",
                    CurrencySource.AdminGrant
                );
                from.SendMessage($"Granted {result.DeliveredAmount:N0} Britannia Tokens to {targetPlayer.Name}.");
            }
        );
    }

    private sealed class CurrencyOverviewGump : DynamicGump
    {
        private const int LabelHue = 0x481;

        private readonly PlayerMobile _player;

        private CurrencyOverviewGump(PlayerMobile player) : base(90, 90) => _player = player;

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player)
        {
            if (player is not { Deleted: false, NetState: not null })
            {
                return;
            }

            player.CloseGump<CurrencyOverviewGump>();
            player.SendGump(new CurrencyOverviewGump(player));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var gold = BritanniaCurrencyService.GetGoldBalance(_player);
            var tokens = BritanniaCurrencyService.GetTokenBalance(_player);
            var bd = BritanniaCurrencyService.GetBritanniaDollarBalance(_player);
            var earned = BritanniaEconomyState.GetLifetimeBdEarned(_player.Account);
            var spent = BritanniaEconomyState.GetLifetimeBdSpent(_player.Account);

            var next100 = (earned / BritanniaCurrencyService.UniDyeMilestoneStep + 1) *
                BritanniaCurrencyService.UniDyeMilestoneStep;
            var next500 = (earned / BritanniaCurrencyService.BlessDeedMilestoneStep + 1) *
                BritanniaCurrencyService.BlessDeedMilestoneStep;
            var next1000 = (earned / BritanniaCurrencyService.RebateMilestoneStep + 1) *
                BritanniaCurrencyService.RebateMilestoneStep;

            builder.AddPage();
            builder.AddBackground(0, 0, 420, 290, 0x13BE);
            builder.AddAlphaRegion(10, 10, 400, 270);

            builder.AddLabel(22, 16, 0x481, "Britannia Currency & Progression Overview");

            builder.AddLabel(22, 48, 0x8A5, $"Gold (Pack + Bank): {gold:N0} gp");
            builder.AddLabel(22, 70, BritanniaToken.TokenHue, $"Britannia Tokens: {tokens:N0}");
            builder.AddLabel(22, 92, BritanniaDollar.DollarHue, $"Britannia Dollars: {bd:N0} BD");

            builder.AddLabel(22, 124, 0x35, $"Lifetime BD Earned: {earned:N0}   |   Spent: {spent:N0}");
            builder.AddLabel(22, 148, LabelHue, $"Next 100 BD (Universal Dye Tub): {earned:N0} / {next100:N0}");
            builder.AddLabel(22, 170, LabelHue, $"Next 500 BD (Item Bless Deed): {earned:N0} / {next500:N0}");
            builder.AddLabel(22, 192, LabelHue, $"Next 1,000 BD (+100 BD Rebate): {earned:N0} / {next1000:N0}");

            var petBonus = BritanniaEconomyState.GetBonusPetSlots(_player);
            var houseBonus = BritanniaEconomyState.GetBonusHouseSlots(_player.Account);
            var weightBonus = BritanniaEconomyState.GetBonusBackpackWeight(_player);
            builder.AddLabel(
                22,
                224,
                0x3B2,
                $"Bonuses: +{petBonus} Pet Slots | +{houseBonus} House Slots | +{weightBonus} Pack Wt"
            );
            builder.AddLabel(22, 248, 0x3B2, "Spend at Trinsic Bank Plaza & the White Reward Moongate.");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
        }
    }
}
