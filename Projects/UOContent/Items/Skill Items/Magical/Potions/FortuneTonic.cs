using System;
using ModernUO.Serialization;
using Server.Engines.BuffIcons;
using Server.Mobiles;

namespace Server.Items;

[SerializationGenerator(0, false)]
public partial class FortuneTonic : BasePotion
{
    public const int LuckBonus = 300;

    [Constructible]
    public FortuneTonic() : base(0xF0C, PotionEffect.FortuneTonic)
    {
        Hue = 0x8A5;
    }

    public override string DefaultName => "Fortune Tonic";
    public override int LabelNumber => 1165790; // Luck Bonus

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1165789, $"{LuckBonus}"); // Luck increased by ~1_VAL~
    }

    public override bool CanDrink(Mobile from) =>
        Core.AOS && from is PlayerMobile { Alive: true } && base.CanDrink(from);

    public override void Drink(Mobile from)
    {
        if (from is not PlayerMobile player)
        {
            return;
        }

        if (player.HasFortuneTonic)
        {
            player.SendMessage("Your Fortune Tonic is still active.");
            return;
        }

        player.AddBuff(new BuffInfo(
            BuffIcon.PotionGloriousFortune,
            1165790, // Luck Bonus
            1165789, // Luck increased by ~1_VAL~
            GetBuffDuration(player, TimeSpan.FromMinutes(30)),
            LuckBonus.ToString(),
            persistAcrossRestart: true
        ));
        player.SendMessage($"Your Luck increases by {LuckBonus}.");
        PlayDrinkEffect(player);
    }
}
