using System;
using System.Collections.Generic;
using Server.Engines.Craft;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public enum QuestCategory
{
    StoryChain    = 0,
    UoexClassic   = 1,
    WorldBounty   = 2,
    DungeonEscort = 3,
    Artisan       = 4,
    Exploration   = 5,
    PinnacleBoss  = 6
}

public enum QuestTier
{
    Novice     = 1,
    Journeyman = 2,
    Veteran    = 3,
    Master     = 4,
    Legendary  = 5
}

public enum QuestRepeatability
{
    OneTime  = 0,
    Cooldown = 1,
    Daily    = 2,
    Weekly   = 3,
    Radiant  = 4
}

public enum QuestObjectiveFlow
{
    Parallel   = 0,
    Sequential = 1
}

public enum QuestFactionId
{
    None            = 0,
    OrderOfTrinsic  = 1,
    DelversLeague   = 2,
    ArtisansGuild   = 3,
    WildsWardens    = 4,
    ArcaneCircle    = 5,
    ShadowSyndicate = 6
}

public enum QuestStatus
{
    Active        = 0,
    ReadyToTurnIn = 1,
    Failed        = 2
}

[Flags]
public enum QuestModifierFlags : uint
{
    None         = 0,
    TimedTrial   = 1u << 0,
    ParagonSurge = 1u << 1,
    Unassisted   = 1u << 2,
    Relentless   = 1u << 3,
    IronmanCraft = 1u << 4,
    NoFastTravel = 1u << 5
}

public enum NpcProfession
{
    None        = 0,
    Smith       = 1,
    Tailor      = 2,
    Alchemist   = 3,
    Mage        = 4,
    Healer      = 5,
    Carpenter   = 6,
    Bowyer      = 7,
    Tinker      = 8,
    Merchant    = 9,
    Tavern      = 10,
    Beastmaster = 11,
    Mariner     = 12,
    Guard       = 13,
    Scholar     = 14
}

public readonly record struct QuestWaypoint(Point3D Location, Map Map, string RegionName, string Label);

public readonly record struct SkillRequirement(SkillName Skill, double MinValue);

public sealed record QuestPrerequisites(
    string[] RequiredCompletedQuestIds = null,
    QuestFactionId RequiredFaction = QuestFactionId.None,
    int MinRenownRank = 0,
    SkillRequirement[] RequiredSkills = null,
    int? MaxAccountAgeDays = null
);

public sealed record QuestItemReward(
    string DisplayName,
    int IconItemId,
    int IconHue,
    Func<PlayerMobile, Item> Factory
);

public sealed record QuestRewardDefinition(
    int Gold = 0,
    int Tokens = 0,
    int BritanniaDollars = 0,
    QuestFactionId RenownFaction = QuestFactionId.None,
    int RenownAmount = 0,
    QuestItemReward[] GuaranteedItems = null,
    QuestItemReward[] ChoiceItems = null,
    SkillName? PowerScrollSkill = null,
    double PowerScrollValue = 0,
    string UnlockTitle = null
);

public sealed record QuestDefinition(
    string QuestId,
    string Title,
    string Summary,
    string LoreText,
    string CompletionText,
    QuestCategory Category,
    QuestTier Tier,
    QuestRepeatability Repeatability,
    TimeSpan Cooldown,
    string GiverId,
    string TurnInGiverId,
    string ChainId,
    int ChainStage,
    string NextQuestId,
    QuestPrerequisites Prerequisites,
    QuestObjectiveDefinition[] Objectives,
    QuestRewardDefinition Rewards,
    QuestObjectiveFlow ObjectiveFlow = QuestObjectiveFlow.Parallel,
    QuestModifierFlags AllowedModifiers = QuestModifierFlags.None,
    TimeSpan? TimedTrialLimit = null,
    bool AutoCompleteOnObjectivesDone = false
);

public sealed record QuestGiverPlacement(
    string GiverId,
    string Name,
    string Title,
    Point3D Location,
    Map Map,
    QuestFactionId Faction,
    bool Female = false,
    int Hue = 0x83EA,
    int OutfitPreset = 0
);

public sealed record QuestInspectablePlacement(
    string InteractObjectKey,
    string Name,
    int ItemId,
    int Hue,
    Point3D Location,
    Map Map,
    string InspectMessage
);

public abstract record QuestObjectiveDefinition(
    string ObjectiveId,
    string KindKey,
    string Description,
    int TargetCount,
    QuestWaypoint? Waypoint = null,
    bool IsOptional = false
);

public sealed record KillObjectiveDefinition(
    string ObjectiveId,
    string Description,
    int TargetCount,
    Type[] TargetTypes,
    bool IncludeSubclasses = true,
    string[] DataDrivenIds = null,
    int MinFame = 0,
    bool RequireParagon = false,
    string RequiredRegion = null,
    Map RequiredMap = null,
    QuestWaypoint? Waypoint = null,
    bool IsOptional = false
) : QuestObjectiveDefinition(ObjectiveId, ObjectiveKinds.Kill, Description, TargetCount, Waypoint, IsOptional);

public sealed record FetchObjectiveDefinition(
    string ObjectiveId,
    string Description,
    int TargetCount,
    Type ItemType = null,
    bool IsMobQuestDrop = false,
    Type[] DropSourceMobTypes = null,
    string DropRegion = null,
    Map DropMap = null,
    double DropChance = 1.0,
    string DropItemName = null,
    int DropItemId = 0x0E76,
    int DropHue = 0,
    bool DirectToBackpack = true,
    bool ConsumeOnTurnIn = true,
    QuestWaypoint? Waypoint = null,
    bool IsOptional = false
) : QuestObjectiveDefinition(ObjectiveId, ObjectiveKinds.Fetch, Description, TargetCount, Waypoint, IsOptional);

public sealed record ExploreVisitObjectiveDefinition(
    string ObjectiveId,
    string Description,
    Point3D TargetLocation,
    Map TargetMap,
    int Radius = 8,
    int ZTolerance = 25,
    string TargetRegion = null,
    bool RequireInteractObject = false,
    string InteractObjectKey = null,
    QuestWaypoint? Waypoint = null,
    bool IsOptional = false
) : QuestObjectiveDefinition(
    ObjectiveId,
    ObjectiveKinds.Explore,
    Description,
    1,
    Waypoint ?? new QuestWaypoint(TargetLocation, TargetMap, TargetRegion ?? string.Empty, Description),
    IsOptional
);

public sealed record CraftDeliverObjectiveDefinition(
    string ObjectiveId,
    string Description,
    int TargetCount,
    Type ItemType,
    bool RequirePlayerConstructed = true,
    bool RequireExceptional = false,
    CraftResource? RequiredResource = null,
    CraftResource[] AllowedResources = null,
    bool MustCraftWhileActive = false,
    bool ConsumeOnTurnIn = true,
    QuestWaypoint? Waypoint = null,
    bool IsOptional = false
) : QuestObjectiveDefinition(ObjectiveId, ObjectiveKinds.CraftDeliver, Description, TargetCount, Waypoint, IsOptional);

public sealed record DungeonRescueEscortObjectiveDefinition(
    string ObjectiveId,
    string Description,
    string CaptiveName,
    string CaptiveTitle,
    Point3D CaptiveSpawn,
    Map DungeonMap,
    string DungeonRegion,
    string[] AllowedDungeonRegions,
    Point3D ExitZoneCenter,
    int ExitZoneRadius = 10,
    string ExitRegion = null,
    int CaptiveHits = 500,
    int CaptiveOutfitPreset = 0,
    int MaxAbandonDistance = 24,
    int AbandonGraceSeconds = 45,
    QuestWaypoint? Waypoint = null,
    bool IsOptional = false
) : QuestObjectiveDefinition(
    ObjectiveId,
    ObjectiveKinds.DungeonRescueEscort,
    Description,
    1,
    Waypoint ?? new QuestWaypoint(CaptiveSpawn, DungeonMap, DungeonRegion ?? string.Empty, $"Rescue {CaptiveName}"),
    IsOptional
);

public sealed record DeliverParcelObjectiveDefinition(
    string ObjectiveId,
    string Description,
    string ParcelName,
    int ParcelItemId,
    int ParcelHue,
    Type RecipientNpcType = null,
    string RecipientName = null,
    string RecipientRegion = null,
    string RecipientGiverId = null,
    bool AllowVendorSellTurnIn = false,
    bool RequireNoFastTravel = false,
    QuestWaypoint? Waypoint = null,
    bool IsOptional = false
) : QuestObjectiveDefinition(ObjectiveId, ObjectiveKinds.DeliverParcel, Description, 1, Waypoint, IsOptional);

public sealed record BossSlayObjectiveDefinition(
    string ObjectiveId,
    string Description,
    int TargetCount,
    Type[] BossTypes,
    string DataDrivenBossId = null,
    string CustomBossName = null,
    Point3D? SpawnLocation = null,
    Map SpawnMap = null,
    string RequiredRegion = null,
    bool SpawnOnApproach = false,
    double BonusHitsScalar = 1.0,
    bool RequireParagon = false,
    QuestWaypoint? Waypoint = null,
    bool IsOptional = false
) : QuestObjectiveDefinition(
    ObjectiveId,
    ObjectiveKinds.BossSlay,
    Description,
    TargetCount,
    Waypoint ?? (SpawnLocation.HasValue && SpawnMap != null
        ? new QuestWaypoint(SpawnLocation.Value, SpawnMap, RequiredRegion ?? string.Empty, CustomBossName ?? Description)
        : null),
    IsOptional
);

public static class ObjectiveKinds
{
    public const string Kill = "kill";
    public const string Fetch = "fetch";
    public const string Explore = "explore";
    public const string CraftDeliver = "craft";
    public const string DungeonRescueEscort = "rescue_escort";
    public const string DeliverParcel = "deliver_parcel";
    public const string BossSlay = "boss_slay";
}

public abstract class QuestObjectiveProgress
{
    protected QuestObjectiveProgress(string objectiveId, string kindKey)
    {
        ObjectiveId = objectiveId ?? string.Empty;
        KindKey = kindKey ?? string.Empty;
    }

    public string ObjectiveId { get; }
    public string KindKey { get; }
    public int CurrentCount { get; set; }
    public bool IsCompleted { get; set; }
    public bool IsFailed { get; set; }
    public string FailureReason { get; set; }

    public abstract void SerializeState(IGenericWriter writer);
    public abstract void DeserializeState(IGenericReader reader, int version);

    public virtual string FormatHudSummary(QuestObjectiveDefinition def)
    {
        if (def == null)
        {
            return $"{ObjectiveId}: {CurrentCount}";
        }

        if (IsFailed)
        {
            return $"{def.Description} [FAILED]";
        }

        if (IsCompleted)
        {
            return $"{def.Description} [Done]";
        }

        return def.TargetCount > 1
            ? $"{def.Description}: {CurrentCount}/{def.TargetCount}"
            : def.Description;
    }
}

public interface IQuestObjectiveHandler
{
    string KindKey { get; }

    QuestObjectiveProgress CreateProgress(QuestObjectiveDefinition definition);
    QuestObjectiveProgress DeserializeProgress(string objectiveId, IGenericReader reader, int version);

    void OnAccepted(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    bool OnMobKilled(PlayerMobile pm, BaseCreature victim, Container corpse, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    bool OnCraftCompleted(PlayerMobile pm, Item crafted, CraftSystem system, int endQuality, CraftResource resource, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    bool OnPlayerMoved(PlayerMobile pm, Point3D oldLoc, Map oldMap, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    bool OnItemUsedOrInspected(PlayerMobile pm, Item item, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    bool OnInventoryChanged(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    bool OnNpcInteraction(PlayerMobile pm, Mobile npc, bool isVendorSell, Item soldItem, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    bool OnPlayerDeath(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    void OnAbandonedOrFailed(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
    bool CanComplete(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress, out string reason);
    void ConsumeOnTurnIn(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress);
}

public abstract class QuestObjectiveHandlerBase<TDef, TProg> : IQuestObjectiveHandler
    where TDef : QuestObjectiveDefinition
    where TProg : QuestObjectiveProgress
{
    public abstract string KindKey { get; }

    public QuestObjectiveProgress CreateProgress(QuestObjectiveDefinition definition) =>
        CreateTypedProgress((TDef)definition);

    public QuestObjectiveProgress DeserializeProgress(string objectiveId, IGenericReader reader, int version)
    {
        var progress = CreateEmptyProgress(objectiveId);
        progress.DeserializeState(reader, version);
        return progress;
    }

    protected abstract TProg CreateTypedProgress(TDef definition);
    protected abstract TProg CreateEmptyProgress(string objectiveId);

    public void OnAccepted(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress)
    {
        if (def is TDef typedDef && progress is TProg typedProg)
        {
            OnAccepted(pm, instance, typedDef, typedProg);
        }
    }

    public bool OnMobKilled(PlayerMobile pm, BaseCreature victim, Container corpse, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress) =>
        def is TDef typedDef && progress is TProg typedProg && OnMobKilled(pm, victim, corpse, instance, typedDef, typedProg);

    public bool OnCraftCompleted(PlayerMobile pm, Item crafted, CraftSystem system, int endQuality, CraftResource resource, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress) =>
        def is TDef typedDef && progress is TProg typedProg && OnCraftCompleted(pm, crafted, system, endQuality, resource, instance, typedDef, typedProg);

    public bool OnPlayerMoved(PlayerMobile pm, Point3D oldLoc, Map oldMap, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress) =>
        def is TDef typedDef && progress is TProg typedProg && OnPlayerMoved(pm, oldLoc, oldMap, instance, typedDef, typedProg);

    public bool OnItemUsedOrInspected(PlayerMobile pm, Item item, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress) =>
        def is TDef typedDef && progress is TProg typedProg && OnItemUsedOrInspected(pm, item, instance, typedDef, typedProg);

    public bool OnInventoryChanged(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress) =>
        def is TDef typedDef && progress is TProg typedProg && OnInventoryChanged(pm, instance, typedDef, typedProg);

    public bool OnNpcInteraction(PlayerMobile pm, Mobile npc, bool isVendorSell, Item soldItem, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress) =>
        def is TDef typedDef && progress is TProg typedProg && OnNpcInteraction(pm, npc, isVendorSell, soldItem, instance, typedDef, typedProg);

    public bool OnPlayerDeath(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress) =>
        def is TDef typedDef && progress is TProg typedProg && OnPlayerDeath(pm, instance, typedDef, typedProg);

    public void OnAbandonedOrFailed(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress)
    {
        if (def is TDef typedDef && progress is TProg typedProg)
        {
            OnAbandonedOrFailed(pm, instance, typedDef, typedProg);
        }
    }

    public bool CanComplete(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress, out string reason)
    {
        if (def is TDef typedDef && progress is TProg typedProg)
        {
            return CanComplete(pm, instance, typedDef, typedProg, out reason);
        }

        reason = "Invalid objective state.";
        return false;
    }

    public void ConsumeOnTurnIn(PlayerMobile pm, QuestInstance instance, QuestObjectiveDefinition def, QuestObjectiveProgress progress)
    {
        if (def is TDef typedDef && progress is TProg typedProg)
        {
            ConsumeOnTurnIn(pm, instance, typedDef, typedProg);
        }
    }

    protected virtual void OnAccepted(PlayerMobile pm, QuestInstance instance, TDef def, TProg progress)
    {
    }

    protected virtual bool OnMobKilled(PlayerMobile pm, BaseCreature victim, Container corpse, QuestInstance instance, TDef def, TProg progress) => false;

    protected virtual bool OnCraftCompleted(PlayerMobile pm, Item crafted, CraftSystem system, int endQuality, CraftResource resource, QuestInstance instance, TDef def, TProg progress) => false;

    protected virtual bool OnPlayerMoved(PlayerMobile pm, Point3D oldLoc, Map oldMap, QuestInstance instance, TDef def, TProg progress) => false;

    protected virtual bool OnItemUsedOrInspected(PlayerMobile pm, Item item, QuestInstance instance, TDef def, TProg progress) => false;

    protected virtual bool OnInventoryChanged(PlayerMobile pm, QuestInstance instance, TDef def, TProg progress) => false;

    protected virtual bool OnNpcInteraction(PlayerMobile pm, Mobile npc, bool isVendorSell, Item soldItem, QuestInstance instance, TDef def, TProg progress) => false;

    protected virtual bool OnPlayerDeath(PlayerMobile pm, QuestInstance instance, TDef def, TProg progress) => false;

    protected virtual void OnAbandonedOrFailed(PlayerMobile pm, QuestInstance instance, TDef def, TProg progress)
    {
    }

    protected virtual bool CanComplete(PlayerMobile pm, QuestInstance instance, TDef def, TProg progress, out string reason)
    {
        if (progress.IsFailed)
        {
            reason = progress.FailureReason ?? "This objective has failed.";
            return false;
        }

        if (!progress.IsCompleted)
        {
            reason = $"Incomplete objective: {def.Description}.";
            return false;
        }

        reason = null;
        return true;
    }

    protected virtual void ConsumeOnTurnIn(PlayerMobile pm, QuestInstance instance, TDef def, TProg progress)
    {
    }
}

public readonly record struct RadiantSpec(
    string TemplateId,
    int Seed,
    QuestTier Tier,
    NpcProfession Profession,
    Serial GiverSerial,
    string GiverName,
    long WindowId
)
{
    public string BuildQuestId() => $"radiant:{TemplateId}:{WindowId}:{Seed:X8}";

    public void Serialize(IGenericWriter writer)
    {
        writer.Write(TemplateId ?? string.Empty);
        writer.Write(Seed);
        writer.Write((byte)Tier);
        writer.Write((byte)Profession);
        writer.Write(GiverSerial);
        writer.Write(GiverName ?? string.Empty);
        writer.Write(WindowId);
    }

    public static RadiantSpec Deserialize(IGenericReader reader)
    {
        var templateId = reader.ReadString() ?? string.Empty;
        var seed = reader.ReadInt();
        var tier = (QuestTier)reader.ReadByte();
        var profession = (NpcProfession)reader.ReadByte();
        var giverSerial = reader.ReadSerial();
        var giverName = reader.ReadString() ?? string.Empty;
        var windowId = reader.ReadLong();

        return new RadiantSpec(templateId, seed, tier, profession, giverSerial, giverName, windowId);
    }
}

public sealed record RadiantQuestTemplate(
    string TemplateId,
    NpcProfession[] Professions,
    QuestTier MinTier,
    QuestTier MaxTier,
    QuestCategory Category,
    QuestFactionId Faction,
    QuestModifierFlags AllowedModifiers,
    Func<RadiantSpec, QuestDefinition> Materializer,
    bool BoardEligible = true
);
