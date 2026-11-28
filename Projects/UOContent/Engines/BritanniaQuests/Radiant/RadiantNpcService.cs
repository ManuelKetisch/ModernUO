using System;
using System.Collections.Generic;
using Server.Collections;
using Server.ContextMenus;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

/// <summary>
/// Radiant town NPC integration helpers: context menu entry insertion, keyword speech handling,
/// pure-read property tooltips, and wraparound-safe throttled overhead [!]/[?] indicators.
/// </summary>
public static class RadiantNpcService
{
    public const int QuestConversationCliloc = 3006156; // 6156 + 3000000
    public const long DedicatedApproachCooldownMs = 45_000;
    public const long RadiantApproachCooldownMs = 120_000;
    private const int ApproachThrottleMaxEntries = 2048;

    private static readonly Dictionary<(Serial Player, Serial Npc), long> _indicatorCooldowns = new();

    /// <summary>
    /// Appends the Quest Conversation context menu entry for radiant town NPCs and turn-in recipients
    /// without disturbing existing vendor, bank, BOD, stable, or teach entries.
    /// Skips dedicated <see cref="BritanniaQuestGiver"/> instances because they wire their own override.
    /// </summary>
    public static bool TryAddRadiantContextEntry(
        BaseCreature npc,
        Mobile from,
        ref PooledRefList<ContextMenuEntry> list
    )
    {
        if (npc == null || npc.Deleted || npc is BritanniaQuestGiver or QuestCaptiveMobile)
        {
            return false;
        }

        if (from is not PlayerMobile pm || !pm.Alive)
        {
            return false;
        }

        // Guard against duplicate insertion if both base and derived hooks run.
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Number == QuestConversationCliloc)
            {
                return false;
            }
        }

        var before = list.Count;
        BritanniaQuestHooks.AddNpcContextMenuEntries(npc, pm, ref list);
        return list.Count > before;
    }

    /// <summary>
    /// Handles player speech keywords ("quest", "contract", "bounty", "task") near an NPC that currently
    /// has an available offer or ready turn-in for the speaker. Never intercepts unrelated vendor commands.
    /// </summary>
    public static bool TryHandleSpeech(BaseCreature npc, SpeechEventArgs e)
    {
        if (npc == null || npc.Deleted || npc is QuestCaptiveMobile || e == null || e.Handled)
        {
            return false;
        }

        if (e.Mobile is not PlayerMobile pm || !pm.Alive || !pm.InRange(npc.Location, 4))
        {
            return false;
        }

        if (!ContainsQuestKeyword(e.Speech))
        {
            return false;
        }

        if (!BritanniaQuestManager.HasNpcQuestAvailableOrTurnIn(pm, npc, out _))
        {
            return false;
        }

        npc.Direction = npc.GetDirectionTo(pm);
        e.Handled = true;
        BritanniaQuestManager.OpenNpcConversation(pm, npc);
        return true;
    }

    /// <summary>
    /// Pure-read tooltip properties for radiant town NPCs — NEVER calls InvalidateProperties().
    /// Skips dedicated <see cref="BritanniaQuestGiver"/> instances because they call the hook directly.
    /// </summary>
    public static void AppendRadiantProperties(BaseCreature npc, IPropertyList list)
    {
        if (npc == null || npc.Deleted || list == null || npc is BritanniaQuestGiver or QuestCaptiveMobile)
        {
            return;
        }

        BritanniaQuestHooks.AppendNpcQuestProperties(npc, list);
    }

    /// <summary>
    /// Emits a throttled private overhead [!] or [?] indicator when a player approaches a quest-offering NPC.
    /// Dedicated givers and ready turn-ins trigger at range 8; radiant offers trigger at close range 4.
    /// </summary>
    public static bool TryShowOverheadIndicator(BaseCreature npc, Mobile m, Point3D oldLocation)
    {
        if (npc == null || npc.Deleted || npc is QuestCaptiveMobile || m is not PlayerMobile pm || !pm.Alive || pm.NetState == null)
        {
            return false;
        }

        var isDedicated = npc is BritanniaQuestGiver;
        if (!isDedicated && NpcProfessionClassifier.Classify(npc) == NpcProfession.None)
        {
            return false;
        }

        // Quick outer-radius rejection before checking quest eligibility.
        if (!pm.InRange(npc.Location, 8))
        {
            return false;
        }

        if (!BritanniaQuestManager.HasNpcQuestAvailableOrTurnIn(pm, npc, out var hasReadyTurnIn))
        {
            return false;
        }

        var range = isDedicated || hasReadyTurnIn ? 8 : 4;
        if (!pm.InRange(npc.Location, range) || Utility.InRange(oldLocation, npc.Location, range))
        {
            return false;
        }

        var key = (pm.Serial, npc.Serial);
        var nowTick = Core.TickCount;
        var cooldownMs = isDedicated ? DedicatedApproachCooldownMs : RadiantApproachCooldownMs;

        if (_indicatorCooldowns.TryGetValue(key, out var lastTick) && nowTick - lastTick < cooldownMs)
        {
            return false;
        }

        if (_indicatorCooldowns.Count >= ApproachThrottleMaxEntries)
        {
            _indicatorCooldowns.Clear();
        }

        _indicatorCooldowns[key] = nowTick;

        if (hasReadyTurnIn)
        {
            npc.PrivateOverheadMessage(
                MessageType.Regular,
                0x44,
                true,
                isDedicated ? "[?] Quest Ready to Turn In!" : "[?] Contract Ready to Turn In!",
                pm.NetState
            );
        }
        else
        {
            npc.PrivateOverheadMessage(
                MessageType.Regular,
                0x35,
                true,
                isDedicated ? "[!] Quest Available" : "[!] Contract Available",
                pm.NetState
            );
        }

        return true;
    }

    private static bool ContainsQuestKeyword(string speech)
    {
        if (string.IsNullOrWhiteSpace(speech))
        {
            return false;
        }

        var span = speech.AsSpan();
        var i = 0;

        while (i < span.Length)
        {
            while (i < span.Length && !char.IsLetter(span[i]))
            {
                i++;
            }

            var start = i;
            while (i < span.Length && char.IsLetter(span[i]))
            {
                i++;
            }

            if (i > start)
            {
                var word = span[start..i];
                if (word.Equals("quest", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("quests", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("contract", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("contracts", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("bounty", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("bounties", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("task", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("tasks", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static void ClearThrottleForTesting()
    {
        _indicatorCooldowns.Clear();
    }
}
