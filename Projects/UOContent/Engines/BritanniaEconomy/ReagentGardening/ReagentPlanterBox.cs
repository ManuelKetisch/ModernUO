using System;
using ModernUO.Serialization;

namespace Server.Items;

/// <summary>
/// Full-featured Horticulture planter box sharing the canonical <see cref="ReagentPlanterPot"/>
/// seed/water/fertile-dirt/harvest lifecycle, with wraparound-safe tick tracking for elapsed care windows.
/// </summary>
[SerializationGenerator(0)]
public sealed partial class ReagentPlanterBox : ReagentPlanterPot
{
    private long _lastCareTick;
    private bool _careTickInitialized;

    [Constructible]
    public ReagentPlanterBox()
    {
        SeedCareTick();
    }

    public override string DefaultName => HasSeed
        ? $"{ReagentSeedCatalog.GetSpec(SeedKind).DisplayName} planter box"
        : "reagent planter box";

    [AfterDeserialization]
    private void AfterBoxDeserialization()
    {
        SeedCareTick();
    }

    private void SeedCareTick()
    {
        _lastCareTick = Core.TickCount;
        _careTickInitialized = true;
    }

    /// <summary>
    /// Wraparound-safe elapsed milliseconds since the planter box's last care tick.
    /// </summary>
    public long GetElapsedCareMilliseconds()
    {
        if (!_careTickInitialized)
        {
            SeedCareTick();
            return 0;
        }

        var elapsed = Core.TickCount - _lastCareTick;
        return elapsed < 0 ? 0 : elapsed;
    }

    public void TouchCareTick()
    {
        _lastCareTick = Core.TickCount;
        _careTickInitialized = true;
    }
}
