using System;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;
using Server.Text;

namespace Server.Engines.BritanniaQuests;

public sealed class BritanniaQuestOfferGump : DynamicGump
{
    private const int ButtonDecline = 0;
    private const int ButtonAccept = 1;
    private const int ButtonTurnIn = 2;
    private const int ButtonRecalc = 3;

    private const int SwitchTimed = 10;
    private const int SwitchParagon = 11;
    private const int SwitchUnassisted = 12;
    private const int SwitchRelentless = 13;
    private const int SwitchIronman = 14;
    private const int SwitchNoFastTravel = 15;

    private const int RadioChoiceBase = 100;

    private readonly PlayerMobile _player;
    private readonly string _giverName;
    private readonly QuestDefinition _definition;
    private readonly QuestInstance _turnInInstance;
    private readonly RadiantSpec? _radiantSpec;
    private readonly QuestModifierFlags _selectedModifiers;
    private readonly int _selectedChoiceIndex;

    public override bool Singleton => true;

    private BritanniaQuestOfferGump(
        PlayerMobile player,
        string giverName,
        QuestDefinition definition,
        QuestInstance turnInInstance,
        RadiantSpec? radiantSpec,
        QuestModifierFlags selectedModifiers,
        int selectedChoiceIndex
    ) : base(140, 80)
    {
        _player = player;
        _giverName = string.IsNullOrWhiteSpace(giverName) ? "Quest Herald" : giverName;
        _definition = definition;
        _turnInInstance = turnInInstance;
        _radiantSpec = radiantSpec;
        _selectedModifiers = selectedModifiers;
        _selectedChoiceIndex = selectedChoiceIndex;
    }

    public static void DisplayOffer(
        PlayerMobile pm,
        string giverName,
        QuestDefinition definition,
        RadiantSpec? radiantSpec,
        QuestModifierFlags selectedModifiers = QuestModifierFlags.None
    )
    {
        if (pm?.NetState == null || definition == null)
        {
            return;
        }

        pm.SendGump(new BritanniaQuestOfferGump(pm, giverName, definition, null, radiantSpec, selectedModifiers, 0));
    }

    public static void DisplayTurnIn(
        PlayerMobile pm,
        string giverName,
        QuestDefinition definition,
        QuestInstance instance,
        int selectedChoiceIndex = 0
    )
    {
        if (pm?.NetState == null || definition == null || instance == null)
        {
            return;
        }

        pm.SendGump(new BritanniaQuestOfferGump(pm, giverName, definition, instance, null, instance.ActiveModifiers, selectedChoiceIndex));
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        var isTurnIn = _turnInInstance != null;

        builder.AddPage();
        builder.AddBackground(0, 0, 560, 490, 9270);
        builder.AddAlphaRegion(10, 10, 540, 470);

        // Header
        builder.AddLabel(22, 18, 0x35, isTurnIn ? "QUEST COMPLETE - TURN IN" : "QUEST OFFER");
        builder.AddLabelCropped(22, 40, 380, 22, 0x481, $"{_definition.Title}");
        builder.AddLabel(415, 20, 0x59, $"Tier: {_definition.Tier}");
        builder.AddLabelCropped(415, 40, 130, 20, 0x3B2, $"From: {_giverName}");

        // Lore / Completion HTML
        var bodyText = isTurnIn && !string.IsNullOrWhiteSpace(_definition.CompletionText)
            ? _definition.CompletionText
            : (!string.IsNullOrWhiteSpace(_definition.LoreText) ? _definition.LoreText : _definition.Summary);

        builder.AddImageTiled(20, 68, 520, 96, 2624);
        builder.AddAlphaRegion(20, 68, 520, 96);
        builder.AddHtml(28, 74, 504, 84, $"<basefont color=#E6E6E6>{bodyText}", background: false, scrollbar: true);

        // Objectives section
        var y = 172;
        builder.AddLabel(22, y, 0x35, "OBJECTIVES");
        y += 20;

        if (_definition.Objectives != null)
        {
            var maxShown = Math.Min(4, _definition.Objectives.Length);
            for (var i = 0; i < maxShown; i++)
            {
                var obj = _definition.Objectives[i];
                var prog = _turnInInstance?.FindProgress(obj.ObjectiveId);
                var mark = prog?.IsCompleted == true ? "[✓]" : "[ ]";
                var hue = prog?.IsCompleted == true ? 0x44 : 0x481;
                var line = prog != null ? prog.FormatHudSummary(obj) : obj.Description;
                builder.AddLabelCropped(28, y, 504, 18, hue, $"{mark} {line}");
                y += 18;
            }
        }

        y += 6;

        // PoE Modifiers (Offer mode when allowed) OR Choice Rewards (Turn-In mode)
        if (!isTurnIn && _definition.AllowedModifiers != QuestModifierFlags.None)
        {
            builder.AddLabel(22, y, 0x35, "CHALLENGE MODIFIERS (Boosts Tokens, BD & Renown up to 2.5x)");
            builder.AddButton(430, y - 2, 4005, 4007, ButtonRecalc);
            builder.AddLabel(464, y, 0x59, "Recalc");
            y += 22;

            var col = 0;
            var startY = y;
            AddModifierToggle(ref builder, QuestModifierFlags.TimedTrial, SwitchTimed, "Timed Trial (+25%)", ref col, ref y, startY);
            AddModifierToggle(ref builder, QuestModifierFlags.ParagonSurge, SwitchParagon, "Paragon Surge (+35%)", ref col, ref y, startY);
            AddModifierToggle(ref builder, QuestModifierFlags.Unassisted, SwitchUnassisted, "Unassisted (+30%)", ref col, ref y, startY);
            AddModifierToggle(ref builder, QuestModifierFlags.Relentless, SwitchRelentless, "Relentless (+40%)", ref col, ref y, startY);
            AddModifierToggle(ref builder, QuestModifierFlags.IronmanCraft, SwitchIronman, "Ironman Craft (+25%)", ref col, ref y, startY);
            AddModifierToggle(ref builder, QuestModifierFlags.NoFastTravel, SwitchNoFastTravel, "No Fast Travel (+25%)", ref col, ref y, startY);

            if (col == 1)
            {
                y += 22;
            }

            y += 6;
        }
        else if (isTurnIn && _definition.Rewards?.ChoiceItems is { Length: > 0 } choices)
        {
            builder.AddLabel(22, y, 0x35, "CHOOSE ONE REWARD");
            y += 22;

            builder.AddGroup(1);
            var shownChoices = Math.Min(3, choices.Length);
            for (var i = 0; i < shownChoices; i++)
            {
                var choice = choices[i];
                var selected = i == Math.Clamp(_selectedChoiceIndex, 0, shownChoices - 1);
                builder.AddRadio(24, y, 210, 211, selected, RadioChoiceBase + i);
                builder.AddItem(52, y - 4, choice.IconItemId > 0 ? choice.IconItemId : 0x0E76, choice.IconHue);
                builder.AddLabelCropped(100, y + 2, 420, 20, 0x481, choice.DisplayName ?? "Choice Reward");
                y += 28;
            }
        }

        // Rewards summary panel
        var rewardY = Math.Max(y, 332);
        builder.AddImageTiled(20, rewardY, 520, 92, 2624);
        builder.AddAlphaRegion(20, rewardY, 520, 92);

        var profile = BritanniaQuestPersistence.FindProfile(_player);
        var faction = _definition.Rewards?.RenownFaction ?? QuestFactionId.None;
        var renownRank = faction != QuestFactionId.None ? (profile?.GetRenownRank(faction) ?? 0) : 0;
        var activeMods = isTurnIn ? _turnInInstance.ActiveModifiers : (_selectedModifiers & _definition.AllowedModifiers);
        var payout = QuestRewardCurves.ComputePayout(_definition.Rewards, activeMods, renownRank);

        builder.AddLabel(30, rewardY + 6, 0x35, $"REWARDS (Mod x{payout.ModifierMultiplier:0.00} | Renown x{payout.RenownMultiplier:0.000})");
        builder.AddLabel(
            30,
            rewardY + 28,
            0x44,
            $"Gold: {payout.Gold:N0}   Tokens: {payout.Tokens:N0}   Britannia Dollars: {payout.BritanniaDollars:N0} BD"
        );

        if (faction != QuestFactionId.None && payout.Renown > 0)
        {
            var fName = QuestRewardCurves.GetFactionDisplayName(faction);
            builder.AddLabel(30, rewardY + 48, 0x59, $"Renown: +{payout.Renown} {fName}");
        }

        using var itemSummary = ValueStringBuilder.Create();
        if (_definition.Rewards?.GuaranteedItems is { Length: > 0 } guaranteed)
        {
            for (var i = 0; i < guaranteed.Length; i++)
            {
                if (itemSummary.Length > 0)
                {
                    itemSummary.Append(", ");
                }

                itemSummary.Append(guaranteed[i].DisplayName ?? "Reward Item");
            }
        }

        if (_definition.Rewards?.PowerScrollSkill.HasValue == true && _definition.Rewards.PowerScrollValue >= 105.0)
        {
            if (itemSummary.Length > 0)
            {
                itemSummary.Append(", ");
            }

            itemSummary.Append($"{_definition.Rewards.PowerScrollValue:0} {_definition.Rewards.PowerScrollSkill.Value} Power Scroll");
        }

        if (itemSummary.Length > 0)
        {
            builder.AddLabelCropped(30, rewardY + 68, 500, 18, 0x481, $"Items: {itemSummary.AsSpan()}");
        }

        // Action buttons
        if (isTurnIn)
        {
            builder.AddButton(24, 444, 4005, 4007, ButtonTurnIn);
            builder.AddLabel(60, 446, 0x44, "Complete & Claim Rewards");
        }
        else
        {
            builder.AddButton(24, 444, 4005, 4007, ButtonAccept);
            builder.AddLabel(60, 446, 0x44, "Accept Quest");
        }

        builder.AddButton(430, 444, 4017, 4019, ButtonDecline);
        builder.AddLabel(466, 446, 0x22, "Close");
    }

    private void AddModifierToggle(
        ref DynamicGumpBuilder builder,
        QuestModifierFlags flag,
        int switchId,
        string label,
        ref int col,
        ref int y,
        int startY
    )
    {
        if ((_definition.AllowedModifiers & flag) == 0)
        {
            return;
        }

        var x = col == 0 ? 24 : 290;
        var selected = (_selectedModifiers & flag) != 0;
        builder.AddCheckbox(x, y, 210, 211, selected, switchId);
        builder.AddLabelCropped(x + 26, y, 225, 20, selected ? 0x44 : 0x481, label);

        if (col == 0)
        {
            col = 1;
        }
        else
        {
            col = 0;
            y += 22;
        }
    }

    public override void OnResponse(NetState state, in RelayInfo info)
    {
        if (state.Mobile is not PlayerMobile pm || pm != _player || info.ButtonID == ButtonDecline)
        {
            return;
        }

        if (_turnInInstance != null)
        {
            if (info.ButtonID == ButtonTurnIn)
            {
                var choiceIdx = ReadSelectedChoice(info);
                if (!BritanniaQuestManager.TryTurnInQuest(pm, _turnInInstance.QuestId, choiceIdx, out _, out var err))
                {
                    pm.SendMessage(0x22, err ?? "Unable to turn in quest.");
                }
            }

            return;
        }

        var mods = ReadSelectedModifiers(info) & _definition.AllowedModifiers;

        if (info.ButtonID == ButtonRecalc)
        {
            DisplayOffer(pm, _giverName, _definition, _radiantSpec, mods);
            return;
        }

        if (info.ButtonID == ButtonAccept)
        {
            if (!BritanniaQuestManager.TryAcceptQuest(pm, _definition, mods, out _, out var err, _radiantSpec))
            {
                pm.SendMessage(0x22, err ?? "Unable to accept quest.");
            }
        }
    }

    private static QuestModifierFlags ReadSelectedModifiers(in RelayInfo info)
    {
        var flags = QuestModifierFlags.None;
        if (info.IsSwitched(SwitchTimed))
        {
            flags |= QuestModifierFlags.TimedTrial;
        }

        if (info.IsSwitched(SwitchParagon))
        {
            flags |= QuestModifierFlags.ParagonSurge;
        }

        if (info.IsSwitched(SwitchUnassisted))
        {
            flags |= QuestModifierFlags.Unassisted;
        }

        if (info.IsSwitched(SwitchRelentless))
        {
            flags |= QuestModifierFlags.Relentless;
        }

        if (info.IsSwitched(SwitchIronman))
        {
            flags |= QuestModifierFlags.IronmanCraft;
        }

        if (info.IsSwitched(SwitchNoFastTravel))
        {
            flags |= QuestModifierFlags.NoFastTravel;
        }

        return flags;
    }

    private int ReadSelectedChoice(in RelayInfo info)
    {
        var choices = _definition.Rewards?.ChoiceItems;
        if (choices == null || choices.Length == 0)
        {
            return 0;
        }

        for (var i = 0; i < choices.Length; i++)
        {
            if (info.IsSwitched(RadioChoiceBase + i))
            {
                return i;
            }
        }

        return _selectedChoiceIndex;
    }
}
