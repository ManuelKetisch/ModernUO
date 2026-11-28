using System;
using Server.Items;
using Server.Mobiles;
using Server.Regions;
using Server.Spells;

namespace Server.Engines.BritanniaQuests;

/// <summary>
/// 5-layer anti-portal dungeon rescue escort service.
/// Blocks all fast travel, moongates, public moongates, stuck-menu teleports, and non-stair pet teleports
/// while transparently allowing legitimate intra-dungeon stair teleporters.
/// </summary>
public static class BritanniaQuestEscortService
{
    public const int CaptiveApproachSpawnRange = 22;
    public const int ExitStairToleranceBuffer = 20;
    public const int MaxWarpJumpDistance = 120;

    // Single-threaded stair transition scope set exclusively by Teleporter.DoTeleport.
    private static Serial _activeStairPlayerSerial;
    private static Map _activeStairTargetMap;
    private static Point3D _activeStairTargetLoc;

    internal static bool AllowOfflineTickForTesting { get; set; }

    public static bool HasActiveEscort(Mobile m)
    {
        if (m is not PlayerMobile pm)
        {
            return false;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        return profile?.ActiveEscort != null;
    }

    public static ActiveEscortState GetActiveEscort(PlayerMobile pm) =>
        pm != null ? BritanniaQuestPersistence.FindProfile(pm)?.ActiveEscort : null;

    // LAYER 1: SpellHelper.CheckTravel (blocks Recall, Gate, Sacred Journey, Runebook, Teleport, ShadowJump, BraceletOfBinding, Druid portals)
    public static bool IsFastTravelBlocked(Mobile m, TravelCheckType type, out TextDefinition message)
    {
        message = null;
        if (m is not PlayerMobile pm)
        {
            return false;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null)
        {
            return false;
        }

        if (profile.ActiveEscort != null)
        {
            message = "You cannot use fast travel, teleportation, or portals while escorting a dungeon captive — lead them out on foot!";
            return true;
        }

        if (profile.HasActiveNoFastTravel && type is not (TravelCheckType.TeleportFrom or TravelCheckType.TeleportTo))
        {
            message = "Your active No Fast Travel contract forbids recall, gate, and mark magic.";
            return true;
        }

        return false;
    }

    // LAYER 2: Moongate.UseGate (covers Moongate, GateTravelMoongate, ConfirmationMoongate, HornOfRetreatMoongate, White Moongate)
    public static bool CanUseMoongate(Mobile m, out string message)
    {
        message = null;
        if (m is not PlayerMobile pm)
        {
            return true;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile == null)
        {
            return true;
        }

        if (profile.ActiveEscort != null)
        {
            message = "You cannot enter a moongate while escorting a dungeon captive — lead them to the dungeon exit on foot!";
            return false;
        }

        if (profile.HasActiveNoFastTravel)
        {
            message = "Your active No Fast Travel contract forbids using moongates.";
            return false;
        }

        return true;
    }

    // LAYER 3: PublicMoongate.UseGate & MoongateGump.OnResponse
    public static bool CanUsePublicMoongate(Mobile m, out string message)
    {
        return CanUseMoongate(m, out message);
    }

    // LAYER 4: PlayerMobile.CanUseStuckMenu & StuckMenu.OnResponse / TeleportTimer.OnTick
    public static bool CanUseStuckMenu(Mobile m, out string message)
    {
        message = null;
        if (m is not PlayerMobile pm)
        {
            return true;
        }

        if (HasActiveEscort(pm))
        {
            message = "You cannot use the Help Stuck teleport while escorting a dungeon captive. Abandon the escort quest first if truly trapped.";
            return false;
        }

        return true;
    }

    // LAYER 5A: BaseCreature.TeleportPets guard
    public static bool CanPetTeleportWithMaster(BaseCreature pet, Map targetMap, Point3D targetLoc)
    {
        if (pet is QuestCaptiveMobile captive)
        {
            return captive.CanTeleportWithMaster(targetMap, targetLoc);
        }

        return true;
    }

    // LAYER 5B: Intra-dungeon stair Teleporter whitelist scope
    public static bool IsInAllowedDungeonStairScope(Mobile owner, Map targetMap, Point3D targetLoc)
    {
        if (owner == null || targetMap == null)
        {
            return false;
        }

        return _activeStairPlayerSerial == owner.Serial &&
               _activeStairTargetMap == targetMap &&
               _activeStairTargetLoc == targetLoc;
    }

    public static bool CanTeleporterCarryEscort(Teleporter teleporter, Mobile m, Point3D dest, Map destMap)
    {
        if (teleporter == null || m is not PlayerMobile pm || destMap == null || destMap == Map.Internal)
        {
            return false;
        }

        var escort = GetActiveEscort(pm);
        if (escort == null)
        {
            return false;
        }

        if (escort.DungeonMap != null && destMap != escort.DungeonMap)
        {
            return false;
        }

        // Allow if destination is near the exit zone (e.g. dungeon entrance stair stepping outside).
        if (escort.ExitZoneCenter != Point3D.Zero)
        {
            var exitTolerance = Math.Max(1, escort.ExitZoneRadius) + ExitStairToleranceBuffer;
            if (Utility.InRange(dest, escort.ExitZoneCenter, exitTolerance))
            {
                return true;
            }
        }

        var destRegion = Region.Find(dest, destMap);

        // Allow if destination is inside the designated exit region.
        if (!string.IsNullOrWhiteSpace(escort.ExitRegion) &&
            QuestObjectiveHelpers.MatchesRegionName(destRegion, escort.ExitRegion))
        {
            return true;
        }

        // Allow if destination stays within the whitelisted dungeon regions (e.g. Covetous L3 -> L2 -> L1).
        if (escort.AllowedDungeonRegions is { Length: > 0 })
        {
            for (var i = 0; i < escort.AllowedDungeonRegions.Length; i++)
            {
                if (QuestObjectiveHelpers.MatchesRegionName(destRegion, escort.AllowedDungeonRegions[i]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static DungeonStairScope EnterDungeonStairScope(Teleporter teleporter, Mobile m, Point3D dest, Map destMap)
    {
        if (CanTeleporterCarryEscort(teleporter, m, dest, destMap))
        {
            var prevSerial = _activeStairPlayerSerial;
            var prevMap = _activeStairTargetMap;
            var prevLoc = _activeStairTargetLoc;

            _activeStairPlayerSerial = m.Serial;
            _activeStairTargetMap = destMap;
            _activeStairTargetLoc = dest;

            return new DungeonStairScope(true, prevSerial, prevMap, prevLoc);
        }

        return default;
    }

    public readonly struct DungeonStairScope : IDisposable
    {
        private readonly bool _active;
        private readonly Serial _prevSerial;
        private readonly Map _prevMap;
        private readonly Point3D _prevLoc;

        internal DungeonStairScope(bool active, Serial prevSerial, Map prevMap, Point3D prevLoc)
        {
            _active = active;
            _prevSerial = prevSerial;
            _prevMap = prevMap;
            _prevLoc = prevLoc;
        }

        public void Dispose()
        {
            if (_active)
            {
                _activeStairPlayerSerial = _prevSerial;
                _activeStairTargetMap = _prevMap;
                _activeStairTargetLoc = _prevLoc;
            }
        }
    }

    public static QuestCaptiveMobile TrySpawnCaptiveIfNearby(
        PlayerMobile pm,
        QuestInstance instance,
        DungeonRescueEscortObjectiveDefinition def,
        DungeonRescueEscortObjectiveProgress progress
    )
    {
        if (pm == null || pm.Deleted || def == null || progress == null || progress.IsCompleted || progress.IsFailed)
        {
            return null;
        }

        if (progress.CaptiveSerial != Serial.Zero)
        {
            var existing = World.FindMobile(progress.CaptiveSerial) as QuestCaptiveMobile;
            if (existing is { Deleted: false, Alive: true })
            {
                return existing;
            }

            progress.CaptiveSerial = Serial.Zero;
            progress.CaptiveSpawned = false;
        }

        if (def.DungeonMap == null || pm.Map != def.DungeonMap)
        {
            return null;
        }

        if (!pm.InRange(def.CaptiveSpawn, CaptiveApproachSpawnRange))
        {
            return null;
        }

        var captive = new QuestCaptiveMobile(
            pm.Serial,
            instance.QuestId,
            def.ObjectiveId,
            def.CaptiveName,
            def.CaptiveTitle,
            Math.Max(200, def.CaptiveHits),
            def.CaptiveOutfitPreset
        );

        captive.MoveToWorld(def.CaptiveSpawn, def.DungeonMap);
        progress.CaptiveSerial = captive.Serial;
        progress.CaptiveSpawned = true;

        pm.SendMessage(0x35, $"{def.CaptiveName} calls out from nearby: \"Over here! Please help me escape this dungeon!\"");
        return captive;
    }

    public static bool TryInitiateRescue(PlayerMobile pm, QuestCaptiveMobile captive)
    {
        if (pm == null || pm.Deleted || captive == null || captive.Deleted || !captive.Alive)
        {
            return false;
        }

        if (captive.OwnerSerial != pm.Serial)
        {
            pm.SendMessage(0x22, "This captive is awaiting another adventurer.");
            return false;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        var instance = profile?.FindActiveQuest(captive.QuestId);
        var def = instance?.ResolveDefinition();
        if (profile == null || instance == null || def == null || instance.Status == QuestStatus.Failed)
        {
            return false;
        }

        if (FindEscortObjective(def, instance, captive.ObjectiveId, out var escortDef, out var progress) == false)
        {
            return false;
        }

        if (progress.IsCompleted || progress.IsFailed)
        {
            return false;
        }

        if (progress.RescueInitiated)
        {
            pm.SendMessage(0x59, $"{captive.Name} is already following you toward the exit.");
            return true;
        }

        if (profile.ActiveEscort != null && !string.Equals(profile.ActiveEscort.QuestId, instance.QuestId, StringComparison.OrdinalIgnoreCase))
        {
            pm.SendMessage(0x22, "You are already escorting another captive. Complete or abandon that escort first.");
            return false;
        }

        progress.CaptiveSerial = captive.Serial;
        progress.CaptiveSpawned = true;
        progress.RescueInitiated = true;
        progress.OutOfRangeSinceUtc = null;

        captive.BeginEscortFollow(pm);

        profile.ActiveEscort = BuildEscortState(instance.QuestId, escortDef, captive.Serial);
        profile.RebuildFastFlags();

        if (escortDef.ExitZoneCenter != Point3D.Zero && escortDef.DungeonMap != null)
        {
            BritanniaQuestManager.PointQuestArrow(
                pm,
                new QuestWaypoint(
                    escortDef.ExitZoneCenter,
                    escortDef.DungeonMap,
                    escortDef.ExitRegion ?? escortDef.DungeonRegion ?? string.Empty,
                    $"Dungeon Exit ({escortDef.CaptiveName})"
                )
            );
        }

        captive.Say("Thank the Virtues! Stay close — magic portals won't carry me out. Lead me to the exit on foot!");
        pm.PlaySound(0x5B4);
        pm.SendMessage(0x35, $"Escort started: Lead {captive.Name} to the dungeon exit on foot (all portals & fast travel disabled).");
        BritanniaQuestManager.RefreshTrackerHud(pm);

        return true;
    }

    public static bool CheckExitArrival(
        PlayerMobile pm,
        QuestInstance instance,
        DungeonRescueEscortObjectiveDefinition def,
        DungeonRescueEscortObjectiveProgress progress
    )
    {
        if (pm == null || pm.Deleted || !pm.Alive || def == null || progress == null)
        {
            return false;
        }

        if (!progress.RescueInitiated || progress.IsCompleted || progress.IsFailed)
        {
            return false;
        }

        var captive = World.FindMobile(progress.CaptiveSerial) as QuestCaptiveMobile;
        if (captive == null || captive.Deleted || !captive.Alive)
        {
            return false;
        }

        if (def.DungeonMap != null && (pm.Map != def.DungeonMap || captive.Map != def.DungeonMap))
        {
            return false;
        }

        if (!IsAtExitZone(pm.Location, pm.Map, def) || !IsAtExitZone(captive.Location, captive.Map, def))
        {
            return false;
        }

        CompleteEscort(pm, instance, def, progress, captive);
        return true;
    }

    public static void EvaluateEscortTick(QuestCaptiveMobile captive)
    {
        if (captive == null || captive.Deleted || !captive.Alive || !captive.RescueInitiated)
        {
            return;
        }

        var pm = captive.Owner;
        if (pm == null || pm.Deleted)
        {
            captive.Delete();
            return;
        }

        // Pause watchdog cleanly while player is disconnected (unless test explicitly enables offline ticking).
        if (pm.NetState == null && !AllowOfflineTickForTesting)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        var instance = profile?.FindActiveQuest(captive.QuestId);
        var def = instance?.ResolveDefinition();
        if (profile == null || instance == null || def == null || instance.Status == QuestStatus.Failed)
        {
            captive.Delete();
            return;
        }

        if (!FindEscortObjective(def, instance, captive.ObjectiveId, out var escortDef, out var progress) ||
            progress.IsCompleted || progress.IsFailed)
        {
            captive.Delete();
            return;
        }

        // 1. Check exit completion first!
        if (pm.Alive && CheckExitArrival(pm, instance, escortDef, progress))
        {
            return;
        }

        // 2. Immediate fail on facet change or illicit warp (> 120 tiles away).
        if (pm.Map != captive.Map)
        {
            FailEscort(pm, profile, instance, escortDef, progress, captive, $"{escortDef.CaptiveName} was left behind when you left the facet.");
            return;
        }

        var dist = (int)pm.GetDistanceToSqrt(captive.Location);
        if (dist > MaxWarpJumpDistance)
        {
            FailEscort(pm, profile, instance, escortDef, progress, captive, $"{escortDef.CaptiveName} lost track of you across too great a distance.");
            return;
        }

        // 3. Abandon distance & grace window.
        var maxDist = Math.Max(8, escortDef.MaxAbandonDistance);
        if (dist > maxDist)
        {
            var now = Core.Now;
            if (!progress.OutOfRangeSinceUtc.HasValue)
            {
                progress.OutOfRangeSinceUtc = now;
                pm.SendMessage(0x22, $"Warning: You are moving too far from {captive.Name}! Return immediately or the escort will fail.");
                return;
            }

            var elapsed = (now - progress.OutOfRangeSinceUtc.Value).TotalSeconds;
            var grace = Math.Max(10, escortDef.AbandonGraceSeconds);

            if (elapsed >= grace)
            {
                FailEscort(pm, profile, instance, escortDef, progress, captive, $"You abandoned {escortDef.CaptiveName} in the dungeon.");
                return;
            }

            if (elapsed is >= 10 and < 12 || elapsed is >= 25 and < 27)
            {
                var remaining = Math.Max(1, (int)Math.Ceiling(grace - elapsed));
                pm.SendMessage(0x22, $"Return to {captive.Name} within {remaining}s or the rescue will fail!");
            }
        }
        else if (progress.OutOfRangeSinceUtc.HasValue)
        {
            progress.OutOfRangeSinceUtc = null;
        }

        // Keep follow command fresh so captive keeps tracking master through dungeon corners.
        if (captive.ControlOrder != OrderType.Follow || captive.ControlTarget != pm)
        {
            captive.ControlTarget = pm;
            captive.ControlOrder = OrderType.Follow;
        }
    }

    public static void OnCaptiveDied(QuestCaptiveMobile captive)
    {
        if (captive == null)
        {
            return;
        }

        var pm = captive.Owner;
        if (pm == null || pm.Deleted)
        {
            return;
        }

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        var instance = profile?.FindActiveQuest(captive.QuestId);
        var def = instance?.ResolveDefinition();
        if (profile == null || instance == null || def == null)
        {
            return;
        }

        if (!FindEscortObjective(def, instance, captive.ObjectiveId, out var escortDef, out var progress))
        {
            return;
        }

        if (progress.IsCompleted || progress.IsFailed)
        {
            return;
        }

        FailEscort(
            pm,
            profile,
            instance,
            escortDef,
            progress,
            captive,
            $"{escortDef.CaptiveName} was slain before reaching safety! Abandon and retry the rescue."
        );
    }

    public static void CleanupEscort(
        PlayerMobile pm,
        DungeonRescueEscortObjectiveProgress progress,
        bool deleteCaptive = true
    )
    {
        if (progress != null && progress.CaptiveSerial != Serial.Zero)
        {
            var captive = World.FindMobile(progress.CaptiveSerial) as QuestCaptiveMobile;
            if (captive is { Deleted: false })
            {
                captive.StopWatchdog();
                if (deleteCaptive)
                {
                    captive.Delete();
                }
            }

            progress.CaptiveSerial = Serial.Zero;
            progress.CaptiveSpawned = false;
            progress.RescueInitiated = false;
            progress.OutOfRangeSinceUtc = null;
        }

        if (pm != null)
        {
            var profile = BritanniaQuestPersistence.FindProfile(pm);
            if (profile?.ActiveEscort != null)
            {
                profile.ActiveEscort = null;
                profile.RebuildFastFlags();
            }

            BritanniaQuestManager.ClearQuestArrow(pm);
        }
    }

    public static void RebuildActiveEscortFromProfile(PlayerMobile pm, PlayerQuestProfile profile)
    {
        if (pm == null || profile == null)
        {
            return;
        }

        profile.ActiveEscort = null;

        for (var i = 0; i < profile.ActiveQuests.Count; i++)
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

            for (var j = 0; j < def.Objectives.Length; j++)
            {
                if (def.Objectives[j] is DungeonRescueEscortObjectiveDefinition escortDef &&
                    inst.FindProgress(escortDef.ObjectiveId) is DungeonRescueEscortObjectiveProgress prog &&
                    prog.RescueInitiated && !prog.IsCompleted && !prog.IsFailed)
                {
                    var captive = World.FindMobile(prog.CaptiveSerial) as QuestCaptiveMobile;
                    if (captive is { Deleted: false, Alive: true })
                    {
                        profile.ActiveEscort = BuildEscortState(inst.QuestId, escortDef, captive.Serial);
                        captive.BeginEscortFollow(pm);
                        return;
                    }

                    // Captive vanished across restart: reset to uninitiated so player can re-approach and rescue cleanly.
                    prog.CaptiveSerial = Serial.Zero;
                    prog.CaptiveSpawned = false;
                    prog.RescueInitiated = false;
                    prog.OutOfRangeSinceUtc = null;
                }
            }
        }
    }

    private static bool IsAtExitZone(Point3D loc, Map map, DungeonRescueEscortObjectiveDefinition def)
    {
        if (def.ExitZoneCenter != Point3D.Zero)
        {
            var radius = Math.Max(2, def.ExitZoneRadius);
            if (Utility.InRange(loc, def.ExitZoneCenter, radius))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(def.ExitRegion) && map != null)
        {
            var region = Region.Find(loc, map);
            if (QuestObjectiveHelpers.MatchesRegionName(region, def.ExitRegion) &&
                region is not DungeonRegion)
            {
                return true;
            }
        }

        return false;
    }

    private static void CompleteEscort(
        PlayerMobile pm,
        QuestInstance instance,
        DungeonRescueEscortObjectiveDefinition def,
        DungeonRescueEscortObjectiveProgress progress,
        QuestCaptiveMobile captive
    )
    {
        progress.CurrentCount = 1;
        progress.IsCompleted = true;
        progress.OutOfRangeSinceUtc = null;

        var profile = BritanniaQuestPersistence.FindProfile(pm);
        if (profile != null)
        {
            profile.ActiveEscort = null;
            profile.RebuildFastFlags();
        }

        BritanniaQuestManager.ClearQuestArrow(pm);

        captive.CompleteAndScheduleDespawn();
        captive.Say("We made it! Fresh air at last — I owe you my life!");
        captive.FixedParticles(0x373A, 10, 15, 5018, EffectLayer.Waist);

        pm.PlaySound(0x5B5);
        pm.SendMessage(0x35, $"Rescue complete! {def.CaptiveName} reached safety.");

        var questDef = instance.ResolveDefinition();
        if (questDef != null)
        {
            BritanniaQuestManager.EvaluateCompletion(pm, instance, questDef);
        }

        BritanniaQuestManager.RefreshTrackerHud(pm);
    }

    private static void FailEscort(
        PlayerMobile pm,
        PlayerQuestProfile profile,
        QuestInstance instance,
        DungeonRescueEscortObjectiveDefinition def,
        DungeonRescueEscortObjectiveProgress progress,
        QuestCaptiveMobile captive,
        string reason
    )
    {
        progress.IsFailed = true;
        progress.FailureReason = reason;
        progress.RescueInitiated = false;
        progress.OutOfRangeSinceUtc = null;

        profile.ActiveEscort = null;
        profile.RebuildFastFlags();

        BritanniaQuestManager.ClearQuestArrow(pm);

        if (captive is { Deleted: false })
        {
            captive.StopWatchdog();
            if (captive.Alive)
            {
                captive.Delete();
            }
        }

        BritanniaQuestManager.FailQuest(pm, instance, reason);
    }

    private static ActiveEscortState BuildEscortState(
        string questId,
        DungeonRescueEscortObjectiveDefinition def,
        Serial captiveSerial
    ) => new()
    {
        QuestId = questId,
        ObjectiveId = def.ObjectiveId,
        CaptiveSerial = captiveSerial,
        ExitZoneCenter = def.ExitZoneCenter,
        ExitZoneRadius = def.ExitZoneRadius,
        DungeonMap = def.DungeonMap,
        ExitRegion = def.ExitRegion,
        AllowedDungeonRegions = def.AllowedDungeonRegions
    };

    private static bool FindEscortObjective(
        QuestDefinition def,
        QuestInstance instance,
        string objectiveId,
        out DungeonRescueEscortObjectiveDefinition escortDef,
        out DungeonRescueEscortObjectiveProgress progress
    )
    {
        escortDef = null;
        progress = null;

        if (def?.Objectives == null)
        {
            return false;
        }

        for (var i = 0; i < def.Objectives.Length; i++)
        {
            if (def.Objectives[i] is DungeonRescueEscortObjectiveDefinition candidate &&
                string.Equals(candidate.ObjectiveId, objectiveId, StringComparison.OrdinalIgnoreCase))
            {
                escortDef = candidate;
                progress = instance.FindProgress(objectiveId) as DungeonRescueEscortObjectiveProgress;
                return progress != null;
            }
        }

        return false;
    }
}
