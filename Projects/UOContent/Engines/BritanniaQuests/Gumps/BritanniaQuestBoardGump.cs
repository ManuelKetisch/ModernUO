using System;
using Server.Collections;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.BritanniaQuests;

public sealed class BritanniaQuestBoardGump : DynamicGump
{
    private const int ButtonClose = 0;
    private const int ButtonClaimJournal = 1;
    private const int ButtonOpenLog = 2;
    private const int ButtonSelectContractBase = 100;

    private readonly PlayerMobile _player;
    private readonly string _townName;
    private readonly (QuestDefinition Definition, RadiantSpec? Spec)[] _contracts;

    public override bool Singleton => true;

    private BritanniaQuestBoardGump(
        PlayerMobile player,
        string townName,
        (QuestDefinition Definition, RadiantSpec? Spec)[] contracts
    ) : base(110, 70)
    {
        _player = player;
        _townName = string.IsNullOrWhiteSpace(townName) ? "Britannia" : townName;
        _contracts = contracts;
    }

    public static void DisplayTo(PlayerMobile pm, string townName = "Britannia")
    {
        if (pm?.NetState == null)
        {
            return;
        }

        var list = PooledRefList<(QuestDefinition Definition, RadiantSpec? Spec)>.Create();
        try
        {
            RadiantQuestGenerator.GetBoardContracts(pm, townName, ref list, maxRadiantCount: 7);

            var contracts = list.ToArray();
            pm.SendGump(new BritanniaQuestBoardGump(pm, townName, contracts));
        }
        finally
        {
            list.Dispose();
        }
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        builder.AddPage();
        builder.AddBackground(0, 0, 650, 470, 9270);
        builder.AddAlphaRegion(10, 10, 630, 450);

        var windowId = RadiantQuestGenerator.GetCurrentWindowId(Core.Now);
        var nextReset = RadiantQuestGenerator.GetWindowResetTimeUtc(windowId) - Core.Now;
        var resetMins = Math.Max(1, (int)Math.Ceiling(nextReset.TotalMinutes));

        builder.AddLabel(22, 18, 0x35, $"{_townName} QUEST & BOUNTY BOARD");
        builder.AddLabel(435, 18, 0x59, $"Next Rotation: {resetMins}m");

        builder.AddImageTiled(20, 46, 610, 2, 2624);

        if (_contracts.Length == 0)
        {
            builder.AddHtml(
                30,
                90,
                590,
                120,
                "<basefont color=#CCCCCC>No open contracts are currently posted on this board. Check back after the next rotation or speak with townsfolk for radiant tasks.",
                background: false,
                scrollbar: false
            );
        }
        else
        {
            var y = 58;
            var maxDisplay = Math.Min(8, _contracts.Length);

            for (var i = 0; i < maxDisplay; i++)
            {
                var (def, _) = _contracts[i];
                var rewards = def.Rewards ?? new QuestRewardDefinition();

                builder.AddImageTiled(20, y, 610, 42, 2624);
                builder.AddAlphaRegion(20, y, 610, 42);

                builder.AddButton(28, y + 10, 4005, 4007, ButtonSelectContractBase + i);
                builder.AddLabelCropped(64, y + 4, 290, 20, 0x481, $"[{def.Tier}] {def.Title}");
                builder.AddLabelCropped(64, y + 22, 340, 18, 0x3B2, def.Summary ?? string.Empty);

                builder.AddLabel(415, y + 4, 0x44, $"{rewards.Tokens:N0}T / {rewards.BritanniaDollars} BD");
                builder.AddLabel(415, y + 22, 0x35, $"{rewards.Gold:N0}g | {def.Category}");

                y += 46;
            }
        }

        // Footer controls
        builder.AddButton(24, 428, 4011, 4012, ButtonClaimJournal);
        builder.AddLabel(60, 430, 0x59, "Claim Free Quest Journal");

        builder.AddButton(270, 428, 4005, 4007, ButtonOpenLog);
        builder.AddLabel(306, 430, 0x44, "Open Quest Log");

        builder.AddButton(540, 428, 4017, 4019, ButtonClose);
        builder.AddLabel(576, 430, 0x22, "Close");
    }

    public override void OnResponse(NetState state, in RelayInfo info)
    {
        if (state.Mobile is not PlayerMobile pm || pm != _player || info.ButtonID == ButtonClose)
        {
            return;
        }

        if (info.ButtonID == ButtonOpenLog)
        {
            BritanniaQuestManager.OpenQuestLog(pm);
            return;
        }

        if (info.ButtonID == ButtonClaimJournal)
        {
            if (pm.Backpack?.FindItemByType<BritanniaQuestJournal>() != null ||
                pm.FindBankNoCreate()?.FindItemByType<BritanniaQuestJournal>() != null)
            {
                pm.SendMessage(0x59, "You already own a Britannia Quest Journal.");
            }
            else
            {
                var journal = new BritanniaQuestJournal();
                BritanniaQuestRewardService.DeliverItemSafely(pm, journal, out _);
                pm.SendMessage(0x44, "You received a blessed Britannia Quest Journal!");
            }

            DisplayTo(pm, _townName);
            return;
        }

        if (info.ButtonID >= ButtonSelectContractBase && info.ButtonID < ButtonSelectContractBase + _contracts.Length)
        {
            var (def, spec) = _contracts[info.ButtonID - ButtonSelectContractBase];
            BritanniaQuestOfferGump.DisplayOffer(pm, $"{_townName} Board", def, spec);
        }
    }
}
