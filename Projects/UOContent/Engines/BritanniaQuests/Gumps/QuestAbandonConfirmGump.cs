using Server.Gumps;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.BritanniaQuests;

public sealed class QuestAbandonConfirmGump : DynamicGump
{
    private const int ButtonCancel = 0;
    private const int ButtonConfirm = 1;

    private readonly PlayerMobile _player;
    private readonly string _questId;
    private readonly string _questTitle;

    public override bool Singleton => true;

    private QuestAbandonConfirmGump(PlayerMobile player, string questId, string questTitle) : base(220, 180)
    {
        _player = player;
        _questId = questId;
        _questTitle = questTitle;
    }

    public static void DisplayTo(PlayerMobile pm, string questId, string questTitle)
    {
        if (pm?.NetState == null || string.IsNullOrWhiteSpace(questId))
        {
            return;
        }

        pm.SendGump(new QuestAbandonConfirmGump(pm, questId, questTitle ?? questId));
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        builder.AddPage();
        builder.AddBackground(0, 0, 380, 195, 9270);
        builder.AddAlphaRegion(10, 10, 360, 175);

        builder.AddLabel(24, 20, 0x22, "Abandon Quest?");
        builder.AddHtml(
            24,
            50,
            332,
            85,
            $"<basefont color=#FFFFFF>Are you sure you want to abandon <basefont color=#FFD166>{_questTitle}<basefont color=#FFFFFF>?<br><br>Bound quest drops, parcels, and active escorts for this quest will be cleared.",
            background: false,
            scrollbar: false
        );

        builder.AddButton(28, 150, 4005, 4007, ButtonConfirm);
        builder.AddLabel(64, 152, 0x22, "Confirm Abandon");

        builder.AddButton(236, 150, 4017, 4019, ButtonCancel);
        builder.AddLabel(272, 152, 0x481, "Cancel");
    }

    public override void OnResponse(NetState state, in RelayInfo info)
    {
        if (state.Mobile is not PlayerMobile pm || pm != _player)
        {
            return;
        }

        if (info.ButtonID == ButtonConfirm)
        {
            BritanniaQuestManager.TryAbandonQuest(pm, _questId, out _);
        }

        BritanniaQuestManager.OpenQuestLog(pm);
    }
}
