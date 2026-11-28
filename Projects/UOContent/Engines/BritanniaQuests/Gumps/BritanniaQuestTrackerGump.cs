using System;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.BritanniaQuests;

public sealed class BritanniaQuestTrackerGump : DynamicGump
{
    private const int ButtonOpenLog = 1;
    private const int ButtonMinimize = 2;
    private const int ButtonSelectBase = 100;

    private readonly PlayerMobile _player;
    private readonly QuestInstance[] _tracked;

    public override bool Singleton => true;

    private BritanniaQuestTrackerGump(PlayerMobile player, QuestInstance[] tracked, int x, int y) : base(x, y)
    {
        _player = player;
        _tracked = tracked;
    }

    public static void DisplayTo(PlayerMobile pm)
    {
        if (pm?.NetState == null)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || !profile.TrackerVisible || profile.TrackedQuestIds.Count == 0)
        {
            pm.CloseGump<BritanniaQuestTrackerGump>();
            return;
        }

        var count = 0;
        var buffer = new QuestInstance[PlayerQuestProfile.MaxTrackedQuests];

        for (var i = 0; i < profile.TrackedQuestIds.Count && count < PlayerQuestProfile.MaxTrackedQuests; i++)
        {
            var inst = profile.FindActiveQuest(profile.TrackedQuestIds[i]);
            if (inst != null && inst.ResolveDefinition() != null)
            {
                buffer[count++] = inst;
            }
        }

        if (count == 0)
        {
            pm.CloseGump<BritanniaQuestTrackerGump>();
            return;
        }

        var tracked = new QuestInstance[count];
        Array.Copy(buffer, tracked, count);

        pm.SendGump(new BritanniaQuestTrackerGump(pm, tracked, profile.TrackerX, profile.TrackerY));
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        builder.AddPage();

        // Precompute dynamic height so overlay fits tracked quests tightly.
        var totalHeight = 40;
        for (var i = 0; i < _tracked.Length; i++)
        {
            var def = _tracked[i].ResolveDefinition();
            var objLines = def?.Objectives != null ? Math.Min(3, def.Objectives.Length) : 1;
            var extraLines = _tracked[i].ExpiresUtc.HasValue ? 1 : 0;
            totalHeight += 24 + objLines * 18 + 18 + extraLines * 18 + 8;
        }

        totalHeight = Math.Clamp(totalHeight, 92, 460);

        builder.AddBackground(0, 0, 272, totalHeight, 9270);
        builder.AddAlphaRegion(6, 6, 260, totalHeight - 12);

        // Header bar
        builder.AddLabel(14, 10, 0x35, $"QUEST TRACKER ({_tracked.Length})");
        builder.AddButton(212, 9, 4011, 4012, ButtonOpenLog); // [L] Open Quest Log
        builder.AddTooltip(1077595); // Quest Log
        builder.AddButton(242, 11, 4017, 4018, ButtonMinimize); // [x] Hide Tracker

        var y = 36;
        var now = Core.Now;

        for (var i = 0; i < _tracked.Length; i++)
        {
            var inst = _tracked[i];
            var def = inst.ResolveDefinition();
            if (def == null)
            {
                continue;
            }

            var titleHue = inst.Status switch
            {
                QuestStatus.ReadyToTurnIn => 0x44,
                QuestStatus.Failed        => 0x22,
                _                         => 0x59
            };

            var prefix = inst.Status switch
            {
                QuestStatus.ReadyToTurnIn => "[?]",
                QuestStatus.Failed        => "[X]",
                _                         => "[*]"
            };

            builder.AddButton(10, y + 2, 2103, 2104, ButtonSelectBase + i);
            builder.AddLabelCropped(26, y, 236, 18, titleHue, $"{prefix} {def.Title}");
            y += 20;

            if (def.Objectives != null)
            {
                var shown = 0;
                for (var j = 0; j < def.Objectives.Length && shown < 3; j++)
                {
                    var objDef = def.Objectives[j];
                    var prog = inst.FindProgress(objDef.ObjectiveId);
                    var summary = prog != null ? prog.FormatHudSummary(objDef) : objDef.Description;
                    var lineHue = prog?.IsFailed == true ? 0x22 : prog?.IsCompleted == true ? 0x44 : 0x481;
                    builder.AddLabelCropped(20, y, 244, 18, lineHue, $"- {summary}");
                    y += 18;
                    shown++;
                }
            }

            if (inst.ExpiresUtc.HasValue)
            {
                var rem = inst.ExpiresUtc.Value - now;
                if (rem <= TimeSpan.Zero)
                {
                    builder.AddLabelCropped(20, y, 244, 18, 0x22, "Timer: EXPIRED");
                }
                else
                {
                    var mins = (int)rem.TotalMinutes;
                    var secs = rem.Seconds;
                    builder.AddLabelCropped(20, y, 244, 18, 0x35, $"Timer: {mins:D2}:{secs:D2} remaining");
                }

                y += 18;
            }

            var wp = BritanniaQuestManager.GetNextWaypoint(_player, inst, def);
            if (wp.HasValue)
            {
                var compact = QuestCompassHelper.FormatCompactCompass(_player, wp.Value);
                builder.AddLabelCropped(20, y, 244, 18, 0x3B2, $"Compass: {compact} ({wp.Value.Label})");
                y += 18;
            }

            y += 8;
        }
    }

    public override void OnResponse(NetState state, in RelayInfo info)
    {
        if (state.Mobile is not PlayerMobile pm || pm != _player)
        {
            return;
        }

        if (info.ButtonID == ButtonOpenLog)
        {
            BritanniaQuestManager.OpenQuestLog(pm);
            return;
        }

        if (info.ButtonID == ButtonMinimize)
        {
            BritanniaQuestManager.SetTrackerVisible(pm, false);
            pm.SendMessage(0x59, "Quest tracker minimized. Type [qtrack to restore it.");
            return;
        }

        if (info.ButtonID >= ButtonSelectBase && info.ButtonID < ButtonSelectBase + _tracked.Length)
        {
            var idx = info.ButtonID - ButtonSelectBase;
            BritanniaQuestManager.OpenQuestLog(pm, 0, _tracked[idx].QuestId);
        }
    }
}
