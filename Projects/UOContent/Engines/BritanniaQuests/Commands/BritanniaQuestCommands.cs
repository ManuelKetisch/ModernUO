using System;
using Server.Commands;
using Server.Mobiles;
using Server.Targeting;

namespace Server.Engines.BritanniaQuests;

public static class BritanniaQuestCommands
{
    public static void Configure()
    {
        CommandSystem.Register("quests", AccessLevel.Player, OnQuestsCommand);
        CommandSystem.Register("questlog", AccessLevel.Player, OnQuestsCommand);
        CommandSystem.Register("qtrack", AccessLevel.Player, OnTrackCommand);
        CommandSystem.Register("questjournal", AccessLevel.Player, OnQuestJournalCommand);
        CommandSystem.Register("SpawnQuestWorld", AccessLevel.GameMaster, OnSpawnQuestWorldCommand);
        CommandSystem.Register("QuestReset", AccessLevel.GameMaster, OnQuestResetCommand);
    }

    [Usage("quests")]
    [Aliases("questlog")]
    [Description("Opens the Britannia Quest Log.")]
    private static void OnQuestsCommand(CommandEventArgs e)
    {
        if (e.Mobile is not PlayerMobile pm)
        {
            return;
        }

        BritanniaQuestManager.OpenQuestLog(pm);
    }

    [Usage("qtrack [on|off|x y]")]
    [Description("Toggles or repositions the pinned Britannia Quest Tracker HUD.")]
    private static void OnTrackCommand(CommandEventArgs e)
    {
        if (e.Mobile is not PlayerMobile pm)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);
        if (profile == null)
        {
            return;
        }

        if (e.Length == 0)
        {
            var next = !profile.TrackerVisible;
            BritanniaQuestManager.SetTrackerVisible(pm, next);
            pm.SendMessage(0x59, next ? "Quest tracker HUD enabled." : "Quest tracker HUD hidden.");
            return;
        }

        var first = e.GetString(0);
        if (string.Equals(first, "on", StringComparison.OrdinalIgnoreCase))
        {
            BritanniaQuestManager.SetTrackerVisible(pm, true);
            pm.SendMessage(0x59, "Quest tracker HUD enabled.");
            return;
        }

        if (string.Equals(first, "off", StringComparison.OrdinalIgnoreCase))
        {
            BritanniaQuestManager.SetTrackerVisible(pm, false);
            pm.SendMessage(0x59, "Quest tracker HUD hidden.");
            return;
        }

        if (e.Length >= 2 && int.TryParse(first, out var x) && int.TryParse(e.GetString(1), out var y))
        {
            BritanniaQuestManager.SetTrackerPosition(pm, x, y);
            pm.SendMessage(0x59, $"Quest tracker HUD moved to ({x}, {y}).");
            return;
        }

        pm.SendMessage(0x35, "Usage: [qtrack [on|off|x y]");
    }

    [Usage("questjournal")]
    [Description("Claims a blessed Britannia Quest Journal if you do not already carry one.")]
    private static void OnQuestJournalCommand(CommandEventArgs e)
    {
        if (e.Mobile is not PlayerMobile pm)
        {
            return;
        }

        var hasInPack = pm.Backpack?.FindItemByType<BritanniaQuestJournal>() != null;
        var hasInBank = pm.FindBankNoCreate()?.FindItemByType<BritanniaQuestJournal>() != null;

        if (hasInPack || hasInBank)
        {
            pm.SendMessage(0x59, "You already own a Britannia Quest Journal. Opening your quest log...");
            BritanniaQuestManager.OpenQuestLog(pm);
            return;
        }

        var journal = new BritanniaQuestJournal();
        BritanniaQuestRewardService.DeliverItemSafely(pm, journal, out var toBank);
        pm.SendMessage(
            0x44,
            toBank
                ? "A Britannia Quest Journal has been placed in your bank box."
                : "A Britannia Quest Journal has been placed in your backpack."
        );
    }

    [Usage("SpawnQuestWorld [all]")]
    [Description("Idempotently spawns Britannia Quest Boards, dedicated Quest Givers, and Inspectable Landmarks.")]
    private static void OnSpawnQuestWorldCommand(CommandEventArgs e)
    {
        var from = e.Mobile;
        if (from == null)
        {
            return;
        }

        var spawnAll = e.Length > 0 && string.Equals(e.GetString(0), "all", StringComparison.OrdinalIgnoreCase);
        if (spawnAll)
        {
            QuestWorldSpawner.EnsurePlaced(Map.Trammel);
            QuestWorldSpawner.EnsurePlaced(Map.Felucca);
            QuestWorldSpawner.EnsurePlaced(Map.Ilshenar);
            QuestWorldSpawner.EnsurePlaced(Map.Malas);
            QuestWorldSpawner.EnsurePlaced(Map.Tokuno);
            from.SendMessage(0x44, "Britannia Quest World entities verified & placed across all facets.");
            return;
        }

        if (from.Map == null || from.Map == Map.Internal)
        {
            from.SendMessage(0x22, "You must be on a valid facet.");
            return;
        }

        QuestWorldSpawner.EnsurePlaced(from.Map);
        from.SendMessage(0x44, $"Britannia Quest World entities verified & placed on {from.Map}.");
    }

    [Usage("QuestReset [self|<questId>]")]
    [Description("Resets a target player's Britannia Quest profile (or abandons a single quest ID).")]
    private static void OnQuestResetCommand(CommandEventArgs e)
    {
        var from = e.Mobile;
        if (from == null)
        {
            return;
        }

        var arg = e.Length > 0 ? e.GetString(0) : null;
        if (string.Equals(arg, "self", StringComparison.OrdinalIgnoreCase) && from is PlayerMobile selfPm)
        {
            BritanniaQuestPersistence.ResetProfile(selfPm);
            selfPm.SendMessage(0x44, "Your Britannia Quest profile has been reset.");
            return;
        }

        from.SendMessage(0x59, "Target the player whose Britannia Quest profile you wish to reset.");
        from.Target = new QuestResetTarget(arg);
    }

    private sealed class QuestResetTarget : Target
    {
        private readonly string _questId;

        public QuestResetTarget(string questId) : base(12, false, TargetFlags.None) => _questId = questId;

        protected override void OnTarget(Mobile from, object targeted)
        {
            if (targeted is not PlayerMobile pm)
            {
                from.SendMessage(0x22, "You must target a player.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(_questId))
            {
                if (BritanniaQuestManager.TryAbandonQuest(pm, _questId, out var reason))
                {
                    from.SendMessage(0x44, $"Removed quest '{_questId}' from {pm.Name}.");
                }
                else
                {
                    from.SendMessage(0x22, $"Could not remove '{_questId}': {reason}");
                }

                return;
            }

            BritanniaQuestPersistence.ResetProfile(pm);
            from.SendMessage(0x44, $"Reset Britannia Quest profile for {pm.Name}.");
            pm.SendMessage(0x35, "A Game Master has reset your Britannia Quest progress.");
        }
    }
}
