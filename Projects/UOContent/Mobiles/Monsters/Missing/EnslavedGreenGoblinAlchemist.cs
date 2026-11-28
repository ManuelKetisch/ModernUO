using ModernUO.Serialization;

namespace Server.Mobiles;

// Minimal constructible stub restoring a spawn name with no class in this fork.
// NOT a faithful restoration: no unique AI, loot, abilities, body, or karma/fame.
[SerializationGenerator(0, false)]
public partial class EnslavedGreenGoblinAlchemist : BaseCreature
{
    [Constructible]
    public EnslavedGreenGoblinAlchemist() : base(AIType.AI_Melee, FightMode.Closest)
    {
        Body = 0x190;
        Name = "EnslavedGreenGoblinAlchemist";
        InitStats(50, 50, 50);
        SetSkill(SkillName.Wrestling, 50.0, 80.0);
        Karma = -1000;
        Fame = 500;
    }
}
