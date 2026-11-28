using Server.Items;
using Server.Logging;

namespace Server.Engines.BritanniaEconomy;

public static class TrinsicPlazaSpawner
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(TrinsicPlazaSpawner));

    // Trinsic Bank East Plaza (keeps (1820, 2828, 0) WeaponLevelExchange and (1824, 2828, 0) BritanniaQuestBoard clear).
    public static readonly Point3D ReagentStonePoint = new(1819, 2821, 0);
    public static readonly Point3D GoldStonePoint = new(1821, 2821, 0);
    public static readonly Point3D TokenStonePoint = new(1823, 2821, 0);
    public static readonly Point3D TrinsicMoongatePoint = new(1825, 2823, 0);
    public static readonly Point3D TrinsicReturnPoint = new(1824, 2823, 0);

    // Reserved coordinates owned by other systems (verified clear of all plaza spawns).
    public static readonly Point3D ReservedWeaponExchangePoint = new(1820, 2828, 0);
    public static readonly Point3D ReservedQuestBoardPoint = new(1824, 2828, 0);

    // Britannia Dollar Reward Room (Map.Trammel, Green Acres Sanctuary X: 5454..5474, Y: 1134..1150, Z: 0).
    public static readonly Point3D RewardRoomArrivalPoint = new(5464, 1142, 0);
    public static readonly Point3D RewardRoomReturnGatePoint = new(5464, 1148, 0);

    public static readonly (BdStoneCategory Category, Point3D Location)[] RewardRoomStones =
    [
        (BdStoneCategory.CharacterAndProgression, new Point3D(5458, 1138, 0)),
        (BdStoneCategory.EquipmentAndRelayers, new Point3D(5461, 1136, 0)),
        (BdStoneCategory.MagicBagsAndMounts, new Point3D(5464, 1135, 0)),
        (BdStoneCategory.HousingAndServices, new Point3D(5467, 1136, 0)),
        (BdStoneCategory.BritanniaOriginalsAndMilestones, new Point3D(5470, 1138, 0))
    ];

    private static readonly Point3D[] _pillarPoints =
    [
        new(5455, 1135, 0),
        new(5473, 1135, 0),
        new(5455, 1149, 0),
        new(5473, 1149, 0)
    ];

    private static readonly Point3D[] _brazierPoints =
    [
        new(5461, 1142, 0),
        new(5467, 1142, 0),
        new(5461, 1148, 0),
        new(5467, 1148, 0)
    ];

    public static void Initialize()
    {
        CommandSystem.Register("SpawnTrinsicPlaza", AccessLevel.GameMaster, OnSpawnCommand);

        if (Core.IsRunningFromXUnit)
        {
            return;
        }

        if (ServerConfiguration.GetSetting("britanniaEconomy.spawnTrinsicPlaza", true))
        {
            EnsurePlaced();
        }
    }

    [Usage("SpawnTrinsicPlaza")]
    [Description("Idempotently places the Trinsic Bank Vendor Stones, White Reward Moongate, and Britannia Dollar Reward Room.")]
    private static void OnSpawnCommand(CommandEventArgs args)
    {
        var placed = EnsurePlaced();
        args.Mobile.SendMessage(
            BritanniaDollar.DollarHue,
            $"Trinsic Bank Plaza & Britannia Dollar Reward Room verified ({placed:N0} new object(s) placed)."
        );
    }

    public static int EnsurePlaced()
    {
        var placed = 0;
        placed += EnsureTrinsicPlaza(Map.Trammel);
        placed += EnsureTrinsicPlaza(Map.Felucca);
        placed += EnsureRewardRoom(Map.Trammel);

        if (placed > 0)
        {
            _logger.Information("Placed {Count} Trinsic Bank Plaza / Britannia Reward Room objects.", placed);
        }

        return placed;
    }

    public static int EnsureTrinsicPlaza(Map map)
    {
        if (map == null || map == Map.Internal)
        {
            return 0;
        }

        var placed = 0;

        if (!HasItemInRange<ReagentVendingStone>(map, ReagentStonePoint, 3))
        {
            new ReagentVendingStone().MoveToWorld(ReagentStonePoint, map);
            placed++;
        }

        if (!HasItemInRange<GoldVendorStone>(map, GoldStonePoint, 3))
        {
            new GoldVendorStone().MoveToWorld(GoldStonePoint, map);
            placed++;
        }

        if (!HasItemInRange<TokenVendorStone>(map, TokenStonePoint, 3))
        {
            new TokenVendorStone().MoveToWorld(TokenStonePoint, map);
            placed++;
        }

        if (!HasMoongateInRange(map, TrinsicMoongatePoint, 3, false))
        {
            new BritanniaRewardMoongate(RewardRoomArrivalPoint, Map.Trammel, false)
                .MoveToWorld(TrinsicMoongatePoint, map);
            placed++;
        }

        return placed;
    }

    public static int EnsureRewardRoom(Map map)
    {
        if (map == null || map == Map.Internal)
        {
            return 0;
        }

        var placed = 0;

        // Marble sanctuary floor tiles (X: 5455..5473, Y: 1135..1149, Z: 0)
        for (var x = 5455; x <= 5473; x++)
        {
            for (var y = 1135; y <= 1149; y++)
            {
                var tilePoint = new Point3D(x, y, 0);
                if (!HasStaticAt(map, tilePoint, 0x0495))
                {
                    var tile = new Static(0x0495)
                    {
                        Name = "marble sanctuary floor",
                        Hue = 0x481
                    };
                    tile.MoveToWorld(tilePoint, map);
                    placed++;
                }
            }
        }

        // Corner marble pillars
        for (var i = 0; i < _pillarPoints.Length; i++)
        {
            var point = _pillarPoints[i];
            if (!HasStaticAt(map, point, 0x019E))
            {
                var pillar = new Static(0x019E)
                {
                    Name = "marble sanctuary pillar",
                    Hue = 0x481
                };
                pillar.MoveToWorld(point, map);
                placed++;
            }
        }

        // Glowing braziers flanking the sanctuary walkway
        for (var i = 0; i < _brazierPoints.Length; i++)
        {
            var point = _brazierPoints[i];
            if (!HasStaticAt(map, point, 0x0E31))
            {
                var brazier = new Static(0x0E31)
                {
                    Name = "sanctuary brazier",
                    Light = LightType.Circle225
                };
                brazier.MoveToWorld(point, map);
                placed++;
            }
        }

        // Welcome & Milestone info plaque
        var plaquePoint = new Point3D(5464, 1140, 0);
        if (!HasStaticAt(map, plaquePoint, 0x0BCF))
        {
            var plaque = new Static(0x0BCF)
            {
                Name = "Britannia Dollar Reward Sanctuary (Milestones: 100 BD Uni-Dye | 500 BD Bless | 1,000 BD +100 BD)",
                Hue = 0x481
            };
            plaque.MoveToWorld(plaquePoint, map);
            placed++;
        }

        // 5 Categorized White BD Stones
        for (var i = 0; i < RewardRoomStones.Length; i++)
        {
            var (category, loc) = RewardRoomStones[i];
            if (!HasBdStoneCategory(map, loc, 3, category))
            {
                new BritanniaDollarStone(category).MoveToWorld(loc, map);
                placed++;
            }
        }

        // Return White Moongate -> Trinsic Bank
        if (!HasMoongateInRange(map, RewardRoomReturnGatePoint, 3, true))
        {
            new BritanniaRewardMoongate(TrinsicReturnPoint, Map.Trammel, true)
                .MoveToWorld(RewardRoomReturnGatePoint, map);
            placed++;
        }

        return placed;
    }

    private static bool HasItemInRange<T>(Map map, Point3D center, int range) where T : Item
    {
        foreach (var item in map.GetItemsInRange<T>(center, range))
        {
            if (!item.Deleted)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasBdStoneCategory(Map map, Point3D center, int range, BdStoneCategory category)
    {
        foreach (var stone in map.GetItemsInRange<BritanniaDollarStone>(center, range))
        {
            if (!stone.Deleted && stone.Category == category)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasMoongateInRange(Map map, Point3D center, int range, bool isReturnGate)
    {
        foreach (var gate in map.GetItemsInRange<BritanniaRewardMoongate>(center, range))
        {
            if (!gate.Deleted && gate.IsReturnGate == isReturnGate)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasStaticAt(Map map, Point3D location, int itemId)
    {
        foreach (var item in map.GetItemsInRange<Static>(location, 0))
        {
            if (!item.Deleted && item.ItemID == itemId && item.Location == location)
            {
                return true;
            }
        }

        return false;
    }
}
