using System;
using System.Collections.Generic;
using Server.Logging;

namespace Server.Engines.BritanniaQuests;

public static class QuestObjectiveRegistry
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(QuestObjectiveRegistry));
    private static readonly Dictionary<string, IQuestObjectiveHandler> _handlers = new(StringComparer.OrdinalIgnoreCase);

    private static bool _initialized;

    public static void Configure()
    {
        EnsureInitialized();
    }

    public static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;

        Register(new KillObjectiveHandler());
        Register(new FetchObjectiveHandler());
        Register(new ExploreVisitObjectiveHandler());
        Register(new CraftDeliverObjectiveHandler());
        Register(new DungeonRescueEscortObjectiveHandler());
        Register(new DeliverParcelObjectiveHandler());
        Register(new BossSlayObjectiveHandler());
    }

    public static void Register(IQuestObjectiveHandler handler)
    {
        if (handler == null || string.IsNullOrWhiteSpace(handler.KindKey))
        {
            throw new ArgumentException("IQuestObjectiveHandler and KindKey are required.", nameof(handler));
        }

        _handlers[handler.KindKey] = handler;
    }

    public static bool TryGetHandler(string kindKey, out IQuestObjectiveHandler handler)
    {
        EnsureInitialized();

        if (string.IsNullOrWhiteSpace(kindKey))
        {
            handler = null;
            return false;
        }

        return _handlers.TryGetValue(kindKey, out handler);
    }

    public static QuestObjectiveProgress CreateProgress(QuestObjectiveDefinition definition)
    {
        EnsureInitialized();

        if (definition == null)
        {
            return null;
        }

        if (_handlers.TryGetValue(definition.KindKey, out var handler))
        {
            return handler.CreateProgress(definition);
        }

        _logger.Warning("No objective handler registered for KindKey '{KindKey}'.", definition.KindKey);
        return null;
    }

    public static QuestObjectiveProgress DeserializeProgress(
        string kindKey,
        string objectiveId,
        IGenericReader reader,
        int version
    )
    {
        EnsureInitialized();

        if (_handlers.TryGetValue(kindKey, out var handler))
        {
            return handler.DeserializeProgress(objectiveId, reader, version);
        }

        _logger.Warning("Unknown serialized objective KindKey '{KindKey}' for '{ObjectiveId}'.", kindKey, objectiveId);
        return null;
    }

    public static int HandlerCount
    {
        get
        {
            EnsureInitialized();
            return _handlers.Count;
        }
    }
}
