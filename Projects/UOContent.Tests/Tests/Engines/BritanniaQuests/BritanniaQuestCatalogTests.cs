using System;
using System.Collections.Generic;
using Server;
using Server.Engines.BritanniaQuests;
using Server.Items;
using Server.Mobiles;
using Server.Tests;
using Xunit;

namespace UOContent.Tests.Engines.BritanniaQuests;

[Collection("Sequential UOContent Tests")]
public sealed class BritanniaQuestCatalogTests : IDisposable
{
    private readonly MobileTestHarness _world = new();

    public BritanniaQuestCatalogTests()
    {
        QuestCatalogBootstrap.RegisterAll(force: true);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void CatalogRegistersAllSeventyNineQuestsAndTemplatesWithoutDuplicates()
    {
        Assert.Equal(38, QuestRegistry.QuestCount);
        Assert.Equal(41, QuestRegistry.RadiantTemplateCount);
        Assert.Equal(79, QuestRegistry.QuestCount + QuestRegistry.RadiantTemplateCount);

        var questIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var quest in QuestRegistry.AllQuests)
        {
            Assert.True(questIds.Add(quest.QuestId), $"Duplicate QuestId: {quest.QuestId}");
        }

        var templateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var template in QuestRegistry.AllRadiantTemplates)
        {
            Assert.True(templateIds.Add(template.TemplateId), $"Duplicate TemplateId: {template.TemplateId}");
        }

        string[] expectedUoexIds =
        [
            "uoex_rat_apprentice",
            "uoex_dying_wish",
            "uoex_solen_warrior",
            "uoex_debras_lost_crafts",
            "uoex_crystal_freighting"
        ];

        foreach (var id in expectedUoexIds)
        {
            Assert.True(QuestRegistry.TryGetQuest(id, out var quest), $"Missing UOEX classic quest: {id}");
            Assert.Equal(QuestCategory.UoexClassic, quest.Category);
        }

        var expectedChainStages = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["chain_ashen_crown"] = 4,
            ["chain_lanterns"] = 4,
            ["chain_stariron"] = 4,
            ["chain_chimera"] = 4,
            ["chain_virtues"] = 4,
            ["chain_crimson"] = 4,
            ["chain_khaldun"] = 4,
            ["chain_trials"] = 5
        };

        var totalChainStages = 0;
        foreach (var (chainId, expectedCount) in expectedChainStages)
        {
            var chain = QuestRegistry.GetChainQuests(chainId);
            Assert.Equal(expectedCount, chain.Count);
            totalChainStages += chain.Count;
        }

        Assert.Equal(33, totalChainStages);
    }

    [Fact]
    public void AllStoryChainsFormValidAcyclicDags()
    {
        var chains = new Dictionary<string, List<QuestDefinition>>(StringComparer.OrdinalIgnoreCase);
        foreach (var quest in QuestRegistry.AllQuests)
        {
            if (string.IsNullOrWhiteSpace(quest.ChainId))
            {
                continue;
            }

            if (!chains.TryGetValue(quest.ChainId, out var list))
            {
                list = [];
                chains[quest.ChainId] = list;
            }

            list.Add(quest);
        }

        Assert.Equal(8, chains.Count);

        foreach (var (chainId, stages) in chains)
        {
            stages.Sort((a, b) => a.ChainStage.CompareTo(b.ChainStage));

            for (var i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                Assert.Equal(i + 1, stage.ChainStage);

                if (i == 0)
                {
                    Assert.True(
                        stage.Prerequisites?.RequiredCompletedQuestIds == null ||
                        stage.Prerequisites.RequiredCompletedQuestIds.Length == 0,
                        $"Chain '{chainId}' stage 1 should not require completed quests."
                    );
                }
                else
                {
                    var prev = stages[i - 1];
                    Assert.NotNull(stage.Prerequisites?.RequiredCompletedQuestIds);
                    Assert.Contains(prev.QuestId, stage.Prerequisites.RequiredCompletedQuestIds);
                }

                if (i < stages.Count - 1)
                {
                    var next = stages[i + 1];
                    Assert.Equal(next.QuestId, stage.NextQuestId);
                    Assert.True(QuestRegistry.TryGetQuest(stage.NextQuestId, out _));
                }
                else
                {
                    Assert.Null(stage.NextQuestId);
                }
            }

            // Walk NextQuestId pointers to verify zero cycles.
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var current = stages[0];
            while (current != null)
            {
                Assert.True(visited.Add(current.QuestId), $"Cycle detected in chain '{chainId}' at '{current.QuestId}'.");
                if (string.IsNullOrWhiteSpace(current.NextQuestId))
                {
                    break;
                }

                Assert.True(QuestRegistry.TryGetQuest(current.NextQuestId, out current));
            }

            Assert.Equal(stages.Count, visited.Count);
        }
    }

    [Fact]
    public void AllHandcraftedQuestsHaveValidObjectivesRewardsFactoriesAndCurves()
    {
        var player = _world.NewPlayer();
        player.MoveToWorld(new Point3D(1824, 2828, 0), Map.Trammel);
        player.AddItem(_world.TrackItem(new Backpack()));

        var sawDruidBook = false;
        var sawShovel = false;
        var sawAegis = false;
        var sawSpellKeys = false;

        foreach (var quest in QuestRegistry.AllQuests)
        {
            Assert.False(string.IsNullOrWhiteSpace(quest.Title));
            Assert.False(string.IsNullOrWhiteSpace(quest.Summary));
            Assert.False(string.IsNullOrWhiteSpace(quest.LoreText));
            Assert.False(string.IsNullOrWhiteSpace(quest.CompletionText));
            Assert.NotNull(quest.Objectives);
            Assert.NotEmpty(quest.Objectives);

            Assert.True(
                QuestRegistry.TryGetGiverPlacement(quest.GiverId, out _),
                $"Quest '{quest.QuestId}' references unknown GiverId '{quest.GiverId}'."
            );

            if (!string.IsNullOrWhiteSpace(quest.TurnInGiverId))
            {
                Assert.True(
                    QuestRegistry.TryGetGiverPlacement(quest.TurnInGiverId, out _),
                    $"Quest '{quest.QuestId}' references unknown TurnInGiverId '{quest.TurnInGiverId}'."
                );
            }

            Assert.NotNull(quest.Rewards);
            Assert.True(quest.Rewards.Gold > 0, $"Quest '{quest.QuestId}' has non-positive Gold.");
            Assert.True(quest.Rewards.Tokens > 0, $"Quest '{quest.QuestId}' has non-positive Tokens.");
            Assert.True(quest.Rewards.BritanniaDollars > 0, $"Quest '{quest.QuestId}' has non-positive BD.");
            Assert.True(quest.Rewards.RenownAmount > 0, $"Quest '{quest.QuestId}' has non-positive Renown.");

            var maxPayout = QuestRewardCurves.ComputePayout(
                quest.Rewards,
                quest.AllowedModifiers,
                QuestRewardCurves.MaxRenownRank
            );

            Assert.True(maxPayout.Gold > 0);
            Assert.True(maxPayout.Tokens > 0);
            Assert.True(maxPayout.BritanniaDollars > 0);
            Assert.True(maxPayout.BritanniaDollars <= QuestRewardCurves.MaxSingleTurnInBd);

            VerifyRewardItems(quest.QuestId, quest.Rewards.GuaranteedItems, player, ref sawDruidBook, ref sawShovel, ref sawAegis, ref sawSpellKeys);
            VerifyRewardItems(quest.QuestId, quest.Rewards.ChoiceItems, player, ref sawDruidBook, ref sawShovel, ref sawAegis, ref sawSpellKeys);

            foreach (var objective in quest.Objectives)
            {
                VerifyObjective(quest.QuestId, objective);
            }
        }

        Assert.True(sawDruidBook, "Roots of the Eight Virtues finale must award Server.Items.DruidSpellbook.");
        Assert.True(sawShovel, "A Dying Wish must award GravediggersShovel.");
        Assert.True(sawAegis, "The Trials of Britannia finale must award AegisOfTheTrials.");
        Assert.True(sawSpellKeys, "Debra's Lost Crafts must award TradeResourceStorage(Spellcasting).");
    }

    [Fact]
    public void AllFortyOneRadiantTemplatesCoverAllProfessionsArchetypesAndMaterializeDeterministically()
    {
        var coveredProfessions = new HashSet<NpcProfession>();
        var coveredKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var template in QuestRegistry.AllRadiantTemplates)
        {
            Assert.NotNull(template.Professions);
            Assert.NotEmpty(template.Professions);
            Assert.True(template.MinTier <= template.MaxTier);

            foreach (var profession in template.Professions)
            {
                coveredProfessions.Add(profession);
            }

            QuestTier[] tiersToCheck = template.MinTier == template.MaxTier
                ? [template.MinTier]
                : [template.MinTier, template.MaxTier];

            foreach (var tier in tiersToCheck)
            {
                var spec = new RadiantSpec(
                    template.TemplateId,
                    Seed: 0x13579BDF,
                    Tier: tier,
                    Profession: template.Professions[0],
                    GiverSerial: (Serial)0x40001234,
                    GiverName: "Test Guildmaster",
                    WindowId: 42
                );

                var first = QuestRegistry.RehydrateRadiant(in spec);
                var second = QuestRegistry.RehydrateRadiant(in spec);

                Assert.NotNull(first);
                Assert.NotNull(second);
                Assert.Equal(first.QuestId, second.QuestId);
                Assert.Equal(first.Title, second.Title);
                Assert.Equal(first.Objectives.Length, second.Objectives.Length);
                Assert.Equal(first.Rewards.Gold, second.Rewards.Gold);
                Assert.Equal(first.Rewards.Tokens, second.Rewards.Tokens);
                Assert.Equal(first.Rewards.BritanniaDollars, second.Rewards.BritanniaDollars);

                Assert.True(first.Rewards.Gold > 0);
                Assert.True(first.Rewards.Tokens > 0);
                Assert.True(first.Rewards.BritanniaDollars > 0);
                Assert.True(first.Rewards.RenownAmount > 0);

                foreach (var objective in first.Objectives)
                {
                    coveredKinds.Add(objective.KindKey);
                    VerifyObjective(first.QuestId, objective);
                }
            }
        }

        // All 14 non-None NpcProfession buckets must be covered.
        for (var i = 1; i <= 14; i++)
        {
            var profession = (NpcProfession)i;
            Assert.Contains(profession, coveredProfessions);
        }

        // All 7 objective archetypes must be covered.
        Assert.Contains(ObjectiveKinds.Kill, coveredKinds);
        Assert.Contains(ObjectiveKinds.Fetch, coveredKinds);
        Assert.Contains(ObjectiveKinds.Explore, coveredKinds);
        Assert.Contains(ObjectiveKinds.CraftDeliver, coveredKinds);
        Assert.Contains(ObjectiveKinds.DungeonRescueEscort, coveredKinds);
        Assert.Contains(ObjectiveKinds.DeliverParcel, coveredKinds);
        Assert.Contains(ObjectiveKinds.BossSlay, coveredKinds);
    }

    [Fact]
    public void WorldSpawnerPlacementsHaveValidCoordinatesAndZeroTrinsicPlazaCollisions()
    {
        var reservedTrinsicTiles = new HashSet<(int X, int Y)>
        {
            (1819, 2821),
            (1820, 2821),
            (1821, 2821),
            (1822, 2821),
            (1823, 2821),
            (1825, 2823), // White Moongate
            (1820, 2828)  // WeaponLevelExchange
        };

        var occupiedTiles = new HashSet<(Map Map, int X, int Y)>();
        var boardTowns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasTrinsicTrammelBoard = false;

        foreach (var board in QuestWorldSpawner.BoardPlacements)
        {
            AssertValidCoordinate(board.Map, board.Location, $"Board:{board.TownName}");
            boardTowns.Add(board.TownName);

            Assert.True(
                occupiedTiles.Add((board.Map, board.Location.X, board.Location.Y)),
                $"Duplicate board tile on {board.Map} at {board.Location}."
            );

            if (board.Map == Map.Trammel && board.TownName == "Trinsic")
            {
                Assert.Equal(new Point3D(1824, 2828, 0), board.Location);
                hasTrinsicTrammelBoard = true;
            }

            if (board.Map == Map.Trammel || board.Map == Map.Felucca)
            {
                Assert.DoesNotContain((board.Location.X, board.Location.Y), reservedTrinsicTiles);
            }
        }

        Assert.True(hasTrinsicTrammelBoard);
        Assert.Equal(10, boardTowns.Count);

        Assert.True(QuestRegistry.TryGetGiverPlacement("valerius_trials", out var valerius));
        Assert.Equal(new Point3D(1826, 2828, 0), valerius.Location);
        Assert.True(QuestRegistry.TryGetGiverPlacement("aldric_trinsic", out var aldric));
        Assert.Equal(new Point3D(1822, 2831, 0), aldric.Location);
        Assert.True(QuestRegistry.TryGetGiverPlacement("joe_apprentice", out var joe));
        Assert.Equal(new Point3D(1845, 2838, 0), joe.Location);

        foreach (var giver in QuestRegistry.AllGiverPlacements)
        {
            AssertValidCoordinate(giver.Map, giver.Location, $"Giver:{giver.GiverId}");
            Assert.True(
                occupiedTiles.Add((giver.Map, giver.Location.X, giver.Location.Y)),
                $"Giver '{giver.GiverId}' collides with an existing board or giver on {giver.Map} at {giver.Location}."
            );

            if (giver.Map == Map.Trammel || giver.Map == Map.Felucca)
            {
                Assert.DoesNotContain((giver.Location.X, giver.Location.Y), reservedTrinsicTiles);
            }
        }

        foreach (var inspectable in QuestRegistry.AllInspectablePlacements)
        {
            AssertValidCoordinate(inspectable.Map, inspectable.Location, $"Inspectable:{inspectable.InteractObjectKey}");
            Assert.True(inspectable.ItemId > 0);
        }
    }

    [Fact]
    public void EnsurePlacedIsIdempotentForBoardsGiversAndInspectables()
    {
        try
        {
            QuestWorldSpawner.EnsurePlaced(Map.Trammel);

            var boardsAfterFirst = CollectPlacedBoards(Map.Trammel);
            var giversAfterFirst = CollectPlacedGivers(Map.Trammel);
            var inspectablesAfterFirst = CollectPlacedInspectables(Map.Trammel);

            Assert.Equal(8, boardsAfterFirst.Count);
            Assert.Equal(13, giversAfterFirst.Count);
            Assert.Equal(4, inspectablesAfterFirst.Count);

            // Second invocation must be completely idempotent (zero duplicates).
            QuestWorldSpawner.EnsurePlaced(Map.Trammel);

            var boardsAfterSecond = CollectPlacedBoards(Map.Trammel);
            var giversAfterSecond = CollectPlacedGivers(Map.Trammel);
            var inspectablesAfterSecond = CollectPlacedInspectables(Map.Trammel);

            Assert.Equal(boardsAfterFirst.Count, boardsAfterSecond.Count);
            Assert.Equal(giversAfterFirst.Count, giversAfterSecond.Count);
            Assert.Equal(inspectablesAfterFirst.Count, inspectablesAfterSecond.Count);
        }
        finally
        {
            foreach (var board in CollectPlacedBoards(Map.Trammel))
            {
                board.Delete();
            }

            foreach (var obj in CollectPlacedInspectables(Map.Trammel))
            {
                obj.Delete();
            }

            foreach (var giver in CollectPlacedGivers(Map.Trammel))
            {
                giver.Delete();
            }
        }
    }

    private static List<BritanniaQuestBoard> CollectPlacedBoards(Map map)
    {
        var found = new List<BritanniaQuestBoard>();
        var seen = new HashSet<Serial>();
        foreach (var placement in QuestWorldSpawner.BoardPlacements)
        {
            if (placement.Map != map)
            {
                continue;
            }

            foreach (var board in map.GetItemsInRange<BritanniaQuestBoard>(placement.Location, 6))
            {
                if (!board.Deleted && seen.Add(board.Serial))
                {
                    found.Add(board);
                }
            }
        }

        return found;
    }

    private static List<BritanniaQuestGiver> CollectPlacedGivers(Map map)
    {
        var found = new List<BritanniaQuestGiver>();
        var seen = new HashSet<Serial>();
        foreach (var placement in QuestRegistry.AllGiverPlacements)
        {
            if (placement.Map != map)
            {
                continue;
            }

            foreach (var giver in map.GetMobilesInRange<BritanniaQuestGiver>(placement.Location, 12))
            {
                if (!giver.Deleted && seen.Add(giver.Serial))
                {
                    found.Add(giver);
                }
            }
        }

        return found;
    }

    private static List<QuestInspectableObject> CollectPlacedInspectables(Map map)
    {
        var found = new List<QuestInspectableObject>();
        var seen = new HashSet<Serial>();
        foreach (var placement in QuestRegistry.AllInspectablePlacements)
        {
            if (placement.Map != map)
            {
                continue;
            }

            foreach (var obj in map.GetItemsInRange<QuestInspectableObject>(placement.Location, 6))
            {
                if (!obj.Deleted && seen.Add(obj.Serial))
                {
                    found.Add(obj);
                }
            }
        }

        return found;
    }

    private static void VerifyRewardItems(
        string questId,
        QuestItemReward[] rewards,
        PlayerMobile player,
        ref bool sawDruidBook,
        ref bool sawShovel,
        ref bool sawAegis,
        ref bool sawSpellKeys
    )
    {
        if (rewards == null)
        {
            return;
        }

        foreach (var reward in rewards)
        {
            Assert.False(string.IsNullOrWhiteSpace(reward.DisplayName));
            Assert.NotNull(reward.Factory);

            var item = reward.Factory(player);
            Assert.NotNull(item);
            Assert.False(item.Deleted, $"Reward factory for '{questId}' -> '{reward.DisplayName}' returned deleted item.");

            if (questId == "chain_virtues_04" && item is DruidSpellbook)
            {
                sawDruidBook = true;
            }

            if (questId == "uoex_dying_wish" && item is GravediggersShovel)
            {
                sawShovel = true;
            }

            if (questId == "chain_trials_05" && item is AegisOfTheTrials)
            {
                sawAegis = true;
            }

            if (questId == "uoex_debras_lost_crafts" && item is TradeResourceStorage)
            {
                sawSpellKeys = true;
            }

            item.Delete();
        }
    }

    private static void VerifyObjective(string questId, QuestObjectiveDefinition objective)
    {
        Assert.False(string.IsNullOrWhiteSpace(objective.ObjectiveId));
        Assert.False(string.IsNullOrWhiteSpace(objective.Description));
        Assert.True(objective.TargetCount > 0, $"Objective '{objective.ObjectiveId}' on '{questId}' has TargetCount <= 0.");

        if (objective.Waypoint.HasValue)
        {
            AssertValidCoordinate(objective.Waypoint.Value.Map, objective.Waypoint.Value.Location, $"{questId}:{objective.ObjectiveId}");
        }

        switch (objective)
        {
            case KillObjectiveDefinition kill:
                Assert.NotNull(kill.TargetTypes);
                Assert.NotEmpty(kill.TargetTypes);
                foreach (var t in kill.TargetTypes)
                {
                    Assert.True(typeof(Mobile).IsAssignableFrom(t), $"Kill target '{t}' on '{questId}' is not a Mobile.");
                }

                break;

            case FetchObjectiveDefinition fetch:
                if (fetch.IsMobQuestDrop)
                {
                    Assert.NotNull(fetch.DropSourceMobTypes);
                    Assert.NotEmpty(fetch.DropSourceMobTypes);
                    foreach (var t in fetch.DropSourceMobTypes)
                    {
                        Assert.True(typeof(Mobile).IsAssignableFrom(t), $"Drop source '{t}' on '{questId}' is not a Mobile.");
                    }

                    Assert.True(fetch.DropChance is > 0.0 and <= 1.0);
                }
                else
                {
                    Assert.NotNull(fetch.ItemType);
                    Assert.True(typeof(Item).IsAssignableFrom(fetch.ItemType), $"Fetch item '{fetch.ItemType}' on '{questId}' is not an Item.");
                }

                break;

            case ExploreVisitObjectiveDefinition explore:
                AssertValidCoordinate(explore.TargetMap, explore.TargetLocation, $"{questId}:{explore.ObjectiveId}");
                Assert.True(explore.Radius > 0);
                if (explore.RequireInteractObject)
                {
                    Assert.True(
                        QuestRegistry.TryGetInspectablePlacement(explore.InteractObjectKey, out _),
                        $"Explore objective '{explore.ObjectiveId}' references missing inspectable '{explore.InteractObjectKey}'."
                    );
                }

                break;

            case CraftDeliverObjectiveDefinition craft:
                Assert.NotNull(craft.ItemType);
                Assert.True(typeof(Item).IsAssignableFrom(craft.ItemType), $"Craft item '{craft.ItemType}' on '{questId}' is not an Item.");
                break;

            case DungeonRescueEscortObjectiveDefinition escort:
                AssertValidCoordinate(escort.DungeonMap, escort.CaptiveSpawn, $"{questId}:spawn");
                AssertValidCoordinate(escort.DungeonMap, escort.ExitZoneCenter, $"{questId}:exit");
                Assert.True(escort.CaptiveHits > 0);
                Assert.True(escort.ExitZoneRadius > 0);
                Assert.NotEqual(escort.CaptiveSpawn, escort.ExitZoneCenter);
                break;

            case DeliverParcelObjectiveDefinition parcel:
                Assert.False(string.IsNullOrWhiteSpace(parcel.ParcelName));
                Assert.True(parcel.ParcelItemId > 0);
                if (!string.IsNullOrWhiteSpace(parcel.RecipientGiverId))
                {
                    Assert.True(
                        QuestRegistry.TryGetGiverPlacement(parcel.RecipientGiverId, out _),
                        $"Parcel objective '{parcel.ObjectiveId}' references unknown RecipientGiverId '{parcel.RecipientGiverId}'."
                    );
                }

                break;

            case BossSlayObjectiveDefinition boss:
                Assert.NotNull(boss.BossTypes);
                Assert.NotEmpty(boss.BossTypes);
                foreach (var t in boss.BossTypes)
                {
                    Assert.True(typeof(Mobile).IsAssignableFrom(t), $"Boss target '{t}' on '{questId}' is not a Mobile.");
                }

                if (boss.SpawnOnApproach)
                {
                    Assert.True(boss.SpawnLocation.HasValue);
                    AssertValidCoordinate(boss.SpawnMap, boss.SpawnLocation.Value, $"{questId}:boss_spawn");
                }

                break;
        }
    }

    private static void AssertValidCoordinate(Map map, Point3D loc, string context)
    {
        Assert.NotNull(map);
        Assert.NotEqual(Map.Internal, map);
        Assert.True(loc.X > 0 && loc.Y > 0, $"Invalid coordinate {loc} for {context}.");
        Assert.True(loc.X < map.Width && loc.Y < map.Height, $"Out-of-bounds coordinate {loc} for {context} on {map.Name}.");
    }
}
