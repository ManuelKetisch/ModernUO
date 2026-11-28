using System;
using System.Collections.Generic;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class NpcProfessionClassifier
{
    private static readonly Dictionary<Type, NpcProfession> _typeMap = new()
    {
        // Smith
        [typeof(Blacksmith)] = NpcProfession.Smith,
        [typeof(Armorer)] = NpcProfession.Smith,
        [typeof(Weaponsmith)] = NpcProfession.Smith,
        [typeof(IronWorker)] = NpcProfession.Smith,
        [typeof(Miner)] = NpcProfession.Smith,
        [typeof(StoneCrafter)] = NpcProfession.Smith,

        // Tailor
        [typeof(Tailor)] = NpcProfession.Tailor,
        [typeof(Weaver)] = NpcProfession.Tailor,
        [typeof(Tanner)] = NpcProfession.Tailor,
        [typeof(LeatherWorker)] = NpcProfession.Tailor,
        [typeof(Cobbler)] = NpcProfession.Tailor,
        [typeof(Furtrader)] = NpcProfession.Tailor,

        // Alchemist
        [typeof(Alchemist)] = NpcProfession.Alchemist,
        [typeof(Herbalist)] = NpcProfession.Alchemist,
        [typeof(Glassblower)] = NpcProfession.Alchemist,

        // Mage
        [typeof(Mage)] = NpcProfession.Mage,
        [typeof(HolyMage)] = NpcProfession.Mage,
        [typeof(Scribe)] = NpcProfession.Mage,
        [typeof(GolemCrafter)] = NpcProfession.Mage,
        [typeof(EscortableMage)] = NpcProfession.Mage,

        // Healer
        [typeof(Healer)] = NpcProfession.Healer,
        [typeof(WanderingHealer)] = NpcProfession.Healer,
        [typeof(PricedHealer)] = NpcProfession.Healer,
        [typeof(Monk)] = NpcProfession.Healer,

        // Carpenter
        [typeof(Carpenter)] = NpcProfession.Carpenter,
        [typeof(Architect)] = NpcProfession.Carpenter,

        // Bowyer
        [typeof(Bowyer)] = NpcProfession.Bowyer,
        [typeof(Ranger)] = NpcProfession.Bowyer,

        // Tinker
        [typeof(Tinker)] = NpcProfession.Tinker,
        [typeof(Jeweler)] = NpcProfession.Tinker,
        [typeof(Mapmaker)] = NpcProfession.Tinker,

        // Merchant
        [typeof(Provisioner)] = NpcProfession.Merchant,
        [typeof(Banker)] = NpcProfession.Merchant,
        [typeof(GypsyBanker)] = NpcProfession.Merchant,
        [typeof(Minter)] = NpcProfession.Merchant,
        [typeof(Merchant)] = NpcProfession.Merchant,
        [typeof(RealEstateBroker)] = NpcProfession.Merchant,
        [typeof(VarietyDealer)] = NpcProfession.Merchant,
        [typeof(Baker)] = NpcProfession.Merchant,
        [typeof(Butcher)] = NpcProfession.Merchant,
        [typeof(Farmer)] = NpcProfession.Merchant,
        [typeof(Miller)] = NpcProfession.Merchant,
        [typeof(Beekeeper)] = NpcProfession.Merchant,

        // Tavern
        [typeof(TavernKeeper)] = NpcProfession.Tavern,
        [typeof(InnKeeper)] = NpcProfession.Tavern,
        [typeof(Barkeeper)] = NpcProfession.Tavern,
        [typeof(Cook)] = NpcProfession.Tavern,
        [typeof(Waiter)] = NpcProfession.Tavern,
        [typeof(Bard)] = NpcProfession.Tavern,

        // Beastmaster
        [typeof(AnimalTrainer)] = NpcProfession.Beastmaster,
        [typeof(GypsyAnimalTrainer)] = NpcProfession.Beastmaster,
        [typeof(Veterinarian)] = NpcProfession.Beastmaster,
        [typeof(Rancher)] = NpcProfession.Beastmaster,

        // Mariner
        [typeof(Shipwright)] = NpcProfession.Mariner,
        [typeof(Fisherman)] = NpcProfession.Mariner,
        [typeof(HarborMaster)] = NpcProfession.Mariner,

        // Guard
        [typeof(WarriorGuard)] = NpcProfession.Guard,
        [typeof(ArcherGuard)] = NpcProfession.Guard,
        [typeof(KeeperOfChivalry)] = NpcProfession.Guard,
        [typeof(Samurai)] = NpcProfession.Guard,
        [typeof(Ninja)] = NpcProfession.Guard,

        // Scholar
        [typeof(TownCrier)] = NpcProfession.Scholar,
        [typeof(Artist)] = NpcProfession.Scholar,
        [typeof(Sculptor)] = NpcProfession.Scholar,
        [typeof(Actor)] = NpcProfession.Scholar,
        [typeof(Noble)] = NpcProfession.Scholar,
        [typeof(FortuneTeller)] = NpcProfession.Scholar,
        [typeof(Messenger)] = NpcProfession.Scholar
    };

    public static NpcProfession Classify(Mobile npc)
    {
        if (npc == null || npc.Deleted || npc.Player)
        {
            return NpcProfession.None;
        }

        if (npc is BritanniaQuestGiver or QuestCaptiveMobile or QuestRiftBoss or EvilHealer or EvilWanderingHealer)
        {
            return NpcProfession.None;
        }

        var type = npc.GetType();
        if (_typeMap.TryGetValue(type, out var exact))
        {
            return exact;
        }

        if (npc is BaseHealer)
        {
            return NpcProfession.Healer;
        }

        if (npc is BaseGuard)
        {
            return NpcProfession.Guard;
        }

        if (npc is BaseVendor)
        {
            return NpcProfession.Merchant;
        }

        return NpcProfession.None;
    }
}
