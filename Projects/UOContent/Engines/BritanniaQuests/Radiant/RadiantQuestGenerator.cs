using System;
using Server.Collections;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class RadiantQuestGenerator
{
    public const int DefaultRotationMinutes = 180;

    public static int RotationMinutes { get; set; } = DefaultRotationMinutes;

    public static void Configure()
    {
        RotationMinutes = Math.Clamp(
            ServerConfiguration.GetSetting("britanniaQuests.radiantRotationMinutes", DefaultRotationMinutes),
            15,
            1440
        );
    }

    public static long GetCurrentWindowId(DateTime utcNow)
    {
        var minutes = (long)(utcNow - DateTime.UnixEpoch).TotalMinutes;
        var span = Math.Max(15, RotationMinutes);
        return Math.Max(0, minutes / span);
    }

    public static DateTime GetWindowResetTimeUtc(long windowId)
    {
        var span = Math.Max(15, RotationMinutes);
        return DateTime.UnixEpoch.AddMinutes((windowId + 1) * span);
    }

    public static ulong BuildClaimKey(Serial npcSerial, NpcProfession profession) =>
        ((ulong)npcSerial.Value << 32) | (uint)profession;

    public static QuestTier DeterminePlayerTier(PlayerMobile pm)
    {
        if (pm == null)
        {
            return QuestTier.Novice;
        }

        var maxSkill = 0.0;
        for (var i = 0; i < pm.Skills.Length; i++)
        {
            var val = pm.Skills[i].Base;
            if (val > maxSkill)
            {
                maxSkill = val;
            }
        }

        return maxSkill switch
        {
            >= 115.0 => QuestTier.Legendary,
            >= 100.0 => QuestTier.Master,
            >= 85.0  => QuestTier.Veteran,
            >= 65.0  => QuestTier.Journeyman,
            _        => QuestTier.Novice
        };
    }

    public static bool HasUnclaimedOffer(PlayerMobile pm, Mobile npc, DateTime? utcNowOverride = null)
    {
        return TryGetOfferForNpc(pm, npc, out _, out _, utcNowOverride);
    }

    public static bool TryGetOfferForNpc(
        PlayerMobile pm,
        Mobile npc,
        out QuestDefinition definition,
        out RadiantSpec spec,
        DateTime? utcNowOverride = null
    )
    {
        definition = null;
        spec = default;

        if (pm == null || pm.Deleted || npc == null || npc.Deleted)
        {
            return false;
        }

        var profession = NpcProfessionClassifier.Classify(npc);
        if (profession == NpcProfession.None)
        {
            return false;
        }

        var templates = QuestRegistry.AllRadiantTemplates;
        if (templates.Count == 0)
        {
            return false;
        }

        var windowId = GetCurrentWindowId(utcNowOverride ?? Core.Now);
        var claimKey = BuildClaimKey(npc.Serial, profession);

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile != null &&
            profile.RadiantNpcWindowClaims.TryGetValue(claimKey, out var claimedWindow) &&
            claimedWindow == windowId)
        {
            return false;
        }

        var playerTier = DeterminePlayerTier(pm);
        using var eligible = PooledRefList<RadiantQuestTemplate>.Create();

        for (var i = 0; i < templates.Count; i++)
        {
            var tmpl = templates[i];
            if (!MatchesProfession(tmpl, profession))
            {
                continue;
            }

            if (playerTier >= tmpl.MinTier && playerTier <= tmpl.MaxTier)
            {
                eligible.Add(tmpl);
            }
        }

        // Fallback to any template for this profession if player tier falls outside strict band.
        if (eligible.Count == 0)
        {
            for (var i = 0; i < templates.Count; i++)
            {
                if (MatchesProfession(templates[i], profession))
                {
                    eligible.Add(templates[i]);
                }
            }
        }

        if (eligible.Count == 0)
        {
            return false;
        }

        var seed = ComputeDeterministicSeed(npc.Serial.Value, windowId, (int)profession);
        var chosen = eligible[(int)((uint)seed % (uint)eligible.Count)];
        var clampedTier = ClampTier(playerTier, chosen.MinTier, chosen.MaxTier);

        spec = new RadiantSpec(
            chosen.TemplateId,
            seed,
            clampedTier,
            profession,
            npc.Serial,
            npc.Name ?? "Townsfolk",
            windowId
        );

        var questId = spec.BuildQuestId();
        if (profile?.FindActiveQuest(questId) != null)
        {
            return false;
        }

        definition = chosen.Materializer(spec);
        return definition != null;
    }

    public static void GetBoardContracts(
        PlayerMobile pm,
        string townName,
        ref PooledRefList<(QuestDefinition Definition, RadiantSpec? Spec)> results,
        int maxRadiantCount = 6,
        DateTime? utcNowOverride = null
    )
    {
        if (pm == null || pm.Deleted)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);

        // 1. Handcrafted board quests (GiverId == "board")
        var boardQuests = QuestRegistry.GetQuestsForGiver("board");
        for (var i = 0; i < boardQuests.Count; i++)
        {
            var q = boardQuests[i];
            if (profile?.FindActiveQuest(q.QuestId) == null && BritanniaQuestManager.CanAcceptQuest(pm, q, out _))
            {
                results.Add((q, null));
            }
        }

        // 2. Deterministic rotating radiant board contracts
        var templates = QuestRegistry.AllRadiantTemplates;
        if (templates.Count == 0 || maxRadiantCount <= 0)
        {
            return;
        }

        using var pool = PooledRefList<RadiantQuestTemplate>.Create();
        for (var i = 0; i < templates.Count; i++)
        {
            if (templates[i].BoardEligible)
            {
                pool.Add(templates[i]);
            }
        }

        if (pool.Count == 0)
        {
            return;
        }

        var windowId = GetCurrentWindowId(utcNowOverride ?? Core.Now);
        var townHash = ComputeStringHash(townName ?? "Britannia");
        var playerTier = DeterminePlayerTier(pm);
        var count = Math.Min(maxRadiantCount, pool.Count);

        using var usedIndices = PooledRefList<int>.Create();
        for (var slot = 0; slot < count; slot++)
        {
            var seed = ComputeDeterministicSeed(townHash, windowId, slot + 1000);
            var idx = (int)((uint)seed % (uint)pool.Count);

            // Linear probe to avoid duplicate templates in the same board window.
            for (var probe = 0; probe < pool.Count; probe++)
            {
                var candidateIdx = (idx + probe) % pool.Count;
                var duplicate = false;
                for (var u = 0; u < usedIndices.Count; u++)
                {
                    if (usedIndices[u] == candidateIdx)
                    {
                        duplicate = true;
                        break;
                    }
                }

                if (!duplicate)
                {
                    idx = candidateIdx;
                    break;
                }
            }

            usedIndices.Add(idx);
            var tmpl = pool[idx];
            var clampedTier = ClampTier(playerTier, tmpl.MinTier, tmpl.MaxTier);
            var prof = tmpl.Professions is { Length: > 0 } ? tmpl.Professions[0] : NpcProfession.Guard;

            var spec = new RadiantSpec(
                tmpl.TemplateId,
                seed,
                clampedTier,
                prof,
                Serial.Zero,
                $"{townName ?? "Britannia"} Board",
                windowId
            );

            var questId = spec.BuildQuestId();
            if (profile?.FindActiveQuest(questId) != null || profile?.HasCompletedQuest(questId) == true)
            {
                continue;
            }

            var def = tmpl.Materializer(spec);
            if (def != null)
            {
                results.Add((def, spec));
            }
        }
    }

    public static QuestDefinition Rehydrate(in RadiantSpec spec) =>
        QuestRegistry.RehydrateRadiant(spec);

    private static bool MatchesProfession(RadiantQuestTemplate template, NpcProfession profession)
    {
        if (template?.Professions == null || template.Professions.Length == 0)
        {
            return false;
        }

        for (var i = 0; i < template.Professions.Length; i++)
        {
            if (template.Professions[i] == profession)
            {
                return true;
            }
        }

        return false;
    }

    private static QuestTier ClampTier(QuestTier tier, QuestTier min, QuestTier max)
    {
        if (tier < min)
        {
            return min;
        }

        if (tier > max)
        {
            return max;
        }

        return tier;
    }

    private static int ComputeDeterministicSeed(uint entityKey, long windowId, int salt)
    {
        unchecked
        {
            var h = 0x9E3779B97F4A7C15UL;
            h ^= entityKey + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
            h ^= (ulong)windowId + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
            h ^= (ulong)(uint)salt + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
            h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
            h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
            h ^= h >> 31;
            return (int)(h & 0x7FFFFFFF);
        }
    }

    private static uint ComputeStringHash(string text)
    {
        unchecked
        {
            var hash = 2166136261u;
            if (text != null)
            {
                for (var i = 0; i < text.Length; i++)
                {
                    hash ^= char.ToUpperInvariant(text[i]);
                    hash *= 16777619u;
                }
            }

            return hash;
        }
    }
}
