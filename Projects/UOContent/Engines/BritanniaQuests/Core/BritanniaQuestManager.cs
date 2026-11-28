using System;
using System.Collections.Generic;
using Server.Collections;
using Server.Engines.Craft;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class BritanniaQuestManager
{
    public const int DefaultMaxActiveQuests = 15;
    public const long MovementHudThrottleMs = 750;

    public static int MaxActiveQuests { get; set; } = DefaultMaxActiveQuests;
    public static bool EnforceAccountAgeGates { get; set; }

    public static void Configure()
    {
        MaxActiveQuests = Math.Clamp(
            ServerConfiguration.GetSetting("britanniaQuests.maxActiveQuests", DefaultMaxActiveQuests),
            5,
            50
        );
        EnforceAccountAgeGates = ServerConfiguration.GetSetting("britanniaQuests.enforceAccountAgeGates", false);
    }

    public static int GetPlayerQuestCap(PlayerMobile pm)
    {
        var profile = BritanniaQuestPersistence.FindProfile(pm);
        return MaxActiveQuests + (profile?.GetBonusQuestSlots() ?? 0);
    }

    public static bool HasActiveQuests(PlayerMobile pm)
    {
        var profile = BritanniaQuestPersistence.FindProfile(pm);
        return profile is { ActiveQuests.Count: > 0 };
    }

    public static bool HasActiveFetchObjective(PlayerMobile pm) =>
        BritanniaQuestPersistence.FindProfile(pm)?.HasActiveFetch == true;

    public static bool HasActiveExploreObjective(PlayerMobile pm) =>
        BritanniaQuestPersistence.FindProfile(pm)?.HasActiveExplore == true;

    public static bool HasActiveNoFastTravelContract(PlayerMobile pm) =>
        BritanniaQuestPersistence.FindProfile(pm)?.HasActiveNoFastTravel == true;

    public static bool CanAcceptQuest(PlayerMobile pm, QuestDefinition def, out string reason)
    {
        reason = null;
        if (pm == null || pm.Deleted || def == null)
        {
            reason = "Quest is unavailable.";
            return false;
        }

        var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);
        if (profile == null)
        {
            reason = "Quest profile unavailable.";
            return false;
        }

        if (profile.FindActiveQuest(def.QuestId) != null)
        {
            reason = "You already have this quest active.";
            return false;
        }

        var cap = MaxActiveQuests + profile.GetBonusQuestSlots();
        if (profile.ActiveQuests.Count >= cap)
        {
            reason = $"Your quest log is full ({profile.ActiveQuests.Count}/{cap}). Complete or abandon a quest first.";
            return false;
        }

        // Repeatability & cooldown enforcement
        if (profile.CompletedQuests.TryGetValue(def.QuestId, out var completion) && completion.CompletionCount > 0)
        {
            if (def.Repeatability == QuestRepeatability.OneTime)
            {
                reason = "You have already completed this quest.";
                return false;
            }

            if (completion.NextAvailableUtc.HasValue && Core.Now < completion.NextAvailableUtc.Value)
            {
                var remaining = completion.NextAvailableUtc.Value - Core.Now;
                reason = remaining.TotalHours >= 1
                    ? $"Available again in {(int)remaining.TotalHours}h {remaining.Minutes}m."
                    : $"Available again in {Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))}m.";
                return false;
            }
        }

        // Prerequisites
        var prereqs = def.Prerequisites;
        if (prereqs != null)
        {
            if (prereqs.RequiredCompletedQuestIds is { Length: > 0 })
            {
                for (var i = 0; i < prereqs.RequiredCompletedQuestIds.Length; i++)
                {
                    var reqId = prereqs.RequiredCompletedQuestIds[i];
                    if (!profile.HasCompletedQuest(reqId))
                    {
                        var reqTitle = QuestRegistry.TryGetQuest(reqId, out var reqDef) ? reqDef.Title : reqId;
                        reason = $"Requires completing '{reqTitle}' first.";
                        return false;
                    }
                }
            }

            if (prereqs.RequiredFaction != QuestFactionId.None && prereqs.MinRenownRank > 0)
            {
                var currentRank = profile.GetRenownRank(prereqs.RequiredFaction);
                if (currentRank < prereqs.MinRenownRank)
                {
                    var fName = QuestRewardCurves.GetFactionDisplayName(prereqs.RequiredFaction);
                    reason = $"Requires {fName} Renown Rank {prereqs.MinRenownRank} (current: {currentRank}).";
                    return false;
                }
            }

            if (prereqs.RequiredSkills is { Length: > 0 })
            {
                for (var i = 0; i < prereqs.RequiredSkills.Length; i++)
                {
                    var req = prereqs.RequiredSkills[i];
                    if (pm.Skills[req.Skill].Base < req.MinValue)
                    {
                        reason = $"Requires {req.MinValue:0.#} {req.Skill}.";
                        return false;
                    }
                }
            }

            if (EnforceAccountAgeGates && prereqs.MaxAccountAgeDays.HasValue && pm.Account != null)
            {
                var ageDays = (Core.Now - pm.Account.Created).TotalDays;
                if (ageDays > prereqs.MaxAccountAgeDays.Value)
                {
                    reason = "This quest is only available to younger accounts.";
                    return false;
                }
            }
        }

        return true;
    }

    public static bool TryAcceptQuest(
        PlayerMobile pm,
        QuestDefinition def,
        QuestModifierFlags requestedModifiers,
        out QuestInstance instance,
        out string failureReason,
        RadiantSpec? radiantSpec = null
    )
    {
        instance = null;
        if (!CanAcceptQuest(pm, def, out failureReason))
        {
            return false;
        }

        QuestObjectiveRegistry.EnsureInitialized();

        var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);
        var sanitizedModifiers = requestedModifiers & def.AllowedModifiers;
        var now = Core.Now;

        DateTime? expiresUtc = null;
        if ((sanitizedModifiers & QuestModifierFlags.TimedTrial) != 0)
        {
            var limit = def.TimedTrialLimit ?? QuestRewardCurves.GetDefaultTimedTrialLimit(def.Tier);
            expiresUtc = now + limit;
        }

        var objDefs = def.Objectives ?? Array.Empty<QuestObjectiveDefinition>();
        var progressList = new List<QuestObjectiveProgress>(objDefs.Length);
        for (var i = 0; i < objDefs.Length; i++)
        {
            var prog = QuestObjectiveRegistry.CreateProgress(objDefs[i]);
            if (prog != null)
            {
                progressList.Add(prog);
            }
        }

        instance = new QuestInstance(
            def.QuestId,
            QuestStatus.Active,
            now,
            expiresUtc,
            sanitizedModifiers,
            0,
            radiantSpec.HasValue,
            radiantSpec,
            progressList
        );
        instance.BindDefinition(def);

        profile.ActiveQuests.Add(instance);

        if (profile.TrackedQuestIds.Count < PlayerQuestProfile.MaxTrackedQuests && !profile.IsTracked(def.QuestId))
        {
            profile.TrackedQuestIds.Add(def.QuestId);
        }

        if (radiantSpec.HasValue)
        {
            var claimKey = RadiantQuestGenerator.BuildClaimKey(radiantSpec.Value.GiverSerial, radiantSpec.Value.Profession);
            profile.RadiantNpcWindowClaims[claimKey] = radiantSpec.Value.WindowId;
        }

        // Notify objective handlers on acceptance (only unlocked objectives for Sequential quests).
        for (var i = 0; i < objDefs.Length; i++)
        {
            if (!instance.IsObjectiveUnlocked(def, i))
            {
                continue;
            }

            var objDef = objDefs[i];
            var prog = instance.FindProgress(objDef.ObjectiveId);
            if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
            {
                handler.OnAccepted(pm, instance, objDef, prog);
            }
        }

        profile.RebuildFastFlags();

        pm.PlaySound(0x5B4);
        pm.SendMessage(0x59, $"Quest accepted: {def.Title}");

        EvaluateCompletion(pm, instance, def);
        RefreshTrackerHud(pm);
        return true;
    }

    public static void EvaluateCompletion(PlayerMobile pm, QuestInstance instance, QuestDefinition def)
    {
        if (pm == null || instance == null || def == null || instance.Status == QuestStatus.Failed)
        {
            return;
        }

        if (instance.IsExpired(Core.Now))
        {
            FailQuest(pm, instance, "Timed Trial expired before completion!");
            return;
        }

        if (instance.HasFailedRequiredObjective(def))
        {
            FailQuest(pm, instance, "A required objective has failed.");
            return;
        }

        if (instance.AreRequiredObjectivesComplete(def))
        {
            if (instance.Status != QuestStatus.ReadyToTurnIn)
            {
                instance.Status = QuestStatus.ReadyToTurnIn;
                pm.PlaySound(0x5B5);
                pm.SendMessage(0x44, $"Quest ready to turn in: {def.Title}!");
            }

            if (def.AutoCompleteOnObjectivesDone && (def.Rewards?.ChoiceItems == null || def.Rewards.ChoiceItems.Length == 0))
            {
                TryTurnInQuest(pm, instance.QuestId, 0, out _, out _);
            }
        }
        else if (instance.Status == QuestStatus.ReadyToTurnIn)
        {
            // E.g. player dropped a required fetch/craft item before turning in.
            instance.Status = QuestStatus.Active;
        }
    }

    public static bool CanTurnInQuest(PlayerMobile pm, QuestInstance instance, out string reason)
    {
        reason = null;
        if (pm == null || pm.Deleted || instance == null)
        {
            reason = "Quest is not active.";
            return false;
        }

        if (instance.Status == QuestStatus.Failed)
        {
            reason = "This quest has failed and must be abandoned.";
            return false;
        }

        if (instance.IsExpired(Core.Now))
        {
            FailQuest(pm, instance, "Timed Trial expired before turn-in!");
            reason = "Timed Trial expired.";
            return false;
        }

        var def = instance.ResolveDefinition();
        if (def == null)
        {
            reason = "Quest definition not found.";
            return false;
        }

        if (def.Objectives != null)
        {
            for (var i = 0; i < def.Objectives.Length; i++)
            {
                var objDef = def.Objectives[i];
                if (objDef.IsOptional)
                {
                    continue;
                }

                var prog = instance.FindProgress(objDef.ObjectiveId);
                if (prog == null || !QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    reason = $"Objective state missing for '{objDef.Description}'.";
                    return false;
                }

                if (!handler.CanComplete(pm, instance, objDef, prog, out reason))
                {
                    return false;
                }
            }
        }

        return true;
    }

    public static bool TryTurnInQuest(
        PlayerMobile pm,
        string questId,
        int choiceIndex,
        out QuestTurnInResult result,
        out string failureReason
    )
    {
        result = default;
        failureReason = null;

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        var instance = profile?.FindActiveQuest(questId);
        if (profile == null || instance == null)
        {
            failureReason = "You do not have that quest active.";
            return false;
        }

        var def = instance.ResolveDefinition();
        if (def == null)
        {
            failureReason = "Quest definition missing.";
            return false;
        }

        // Atomic validation BEFORE consuming any objective item or mutating state.
        if (!CanTurnInQuest(pm, instance, out failureReason))
        {
            return false;
        }

        instance.SelectedChoiceIndex = choiceIndex;

        // Consume turn-in requirements.
        if (def.Objectives != null)
        {
            for (var i = 0; i < def.Objectives.Length; i++)
            {
                var objDef = def.Objectives[i];
                var prog = instance.FindProgress(objDef.ObjectiveId);
                if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    handler.ConsumeOnTurnIn(pm, instance, objDef, prog);
                }
            }
        }

        // Grant rewards.
        result = BritanniaQuestRewardService.GrantRewards(pm, profile, def, instance, choiceIndex);

        // Update completion record & cooldowns.
        var now = Core.Now;
        if (!profile.CompletedQuests.TryGetValue(def.QuestId, out var rec))
        {
            rec = new QuestCompletionRecord
            {
                FirstCompletedUtc = now
            };
            profile.CompletedQuests[def.QuestId] = rec;
        }

        rec.CompletionCount++;
        rec.LastCompletedUtc = now;
        rec.NextAvailableUtc = ComputeNextAvailableUtc(def, now);

        // Remove active quest & tracking.
        profile.ActiveQuests.Remove(instance);
        profile.TrackedQuestIds.RemoveAll(id => string.Equals(id, def.QuestId, StringComparison.OrdinalIgnoreCase));
        if (profile.ActiveEscort != null &&
            string.Equals(profile.ActiveEscort.QuestId, def.QuestId, StringComparison.OrdinalIgnoreCase))
        {
            profile.ActiveEscort = null;
        }

        profile.RebuildFastFlags();
        ClearQuestArrow(pm);

        // Celebratory feedback.
        pm.PlaySound(0x5B6);
        pm.FixedParticles(0x373A, 10, 15, 5018, EffectLayer.Waist);
        pm.SendMessage(
            0x44,
            $"Quest Completed: {def.Title}! (+{result.Payout.Gold:N0}g, +{result.TokensDelivered:N0} Tokens, +{result.BdDelivered:N0} BD)"
        );

        if (!string.IsNullOrEmpty(def.NextQuestId) && QuestRegistry.TryGetQuest(def.NextQuestId, out var nextDef))
        {
            pm.SendMessage(0x35, $"Next chapter unlocked: '{nextDef.Title}'!");
        }

        RefreshTrackerHud(pm);
        return true;
    }

    public static bool TryAbandonQuest(PlayerMobile pm, string questId, out string reason)
    {
        reason = null;
        var profile = BritanniaQuestPersistence.FindProfile(pm);
        var instance = profile?.FindActiveQuest(questId);
        if (profile == null || instance == null)
        {
            reason = "Quest is not active.";
            return false;
        }

        var def = instance.ResolveDefinition();
        if (def?.Objectives != null)
        {
            for (var i = 0; i < def.Objectives.Length; i++)
            {
                var objDef = def.Objectives[i];
                var prog = instance.FindProgress(objDef.ObjectiveId);
                if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    handler.OnAbandonedOrFailed(pm, instance, objDef, prog);
                }
            }
        }

        profile.ActiveQuests.Remove(instance);
        profile.TrackedQuestIds.RemoveAll(id => string.Equals(id, questId, StringComparison.OrdinalIgnoreCase));
        if (profile.ActiveEscort != null &&
            string.Equals(profile.ActiveEscort.QuestId, questId, StringComparison.OrdinalIgnoreCase))
        {
            profile.ActiveEscort = null;
        }

        profile.RebuildFastFlags();
        ClearQuestArrow(pm);

        pm.SendMessage(0x22, $"Abandoned quest: {def?.Title ?? questId}.");
        RefreshTrackerHud(pm);
        return true;
    }

    public static void FailQuest(PlayerMobile pm, QuestInstance instance, string reason)
    {
        if (pm == null || instance == null || instance.Status == QuestStatus.Failed)
        {
            return;
        }

        instance.Status = QuestStatus.Failed;

        var def = instance.ResolveDefinition();
        if (def?.Objectives != null)
        {
            for (var i = 0; i < def.Objectives.Length; i++)
            {
                var objDef = def.Objectives[i];
                var prog = instance.FindProgress(objDef.ObjectiveId);
                if (prog != null)
                {
                    if (!prog.IsCompleted && !prog.IsFailed)
                    {
                        prog.IsFailed = true;
                        prog.FailureReason ??= reason;
                    }

                    if (QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                    {
                        handler.OnAbandonedOrFailed(pm, instance, objDef, prog);
                    }
                }
            }
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile != null)
        {
            if (profile.ActiveEscort != null &&
                string.Equals(profile.ActiveEscort.QuestId, instance.QuestId, StringComparison.OrdinalIgnoreCase))
            {
                profile.ActiveEscort = null;
            }

            profile.RebuildFastFlags();
        }

        pm.PlaySound(0x5B3);
        pm.SendMessage(0x22, $"Quest Failed ({def?.Title ?? instance.QuestId}): {reason}");
        RefreshTrackerHud(pm);
    }

    public static bool ToggleTrackQuest(PlayerMobile pm, string questId)
    {
        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || profile.FindActiveQuest(questId) == null)
        {
            return false;
        }

        for (var i = 0; i < profile.TrackedQuestIds.Count; i++)
        {
            if (string.Equals(profile.TrackedQuestIds[i], questId, StringComparison.OrdinalIgnoreCase))
            {
                profile.TrackedQuestIds.RemoveAt(i);
                RefreshTrackerHud(pm);
                return false;
            }
        }

        if (profile.TrackedQuestIds.Count >= PlayerQuestProfile.MaxTrackedQuests)
        {
            profile.TrackedQuestIds.RemoveAt(0);
        }

        profile.TrackedQuestIds.Add(questId);
        profile.TrackerVisible = true;
        RefreshTrackerHud(pm);
        return true;
    }

    public static void SetTrackerVisible(PlayerMobile pm, bool visible)
    {
        var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);
        if (profile == null)
        {
            return;
        }

        profile.TrackerVisible = visible;
        if (!visible)
        {
            pm.CloseGump<BritanniaQuestTrackerGump>();
        }
        else
        {
            RefreshTrackerHud(pm);
        }
    }

    public static void SetTrackerPosition(PlayerMobile pm, int x, int y)
    {
        var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);
        if (profile == null)
        {
            return;
        }

        profile.TrackerX = Math.Clamp(x, 0, 1920);
        profile.TrackerY = Math.Clamp(y, 0, 1080);
        RefreshTrackerHud(pm);
    }

    public static bool EquipQuestTitle(PlayerMobile pm, string title)
    {
        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null)
        {
            return false;
        }

        if (string.IsNullOrEmpty(title))
        {
            profile.ActiveQuestTitle = null;
            pm.Title = null;
            pm.SendMessage(0x59, "Cleared your active quest title.");
            return true;
        }

        if (!profile.UnlockedTitles.Contains(title))
        {
            return false;
        }

        profile.ActiveQuestTitle = title;
        pm.Title = $", {title}";
        pm.SendMessage(0x44, $"Equipped quest title: {title}");
        return true;
    }

    public static QuestWaypoint? GetNextWaypoint(PlayerMobile pm, QuestInstance instance, QuestDefinition def)
    {
        if (instance == null || def == null)
        {
            return null;
        }

        if (instance.Status == QuestStatus.ReadyToTurnIn)
        {
            var turnInId = string.IsNullOrWhiteSpace(def.TurnInGiverId) ? def.GiverId : def.TurnInGiverId;
            if (!string.IsNullOrWhiteSpace(turnInId) &&
                QuestRegistry.TryGetGiverPlacement(turnInId, out var placement))
            {
                return new QuestWaypoint(placement.Location, placement.Map, string.Empty, $"Turn in to {placement.Name}");
            }

            if (instance.IsRadiant && instance.RadiantSpec.HasValue)
            {
                var giver = World.FindMobile(instance.RadiantSpec.Value.GiverSerial);
                if (giver is { Deleted: false } && giver.Map != null && giver.Map != Map.Internal)
                {
                    return new QuestWaypoint(giver.Location, giver.Map, giver.Region?.Name ?? string.Empty, $"Turn in to {giver.Name}");
                }
            }
        }

        if (def.Objectives != null)
        {
            for (var i = 0; i < def.Objectives.Length; i++)
            {
                var objDef = def.Objectives[i];
                var prog = instance.FindProgress(objDef.ObjectiveId);
                if (prog is { IsCompleted: true })
                {
                    continue;
                }

                if (objDef is DungeonRescueEscortObjectiveDefinition escortDef &&
                    prog is DungeonRescueEscortObjectiveProgress { RescueInitiated: true })
                {
                    return new QuestWaypoint(
                        escortDef.ExitZoneCenter,
                        escortDef.DungeonMap,
                        escortDef.ExitRegion ?? escortDef.DungeonRegion ?? string.Empty,
                        $"Exit ({escortDef.CaptiveName})"
                    );
                }

                if (objDef.Waypoint.HasValue)
                {
                    return objDef.Waypoint.Value;
                }
            }
        }

        return null;
    }

    public static void PointQuestArrow(PlayerMobile pm, QuestWaypoint waypoint)
    {
        if (pm == null || pm.Deleted || pm.NetState == null)
        {
            return;
        }

        if (waypoint.Map != null && pm.Map != waypoint.Map)
        {
            pm.SendMessage(0x35, $"Target is on {waypoint.Map}: {waypoint.Label} ({waypoint.Location.X}, {waypoint.Location.Y})");
            return;
        }

        var arrow = new BritanniaQuestArrow(pm, waypoint.Location.X, waypoint.Location.Y);
        pm.QuestArrow = arrow;
        pm.SendMessage(0x59, $"Quest arrow pointing to {waypoint.Label} ({waypoint.Location.X}, {waypoint.Location.Y}).");
    }

    public static bool PointQuestArrowToQuest(PlayerMobile pm, string questId)
    {
        var profile = BritanniaQuestPersistence.FindProfile(pm);
        var inst = profile?.FindActiveQuest(questId);
        var def = inst?.ResolveDefinition();
        if (inst == null || def == null)
        {
            return false;
        }

        var wp = GetNextWaypoint(pm, inst, def);
        if (!wp.HasValue)
        {
            pm.SendMessage(0x59, "This quest has no map waypoint.");
            return false;
        }

        PointQuestArrow(pm, wp.Value);
        return true;
    }

    public static void ClearQuestArrow(PlayerMobile pm)
    {
        if (pm == null || pm.Deleted)
        {
            return;
        }

        if (pm.QuestArrow is BritanniaQuestArrow arrow)
        {
            arrow.Stop();
        }
    }

    public static void OpenQuestLog(PlayerMobile pm, int initialTab = 0, string selectedQuestId = null)
    {
        if (pm == null || pm.Deleted)
        {
            return;
        }

        BritanniaQuestLogGump.DisplayTo(pm, initialTab, selectedQuestId);
    }

    public static void OpenQuestBoard(PlayerMobile pm, string townName = "Britannia")
    {
        if (pm == null || pm.Deleted)
        {
            return;
        }

        BritanniaQuestBoardGump.DisplayTo(pm, townName);
    }

    public static void RefreshTrackerHud(PlayerMobile pm, bool isMovementDriven = false)
    {
        if (pm == null || pm.Deleted || pm.NetState == null)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || !profile.TrackerVisible || profile.TrackedQuestIds.Count == 0)
        {
            pm.CloseGump<BritanniaQuestTrackerGump>();
            return;
        }

        if (isMovementDriven)
        {
            var nowTick = Core.TickCount;
            if (profile.HasCompassHudTick && nowTick - profile.LastCompassHudTick < MovementHudThrottleMs)
            {
                return;
            }

            profile.LastCompassHudTick = nowTick;
            profile.HasCompassHudTick = true;
        }

        BritanniaQuestTrackerGump.DisplayTo(pm);
    }

    public static void OpenNpcConversation(PlayerMobile pm, Mobile npc)
    {
        if (pm == null || pm.Deleted || npc == null || npc.Deleted)
        {
            return;
        }

        // 1. Check active parcel delivery or captive rescue interaction first.
        if (HandleNpcInteraction(pm, npc, isVendorSell: false, soldItem: null))
        {
            return;
        }

        var profile = BritanniaQuestPersistence.GetOrCreateProfile(pm);
        var giverId = npc is BritanniaQuestGiver giver ? giver.GiverId : null;

        // 2. Check for ready turn-ins belonging to this NPC.
        for (var i = 0; i < profile.ActiveQuests.Count; i++)
        {
            var inst = profile.ActiveQuests[i];
            var def = inst.ResolveDefinition();
            if (def == null || inst.Status == QuestStatus.Failed)
            {
                continue;
            }

            if (MatchesTurnInNpc(npc, giverId, inst, def) && CanTurnInQuest(pm, inst, out _))
            {
                BritanniaQuestOfferGump.DisplayTurnIn(pm, npc.Name, def, inst);
                return;
            }
        }

        // 3. Check handcrafted offers for dedicated BritanniaQuestGiver.
        if (!string.IsNullOrEmpty(giverId))
        {
            var quests = QuestRegistry.GetQuestsForGiver(giverId);
            for (var i = 0; i < quests.Count; i++)
            {
                if (CanAcceptQuest(pm, quests[i], out _))
                {
                    BritanniaQuestOfferGump.DisplayOffer(pm, npc.Name, quests[i], null);
                    return;
                }
            }

            // Show active in-progress quest status if player is already on one of this NPC's quests.
            for (var i = 0; i < profile.ActiveQuests.Count; i++)
            {
                var inst = profile.ActiveQuests[i];
                var def = inst.ResolveDefinition();
                if (def != null && MatchesTurnInNpc(npc, giverId, inst, def))
                {
                    pm.SendMessage(0x59, $"{npc.Name}: Return to me once you finish '{def.Title}'.");
                    OpenQuestLog(pm, 0, inst.QuestId);
                    return;
                }
            }

            pm.SendMessage(0x59, $"{npc.Name} has no new tasks for you right now.");
            return;
        }

        // 4. Radiant contract for ordinary world NPCs.
        if (RadiantQuestGenerator.TryGetOfferForNpc(pm, npc, out var radiantDef, out var radiantSpec))
        {
            BritanniaQuestOfferGump.DisplayOffer(pm, npc.Name, radiantDef, radiantSpec);
            return;
        }

        pm.SendMessage(0x59, $"{npc.Name} has no contracts available right now.");
    }

    public static bool HasNpcQuestAvailableOrTurnIn(PlayerMobile pm, Mobile npc, out bool hasReadyTurnIn)
    {
        hasReadyTurnIn = false;
        if (pm == null || pm.Deleted || npc == null || npc.Deleted)
        {
            return false;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        var giverId = npc is BritanniaQuestGiver giver ? giver.GiverId : null;

        if (profile != null)
        {
            for (var i = 0; i < profile.ActiveQuests.Count; i++)
            {
                var inst = profile.ActiveQuests[i];
                if (inst.Status == QuestStatus.Failed)
                {
                    continue;
                }

                var def = inst.ResolveDefinition();
                if (def == null)
                {
                    continue;
                }

                if (MatchesTurnInNpc(npc, giverId, inst, def) &&
                    (inst.Status == QuestStatus.ReadyToTurnIn || CanTurnInQuest(pm, inst, out _)))
                {
                    hasReadyTurnIn = true;
                    return true;
                }

                // Parcel recipient counts as ready turn-in!
                if (def.Objectives != null)
                {
                    for (var j = 0; j < def.Objectives.Length; j++)
                    {
                        if (def.Objectives[j] is DeliverParcelObjectiveDefinition parcelDef &&
                            inst.FindProgress(parcelDef.ObjectiveId) is DeliverParcelObjectiveProgress { IsCompleted: false, IsFailed: false } &&
                            DeliverParcelObjectiveHandler.MatchesRecipient(npc, parcelDef))
                        {
                            hasReadyTurnIn = true;
                            return true;
                        }
                    }
                }
            }
        }

        if (!string.IsNullOrEmpty(giverId))
        {
            var quests = QuestRegistry.GetQuestsForGiver(giverId);
            for (var i = 0; i < quests.Count; i++)
            {
                if (CanAcceptQuest(pm, quests[i], out _))
                {
                    return true;
                }
            }

            return false;
        }

        return RadiantQuestGenerator.HasUnclaimedOffer(pm, npc);
    }

    // --- Event Dispatchers ---

    public static void HandleCreatureKilled(PlayerMobile pm, BaseCreature victim, Container corpse)
    {
        if (pm == null || pm.Deleted || victim == null)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || profile.ActiveQuests.Count == 0)
        {
            return;
        }

        var anyChanged = false;
        for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
        {
            var inst = profile.ActiveQuests[i];
            if (inst.Status == QuestStatus.Failed)
            {
                continue;
            }

            var def = inst.ResolveDefinition();
            if (def?.Objectives == null)
            {
                continue;
            }

            var questChanged = false;
            for (var j = 0; j < def.Objectives.Length; j++)
            {
                if (!inst.IsObjectiveUnlocked(def, j))
                {
                    continue;
                }

                var objDef = def.Objectives[j];
                var prog = inst.FindProgress(objDef.ObjectiveId);
                if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    if (handler.OnMobKilled(pm, victim, corpse, inst, objDef, prog))
                    {
                        questChanged = true;
                    }
                }
            }

            if (questChanged)
            {
                anyChanged = true;
                EvaluateCompletion(pm, inst, def);
            }
        }

        if (anyChanged)
        {
            RefreshTrackerHud(pm);
        }
    }

    public static void HandleItemCrafted(
        PlayerMobile pm,
        Item crafted,
        CraftSystem system,
        int endQuality,
        CraftResource resource
    )
    {
        if (pm == null || pm.Deleted || crafted == null || crafted.Deleted)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || !profile.HasActiveFetch || profile.ActiveQuests.Count == 0)
        {
            return;
        }

        var anyChanged = false;
        for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
        {
            var inst = profile.ActiveQuests[i];
            if (inst.Status == QuestStatus.Failed)
            {
                continue;
            }

            var def = inst.ResolveDefinition();
            if (def?.Objectives == null)
            {
                continue;
            }

            var questChanged = false;
            for (var j = 0; j < def.Objectives.Length; j++)
            {
                if (!inst.IsObjectiveUnlocked(def, j))
                {
                    continue;
                }

                var objDef = def.Objectives[j];
                var prog = inst.FindProgress(objDef.ObjectiveId);
                if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    if (handler.OnCraftCompleted(pm, crafted, system, endQuality, resource, inst, objDef, prog))
                    {
                        questChanged = true;
                    }
                }
            }

            if (questChanged)
            {
                anyChanged = true;
                EvaluateCompletion(pm, inst, def);
            }
        }

        if (anyChanged)
        {
            RefreshTrackerHud(pm);
        }
    }

    public static void HandlePlayerMoved(PlayerMobile pm, Point3D oldLoc, Map oldMap)
    {
        if (pm == null || pm.Deleted)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || profile.ActiveQuests.Count == 0)
        {
            return;
        }

        var anyChanged = false;
        if (profile.HasActiveExplore || profile.HasActiveEscortObjective || profile.HasActiveBossApproach)
        {
            for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
            {
                var inst = profile.ActiveQuests[i];
                if (inst.Status == QuestStatus.Failed)
                {
                    continue;
                }

                var def = inst.ResolveDefinition();
                if (def?.Objectives == null)
                {
                    continue;
                }

                var questChanged = false;
                for (var j = 0; j < def.Objectives.Length; j++)
                {
                    if (!inst.IsObjectiveUnlocked(def, j))
                    {
                        continue;
                    }

                    var objDef = def.Objectives[j];
                    var prog = inst.FindProgress(objDef.ObjectiveId);
                    if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                    {
                        if (handler.OnPlayerMoved(pm, oldLoc, oldMap, inst, objDef, prog))
                        {
                            questChanged = true;
                        }
                    }
                }

                if (questChanged)
                {
                    anyChanged = true;
                    EvaluateCompletion(pm, inst, def);
                }
            }
        }

        RefreshTrackerHud(pm, isMovementDriven: !anyChanged);
    }

    public static bool HandleItemInspected(PlayerMobile pm, Item item)
    {
        if (pm == null || pm.Deleted || item == null || item.Deleted)
        {
            return false;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || profile.ActiveQuests.Count == 0)
        {
            return false;
        }

        var anyChanged = false;
        for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
        {
            var inst = profile.ActiveQuests[i];
            if (inst.Status == QuestStatus.Failed)
            {
                continue;
            }

            var def = inst.ResolveDefinition();
            if (def?.Objectives == null)
            {
                continue;
            }

            var questChanged = false;
            for (var j = 0; j < def.Objectives.Length; j++)
            {
                if (!inst.IsObjectiveUnlocked(def, j))
                {
                    continue;
                }

                var objDef = def.Objectives[j];
                var prog = inst.FindProgress(objDef.ObjectiveId);
                if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    if (handler.OnItemUsedOrInspected(pm, item, inst, objDef, prog))
                    {
                        questChanged = true;
                    }
                }
            }

            if (questChanged)
            {
                anyChanged = true;
                EvaluateCompletion(pm, inst, def);
            }
        }

        if (anyChanged)
        {
            RefreshTrackerHud(pm);
        }

        return anyChanged;
    }

    public static void HandleInventoryChanged(PlayerMobile pm)
    {
        if (pm == null || pm.Deleted)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || !profile.HasActiveFetch || profile.ActiveQuests.Count == 0)
        {
            return;
        }

        var anyChanged = false;
        for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
        {
            var inst = profile.ActiveQuests[i];
            if (inst.Status == QuestStatus.Failed)
            {
                continue;
            }

            var def = inst.ResolveDefinition();
            if (def?.Objectives == null)
            {
                continue;
            }

            var questChanged = false;
            for (var j = 0; j < def.Objectives.Length; j++)
            {
                var objDef = def.Objectives[j];
                var prog = inst.FindProgress(objDef.ObjectiveId);
                if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    if (handler.OnInventoryChanged(pm, inst, objDef, prog))
                    {
                        questChanged = true;
                    }
                }
            }

            if (questChanged)
            {
                anyChanged = true;
                EvaluateCompletion(pm, inst, def);
            }
        }

        if (anyChanged)
        {
            RefreshTrackerHud(pm);
        }
    }

    public static bool HandleNpcInteraction(PlayerMobile pm, Mobile npc, bool isVendorSell, Item soldItem)
    {
        if (pm == null || pm.Deleted || npc == null || npc.Deleted)
        {
            return false;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || profile.ActiveQuests.Count == 0)
        {
            return false;
        }

        var anyHandled = false;
        for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
        {
            var inst = profile.ActiveQuests[i];
            if (inst.Status == QuestStatus.Failed)
            {
                continue;
            }

            var def = inst.ResolveDefinition();
            if (def?.Objectives == null)
            {
                continue;
            }

            var questChanged = false;
            for (var j = 0; j < def.Objectives.Length; j++)
            {
                if (!inst.IsObjectiveUnlocked(def, j))
                {
                    continue;
                }

                var objDef = def.Objectives[j];
                var prog = inst.FindProgress(objDef.ObjectiveId);
                if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    if (handler.OnNpcInteraction(pm, npc, isVendorSell, soldItem, inst, objDef, prog))
                    {
                        questChanged = true;
                        anyHandled = true;
                    }
                }
            }

            if (questChanged)
            {
                EvaluateCompletion(pm, inst, def);
            }
        }

        if (anyHandled)
        {
            RefreshTrackerHud(pm);
        }

        return anyHandled;
    }

    public static void HandlePlayerDeath(PlayerMobile pm)
    {
        if (pm == null || pm.Deleted)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null || profile.ActiveQuests.Count == 0)
        {
            return;
        }

        for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
        {
            var inst = profile.ActiveQuests[i];
            if (inst.Status == QuestStatus.Failed)
            {
                continue;
            }

            if (inst.HasModifier(QuestModifierFlags.Relentless))
            {
                FailQuest(pm, inst, "You died during a Relentless contract!");
                continue;
            }

            var def = inst.ResolveDefinition();
            if (def?.Objectives == null)
            {
                continue;
            }

            for (var j = 0; j < def.Objectives.Length; j++)
            {
                var objDef = def.Objectives[j];
                var prog = inst.FindProgress(objDef.ObjectiveId);
                if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                {
                    handler.OnPlayerDeath(pm, inst, objDef, prog);
                }
            }
        }
    }

    private static bool MatchesTurnInNpc(Mobile npc, string giverId, QuestInstance inst, QuestDefinition def)
    {
        if (inst.IsRadiant && inst.RadiantSpec.HasValue)
        {
            if (inst.RadiantSpec.Value.GiverSerial != Serial.Zero)
            {
                return npc.Serial == inst.RadiantSpec.Value.GiverSerial;
            }
        }

        var targetId = string.IsNullOrWhiteSpace(def.TurnInGiverId) ? def.GiverId : def.TurnInGiverId;
        if (string.IsNullOrWhiteSpace(targetId) || string.Equals(targetId, "board", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !string.IsNullOrEmpty(giverId) &&
               string.Equals(giverId, targetId, StringComparison.OrdinalIgnoreCase);
    }

    private static DateTime? ComputeNextAvailableUtc(QuestDefinition def, DateTime utcNow) => def.Repeatability switch
    {
        QuestRepeatability.Cooldown => def.Cooldown > TimeSpan.Zero ? utcNow + def.Cooldown : null,
        QuestRepeatability.Daily    => utcNow.Date.AddDays(1),
        QuestRepeatability.Weekly   => NextMondayUtc(utcNow),
        _                           => null
    };

    private static DateTime NextMondayUtc(DateTime utcNow)
    {
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)utcNow.DayOfWeek + 7) % 7;
        if (daysUntilMonday == 0)
        {
            daysUntilMonday = 7;
        }

        return utcNow.Date.AddDays(daysUntilMonday);
    }
}
