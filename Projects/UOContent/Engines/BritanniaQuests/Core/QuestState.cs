using System;
using System.Collections.Generic;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public sealed class QuestInstance
{
    private QuestDefinition _cachedDefinition;

    public QuestInstance(
        string questId,
        QuestStatus status,
        DateTime acceptedUtc,
        DateTime? expiresUtc,
        QuestModifierFlags activeModifiers,
        int selectedChoiceIndex,
        bool isRadiant,
        RadiantSpec? radiantSpec,
        List<QuestObjectiveProgress> objectives
    )
    {
        QuestId = questId ?? string.Empty;
        Status = status;
        AcceptedUtc = acceptedUtc;
        ExpiresUtc = expiresUtc;
        ActiveModifiers = activeModifiers;
        SelectedChoiceIndex = selectedChoiceIndex;
        IsRadiant = isRadiant;
        RadiantSpec = radiantSpec;
        Objectives = objectives ?? new List<QuestObjectiveProgress>();
    }

    public string QuestId { get; }
    public QuestStatus Status { get; set; }
    public DateTime AcceptedUtc { get; }
    public DateTime? ExpiresUtc { get; set; }
    public QuestModifierFlags ActiveModifiers { get; set; }
    public int SelectedChoiceIndex { get; set; }
    public bool IsRadiant { get; }
    public RadiantSpec? RadiantSpec { get; }
    public List<QuestObjectiveProgress> Objectives { get; }

    public bool HasModifier(QuestModifierFlags flag) => (ActiveModifiers & flag) != 0;

    public bool IsExpired(DateTime utcNow) => ExpiresUtc.HasValue && utcNow > ExpiresUtc.Value;

    public QuestDefinition ResolveDefinition()
    {
        if (_cachedDefinition != null)
        {
            return _cachedDefinition;
        }

        if (IsRadiant && RadiantSpec.HasValue)
        {
            _cachedDefinition = QuestRegistry.RehydrateRadiant(RadiantSpec.Value);
            return _cachedDefinition;
        }

        if (QuestRegistry.TryGetQuest(QuestId, out var def))
        {
            _cachedDefinition = def;
            return def;
        }

        return null;
    }

    public void BindDefinition(QuestDefinition definition)
    {
        _cachedDefinition = definition;
    }

    public QuestObjectiveProgress FindProgress(string objectiveId)
    {
        if (string.IsNullOrEmpty(objectiveId))
        {
            return null;
        }

        for (var i = 0; i < Objectives.Count; i++)
        {
            if (string.Equals(Objectives[i].ObjectiveId, objectiveId, StringComparison.OrdinalIgnoreCase))
            {
                return Objectives[i];
            }
        }

        return null;
    }

    public bool IsObjectiveUnlocked(QuestDefinition def, int objectiveIndex)
    {
        if (def?.Objectives == null || objectiveIndex < 0 || objectiveIndex >= def.Objectives.Length)
        {
            return false;
        }

        if (def.ObjectiveFlow == QuestObjectiveFlow.Parallel)
        {
            return true;
        }

        for (var i = 0; i < objectiveIndex; i++)
        {
            var prevDef = def.Objectives[i];
            if (prevDef.IsOptional)
            {
                continue;
            }

            var prevProg = FindProgress(prevDef.ObjectiveId);
            if (prevProg == null || !prevProg.IsCompleted)
            {
                return false;
            }
        }

        return true;
    }

    public bool AreRequiredObjectivesComplete(QuestDefinition def)
    {
        if (def?.Objectives == null || def.Objectives.Length == 0)
        {
            return true;
        }

        for (var i = 0; i < def.Objectives.Length; i++)
        {
            var objDef = def.Objectives[i];
            if (objDef.IsOptional)
            {
                continue;
            }

            var prog = FindProgress(objDef.ObjectiveId);
            if (prog == null || !prog.IsCompleted || prog.IsFailed)
            {
                return false;
            }
        }

        return true;
    }

    public bool HasFailedRequiredObjective(QuestDefinition def)
    {
        if (def?.Objectives == null)
        {
            return false;
        }

        for (var i = 0; i < def.Objectives.Length; i++)
        {
            var objDef = def.Objectives[i];
            if (objDef.IsOptional)
            {
                continue;
            }

            var prog = FindProgress(objDef.ObjectiveId);
            if (prog?.IsFailed == true)
            {
                return true;
            }
        }

        return false;
    }
}

public sealed class QuestCompletionRecord
{
    public int CompletionCount { get; set; }
    public DateTime FirstCompletedUtc { get; set; }
    public DateTime LastCompletedUtc { get; set; }
    public DateTime? NextAvailableUtc { get; set; }
}

public sealed class ActiveEscortState
{
    public string QuestId { get; set; }
    public string ObjectiveId { get; set; }
    public Serial CaptiveSerial { get; set; }
    public Point3D ExitZoneCenter { get; set; }
    public int ExitZoneRadius { get; set; }
    public Map DungeonMap { get; set; }
    public string ExitRegion { get; set; }
    public string[] AllowedDungeonRegions { get; set; }
}

public sealed class PlayerQuestProfile
{
    public const int MaxTrackedQuests = 4;
    public const int DefaultTrackerX = 18;
    public const int DefaultTrackerY = 72;

    public ulong TypeHash { get; set; }
    public long CreatedTicks { get; set; }

    public List<QuestInstance> ActiveQuests { get; } = new();
    public List<string> TrackedQuestIds { get; } = new();

    public bool TrackerVisible { get; set; } = true;
    public int TrackerX { get; set; } = DefaultTrackerX;
    public int TrackerY { get; set; } = DefaultTrackerY;

    public Dictionary<string, QuestCompletionRecord> CompletedQuests { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<QuestFactionId, int> RenownPoints { get; } = new();
    public HashSet<string> UnlockedTitles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string ActiveQuestTitle { get; set; }

    public Dictionary<ulong, long> RadiantNpcWindowClaims { get; } = new();

    // Reconstructed on PostDeserialize from active DungeonRescueEscortObjectiveProgress entries.
    public ActiveEscortState ActiveEscort { get; set; }

    // Runtime-only fast-path caches (recomputed whenever quests change).
    public bool HasActiveFetch { get; set; }
    public bool HasActiveExplore { get; set; }
    public bool HasActiveNoFastTravel { get; set; }
    public bool HasActiveBossApproach { get; set; }
    public bool HasActiveEscortObjective { get; set; }

    // Runtime-only HUD movement throttle (wraparound-safe ticks).
    public long LastCompassHudTick { get; set; }
    public bool HasCompassHudTick { get; set; }

    public bool IsDefault =>
        ActiveQuests.Count == 0 &&
        TrackedQuestIds.Count == 0 &&
        TrackerVisible &&
        TrackerX == DefaultTrackerX &&
        TrackerY == DefaultTrackerY &&
        CompletedQuests.Count == 0 &&
        RenownPoints.Count == 0 &&
        UnlockedTitles.Count == 0 &&
        string.IsNullOrEmpty(ActiveQuestTitle) &&
        RadiantNpcWindowClaims.Count == 0;

    public QuestInstance FindActiveQuest(string questId)
    {
        if (string.IsNullOrEmpty(questId))
        {
            return null;
        }

        for (var i = 0; i < ActiveQuests.Count; i++)
        {
            if (string.Equals(ActiveQuests[i].QuestId, questId, StringComparison.OrdinalIgnoreCase))
            {
                return ActiveQuests[i];
            }
        }

        return null;
    }

    public bool IsTracked(string questId)
    {
        if (string.IsNullOrEmpty(questId))
        {
            return false;
        }

        for (var i = 0; i < TrackedQuestIds.Count; i++)
        {
            if (string.Equals(TrackedQuestIds[i], questId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public int GetRenownPoints(QuestFactionId faction) =>
        faction != QuestFactionId.None && RenownPoints.TryGetValue(faction, out var pts) ? pts : 0;

    public int GetRenownRank(QuestFactionId faction) =>
        QuestRewardCurves.GetRenownRank(GetRenownPoints(faction));

    public int GetBonusQuestSlots()
    {
        var bonus = 0;
        foreach (var (faction, points) in RenownPoints)
        {
            if (faction != QuestFactionId.None && QuestRewardCurves.GetRenownRank(points) >= 5)
            {
                bonus = 1;
                break;
            }
        }

        return bonus;
    }

    public bool HasCompletedQuest(string questId) =>
        !string.IsNullOrEmpty(questId) &&
        CompletedQuests.TryGetValue(questId, out var rec) &&
        rec.CompletionCount > 0;

    public void RebuildFastFlags()
    {
        HasActiveFetch = false;
        HasActiveExplore = false;
        HasActiveNoFastTravel = false;
        HasActiveBossApproach = false;
        HasActiveEscortObjective = false;

        for (var i = 0; i < ActiveQuests.Count; i++)
        {
            var inst = ActiveQuests[i];
            if (inst.Status == QuestStatus.Failed)
            {
                continue;
            }

            if (inst.HasModifier(QuestModifierFlags.NoFastTravel))
            {
                HasActiveNoFastTravel = true;
            }

            var def = inst.ResolveDefinition();
            if (def?.Objectives == null)
            {
                continue;
            }

            for (var j = 0; j < def.Objectives.Length; j++)
            {
                var obj = def.Objectives[j];
                switch (obj)
                {
                    case FetchObjectiveDefinition or CraftDeliverObjectiveDefinition:
                        {
                            HasActiveFetch = true;
                            break;
                        }
                    case ExploreVisitObjectiveDefinition:
                        {
                            HasActiveExplore = true;
                            break;
                        }
                    case DungeonRescueEscortObjectiveDefinition:
                        {
                            HasActiveEscortObjective = true;
                            break;
                        }
                    case DeliverParcelObjectiveDefinition { RequireNoFastTravel: true }:
                        {
                            HasActiveNoFastTravel = true;
                            break;
                        }
                    case BossSlayObjectiveDefinition { SpawnOnApproach: true }:
                        {
                            HasActiveBossApproach = true;
                            break;
                        }
                }
            }
        }
    }
}

public readonly record struct QuestTurnInResult(
    string QuestId,
    string QuestTitle,
    ScaledQuestPayout Payout,
    int TokensDelivered,
    int BdDelivered,
    bool GoldOverflowToBank,
    int ItemsDelivered,
    int ItemsOverflowToBank,
    QuestFactionId RenownFaction,
    int PreviousRenownRank,
    int NewRenownRank,
    string UnlockedTitle,
    string NextQuestId
);
