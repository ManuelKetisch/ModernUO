using System;
using System.Collections.Generic;
using System.IO;
using ModernUO.CodeGeneratedEvents;
using Server.Collections;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

/// <summary>
/// Side-table persistence for all Britannia Quest player profiles.
/// Avoids PlayerMobile schema migrations and guards against recycled serials via (TypeHash, CreatedTicks).
/// </summary>
public sealed class BritanniaQuestPersistence : GenericPersistence
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(BritanniaQuestPersistence));

    public const string PersistenceName = "BritanniaQuests";
    public const int PersistencePriority = 20;

    internal const uint FileMagic = 0x42525153; // "BRQS"
    internal const int CurrentVersion = 1;

    private static readonly Dictionary<Serial, PlayerQuestProfile> _profiles = new();

    internal BritanniaQuestPersistence() : base(PersistenceName, PersistencePriority)
    {
    }

    public static BritanniaQuestPersistence Instance { get; private set; }

    public static void Configure()
    {
        Instance ??= new BritanniaQuestPersistence();
    }

    [OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]
    public static void OnPlayerDeleted(PlayerMobile player)
    {
        if (player == null)
        {
            return;
        }

        if (_profiles.Remove(player.Serial, out var profile))
        {
            if (profile.ActiveEscort != null)
            {
                var captive = World.FindMobile(profile.ActiveEscort.CaptiveSerial) as QuestCaptiveMobile;
                if (captive is { Deleted: false })
                {
                    captive.Delete();
                }

                profile.ActiveEscort = null;
            }
        }
    }

    public static PlayerQuestProfile GetOrCreateProfile(PlayerMobile player)
    {
        if (player is not { Deleted: false } || player.Serial == Serial.Zero)
        {
            return null;
        }

        var typeHash = AssemblyHandler.GetTypeHash(player.GetType());
        var createdTicks = player.Created.Ticks;

        if (_profiles.TryGetValue(player.Serial, out var existing))
        {
            if (existing.TypeHash == typeHash && existing.CreatedTicks == createdTicks)
            {
                return existing;
            }
        }

        var created = new PlayerQuestProfile
        {
            TypeHash = typeHash,
            CreatedTicks = createdTicks
        };
        _profiles[player.Serial] = created;
        return created;
    }

    public static PlayerQuestProfile FindProfile(PlayerMobile player)
    {
        if (player is not { Deleted: false } || player.Serial == Serial.Zero)
        {
            return null;
        }

        if (!_profiles.TryGetValue(player.Serial, out var existing))
        {
            return null;
        }

        var typeHash = AssemblyHandler.GetTypeHash(player.GetType());
        return existing.TypeHash == typeHash && existing.CreatedTicks == player.Created.Ticks
            ? existing
            : null;
    }

    public static bool ResetProfile(PlayerMobile player)
    {
        if (player == null)
        {
            return false;
        }

        if (!_profiles.TryGetValue(player.Serial, out var profile))
        {
            return false;
        }

        for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
        {
            var inst = profile.ActiveQuests[i];
            var def = inst.ResolveDefinition();
            if (def?.Objectives != null)
            {
                for (var j = 0; j < def.Objectives.Length; j++)
                {
                    var objDef = def.Objectives[j];
                    var prog = inst.FindProgress(objDef.ObjectiveId);
                    if (prog != null && QuestObjectiveRegistry.TryGetHandler(objDef.KindKey, out var handler))
                    {
                        handler.OnAbandonedOrFailed(player, inst, objDef, prog);
                    }
                }
            }
        }

        BritanniaQuestManager.ClearQuestArrow(player);
        _profiles.Remove(player.Serial);
        return true;
    }

    public override void Serialize(IGenericWriter writer)
    {
        // Strictly read-only during world snapshot serialization.
        writer.Write(FileMagic);
        writer.Write(CurrentVersion);

        var profileCount = 0;
        foreach (var (_, profile) in _profiles)
        {
            if (!profile.IsDefault)
            {
                profileCount++;
            }
        }

        writer.WriteEncodedInt(profileCount);
        foreach (var (serial, profile) in _profiles)
        {
            if (profile.IsDefault)
            {
                continue;
            }

            writer.Write(serial);
            writer.Write(profile.TypeHash);
            writer.Write(profile.CreatedTicks);

            // HUD settings
            writer.Write(profile.TrackerVisible);
            writer.WriteEncodedInt(profile.TrackerX);
            writer.WriteEncodedInt(profile.TrackerY);

            writer.WriteEncodedInt(profile.TrackedQuestIds.Count);
            for (var i = 0; i < profile.TrackedQuestIds.Count; i++)
            {
                writer.Write(profile.TrackedQuestIds[i] ?? string.Empty);
            }

            // Active quests
            writer.WriteEncodedInt(profile.ActiveQuests.Count);
            for (var i = 0; i < profile.ActiveQuests.Count; i++)
            {
                WriteQuestInstance(writer, profile.ActiveQuests[i]);
            }

            // Completed quests
            writer.WriteEncodedInt(profile.CompletedQuests.Count);
            foreach (var (questId, rec) in profile.CompletedQuests)
            {
                writer.Write(questId);
                writer.WriteEncodedInt(rec.CompletionCount);
                writer.Write(rec.FirstCompletedUtc);
                writer.Write(rec.LastCompletedUtc);
                writer.Write(rec.NextAvailableUtc.HasValue);
                if (rec.NextAvailableUtc.HasValue)
                {
                    writer.Write(rec.NextAvailableUtc.Value);
                }
            }

            // Renown
            writer.WriteEncodedInt(profile.RenownPoints.Count);
            foreach (var (faction, pts) in profile.RenownPoints)
            {
                writer.Write((byte)faction);
                writer.WriteEncodedInt(pts);
            }

            // Unlocked titles
            writer.WriteEncodedInt(profile.UnlockedTitles.Count);
            foreach (var title in profile.UnlockedTitles)
            {
                writer.Write(title);
            }

            writer.Write(profile.ActiveQuestTitle ?? string.Empty);

            // Radiant NPC claims
            writer.WriteEncodedInt(profile.RadiantNpcWindowClaims.Count);
            foreach (var (claimKey, windowId) in profile.RadiantNpcWindowClaims)
            {
                writer.Write(claimKey);
                writer.Write(windowId);
            }
        }
    }

    public override void Deserialize(IGenericReader reader)
    {
        QuestObjectiveRegistry.EnsureInitialized();
        _profiles.Clear();

        try
        {
            var magic = reader.ReadUInt();
            if (magic != FileMagic)
            {
                throw new InvalidDataException(
                    $"Corrupt {PersistenceName} header: expected magic 0x{FileMagic:X8}, found 0x{magic:X8}."
                );
            }

            var version = reader.ReadInt();
            if (version != CurrentVersion)
            {
                throw new InvalidDataException(
                    $"Unsupported {PersistenceName} version {version} (expected {CurrentVersion})."
                );
            }

            var profileCount = reader.ReadEncodedInt();
            if (profileCount < 0)
            {
                throw new InvalidDataException($"Invalid {PersistenceName} profile count {profileCount}.");
            }

            for (var i = 0; i < profileCount; i++)
            {
                var serial = reader.ReadSerial();
                var profile = new PlayerQuestProfile
                {
                    TypeHash = reader.ReadULong(),
                    CreatedTicks = reader.ReadLong(),
                    TrackerVisible = reader.ReadBool(),
                    TrackerX = reader.ReadEncodedInt(),
                    TrackerY = reader.ReadEncodedInt()
                };

                var trackedCount = reader.ReadEncodedInt();
                for (var t = 0; t < trackedCount; t++)
                {
                    var qid = reader.ReadString();
                    if (!string.IsNullOrEmpty(qid) && profile.TrackedQuestIds.Count < PlayerQuestProfile.MaxTrackedQuests)
                    {
                        profile.TrackedQuestIds.Add(qid);
                    }
                }

                var activeCount = reader.ReadEncodedInt();
                for (var a = 0; a < activeCount; a++)
                {
                    var inst = ReadQuestInstance(reader, version);
                    if (inst != null)
                    {
                        profile.ActiveQuests.Add(inst);
                    }
                }

                var completedCount = reader.ReadEncodedInt();
                for (var c = 0; c < completedCount; c++)
                {
                    var qid = reader.ReadString();
                    var count = reader.ReadEncodedInt();
                    var firstUtc = reader.ReadDateTime();
                    var lastUtc = reader.ReadDateTime();
                    var hasNext = reader.ReadBool();
                    DateTime? nextUtc = hasNext ? reader.ReadDateTime() : null;

                    if (!string.IsNullOrEmpty(qid))
                    {
                        profile.CompletedQuests[qid] = new QuestCompletionRecord
                        {
                            CompletionCount = count,
                            FirstCompletedUtc = firstUtc,
                            LastCompletedUtc = lastUtc,
                            NextAvailableUtc = nextUtc
                        };
                    }
                }

                var renownCount = reader.ReadEncodedInt();
                for (var r = 0; r < renownCount; r++)
                {
                    var faction = (QuestFactionId)reader.ReadByte();
                    var pts = reader.ReadEncodedInt();
                    if (faction != QuestFactionId.None && pts > 0)
                    {
                        profile.RenownPoints[faction] = pts;
                    }
                }

                var titleCount = reader.ReadEncodedInt();
                for (var ti = 0; ti < titleCount; ti++)
                {
                    var title = reader.ReadString();
                    if (!string.IsNullOrEmpty(title))
                    {
                        profile.UnlockedTitles.Add(title);
                    }
                }

                var activeTitle = reader.ReadString();
                profile.ActiveQuestTitle = string.IsNullOrEmpty(activeTitle) ? null : activeTitle;

                var claimCount = reader.ReadEncodedInt();
                for (var cl = 0; cl < claimCount; cl++)
                {
                    var claimKey = reader.ReadULong();
                    var windowId = reader.ReadLong();
                    profile.RadiantNpcWindowClaims[claimKey] = windowId;
                }

                if (serial != Serial.Zero && !profile.IsDefault)
                {
                    _profiles[serial] = profile;
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            _profiles.Clear();
            _logger.Error(ex, "Failed to deserialize {PersistenceName}; discarding corrupt payload.", PersistenceName);
            throw;
        }
    }

    public override void PostDeserialize()
    {
        base.PostDeserialize();
        QuestObjectiveRegistry.EnsureInitialized();

        if (_profiles.Count == 0)
        {
            return;
        }

        var currentWindow = RadiantQuestGenerator.GetCurrentWindowId(Core.Now);
        using var staleSerials = PooledRefList<Serial>.Create();

        foreach (var (serial, profile) in _profiles)
        {
            var entity = World.FindMobile(serial);
            if (entity is not PlayerMobile { Deleted: false } player ||
                AssemblyHandler.GetTypeHash(player.GetType()) != profile.TypeHash ||
                player.Created.Ticks != profile.CreatedTicks)
            {
                staleSerials.Add(serial);
                continue;
            }

            // Prune active quests whose definitions no longer exist in registry.
            for (var i = profile.ActiveQuests.Count - 1; i >= 0; i--)
            {
                var inst = profile.ActiveQuests[i];
                if (inst.ResolveDefinition() == null)
                {
                    profile.ActiveQuests.RemoveAt(i);
                }
            }

            // Prune tracked quest IDs not in active quests.
            for (var i = profile.TrackedQuestIds.Count - 1; i >= 0; i--)
            {
                if (profile.FindActiveQuest(profile.TrackedQuestIds[i]) == null)
                {
                    profile.TrackedQuestIds.RemoveAt(i);
                }
            }

            // Prune stale radiant window claims older than previous window.
            if (profile.RadiantNpcWindowClaims.Count > 0)
            {
                using var staleClaims = PooledRefList<ulong>.Create();
                foreach (var (key, win) in profile.RadiantNpcWindowClaims)
                {
                    if (win < currentWindow - 1)
                    {
                        staleClaims.Add(key);
                    }
                }

                for (var i = 0; i < staleClaims.Count; i++)
                {
                    profile.RadiantNpcWindowClaims.Remove(staleClaims[i]);
                }
            }

            profile.RebuildFastFlags();
            BritanniaQuestEscortService.RebuildActiveEscortFromProfile(player, profile);
        }

        for (var i = 0; i < staleSerials.Count; i++)
        {
            _profiles.Remove(staleSerials[i]);
        }

        if (staleSerials.Count > 0)
        {
            _logger.Information(
                "Pruned {Count} orphaned player quest profiles from {PersistenceName}.",
                staleSerials.Count,
                PersistenceName
            );
        }
    }

    private static void WriteQuestInstance(IGenericWriter writer, QuestInstance inst)
    {
        writer.Write(inst.QuestId ?? string.Empty);
        writer.Write((byte)inst.Status);
        writer.Write(inst.AcceptedUtc);
        writer.Write(inst.ExpiresUtc.HasValue);
        if (inst.ExpiresUtc.HasValue)
        {
            writer.Write(inst.ExpiresUtc.Value);
        }

        writer.Write((uint)inst.ActiveModifiers);
        writer.WriteEncodedInt(inst.SelectedChoiceIndex);
        writer.Write(inst.IsRadiant && inst.RadiantSpec.HasValue);
        if (inst.IsRadiant && inst.RadiantSpec.HasValue)
        {
            inst.RadiantSpec.Value.Serialize(writer);
        }

        writer.WriteEncodedInt(inst.Objectives.Count);
        for (var i = 0; i < inst.Objectives.Count; i++)
        {
            var prog = inst.Objectives[i];
            writer.Write(prog.KindKey ?? string.Empty);
            writer.Write(prog.ObjectiveId ?? string.Empty);
            writer.WriteEncodedInt(prog.CurrentCount);
            writer.Write(prog.IsCompleted);
            writer.Write(prog.IsFailed);
            writer.Write(prog.FailureReason ?? string.Empty);
            prog.SerializeState(writer);
        }
    }

    private static QuestInstance ReadQuestInstance(IGenericReader reader, int version)
    {
        var questId = reader.ReadString() ?? string.Empty;
        var status = (QuestStatus)reader.ReadByte();
        var acceptedUtc = reader.ReadDateTime();
        var hasExpires = reader.ReadBool();
        DateTime? expiresUtc = hasExpires ? reader.ReadDateTime() : null;
        var modifiers = (QuestModifierFlags)reader.ReadUInt();
        var choiceIndex = reader.ReadEncodedInt();
        var isRadiant = reader.ReadBool();
        RadiantSpec? radiantSpec = isRadiant ? RadiantSpec.Deserialize(reader) : null;

        var objCount = reader.ReadEncodedInt();
        var objectives = new List<QuestObjectiveProgress>(Math.Max(0, objCount));
        for (var i = 0; i < objCount; i++)
        {
            var kindKey = reader.ReadString() ?? string.Empty;
            var objId = reader.ReadString() ?? string.Empty;
            var currentCount = reader.ReadEncodedInt();
            var isCompleted = reader.ReadBool();
            var isFailed = reader.ReadBool();
            var failureReason = reader.ReadString();

            var progress = QuestObjectiveRegistry.DeserializeProgress(kindKey, objId, reader, version);
            if (progress != null)
            {
                progress.CurrentCount = currentCount;
                progress.IsCompleted = isCompleted;
                progress.IsFailed = isFailed;
                progress.FailureReason = string.IsNullOrEmpty(failureReason) ? null : failureReason;
                objectives.Add(progress);
            }
        }

        return new QuestInstance(
            questId,
            status,
            acceptedUtc,
            expiresUtc,
            modifiers,
            choiceIndex,
            isRadiant,
            radiantSpec,
            objectives
        );
    }

    internal static void ClearAllForTesting()
    {
        _profiles.Clear();
    }

    internal static int ProfileCountForTesting => _profiles.Count;

    internal static void InjectRawProfileForTesting(Serial serial, PlayerQuestProfile profile)
    {
        _profiles[serial] = profile;
    }
}
