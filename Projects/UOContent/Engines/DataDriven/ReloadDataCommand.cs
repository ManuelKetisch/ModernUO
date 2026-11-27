using Server.Commands;

namespace Server.Engines.DataDriven;

public static class ReloadDataCommand
{
    public static void Initialize()
    {
        CommandSystem.Register("ReloadBritanniaData", AccessLevel.Administrator, OnCommand);
    }

    [Usage("ReloadBritanniaData")]
    [Description("Atomically reloads data-driven Britannia recipes, loot tables, and archetypes from JSON.")]
    private static void OnCommand(CommandEventArgs e)
    {
        var from = e.Mobile;
        var result = BritanniaDataCatalog.TryReload();

        if (result.Success)
        {
            from.SendMessage(
                0x35,
                $"Reloaded Britannia data catalog (gen {result.Generation}): {result.ArchetypeCount} archetypes, {result.RecipeCount} recipes, {result.LootTableCount} loot tables. Closed {result.ClosedGumps} craft gump(s)."
            );
            return;
        }

        var firstError = result.Errors.Count > 0 ? result.Errors[0] : "Unknown validation error.";
        from.SendMessage(
            0x22,
            $"Britannia data reload aborted with {result.Errors.Count} error(s); previous catalog (gen {result.Generation}) kept intact. First error: {firstError}"
        );
    }
}
