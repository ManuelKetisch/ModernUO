using System;
using System.Collections.Generic;
using ModernUO.CodeGeneratedEvents;
using Server.Mobiles;
using Server.Text;

namespace Server.Engines.Instances;

public sealed class CodexBossRecord
{
    public CodexBossRecord(
        string bossId,
        int killCount,
        int bestClearTimeMs,
        DateTime firstDiscoveredUtc,
        DateTime lastKilledUtc
    )
    {
        BossId = bossId;
        KillCount = killCount;
        BestClearTimeMs = bestClearTimeMs;
        FirstDiscoveredUtc = firstDiscoveredUtc;
        LastKilledUtc = lastKilledUtc;
    }

    public string BossId { get; }

    public int KillCount { get; set; }

    public int BestClearTimeMs { get; set; }

    public DateTime FirstDiscoveredUtc { get; }

    public DateTime LastKilledUtc { get; set; }
}

public sealed class CodexInstanceRecord
{
    public CodexInstanceRecord(
        string definitionId,
        int clearCount,
        int bestClearTimeMs,
        int highestScalingTier,
        DateTime lastClearedUtc
    )
    {
        DefinitionId = definitionId;
        ClearCount = clearCount;
        BestClearTimeMs = bestClearTimeMs;
        HighestScalingTier = highestScalingTier;
        LastClearedUtc = lastClearedUtc;
    }

    public string DefinitionId { get; }

    public int ClearCount { get; set; }

    public int BestClearTimeMs { get; set; }

    public int HighestScalingTier { get; set; }

    public DateTime LastClearedUtc { get; set; }
}

public sealed class CodexPlayerProfile
{
    public Dictionary<string, CodexBossRecord> BossKills { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, CodexInstanceRecord> InstanceClears { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> RareLootDiscoveries { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Persists per-player dungeon codex records: boss kills, cleared instance definitions,
/// best clear times, and rare loot discoveries.
/// </summary>
public sealed class CodexRegistry : GenericPersistence
{
    public const int PersistencePriority = 16;

    private static readonly Dictionary<Serial, CodexPlayerProfile> _profiles = new();

    internal CodexRegistry() : base("BritanniaCodex", PersistencePriority)
    {
    }

    [CallPriority(PersistencePriority)]
    public static void Configure() => _ = new CodexRegistry();

    public static int ProfileCount => _profiles.Count;

    [OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]
    public static void OnPlayerDeleted(PlayerMobile player)
    {
        if (player != null)
        {
            _profiles.Remove(player.Serial);
        }
    }

    public static void RecordBossKill(Mobile player, string bossId, int clearTimeMs = 0)
    {
        if (player == null || player.Deleted || string.IsNullOrWhiteSpace(bossId))
        {
            return;
        }

        var profile = GetOrCreateProfile(player.Serial);
        var now = Core.Now;
        var cleanMs = Math.Max(0, clearTimeMs);

        if (profile.BossKills.TryGetValue(bossId, out var existing))
        {
            existing.KillCount++;
            existing.LastKilledUtc = now;
            if (cleanMs > 0 && (existing.BestClearTimeMs <= 0 || cleanMs < existing.BestClearTimeMs))
            {
                existing.BestClearTimeMs = cleanMs;
            }
        }
        else
        {
            profile.BossKills[bossId] = new CodexBossRecord(bossId, 1, cleanMs, now, now);
        }
    }

    public static void RecordInstanceClear(Mobile player, string definitionId, int clearTimeMs, int scalingTier)
    {
        if (player == null || player.Deleted || string.IsNullOrWhiteSpace(definitionId))
        {
            return;
        }

        var profile = GetOrCreateProfile(player.Serial);
        var now = Core.Now;
        var cleanMs = Math.Max(0, clearTimeMs);
        var cleanTier = Math.Max(1, scalingTier);

        if (profile.InstanceClears.TryGetValue(definitionId, out var existing))
        {
            existing.ClearCount++;
            existing.LastClearedUtc = now;
            if (cleanMs > 0 && (existing.BestClearTimeMs <= 0 || cleanMs < existing.BestClearTimeMs))
            {
                existing.BestClearTimeMs = cleanMs;
            }

            if (cleanTier > existing.HighestScalingTier)
            {
                existing.HighestScalingTier = cleanTier;
            }
        }
        else
        {
            profile.InstanceClears[definitionId] = new CodexInstanceRecord(
                definitionId,
                1,
                cleanMs,
                cleanTier,
                now
            );
        }
    }

    public static bool RecordRareLootDiscovery(Mobile player, string itemDefinitionId)
    {
        if (player == null || player.Deleted || string.IsNullOrWhiteSpace(itemDefinitionId))
        {
            return false;
        }

        var profile = GetOrCreateProfile(player.Serial);
        return profile.RareLootDiscoveries.Add(itemDefinitionId);
    }

    public static bool TryGetProfile(Serial playerSerial, out CodexPlayerProfile profile)
    {
        if (playerSerial == Serial.Zero)
        {
            profile = null;
            return false;
        }

        return _profiles.TryGetValue(playerSerial, out profile);
    }

    public static int GetBossKillCount(Serial playerSerial, string bossId)
    {
        if (string.IsNullOrWhiteSpace(bossId) || !_profiles.TryGetValue(playerSerial, out var profile))
        {
            return 0;
        }

        return profile.BossKills.TryGetValue(bossId, out var rec) ? rec.KillCount : 0;
    }

    public static int GetInstanceClearCount(Serial playerSerial, string definitionId)
    {
        if (string.IsNullOrWhiteSpace(definitionId) || !_profiles.TryGetValue(playerSerial, out var profile))
        {
            return 0;
        }

        return profile.InstanceClears.TryGetValue(definitionId, out var rec) ? rec.ClearCount : 0;
    }

    public static int GetBestClearTimeMs(Serial playerSerial, string definitionId)
    {
        if (string.IsNullOrWhiteSpace(definitionId) || !_profiles.TryGetValue(playerSerial, out var profile))
        {
            return 0;
        }

        return profile.InstanceClears.TryGetValue(definitionId, out var rec) ? rec.BestClearTimeMs : 0;
    }

    public static bool HasDiscoveredRareLoot(Serial playerSerial, string itemDefinitionId)
    {
        if (string.IsNullOrWhiteSpace(itemDefinitionId) || !_profiles.TryGetValue(playerSerial, out var profile))
        {
            return false;
        }

        return profile.RareLootDiscoveries.Contains(itemDefinitionId);
    }

    public static string FormatClassicSummary(Serial playerSerial)
    {
        if (!_profiles.TryGetValue(playerSerial, out var profile))
        {
            return "Codex: No dungeon records discovered yet.";
        }

        var totalBossKills = 0;
        foreach (var boss in profile.BossKills.Values)
        {
            totalBossKills += boss.KillCount;
        }

        var totalClears = 0;
        var fastestMs = 0;
        foreach (var inst in profile.InstanceClears.Values)
        {
            totalClears += inst.ClearCount;
            if (inst.BestClearTimeMs > 0 && (fastestMs == 0 || inst.BestClearTimeMs < fastestMs))
            {
                fastestMs = inst.BestClearTimeMs;
            }
        }

        using var sb = ValueStringBuilder.Create();
        sb.Append("Codex: ");
        sb.Append(profile.InstanceClears.Count);
        sb.Append(" dungeon(s) cleared (");
        sb.Append(totalClears);
        sb.Append(" runs), ");
        sb.Append(profile.BossKills.Count);
        sb.Append(" boss(es) slain (");
        sb.Append(totalBossKills);
        sb.Append(" kills), ");
        sb.Append(profile.RareLootDiscoveries.Count);
        sb.Append(" rare discoveries");

        if (fastestMs > 0)
        {
            var seconds = fastestMs / 1000;
            sb.Append(", best time ");
            sb.Append(seconds / 60);
            sb.Append(':');
            var remSec = seconds % 60;
            if (remSec < 10)
            {
                sb.Append('0');
            }

            sb.Append(remSec);
        }

        sb.Append('.');
        return sb.ToString();
    }

    public static void SendClassicSummary(Mobile player)
    {
        if (player == null || player.Deleted)
        {
            return;
        }

        player.SendMessage(0x59, FormatClassicSummary(player.Serial));
    }

    internal static void ClearAllForTesting() => _profiles.Clear();

    public override void Serialize(IGenericWriter writer)
    {
        // Strictly read-only during world save.
        writer.WriteEncodedInt(0);
        writer.WriteEncodedInt(_profiles.Count);

        foreach (var (playerSerial, profile) in _profiles)
        {
            writer.Write(playerSerial.Value);

            writer.WriteEncodedInt(profile.BossKills.Count);
            foreach (var boss in profile.BossKills.Values)
            {
                writer.Write(boss.BossId);
                writer.WriteEncodedInt(boss.KillCount);
                writer.WriteEncodedInt(boss.BestClearTimeMs);
                writer.Write(boss.FirstDiscoveredUtc);
                writer.Write(boss.LastKilledUtc);
            }

            writer.WriteEncodedInt(profile.InstanceClears.Count);
            foreach (var inst in profile.InstanceClears.Values)
            {
                writer.Write(inst.DefinitionId);
                writer.WriteEncodedInt(inst.ClearCount);
                writer.WriteEncodedInt(inst.BestClearTimeMs);
                writer.WriteEncodedInt(inst.HighestScalingTier);
                writer.Write(inst.LastClearedUtc);
            }

            writer.WriteEncodedInt(profile.RareLootDiscoveries.Count);
            foreach (var itemId in profile.RareLootDiscoveries)
            {
                writer.Write(itemId);
            }
        }
    }

    public override void Deserialize(IGenericReader reader)
    {
        _profiles.Clear();

        var version = reader.ReadEncodedInt();
        if (version != 0)
        {
            return;
        }

        var profileCount = reader.ReadEncodedInt();
        for (var i = 0; i < profileCount; i++)
        {
            var playerSerial = (Serial)reader.ReadUInt();
            var profile = new CodexPlayerProfile();

            var bossCount = reader.ReadEncodedInt();
            for (var b = 0; b < bossCount; b++)
            {
                var bossId = reader.ReadString();
                var killCount = reader.ReadEncodedInt();
                var bestMs = reader.ReadEncodedInt();
                var firstUtc = reader.ReadDateTime();
                var lastUtc = reader.ReadDateTime();

                if (!string.IsNullOrWhiteSpace(bossId))
                {
                    profile.BossKills[bossId] = new CodexBossRecord(bossId, killCount, bestMs, firstUtc, lastUtc);
                }
            }

            var instCount = reader.ReadEncodedInt();
            for (var c = 0; c < instCount; c++)
            {
                var defId = reader.ReadString();
                var clearCount = reader.ReadEncodedInt();
                var bestMs = reader.ReadEncodedInt();
                var highestTier = reader.ReadEncodedInt();
                var lastUtc = reader.ReadDateTime();

                if (!string.IsNullOrWhiteSpace(defId))
                {
                    profile.InstanceClears[defId] = new CodexInstanceRecord(
                        defId,
                        clearCount,
                        bestMs,
                        highestTier,
                        lastUtc
                    );
                }
            }

            var discoveryCount = reader.ReadEncodedInt();
            for (var d = 0; d < discoveryCount; d++)
            {
                var itemId = reader.ReadString();
                if (!string.IsNullOrWhiteSpace(itemId))
                {
                    profile.RareLootDiscoveries.Add(itemId);
                }
            }

            if (playerSerial != Serial.Zero)
            {
                _profiles[playerSerial] = profile;
            }
        }
    }

    private static CodexPlayerProfile GetOrCreateProfile(Serial playerSerial)
    {
        if (!_profiles.TryGetValue(playerSerial, out var profile))
        {
            profile = new CodexPlayerProfile();
            _profiles[playerSerial] = profile;
        }

        return profile;
    }
}
