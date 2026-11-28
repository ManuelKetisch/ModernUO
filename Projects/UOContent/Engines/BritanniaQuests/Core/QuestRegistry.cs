using System;
using System.Collections.Generic;
using Server.Logging;

namespace Server.Engines.BritanniaQuests;

public static class QuestRegistry
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(QuestRegistry));

    private static readonly Dictionary<string, QuestDefinition> _quests = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<QuestDefinition> _orderedQuests = new();
    private static readonly Dictionary<string, List<QuestDefinition>> _byGiver = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, List<QuestDefinition>> _byChain = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, RadiantQuestTemplate> _radiantTemplates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<RadiantQuestTemplate> _orderedRadiantTemplates = new();

    private static readonly Dictionary<string, QuestGiverPlacement> _giverPlacements = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, QuestInspectablePlacement> _inspectablePlacements = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<QuestDefinition> AllQuests => _orderedQuests;
    public static IReadOnlyList<RadiantQuestTemplate> AllRadiantTemplates => _orderedRadiantTemplates;
    public static IReadOnlyCollection<QuestGiverPlacement> AllGiverPlacements => _giverPlacements.Values;
    public static IReadOnlyCollection<QuestInspectablePlacement> AllInspectablePlacements => _inspectablePlacements.Values;

    public static int QuestCount => _orderedQuests.Count;
    public static int RadiantTemplateCount => _orderedRadiantTemplates.Count;

    public static void Register(QuestDefinition quest)
    {
        if (quest == null || string.IsNullOrWhiteSpace(quest.QuestId))
        {
            throw new ArgumentException("QuestDefinition and QuestId are required.", nameof(quest));
        }

        if (_quests.ContainsKey(quest.QuestId))
        {
            _logger.Warning("Replacing duplicate Britannia quest registration '{QuestId}'.", quest.QuestId);
            RemoveExistingQuest(quest.QuestId);
        }

        _quests[quest.QuestId] = quest;
        _orderedQuests.Add(quest);

        if (!string.IsNullOrWhiteSpace(quest.GiverId))
        {
            if (!_byGiver.TryGetValue(quest.GiverId, out var giverList))
            {
                giverList = new List<QuestDefinition>();
                _byGiver[quest.GiverId] = giverList;
            }

            giverList.Add(quest);
        }

        if (!string.IsNullOrWhiteSpace(quest.ChainId))
        {
            if (!_byChain.TryGetValue(quest.ChainId, out var chainList))
            {
                chainList = new List<QuestDefinition>();
                _byChain[quest.ChainId] = chainList;
            }

            chainList.Add(quest);
        }
    }

    public static void RegisterRadiantTemplate(RadiantQuestTemplate template)
    {
        if (template == null || string.IsNullOrWhiteSpace(template.TemplateId) || template.Materializer == null)
        {
            throw new ArgumentException("RadiantQuestTemplate requires TemplateId and Materializer.", nameof(template));
        }

        if (_radiantTemplates.ContainsKey(template.TemplateId))
        {
            for (var i = _orderedRadiantTemplates.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_orderedRadiantTemplates[i].TemplateId, template.TemplateId, StringComparison.OrdinalIgnoreCase))
                {
                    _orderedRadiantTemplates.RemoveAt(i);
                }
            }
        }

        _radiantTemplates[template.TemplateId] = template;
        _orderedRadiantTemplates.Add(template);
    }

    public static void RegisterGiverPlacement(QuestGiverPlacement placement)
    {
        if (placement == null || string.IsNullOrWhiteSpace(placement.GiverId))
        {
            throw new ArgumentException("QuestGiverPlacement requires GiverId.", nameof(placement));
        }

        _giverPlacements[placement.GiverId] = placement;
    }

    public static void RegisterInspectablePlacement(QuestInspectablePlacement placement)
    {
        if (placement == null || string.IsNullOrWhiteSpace(placement.InteractObjectKey))
        {
            throw new ArgumentException("QuestInspectablePlacement requires InteractObjectKey.", nameof(placement));
        }

        _inspectablePlacements[placement.InteractObjectKey] = placement;
    }

    public static bool TryGetQuest(string questId, out QuestDefinition quest)
    {
        if (string.IsNullOrWhiteSpace(questId))
        {
            quest = null;
            return false;
        }

        return _quests.TryGetValue(questId, out quest);
    }

    public static bool TryGetRadiantTemplate(string templateId, out RadiantQuestTemplate template)
    {
        if (string.IsNullOrWhiteSpace(templateId))
        {
            template = null;
            return false;
        }

        return _radiantTemplates.TryGetValue(templateId, out template);
    }

    public static bool TryGetGiverPlacement(string giverId, out QuestGiverPlacement placement)
    {
        if (string.IsNullOrWhiteSpace(giverId))
        {
            placement = null;
            return false;
        }

        return _giverPlacements.TryGetValue(giverId, out placement);
    }

    public static bool TryGetInspectablePlacement(string interactObjectKey, out QuestInspectablePlacement placement)
    {
        if (string.IsNullOrWhiteSpace(interactObjectKey))
        {
            placement = null;
            return false;
        }

        return _inspectablePlacements.TryGetValue(interactObjectKey, out placement);
    }

    public static IReadOnlyList<QuestDefinition> GetQuestsForGiver(string giverId)
    {
        if (!string.IsNullOrWhiteSpace(giverId) && _byGiver.TryGetValue(giverId, out var list))
        {
            return list;
        }

        return Array.Empty<QuestDefinition>();
    }

    public static IReadOnlyList<QuestDefinition> GetChainQuests(string chainId)
    {
        if (!string.IsNullOrWhiteSpace(chainId) && _byChain.TryGetValue(chainId, out var list))
        {
            return list;
        }

        return Array.Empty<QuestDefinition>();
    }

    public static QuestDefinition RehydrateRadiant(in RadiantSpec spec)
    {
        if (!TryGetRadiantTemplate(spec.TemplateId, out var template))
        {
            return null;
        }

        return template.Materializer(spec);
    }

    internal static void ClearForTesting()
    {
        _quests.Clear();
        _orderedQuests.Clear();
        _byGiver.Clear();
        _byChain.Clear();
        _radiantTemplates.Clear();
        _orderedRadiantTemplates.Clear();
        _giverPlacements.Clear();
        _inspectablePlacements.Clear();
    }

    private static void RemoveExistingQuest(string questId)
    {
        if (!_quests.Remove(questId, out var existing))
        {
            return;
        }

        _orderedQuests.Remove(existing);

        if (!string.IsNullOrWhiteSpace(existing.GiverId) && _byGiver.TryGetValue(existing.GiverId, out var giverList))
        {
            giverList.Remove(existing);
        }

        if (!string.IsNullOrWhiteSpace(existing.ChainId) && _byChain.TryGetValue(existing.ChainId, out var chainList))
        {
            chainList.Remove(existing);
        }
    }
}
