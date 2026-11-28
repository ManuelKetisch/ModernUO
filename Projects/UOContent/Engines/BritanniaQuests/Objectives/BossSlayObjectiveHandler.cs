using System;
using Server.Engines.DataDriven;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public sealed class BossSlayObjectiveProgress : QuestObjectiveProgress
{
    public BossSlayObjectiveProgress(string objectiveId) : base(objectiveId, ObjectiveKinds.BossSlay)
    {
    }

    public Serial SpawnedBossSerial { get; set; }

    public override void SerializeState(IGenericWriter writer)
    {
        writer.Write(SpawnedBossSerial);
    }

    public override void DeserializeState(IGenericReader reader, int version)
    {
        SpawnedBossSerial = reader.ReadSerial();
    }
}

public sealed class BossSlayObjectiveHandler : QuestObjectiveHandlerBase<BossSlayObjectiveDefinition, BossSlayObjectiveProgress>
{
    public const int ApproachSpawnRange = 22;

    public override string KindKey => ObjectiveKinds.BossSlay;

    protected override BossSlayObjectiveProgress CreateTypedProgress(BossSlayObjectiveDefinition definition) =>
        new(definition.ObjectiveId);

    protected override BossSlayObjectiveProgress CreateEmptyProgress(string objectiveId) =>
        new(objectiveId);

    protected override void OnAccepted(
        PlayerMobile pm,
        QuestInstance instance,
        BossSlayObjectiveDefinition def,
        BossSlayObjectiveProgress progress
    )
    {
        if (def.SpawnOnApproach)
        {
            TrySpawnRiftBossIfNearby(pm, instance, def, progress);
        }
    }

    protected override bool OnPlayerMoved(
        PlayerMobile pm,
        Point3D oldLoc,
        Map oldMap,
        QuestInstance instance,
        BossSlayObjectiveDefinition def,
        BossSlayObjectiveProgress progress
    )
    {
        if (!def.SpawnOnApproach || progress.IsCompleted || progress.IsFailed)
        {
            return false;
        }

        TrySpawnRiftBossIfNearby(pm, instance, def, progress);
        return false;
    }

    protected override bool OnMobKilled(
        PlayerMobile pm,
        BaseCreature victim,
        Container corpse,
        QuestInstance instance,
        BossSlayObjectiveDefinition def,
        BossSlayObjectiveProgress progress
    )
    {
        if (progress.IsCompleted || progress.IsFailed || victim == null)
        {
            return false;
        }

        if (victim.Controlled || victim.Summoned)
        {
            return false;
        }

        if (!MatchesBoss(victim, instance, def, progress))
        {
            return false;
        }

        if (instance.HasModifier(QuestModifierFlags.Unassisted) &&
            QuestObjectiveHelpers.WasAssistedByControlledPet(pm, victim))
        {
            pm.SendMessage(0x22, "Unassisted trial: boss kills assisted by pets or summons do not count.");
            return false;
        }

        if (victim.Serial == progress.SpawnedBossSerial)
        {
            progress.SpawnedBossSerial = Serial.Zero;
        }

        progress.CurrentCount++;
        if (progress.CurrentCount >= def.TargetCount)
        {
            progress.CurrentCount = def.TargetCount;
            progress.IsCompleted = true;
            pm.PlaySound(0x5B5);
            pm.SendMessage(0x35, $"Boss defeated: {def.CustomBossName ?? def.Description}!");
        }
        else
        {
            pm.PlaySound(0x5B4);
            pm.SendMessage(0x59, $"Boss progress: {def.Description} ({progress.CurrentCount}/{def.TargetCount})");
        }

        return true;
    }

    protected override void OnAbandonedOrFailed(
        PlayerMobile pm,
        QuestInstance instance,
        BossSlayObjectiveDefinition def,
        BossSlayObjectiveProgress progress
    )
    {
        if (progress.SpawnedBossSerial != Serial.Zero)
        {
            var existing = World.FindMobile(progress.SpawnedBossSerial);
            if (existing is { Deleted: false })
            {
                existing.Delete();
            }

            progress.SpawnedBossSerial = Serial.Zero;
        }
    }

    private static bool MatchesBoss(
        BaseCreature victim,
        QuestInstance instance,
        BossSlayObjectiveDefinition def,
        BossSlayObjectiveProgress progress
    )
    {
        if (progress.SpawnedBossSerial != Serial.Zero && victim.Serial == progress.SpawnedBossSerial)
        {
            return true;
        }

        if (victim is QuestRiftBoss riftBoss)
        {
            return string.Equals(riftBoss.QuestId, instance.QuestId, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(riftBoss.ObjectiveId, def.ObjectiveId, StringComparison.OrdinalIgnoreCase);
        }

        var requireParagon = def.RequireParagon || instance.HasModifier(QuestModifierFlags.ParagonSurge);
        if (requireParagon && !victim.IsParagon)
        {
            return false;
        }

        if (!QuestObjectiveHelpers.MatchesRegion(victim, def.SpawnMap, def.RequiredRegion))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(def.DataDrivenBossId))
        {
            if (victim is DataDrivenCreature dataDriven &&
                string.Equals(dataDriven.DefinitionId, def.DataDrivenBossId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (def.BossTypes is { Length: > 0 } &&
            QuestObjectiveHelpers.MatchesCreatureType(victim, def.BossTypes, true, null))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(def.CustomBossName) &&
            !string.IsNullOrWhiteSpace(victim.Name) &&
            victim.Name.Contains(def.CustomBossName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static void TrySpawnRiftBossIfNearby(
        PlayerMobile pm,
        QuestInstance instance,
        BossSlayObjectiveDefinition def,
        BossSlayObjectiveProgress progress
    )
    {
        if (pm == null || pm.Deleted || !def.SpawnLocation.HasValue || def.SpawnMap == null)
        {
            return;
        }

        if (pm.Map != def.SpawnMap || !pm.InRange(def.SpawnLocation.Value, ApproachSpawnRange))
        {
            return;
        }

        if (progress.SpawnedBossSerial != Serial.Zero)
        {
            var existing = World.FindMobile(progress.SpawnedBossSerial);
            if (existing is { Deleted: false, Alive: true })
            {
                return;
            }

            progress.SpawnedBossSerial = Serial.Zero;
        }

        var paragonSurge = def.RequireParagon || instance.HasModifier(QuestModifierFlags.ParagonSurge);
        var boss = new QuestRiftBoss(
            pm.Serial,
            instance.QuestId,
            def.ObjectiveId,
            def.CustomBossName ?? "Rift Sovereign",
            def.BonusHitsScalar,
            paragonSurge
        );

        var loc = def.SpawnLocation.Value;
        boss.MoveToWorld(loc, def.SpawnMap);
        progress.SpawnedBossSerial = boss.Serial;

        Effects.SendLocationParticles(
            EffectItem.Create(loc, def.SpawnMap, EffectItem.DefaultDuration),
            0x3709,
            10,
            30,
            5052
        );
        Effects.PlaySound(loc, def.SpawnMap, 0x208);
        pm.SendMessage(0x22, $"{boss.Name} tears through a dimensional rift nearby!");
    }
}
