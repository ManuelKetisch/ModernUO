using System;

namespace Server.Engines.BritanniaQuests;

public readonly record struct ScaledQuestPayout(
    int Gold,
    int Tokens,
    int BritanniaDollars,
    int Renown,
    double ModifierMultiplier,
    double RenownMultiplier
);

public static class QuestRewardCurves
{
    public const int DefaultMaxSingleTurnInBd = 250;
    public const double MaxModifierMultiplier = 2.50;
    public const int MaxRenownRank = 10;

    private static readonly int[] _renownThresholds =
    [
        0,     // Rank 0
        250,   // Rank 1
        600,   // Rank 2
        1100,  // Rank 3
        1800,  // Rank 4
        2700,  // Rank 5
        3800,  // Rank 6
        5200,  // Rank 7
        6900,  // Rank 8
        9000,  // Rank 9
        11500  // Rank 10
    ];

    public static double BdScalar { get; set; } = 1.0;
    public static double TokenScalar { get; set; } = 1.0;
    public static double GoldScalar { get; set; } = 1.0;
    public static int MaxSingleTurnInBd { get; set; } = DefaultMaxSingleTurnInBd;

    public static void Configure()
    {
        BdScalar = Math.Clamp(ServerConfiguration.GetSetting("britanniaQuests.bdScalar", 1.0), 0.1, 5.0);
        TokenScalar = Math.Clamp(ServerConfiguration.GetSetting("britanniaQuests.tokenScalar", 1.0), 0.1, 5.0);
        GoldScalar = Math.Clamp(ServerConfiguration.GetSetting("britanniaQuests.goldScalar", 1.0), 0.1, 5.0);
        MaxSingleTurnInBd = Math.Clamp(
            ServerConfiguration.GetSetting("britanniaQuests.maxSingleTurnInBd", DefaultMaxSingleTurnInBd),
            25,
            1000
        );
    }

    public static (int Gold, int Tokens, int Bd, int Renown) GetRadiantBase(QuestTier tier) => tier switch
    {
        QuestTier.Novice     => (2000, 500, 3, 50),
        QuestTier.Journeyman => (5500, 1400, 7, 100),
        QuestTier.Veteran    => (12000, 3200, 15, 175),
        QuestTier.Master     => (24000, 6500, 30, 300),
        QuestTier.Legendary  => (45000, 13000, 60, 500),
        _                    => (2000, 500, 3, 50)
    };

    public static TimeSpan GetDefaultTimedTrialLimit(QuestTier tier) => tier switch
    {
        QuestTier.Novice     => TimeSpan.FromMinutes(15),
        QuestTier.Journeyman => TimeSpan.FromMinutes(15),
        QuestTier.Veteran    => TimeSpan.FromMinutes(25),
        QuestTier.Master     => TimeSpan.FromMinutes(35),
        QuestTier.Legendary  => TimeSpan.FromMinutes(45),
        _                    => TimeSpan.FromMinutes(20)
    };

    public static double ComputeModifierMultiplier(QuestModifierFlags flags)
    {
        var mult = 1.0;

        if ((flags & QuestModifierFlags.TimedTrial) != 0)
        {
            mult += 0.25;
        }

        if ((flags & QuestModifierFlags.ParagonSurge) != 0)
        {
            mult += 0.35;
        }

        if ((flags & QuestModifierFlags.Unassisted) != 0)
        {
            mult += 0.30;
        }

        if ((flags & QuestModifierFlags.Relentless) != 0)
        {
            mult += 0.40;
        }

        if ((flags & QuestModifierFlags.IronmanCraft) != 0)
        {
            mult += 0.25;
        }

        if ((flags & QuestModifierFlags.NoFastTravel) != 0)
        {
            mult += 0.25;
        }

        return Math.Min(MaxModifierMultiplier, mult);
    }

    public static int GetRenownRank(int renownPoints)
    {
        if (renownPoints <= 0)
        {
            return 0;
        }

        for (var i = _renownThresholds.Length - 1; i >= 0; i--)
        {
            if (renownPoints >= _renownThresholds[i])
            {
                return i;
            }
        }

        return 0;
    }

    public static int GetThresholdForRank(int rank) =>
        _renownThresholds[Math.Clamp(rank, 0, MaxRenownRank)];

    public static double GetRenownPayoutMultiplier(int renownRank) =>
        1.0 + Math.Clamp(renownRank, 0, MaxRenownRank) * 0.025;

    public static string GetFactionDisplayName(QuestFactionId faction) => faction switch
    {
        QuestFactionId.OrderOfTrinsic  => "Order of Trinsic",
        QuestFactionId.DelversLeague   => "Delvers' League",
        QuestFactionId.ArtisansGuild   => "Artisans' Guild",
        QuestFactionId.WildsWardens    => "Wilds Wardens",
        QuestFactionId.ArcaneCircle    => "Arcane Circle",
        QuestFactionId.ShadowSyndicate => "Shadow Syndicate",
        _                              => "Britannia"
    };

    public static string GetFactionRankTitle(QuestFactionId faction, int rank)
    {
        if (faction == QuestFactionId.None || rank <= 0)
        {
            return null;
        }

        return (faction, rank) switch
        {
            (QuestFactionId.OrderOfTrinsic, >= 10)  => "Paladin-Marshal of Britannia",
            (QuestFactionId.OrderOfTrinsic, >= 6)   => "Justicar of Trinsic",
            (QuestFactionId.OrderOfTrinsic, >= 3)   => "Warden of Trinsic",
            (QuestFactionId.DelversLeague, >= 10)   => "Abyssal Pathfinder",
            (QuestFactionId.DelversLeague, >= 6)    => "Relic Seeker",
            (QuestFactionId.DelversLeague, >= 3)    => "Delver Pathfinder",
            (QuestFactionId.ArtisansGuild, >= 10)   => "Grandmaster Forgelord",
            (QuestFactionId.ArtisansGuild, >= 6)    => "Star-Iron Artificer",
            (QuestFactionId.ArtisansGuild, >= 3)    => "Guild Masterwright",
            (QuestFactionId.WildsWardens, >= 10)    => "Apex Bio-Sovereign",
            (QuestFactionId.WildsWardens, >= 6)     => "Chimera-Tamer",
            (QuestFactionId.WildsWardens, >= 3)     => "Beast Whisperer",
            (QuestFactionId.ArcaneCircle, >= 10)    => "Archdruid-Sage",
            (QuestFactionId.ArcaneCircle, >= 6)     => "Runekeeper of the Virtues",
            (QuestFactionId.ArcaneCircle, >= 3)     => "Ley-Walker",
            (QuestFactionId.ShadowSyndicate, >= 10) => "Lord of the Black Tides",
            (QuestFactionId.ShadowSyndicate, >= 6)  => "Corsair Captain",
            (QuestFactionId.ShadowSyndicate, >= 3)  => "Syndicate Smuggler",
            _                                       => null
        };
    }

    public static ScaledQuestPayout ComputePayout(
        QuestRewardDefinition rewards,
        QuestModifierFlags activeModifiers,
        int factionRenownRank
    )
    {
        if (rewards == null)
        {
            return new ScaledQuestPayout(0, 0, 0, 0, 1.0, 1.0);
        }

        var modMult = ComputeModifierMultiplier(activeModifiers);
        var renownMult = GetRenownPayoutMultiplier(factionRenownRank);
        var combined = modMult * renownMult;

        var gold = Math.Max(0, (int)Math.Round(rewards.Gold * modMult * GoldScalar));
        var tokens = Math.Max(0, (int)Math.Round(rewards.Tokens * combined * TokenScalar));
        var rawBd = Math.Max(0, (int)Math.Round(rewards.BritanniaDollars * combined * BdScalar));
        var bd = Math.Min(MaxSingleTurnInBd, rawBd);
        var renown = Math.Max(0, (int)Math.Round(rewards.RenownAmount * modMult));

        return new ScaledQuestPayout(gold, tokens, bd, renown, modMult, renownMult);
    }
}
