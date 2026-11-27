using System;
using ModernUO.CodeGeneratedEvents;

namespace Server.Mobiles;

// Hosts BaseCreature's generated events: two generators cannot both emit [GeneratedCode] on one type (CS0579).
public static partial class CreatureEvents
{
    /// <summary>
    /// Raised whenever a creature's <see cref="BaseCreature.ControlMaster"/> changes via
    /// <see cref="BaseCreature.SetControlMaster"/> (tame, transfer, release, or deletion):
    /// <c>(pet, oldMaster, newMaster)</c>.
    /// </summary>
    public static event Action<BaseCreature, Mobile, Mobile> ControlMasterChangedEvent;

    [GeneratedEvent(nameof(CreatureDeathEvent))]
    public static partial void CreatureDeathEvent(BaseCreature bc);

    [GeneratedEvent(nameof(CreatureDeletedEvent))]
    public static partial void CreatureDeletedEvent(BaseCreature bc);

    internal static void InvokeControlMasterChanged(BaseCreature pet, Mobile oldMaster, Mobile newMaster) =>
        ControlMasterChangedEvent?.Invoke(pet, oldMaster, newMaster);
}
