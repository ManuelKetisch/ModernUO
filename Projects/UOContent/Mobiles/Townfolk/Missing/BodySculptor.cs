using ModernUO.Serialization;
using Server.Items;

namespace Server.Mobiles;

[SerializationGenerator(0, false)]
public partial class BodySculptor : BaseCreature
{
    [Constructible]
    public BodySculptor() : base(AIType.AI_Animal, FightMode.None)
    {
        InitStats(31, 41, 51);
        SetSpeed(0.2, 0.4);
        SpeechHue = Utility.RandomDyedHue();
        Title = "the body sculptor";
        Hue = Race.Human.RandomSkinHue();

        if (Female = Utility.RandomBool())
        {
            Body = 0x191;
            Name = NameList.RandomName("female");
        }
        else
        {
            Body = 0x190;
            Name = NameList.RandomName("male");
        }

        SetSkill(SkillName.Tinkering, 40.0, 70.0);
        AddItem(new Doublet(Utility.RandomNeutralHue()));
        AddItem(new LongPants(Utility.RandomNeutralHue()));
        Utility.AssignRandomHair(this);
        PackGold(100, 150);
    }

    public override bool CanTeach => true;
    public override bool ClickTitle => false;
}
