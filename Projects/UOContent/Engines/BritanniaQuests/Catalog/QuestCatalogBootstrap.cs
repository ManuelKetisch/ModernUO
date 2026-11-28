using Server.Logging;

namespace Server.Engines.BritanniaQuests;

public static class QuestCatalogBootstrap
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(QuestCatalogBootstrap));
    private static bool _registered;

    public static void Configure()
    {
        RegisterAll();
    }

    public static void RegisterAll(bool force = false)
    {
        if (_registered && !force)
        {
            return;
        }

        if (force)
        {
            QuestRegistry.ClearForTesting();
        }

        UoexClassicQuests.RegisterAll();
        StoryChainQuestsA.RegisterAll();
        StoryChainQuestsB.RegisterAll();
        RadiantTemplatesCatalog.RegisterAll();

        _registered = true;

        _logger.Information(
            "Registered Britannia Quest catalog: {QuestCount} handcrafted quests, {RadiantCount} radiant templates, {GiverCount} world givers, {InspectableCount} inspectables.",
            QuestRegistry.QuestCount,
            QuestRegistry.RadiantTemplateCount,
            QuestRegistry.AllGiverPlacements.Count,
            QuestRegistry.AllInspectablePlacements.Count
        );
    }
}
