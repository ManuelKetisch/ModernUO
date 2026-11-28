using System;
using System.Collections.Generic;
using ModernUO.CodeGeneratedEvents;
using Server.Collections;
using Server.ContextMenus;
using Server.Engines.Craft;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

/// <summary>
/// Thin static 1-line integration entrypoints for shared ModernUO files (BaseCreature, CraftItem, BaseVendor, PlayerMobile, Container).
/// </summary>
public static class BritanniaQuestHooks
{
    private const long DedicatedApproachCooldownMs = 45_000;
    private const long RadiantApproachCooldownMs = 120_000;
    private const int ApproachThrottleMaxEntries = 2048;

    private static readonly Dictionary<(Serial Player, Serial Npc), long> _approachCooldowns = new();

    [OnEvent(nameof(PlayerMobile.PlayerLoginEvent))]
    public static void OnPlayerLogin(PlayerMobile pm)
    {
        if (pm == null || pm.Deleted)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null)
        {
            return;
        }

        if (profile.TrackerVisible && profile.TrackedQuestIds.Count > 0)
        {
            Timer.StartTimer(TimeSpan.FromSeconds(1.5), () =>
            {
                if (!pm.Deleted && pm.NetState != null)
                {
                    BritanniaQuestManager.RefreshTrackerHud(pm);
                }
            });
        }
    }

    [OnEvent(nameof(PlayerMobile.PlayerDeathEvent))]
    public static void OnPlayerDeath(PlayerMobile pm)
    {
        BritanniaQuestManager.HandlePlayerDeath(pm);
    }

    public static void OnCreatureKilled(PlayerMobile pm, BaseCreature victim, Container corpse)
    {
        BritanniaQuestManager.HandleCreatureKilled(pm, victim, corpse);
    }

    public static void OnItemCrafted(
        PlayerMobile pm,
        Item crafted,
        CraftSystem system,
        int endQuality,
        CraftResource resource
    )
    {
        BritanniaQuestManager.HandleItemCrafted(pm, crafted, system, endQuality, resource);
    }

    public static void OnItemCrafted(
        PlayerMobile pm,
        Item crafted,
        CraftSystem system,
        int endQuality,
        Type typeRes
    )
    {
        var resource = typeRes != null ? CraftResources.GetFromType(typeRes) : CraftResource.None;
        if (resource == CraftResource.None && crafted != null)
        {
            resource = QuestObjectiveHelpers.GetItemCraftResource(crafted);
        }

        BritanniaQuestManager.HandleItemCrafted(pm, crafted, system, endQuality, resource);
    }

    public static void OnVendorItemSold(PlayerMobile pm, Mobile vendor, Item soldItem, int amountSold)
    {
        if (pm == null || vendor == null || soldItem == null || amountSold <= 0)
        {
            return;
        }

        BritanniaQuestManager.HandleNpcInteraction(pm, vendor, isVendorSell: true, soldItem: soldItem);
    }

    public static void OnPlayerLocationChanged(PlayerMobile pm, Point3D oldLocation, Map oldMap)
    {
        BritanniaQuestManager.HandlePlayerMoved(pm, oldLocation, oldMap);
    }

    public static void OnPlayerInventoryChanged(PlayerMobile pm)
    {
        BritanniaQuestManager.HandleInventoryChanged(pm);
    }

    public static void AddNpcContextMenuEntries(
        BaseCreature npc,
        Mobile from,
        ref PooledRefList<ContextMenuEntry> list
    )
    {
        if (npc == null || npc.Deleted || from is not PlayerMobile pm || !pm.Alive)
        {
            return;
        }

        if (npc is QuestCaptiveMobile)
        {
            return;
        }

        if (BritanniaQuestManager.HasNpcQuestAvailableOrTurnIn(pm, npc, out var hasReadyTurnIn))
        {
            list.Add(new QuestConversationEntry(npc, hasReadyTurnIn));
        }
    }

    public static void AddSelfContextMenuEntries(
        PlayerMobile pm,
        Mobile from,
        ref PooledRefList<ContextMenuEntry> list
    )
    {
        if (pm == null || pm.Deleted || from != pm)
        {
            return;
        }

        list.Add(new ViewBritanniaQuestLogEntry(pm));
    }

    /// <summary>
    /// Pure read tooltip properties for quest NPCs — NEVER calls InvalidateProperties().
    /// </summary>
    public static void AppendNpcQuestProperties(BaseCreature npc, IPropertyList list)
    {
        if (npc == null || npc.Deleted || list == null)
        {
            return;
        }

        if (npc is BritanniaQuestGiver giver)
        {
            list.Add(1072269); // Quest Giver
            if (giver.Faction != QuestFactionId.None)
            {
                var factionName = QuestRewardCurves.GetFactionDisplayName(giver.Faction);
                list.Add(1060658, $"{"Faction"}\t{factionName}");
            }

            return;
        }

        if (npc is not QuestCaptiveMobile &&
            NpcProfessionClassifier.Classify(npc) != NpcProfession.None &&
            QuestRegistry.RadiantTemplateCount > 0)
        {
            list.Add(1070722, "Offers Britannia Contracts");
        }
    }

    public static void OnNpcPlayerApproach(BaseCreature npc, Mobile m, Point3D oldLocation)
    {
        if (npc == null || npc.Deleted || m is not PlayerMobile pm || !pm.Alive || pm.NetState == null)
        {
            return;
        }

        var isDedicated = npc is BritanniaQuestGiver;
        if (!isDedicated && NpcProfessionClassifier.Classify(npc) == NpcProfession.None)
        {
            return;
        }

        var range = isDedicated ? 8 : 4;
        if (!pm.InRange(npc.Location, range) || Utility.InRange(oldLocation, npc.Location, range))
        {
            return;
        }

        if (!BritanniaQuestManager.HasNpcQuestAvailableOrTurnIn(pm, npc, out var hasReadyTurnIn))
        {
            return;
        }

        var key = (pm.Serial, npc.Serial);
        var nowTick = Core.TickCount;
        var cooldownMs = isDedicated ? DedicatedApproachCooldownMs : RadiantApproachCooldownMs;

        if (_approachCooldowns.TryGetValue(key, out var lastTick) && nowTick - lastTick < cooldownMs)
        {
            return;
        }

        if (_approachCooldowns.Count >= ApproachThrottleMaxEntries)
        {
            _approachCooldowns.Clear();
        }

        _approachCooldowns[key] = nowTick;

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
    }

    private sealed class QuestConversationEntry : ContextMenuEntry
    {
        private readonly BaseCreature _npc;

        public QuestConversationEntry(BaseCreature npc, bool hasReadyTurnIn) : base(6156, 4) // Quest Conversation
        {
            _npc = npc;
            Color = hasReadyTurnIn ? 0x0040 : 0x0481;
        }

        public override void OnClick(Mobile from, IEntity target)
        {
            if (from is PlayerMobile pm && _npc is { Deleted: false })
            {
                BritanniaQuestManager.OpenNpcConversation(pm, _npc);
            }
        }
    }

    private sealed class ViewBritanniaQuestLogEntry : ContextMenuEntry
    {
        private readonly PlayerMobile _player;

        public ViewBritanniaQuestLogEntry(PlayerMobile player) : base(6154, -1) // View Quest Log
        {
            _player = player;
        }

        public override void OnClick(Mobile from, IEntity target)
        {
            if (from is PlayerMobile pm && pm == _player)
            {
                BritanniaQuestManager.OpenQuestLog(pm);
            }
        }
    }
}
