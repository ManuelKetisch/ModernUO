using System;
using Server.Collections;
using Server.Engines.MLQuests;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;
using Server.Text;

namespace Server.Engines.BritanniaQuests;

public sealed class BritanniaQuestLogGump : DynamicGump
{
    private const int TabActive = 0;
    private const int TabStoryUoex = 1;
    private const int TabWorldBounties = 2;
    private const int TabEscorts = 3;
    private const int TabCompletedRenown = 4;

    private const int ButtonClose = 0;
    private const int ButtonTabBase = 10;       // 10..14
    private const int ButtonToggleHud = 20;
    private const int ButtonLegacyMl = 21;
    private const int ButtonPointArrow = 30;
    private const int ButtonPinQuest = 31;
    private const int ButtonAbandon = 32;
    private const int ButtonTurnIn = 33;
    private const int ButtonClearTitle = 34;
    private const int ButtonPrevPage = 40;
    private const int ButtonNextPage = 41;
    private const int ButtonSelectBase = 100;   // 100..199
    private const int ButtonEquipTitleBase = 300; // 300..399

    private const int ItemsPerPage = 10;

    private static readonly QuestFactionId[] _allFactions =
    [
        QuestFactionId.OrderOfTrinsic,
        QuestFactionId.DelversLeague,
        QuestFactionId.ArtisansGuild,
        QuestFactionId.WildsWardens,
        QuestFactionId.ArcaneCircle,
        QuestFactionId.ShadowSyndicate
    ];

    private readonly PlayerMobile _player;
    private readonly int _tab;
    private readonly int _page;
    private readonly string _selectedQuestId;
    private readonly QuestListEntry[] _entries;
    private readonly string[] _titles;

    public override bool Singleton => true;

    private readonly record struct QuestListEntry(string QuestId, QuestDefinition Definition, QuestInstance ActiveInstance);

    private BritanniaQuestLogGump(
        PlayerMobile player,
        int tab,
        int page,
        string selectedQuestId,
        QuestListEntry[] entries,
        string[] titles
    ) : base(60, 40)
    {
        _player = player;
        _tab = tab;
        _page = page;
        _selectedQuestId = selectedQuestId;
        _entries = entries;
        _titles = titles;
    }

    public static void DisplayTo(PlayerMobile pm, int tab = 0, string selectedQuestId = null, int page = 0)
    {
        if (pm?.NetState == null)
        {
            return;
        }

        tab = Math.Clamp(tab, TabActive, TabCompletedRenown);
        var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);

        using var list = PooledRefList<QuestListEntry>.Create();

        if (tab == TabActive)
        {
            for (var i = 0; i < profile.ActiveQuests.Count; i++)
            {
                var inst = profile.ActiveQuests[i];
                var def = inst.ResolveDefinition();
                if (def != null)
                {
                    list.Add(new QuestListEntry(inst.QuestId, def, inst));
                }
            }
        }
        else if (tab is TabStoryUoex or TabWorldBounties or TabEscorts)
        {
            // Active matching quests first, then registered catalog quests.
            for (var i = 0; i < profile.ActiveQuests.Count; i++)
            {
                var inst = profile.ActiveQuests[i];
                var def = inst.ResolveDefinition();
                if (def != null && MatchesCategoryTab(def.Category, tab))
                {
                    list.Add(new QuestListEntry(inst.QuestId, def, inst));
                }
            }

            var catalog = QuestRegistry.AllQuests;
            for (var i = 0; i < catalog.Count; i++)
            {
                var def = catalog[i];
                if (!MatchesCategoryTab(def.Category, tab))
                {
                    continue;
                }

                if (profile.FindActiveQuest(def.QuestId) != null)
                {
                    continue;
                }

                list.Add(new QuestListEntry(def.QuestId, def, null));
            }
        }

        var entries = list.ToArray();

        if (string.IsNullOrEmpty(selectedQuestId) && entries.Length > 0)
        {
            selectedQuestId = entries[0].QuestId;
        }

        var totalPages = Math.Max(1, (entries.Length + ItemsPerPage - 1) / ItemsPerPage);
        page = Math.Clamp(page, 0, totalPages - 1);

        var titles = Array.Empty<string>();
        if (tab == TabCompletedRenown && profile.UnlockedTitles.Count > 0)
        {
            titles = new string[profile.UnlockedTitles.Count];
            profile.UnlockedTitles.CopyTo(titles);
            Array.Sort(titles, StringComparer.OrdinalIgnoreCase);
        }

        pm.SendGump(new BritanniaQuestLogGump(pm, tab, page, selectedQuestId, entries, titles));
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        var profile = BritanniaQuestPersistence.GetOrCreateProfile(_player);
        var cap = BritanniaQuestManager.GetPlayerQuestCap(_player);

        builder.AddPage();
        builder.AddBackground(0, 0, 760, 520, 9270);
        builder.AddAlphaRegion(10, 10, 740, 500);

        // Header bar
        builder.AddLabel(22, 16, 0x35, "BRITANNIA QUEST LOG");
        builder.AddLabel(210, 16, 0x59, $"Active: {profile.ActiveQuests.Count}/{cap}   Completed: {profile.CompletedQuests.Count}");

        builder.AddButton(445, 14, 4011, 4012, ButtonToggleHud);
        builder.AddLabel(478, 16, 0x481, profile.TrackerVisible ? "HUD: ON" : "HUD: OFF");

        if (MLQuestSystem.Enabled)
        {
            builder.AddButton(555, 14, 4005, 4007, ButtonLegacyMl);
            builder.AddLabel(588, 16, 0x59, "Legacy ML");
        }

        builder.AddButton(716, 14, 4017, 4019, ButtonClose);

        // 5 Category Tabs
        BuildTabButton(ref builder, 18, 46, 128, TabActive, $"Active ({profile.ActiveQuests.Count})");
        BuildTabButton(ref builder, 150, 46, 134, TabStoryUoex, "Story & UOEX");
        BuildTabButton(ref builder, 288, 46, 142, TabWorldBounties, "World Bounties");
        BuildTabButton(ref builder, 434, 46, 118, TabEscorts, "Escorts");
        BuildTabButton(ref builder, 556, 46, 184, TabCompletedRenown, "Completed & Renown");

        builder.AddImageTiled(18, 76, 724, 2, 2624);

        if (_tab == TabCompletedRenown)
        {
            BuildCompletedAndRenownTab(ref builder, profile);
        }
        else
        {
            BuildQuestListAndDetailPane(ref builder, profile);
        }
    }

    private void BuildTabButton(ref DynamicGumpBuilder builder, int x, int y, int width, int tabId, string label)
    {
        var active = _tab == tabId;
        builder.AddImageTiled(x, y, width, 24, active ? 2624 : 9354);
        builder.AddAlphaRegion(x, y, width, 24);
        builder.AddButton(x + 4, y + 4, active ? 211 : 210, 211, ButtonTabBase + tabId);
        builder.AddLabelCropped(x + 24, y + 3, width - 28, 20, active ? 0x35 : 0x481, label);
    }

    private void BuildQuestListAndDetailPane(ref DynamicGumpBuilder builder, PlayerQuestProfile profile)
    {
        // Left Pane (Quest List)
        builder.AddImageTiled(18, 84, 260, 416, 2624);
        builder.AddAlphaRegion(18, 84, 260, 416);

        if (_entries.Length == 0)
        {
            builder.AddHtml(
                28,
                110,
                240,
                120,
                "<basefont color=#CCCCCC>No quests in this category yet.<br><br>Visit a Britannia Quest Board or speak with Quest Givers and townsfolk.",
                background: false,
                scrollbar: false
            );
        }
        else
        {
            var start = _page * ItemsPerPage;
            var end = Math.Min(_entries.Length, start + ItemsPerPage);
            var y = 94;

            for (var i = start; i < end; i++)
            {
                var entry = _entries[i];
                var selected = string.Equals(entry.QuestId, _selectedQuestId, StringComparison.OrdinalIgnoreCase);
                var badge = GetEntryBadge(profile, entry, out var hue);

                if (selected)
                {
                    builder.AddImageTiled(22, y - 2, 252, 34, 9354);
                }

                builder.AddButton(26, y + 4, selected ? 211 : 210, 211, ButtonSelectBase + i);
                builder.AddLabelCropped(48, y, 222, 18, hue, $"{badge} {entry.Definition.Title}");
                builder.AddLabelCropped(48, y + 16, 222, 16, 0x3B2, $"{entry.Definition.Tier} | {entry.Definition.Category}");
                y += 38;
            }

            // Pagination controls
            var totalPages = Math.Max(1, (_entries.Length + ItemsPerPage - 1) / ItemsPerPage);
            if (totalPages > 1)
            {
                if (_page > 0)
                {
                    builder.AddButton(26, 474, 4014, 4016, ButtonPrevPage);
                }

                builder.AddLabel(104, 475, 0x481, $"Page {_page + 1}/{totalPages}");

                if (_page + 1 < totalPages)
                {
                    builder.AddButton(240, 474, 4005, 4007, ButtonNextPage);
                }
            }
        }

        // Right Pane (Selected Quest Details)
        builder.AddImageTiled(286, 84, 456, 416, 2624);
        builder.AddAlphaRegion(286, 84, 456, 416);

        var selectedEntry = FindSelectedEntry();
        if (selectedEntry == null)
        {
            builder.AddLabel(304, 104, 0x3B2, "Select a quest on the left to inspect its details.");
            return;
        }

        var def = selectedEntry.Value.Definition;
        var inst = selectedEntry.Value.ActiveInstance;
        var yDetail = 94;

        builder.AddLabelCropped(300, yDetail, 340, 22, 0x35, def.Title);
        builder.AddLabel(646, yDetail, 0x59, $"{def.Tier}");
        yDetail += 22;

        if (!string.IsNullOrWhiteSpace(def.ChainId))
        {
            var chainTotal = Math.Max(def.ChainStage, QuestRegistry.GetChainQuests(def.ChainId).Count);
            builder.AddLabel(300, yDetail, 0x44, $"Chain Stage {def.ChainStage}/{chainTotal}");
            yDetail += 18;
        }

        if (inst != null && inst.ActiveModifiers != QuestModifierFlags.None)
        {
            builder.AddLabelCropped(300, yDetail, 430, 18, 0x35, $"Modifiers: {inst.ActiveModifiers}");
            yDetail += 18;
        }

        // Lore box
        builder.AddHtml(
            300,
            yDetail + 4,
            430,
            78,
            $"<basefont color=#E6E6E6>{(!string.IsNullOrWhiteSpace(def.LoreText) ? def.LoreText : def.Summary)}",
            background: false,
            scrollbar: true
        );
        yDetail += 86;

        // Objectives + progress bars
        builder.AddLabel(300, yDetail, 0x35, "OBJECTIVES");
        yDetail += 20;

        if (def.Objectives != null)
        {
            var maxObj = Math.Min(4, def.Objectives.Length);
            for (var i = 0; i < maxObj; i++)
            {
                var obj = def.Objectives[i];
                var prog = inst?.FindProgress(obj.ObjectiveId);
                var current = prog?.CurrentCount ?? 0;
                var target = Math.Max(1, obj.TargetCount);
                var mark = prog?.IsFailed == true ? "[X]" : prog?.IsCompleted == true ? "[✓]" : "[ ]";
                var objHue = prog?.IsFailed == true ? 0x22 : prog?.IsCompleted == true ? 0x44 : 0x481;
                var summary = prog != null ? prog.FormatHudSummary(obj) : obj.Description;

                builder.AddLabelCropped(304, yDetail, 300, 18, objHue, $"{mark} {summary}");

                // Tiled progress bar
                var barWidth = 110;
                var filledWidth = (int)Math.Round(barWidth * Math.Clamp(current / (double)target, 0.0, 1.0));
                builder.AddImageTiled(616, yDetail + 4, barWidth, 10, 9354);
                if (filledWidth > 0)
                {
                    builder.AddImageTiled(616, yDetail + 4, filledWidth, 10, 9752);
                }

                yDetail += 22;
            }
        }

        // Live Compass Bearing & Distance
        var wp = inst != null
            ? BritanniaQuestManager.GetNextWaypoint(_player, inst, def)
            : (def.Objectives is { Length: > 0 } ? def.Objectives[0].Waypoint : null);

        if (wp.HasValue)
        {
            var compass = QuestCompassHelper.FormatDetailedCompass(_player, wp.Value);
            builder.AddLabelCropped(300, yDetail + 4, 430, 18, 0x59, $"Compass: {compass}");
            yDetail += 24;
        }

        // Rewards preview
        var faction = def.Rewards?.RenownFaction ?? QuestFactionId.None;
        var rank = faction != QuestFactionId.None ? profile.GetRenownRank(faction) : 0;
        var mods = inst?.ActiveModifiers ?? QuestModifierFlags.None;
        var payout = QuestRewardCurves.ComputePayout(def.Rewards, mods, rank);

        var rewardY = Math.Max(yDetail + 4, 368);
        builder.AddLabel(300, rewardY, 0x35, "REWARDS");
        builder.AddLabel(300, rewardY + 18, 0x44, $"Gold: {payout.Gold:N0}   Tokens: {payout.Tokens:N0}   BD: {payout.BritanniaDollars:N0}");

        if (def.Rewards?.GuaranteedItems is { Length: > 0 } items)
        {
            var iconX = 300;
            var shownIcons = Math.Min(4, items.Length);
            for (var i = 0; i < shownIcons; i++)
            {
                builder.AddItem(iconX, rewardY + 42, items[i].IconItemId > 0 ? items[i].IconItemId : 0x0E76, items[i].IconHue);
                iconX += 54;
            }
        }

        // Bottom Action Buttons
        if (inst != null)
        {
            var pinned = profile.IsTracked(inst.QuestId);
            builder.AddButton(298, 468, 4011, 4012, ButtonPinQuest);
            builder.AddLabel(332, 470, 0x59, pinned ? "Unpin HUD" : "Pin on HUD");

            if (wp.HasValue)
            {
                builder.AddButton(420, 468, 4005, 4007, ButtonPointArrow);
                builder.AddLabel(454, 470, 0x481, "Point Arrow");
            }

            if (inst.Status == QuestStatus.ReadyToTurnIn &&
                (string.Equals(def.TurnInGiverId ?? def.GiverId, "board", StringComparison.OrdinalIgnoreCase) || def.AutoCompleteOnObjectivesDone))
            {
                builder.AddButton(540, 468, 4023, 4025, ButtonTurnIn);
                builder.AddLabel(574, 470, 0x44, "Turn In");
            }

            builder.AddButton(642, 468, 4017, 4019, ButtonAbandon);
            builder.AddLabel(676, 470, 0x22, "Abandon");
        }
        else if (wp.HasValue)
        {
            builder.AddButton(298, 468, 4005, 4007, ButtonPointArrow);
            builder.AddLabel(332, 470, 0x481, "Point Arrow to Start");
        }
    }

    private void BuildCompletedAndRenownTab(ref DynamicGumpBuilder builder, PlayerQuestProfile profile)
    {
        // Left: 6 Factions Renown Ranks (0..10)
        builder.AddImageTiled(18, 84, 360, 416, 2624);
        builder.AddAlphaRegion(18, 84, 360, 416);
        builder.AddLabel(30, 94, 0x35, "FACTION RENOWN (Up to +25% Tokens & BD)");

        var y = 122;
        for (var i = 0; i < _allFactions.Length; i++)
        {
            var faction = _allFactions[i];
            var pts = profile.GetRenownPoints(faction);
            var rank = QuestRewardCurves.GetRenownRank(pts);
            var name = QuestRewardCurves.GetFactionDisplayName(faction);
            var bonusPct = rank * 2.5;

            var curFloor = QuestRewardCurves.GetThresholdForRank(rank);
            var nextCeil = rank < QuestRewardCurves.MaxRenownRank
                ? QuestRewardCurves.GetThresholdForRank(rank + 1)
                : curFloor;

            var ratio = rank >= QuestRewardCurves.MaxRenownRank
                ? 1.0
                : Math.Clamp((pts - curFloor) / (double)Math.Max(1, nextCeil - curFloor), 0.0, 1.0);

            builder.AddLabel(30, y, 0x481, $"{name}  -  Rank {rank}/{QuestRewardCurves.MaxRenownRank} (+{bonusPct:0.#}%)");
            builder.AddLabel(30, y + 18, 0x3B2, $"{pts:N0} / {nextCeil:N0} Renown");

            builder.AddImageTiled(30, y + 38, 330, 10, 9354);
            var filled = (int)Math.Round(330 * ratio);
            if (filled > 0)
            {
                builder.AddImageTiled(30, y + 38, filled, 10, 9752);
            }

            y += 60;
        }

        // Right: Unlocked Titles + Completed Quest History
        builder.AddImageTiled(386, 84, 356, 416, 2624);
        builder.AddAlphaRegion(386, 84, 356, 416);
        builder.AddLabel(398, 94, 0x35, $"UNLOCKED TITLES ({_titles.Length})");

        if (!string.IsNullOrEmpty(profile.ActiveQuestTitle))
        {
            builder.AddButton(614, 92, 4017, 4019, ButtonClearTitle);
            builder.AddLabel(648, 94, 0x22, "Clear Title");
        }

        var ty = 122;
        if (_titles.Length == 0)
        {
            builder.AddLabel(398, ty, 0x3B2, "Complete flagship chains or reach Renown Rank 3+.");
            ty += 24;
        }
        else
        {
            var shownTitles = Math.Min(6, _titles.Length);
            for (var i = 0; i < shownTitles; i++)
            {
                var title = _titles[i];
                var equipped = string.Equals(profile.ActiveQuestTitle, title, StringComparison.OrdinalIgnoreCase);
                builder.AddButton(398, ty, equipped ? 211 : 210, 211, ButtonEquipTitleBase + i);
                if (equipped)
                {
                    builder.AddLabelCropped(424, ty, 304, 20, 0x44, $"{title} [Active]");
                }
                else
                {
                    builder.AddLabelCropped(424, ty, 304, 20, 0x481, title);
                }
                ty += 24;
            }
        }

        var histY = Math.Max(ty + 10, 280);
        builder.AddLabel(398, histY, 0x35, $"COMPLETED QUESTS ({profile.CompletedQuests.Count})");

        using var sb = ValueStringBuilder.Create();
        sb.Append("<basefont color=#E0E0E0>");
        if (profile.CompletedQuests.Count == 0)
        {
            sb.Append("No quests completed yet.");
        }
        else
        {
            foreach (var (qid, rec) in profile.CompletedQuests)
            {
                var title = QuestRegistry.TryGetQuest(qid, out var qDef) ? qDef.Title : qid;
                sb.Append($"• {title} (x{rec.CompletionCount})<br>");
            }
        }

        builder.AddHtml(398, histY + 22, 332, 490 - (histY + 22), sb.AsSpan(), background: false, scrollbar: true);
    }

    public override void OnResponse(NetState state, in RelayInfo info)
    {
        if (state.Mobile is not PlayerMobile pm || pm != _player || info.ButtonID == ButtonClose)
        {
            return;
        }

        if (info.ButtonID == ButtonToggleHud)
        {
            var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);
            BritanniaQuestManager.SetTrackerVisible(pm, !profile.TrackerVisible);
            DisplayTo(pm, _tab, _selectedQuestId, _page);
            return;
        }

        if (info.ButtonID == ButtonLegacyMl)
        {
            MLQuestSystem.QuestGumpRequest(pm);
            return;
        }

        if (info.ButtonID >= ButtonTabBase && info.ButtonID <= ButtonTabBase + TabCompletedRenown)
        {
            DisplayTo(pm, info.ButtonID - ButtonTabBase, null, 0);
            return;
        }

        if (info.ButtonID == ButtonPrevPage)
        {
            DisplayTo(pm, _tab, _selectedQuestId, Math.Max(0, _page - 1));
            return;
        }

        if (info.ButtonID == ButtonNextPage)
        {
            DisplayTo(pm, _tab, _selectedQuestId, _page + 1);
            return;
        }

        if (info.ButtonID == ButtonClearTitle)
        {
            BritanniaQuestManager.EquipQuestTitle(pm, null);
            DisplayTo(pm, _tab, _selectedQuestId, _page);
            return;
        }

        if (info.ButtonID >= ButtonEquipTitleBase && info.ButtonID < ButtonEquipTitleBase + _titles.Length)
        {
            BritanniaQuestManager.EquipQuestTitle(pm, _titles[info.ButtonID - ButtonEquipTitleBase]);
            DisplayTo(pm, _tab, _selectedQuestId, _page);
            return;
        }

        if (info.ButtonID >= ButtonSelectBase && info.ButtonID < ButtonSelectBase + _entries.Length)
        {
            var chosen = _entries[info.ButtonID - ButtonSelectBase];
            DisplayTo(pm, _tab, chosen.QuestId, _page);
            return;
        }

        var selected = FindSelectedEntry();
        if (selected == null)
        {
            return;
        }

        switch (info.ButtonID)
        {
            case ButtonPinQuest:
                {
                    BritanniaQuestManager.ToggleTrackQuest(pm, selected.Value.QuestId);
                    DisplayTo(pm, _tab, selected.Value.QuestId, _page);
                    break;
                }
            case ButtonPointArrow:
                {
                    if (selected.Value.ActiveInstance != null)
                    {
                        BritanniaQuestManager.PointQuestArrowToQuest(pm, selected.Value.QuestId);
                    }
                    else if (selected.Value.Definition.Objectives is { Length: > 0 } &&
                             selected.Value.Definition.Objectives[0].Waypoint.HasValue)
                    {
                        BritanniaQuestManager.PointQuestArrow(pm, selected.Value.Definition.Objectives[0].Waypoint.Value);
                    }

                    DisplayTo(pm, _tab, selected.Value.QuestId, _page);
                    break;
                }
            case ButtonAbandon:
                {
                    QuestAbandonConfirmGump.DisplayTo(pm, selected.Value.QuestId, selected.Value.Definition.Title);
                    break;
                }
            case ButtonTurnIn:
                {
                    if (selected.Value.ActiveInstance != null)
                    {
                        if (selected.Value.Definition.Rewards?.ChoiceItems is { Length: > 0 })
                        {
                            BritanniaQuestOfferGump.DisplayTurnIn(pm, "Quest Log", selected.Value.Definition, selected.Value.ActiveInstance);
                        }
                        else
                        {
                            if (!BritanniaQuestManager.TryTurnInQuest(pm, selected.Value.QuestId, 0, out _, out var err))
                            {
                                pm.SendMessage(0x22, err ?? "Unable to complete quest.");
                            }

                            DisplayTo(pm, _tab, null, 0);
                        }
                    }

                    break;
                }
        }
    }

    private QuestListEntry? FindSelectedEntry()
    {
        for (var i = 0; i < _entries.Length; i++)
        {
            if (string.Equals(_entries[i].QuestId, _selectedQuestId, StringComparison.OrdinalIgnoreCase))
            {
                return _entries[i];
            }
        }

        return _entries.Length > 0 ? _entries[0] : null;
    }

    private static bool MatchesCategoryTab(QuestCategory category, int tab) => tab switch
    {
        TabStoryUoex     => category is QuestCategory.StoryChain or QuestCategory.UoexClassic,
        TabWorldBounties => category is QuestCategory.WorldBounty or QuestCategory.Artisan or QuestCategory.Exploration or QuestCategory.PinnacleBoss,
        TabEscorts       => category == QuestCategory.DungeonEscort,
        _                => true
    };

    private static string GetEntryBadge(PlayerQuestProfile profile, QuestListEntry entry, out int hue)
    {
        if (entry.ActiveInstance != null)
        {
            if (entry.ActiveInstance.Status == QuestStatus.ReadyToTurnIn)
            {
                hue = 0x44;
                return "[?]";
            }

            if (entry.ActiveInstance.Status == QuestStatus.Failed)
            {
                hue = 0x22;
                return "[X]";
            }

            hue = 0x59;
            return profile.IsTracked(entry.QuestId) ? "[*]" : "[...]";
        }

        if (profile.HasCompletedQuest(entry.QuestId))
        {
            hue = 0x3B2;
            return "[✓]";
        }

        hue = 0x35;
        return "[!]";
    }
}
