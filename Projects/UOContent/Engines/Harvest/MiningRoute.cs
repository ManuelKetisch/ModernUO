using System;
using System.Collections.Generic;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Targeting;

namespace Server.Engines.Harvest;

internal sealed class MiningRoute : Target
{
    private const int SearchRange = 16;
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan WalkTimeout = TimeSpan.FromSeconds(12);
    private static readonly Dictionary<Mobile, MiningRoute> Routes = [];
    private static HarvestDefinition Ore => Mining.System.OreAndStone;

    private readonly PlayerMobile _miner;
    private readonly NetState _connection;
    private readonly Map _map;
    private readonly BaseCreature _packAnimal;
    private readonly HashSet<Point2D> _visitedBanks = [];
    private readonly HashSet<Point3D> _rejectedTiles = [];
    private TimerExecutionToken _timer;
    private IPoint3D _node;
    private Point3D? _stand;
    private Item _harvestTool;
    private BaseCreature _attacker;
    private bool _previousWarMode;
    private DateTime _combatStarted;
    private bool _unload;
    private bool _atCapacity;
    private DateTime _unloadStarted;
    private DateTime _lastContact;
    private int _walkId;
    private Point3D? _destination;
    private int _walkRange;
    private DateTime _walkStarted;
    private bool _walkBlocked;

    private MiningRoute(PlayerMobile miner) : base(Ore.MaxRange, true, TargetFlags.None)
    {
        _miner = miner;
        _map = miner.Map;
        _connection = miner.NetState;
        _packAnimal = FindPackAnimal();
        CheckLOS = false;
        DisallowMultis = true;
    }

    public static void Configure()
    {
        CommandSystem.Register("MineRoute", AccessLevel.Player, Start);
        CommandSystem.Register("MineRoutePulse", AccessLevel.Player, Pulse);
        CommandSystem.Register("MineRouteBlocked", AccessLevel.Player, Blocked);
        CommandSystem.Register("StopMineRoute", AccessLevel.Player, Stop);
    }

    private static void Start(CommandEventArgs args)
    {
        if (args.Mobile is not PlayerMobile { Alive: true, NetState: not null, Map: not null } player ||
            player.Map == Map.Internal || !SoloProgression.Enabled)
        {
            args.Mobile.SendMessage("Mining route stopped. Solo mode and a living character are required.");
            return;
        }

        if (Routes.ContainsKey(player))
        {
            player.SendMessage("Mining route stopped. Finish or stop the current route first.");
            return;
        }

        if (player.Target != null || player.Holding != null || FindTool(player) == null)
        {
            player.SendMessage("Mining route stopped. Clear your target and have a shovel or pickaxe in your backpack.");
            return;
        }

        var route = new MiningRoute(player);
        Routes.Add(player, route);
        player.SendMessage("Mining route: select a nearby mountain or cave ore tile.");
        player.Target = route;
        route.BeginTimeout(player, 30_000);
    }

    private static void Pulse(CommandEventArgs args)
    {
        if (Routes.TryGetValue(args.Mobile, out var route))
        {
            route._lastContact = Core.Now;
        }
    }

    private static void Blocked(CommandEventArgs args)
    {
        if (Routes.TryGetValue(args.Mobile, out var route) && args.Length == 1 && args.GetInt32(0) == route._walkId)
        {
            route._walkBlocked = true;
        }
    }

    private static void Stop(CommandEventArgs args)
    {
        if (Routes.TryGetValue(args.Mobile, out var route))
        {
            route.Finish("Cancelled.");
        }
    }

    protected override void OnTarget(Mobile from, object target)
    {
        _node = target switch
        {
            LandTarget land when Ore.Validate(land.TileID, true) => land,
            StaticTarget tile when Ore.Validate(tile.ItemID, false) => tile,
            _ => null
        };
        if (_node == null)
        {
            Finish("Choose ordinary mountain or cave ore terrain. Use Mining for a single deep ore seam.");
            return;
        }

        _stand = from.Location;
        _lastContact = Core.Now;
        if (PackAvailable)
        {
            _packAnimal.ControlTarget = _miner;
            _packAnimal.ControlOrder = OrderType.Follow;
        }

        _miner.SendMessage(PackAvailable
            ? $"Mining route started with {_packAnimal.Name}."
            : "Mining route started. No owned pack animal is nearby.");
        Timer.StartTimer(TickInterval, TickInterval, Tick, out _timer);
    }

    protected override void OnTargetFinish(Mobile from)
    {
        if (_node == null)
        {
            Finish("No ore tile was selected.");
        }
    }

    private static Item FindTool(Mobile miner)
    {
        if (miner.Backpack == null)
        {
            return null;
        }

        foreach (var item in miner.Backpack.FindItems())
        {
            if (item is (Shovel or Pickaxe) and IUsesRemaining { UsesRemaining: > 0 })
            {
                return item;
            }
        }

        return null;
    }

    private BaseCreature FindPackAnimal()
    {
        BaseCreature nearest = null;
        var closest = int.MaxValue;
        foreach (var creature in _map.GetMobilesInRange<BaseCreature>(_miner.Location, SearchRange))
        {
            if (!CanUsePack(creature))
            {
                continue;
            }

            var distance = Distance(_miner.Location, creature.Location);
            if (distance < closest)
            {
                closest = distance;
                nearest = creature;
            }
        }

        return nearest;
    }

    private bool CanUsePack(BaseCreature creature) =>
        creature is { Alive: true, Deleted: false, Controlled: true, IsDeadPet: false, Backpack: StrongBackpack } &&
        creature.Map == _map && creature.ControlMaster == _miner;

    private bool PackAvailable => CanUsePack(_packAnimal);

    private static int Distance(IPoint2D a, IPoint2D b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    private static Point2D Bank(IPoint2D p) => new(p.X / Ore.BankWidth, p.Y / Ore.BankHeight);
    private HarvestBank GetBank(IPoint2D p) => Ore.GetBank(_map, p.X, p.Y);

    private void Tick()
    {
        if (_miner.Deleted || !_miner.Alive || _miner.Map != _map || _miner.NetState != _connection ||
            _miner.Backpack == null || _miner.Target != null || _miner.Holding != null)
        {
            Finish("Your character can no longer continue the route.");
            return;
        }

        if (Core.Now - _lastContact > TimeSpan.FromSeconds(12))
        {
            Finish("Assist is no longer running the route.");
            return;
        }

        if (HandleCombat())
        {
            return;
        }

        if (_destination.HasValue)
        {
            if (WaitingForWalk())
            {
                return;
            }

            if (_walkBlocked)
            {
                RejectNode();
            }
        }

        // Ordinary mining locks the mining system, even when the tool changes.
        if (!_miner.CanBeginAction(Mining.System))
        {
            return;
        }
        _harvestTool = null;

        if (_node != null && GetBank(_node)?.Current < Ore.ConsumedPerHarvest)
        {
            _visitedBanks.Add(Bank(_node));
            _node = null;
            _stand = null;
            BeginUnload();
        }

        if (Mobile.BodyWeight + _miner.TotalWeight >= _miner.MaxWeight)
        {
            _atCapacity = true;
            BeginUnload();
        }

        if (_unload && WaitForUnload())
        {
            return;
        }

        var tool = FindTool(_miner);
        if (tool == null)
        {
            Finish("No usable shovel or pickaxe remains.");
            return;
        }

        if (_node == null && !FindNextNode())
        {
            Finish("No reachable fresh ore bank was found nearby.");
            return;
        }

        if (_stand != _miner.Location && !WalkTo(_stand.Value, 0))
        {
            return;
        }

        _harvestTool = tool;
        new HarvestTarget(tool, Mining.System).Invoke(_miner, _node);
        if (_miner.CanBeginAction(Mining.System) && !_atCapacity)
        {
            _harvestTool = null;
            RejectNode();
        }
    }

    private void RejectNode()
    {
        if (_node != null)
        {
            _rejectedTiles.Add(new Point3D(_node));
        }

        _node = null;
        _stand = null;
        _walkBlocked = false;
    }

    private bool FindNextNode()
    {
        var current = _miner.Location;
        var nodes = new List<IPoint3D>();
        for (var x = Math.Max(0, current.X - SearchRange); x <= Math.Min(_map.Width - 1, current.X + SearchRange); ++x)
        {
            for (var y = Math.Max(0, current.Y - SearchRange); y <= Math.Min(_map.Height - 1, current.Y + SearchRange); ++y)
            {
                var point = new Point2D(x, y);
                if (_visitedBanks.Contains(Bank(point)))
                {
                    continue;
                }

                var land = _map.Tiles.GetLandTile(x, y);
                if (Ore.Validate(land.ID & TileData.MaxLandValue, true))
                {
                    nodes.Add(new LandTarget(new Point3D(x, y, land.Z), _map));
                }

                foreach (var tile in _map.Tiles.GetStaticTiles(x, y))
                {
                    if (Ore.Validate(tile.ID, false))
                    {
                        nodes.Add(new StaticTarget(new Point3D(x, y, tile.Z), tile.ID, tile.Hue));
                    }
                }
            }
        }

        nodes.Sort((a, b) => Distance(current, a).CompareTo(Distance(current, b)));
        foreach (var node in nodes)
        {
            if (_rejectedTiles.Contains(new Point3D(node)) || GetBank(node)?.Current < Ore.ConsumedPerHarvest ||
                !TryFindApproach(node, current, out var stand))
            {
                continue;
            }

            _node = node;
            _stand = stand;
            return true;
        }

        return false;
    }

    private bool TryFindApproach(IPoint3D node, Point3D current, out Point3D stand)
    {
        stand = default;
        var closest = int.MaxValue;
        var target = _map.GetPoint(node, false);
        Point3D best = default;

        void Consider(Point3D candidate)
        {
            var cost = 2 * Distance(current, candidate) + Distance(candidate, node);
            var eye = new Point3D(candidate.X, candidate.Y, candidate.Z + 14);
            if (cost >= closest || candidate != current && !_map.CanFit(candidate, 16) ||
                !_map.LineOfSight(eye, target) && !_map.LineOfSight(eye, new Point3D(node)))
            {
                return;
            }

            closest = cost;
            best = candidate;
        }

        for (var x = Math.Max(0, node.X - Ore.MaxRange); x <= Math.Min(_map.Width - 1, node.X + Ore.MaxRange); ++x)
        {
            for (var y = Math.Max(0, node.Y - Ore.MaxRange); y <= Math.Min(_map.Height - 1, node.Y + Ore.MaxRange); ++y)
            {
                Consider(new Point3D(x, y, _map.GetAverageZ(x, y)));
                foreach (var tile in _map.Tiles.GetStaticTiles(x, y))
                {
                    var data = TileData.ItemTable[tile.ID & TileData.MaxItemValue];
                    if (data.Surface && !data.Impassable)
                    {
                        Consider(new Point3D(x, y, tile.Z + data.CalcHeight));
                    }
                }
            }
        }

        stand = best;
        return closest < int.MaxValue;
    }

    private bool WalkTo(Point3D destination, int range)
    {
        if (Distance(_miner.Location, destination) <= range)
        {
            return true;
        }

        _destination = destination;
        _walkRange = range;
        _walkStarted = Core.Now;
        _walkBlocked = false;
        _miner.SendMessage($"Mining route: walk {++_walkId} {destination.X} {destination.Y} {destination.Z} {range}.");
        return false;
    }

    private bool WaitingForWalk()
    {
        if (_destination is not { } destination)
        {
            return false;
        }

        if (Distance(_miner.Location, destination) <= _walkRange)
        {
            _destination = null;
            _walkBlocked = false;
            return false;
        }

        if (!_walkBlocked && Core.Now - _walkStarted < WalkTimeout)
        {
            return true;
        }

        _walkBlocked = true;
        HaltWalk();
        return false;
    }

    private void HaltWalk()
    {
        if (_destination != null)
        {
            _destination = null;
            _miner.SendMessage("Mining route: halt.");
        }
    }

    private bool IsAttacker(BaseCreature creature) =>
        creature is { Alive: true, Deleted: false, Controlled: false } &&
        creature.Map == _map && _miner.InRange(creature.Location, SearchRange) && _miner.CanSee(creature) &&
        _miner.CanBeHarmful(creature, false);

    private BaseCreature FindAttacker()
    {
        foreach (var creature in _map.GetMobilesInRange<BaseCreature>(_miner.Location, SearchRange))
        {
            if ((creature.Combatant == _miner || PackAvailable && creature.Combatant == _packAnimal) &&
                IsAttacker(creature))
            {
                return creature;
            }
        }

        return null;
    }

    private bool HandleCombat()
    {
        if (_attacker != null && !IsAttacker(_attacker))
        {
            EndCombat();
        }

        if (_attacker == null)
        {
            _attacker = FindAttacker();
            if (_attacker == null)
            {
                return false;
            }

            HaltWalk();
            _walkBlocked = false;
            _previousWarMode = _miner.Warmode;
            _combatStarted = Core.Now;
            _miner.SendMessage($"Mining paused to defend against {_attacker.Name}.");
        }

        if (Core.Now - _combatStarted >= TimeSpan.FromSeconds(45))
        {
            Finish("The attacker is still active. Continue the fight manually.");
            return true;
        }

        var enemy = _attacker;
        var inReach = _miner.InRange(enemy.Location, _miner.Weapon?.MaxRange ?? 1) && _miner.InLOS(enemy);
        if (inReach)
        {
            HaltWalk();
            _miner.Warmode = true;
            if (_miner.Combatant != enemy)
            {
                _miner.Attack(enemy);
            }
        }
        else if (!WaitingForWalk() && (_walkBlocked || WalkTo(enemy.Location, 1)))
        {
            Finish("The attacker could not be reached. Continue the fight manually.");
        }

        return true;
    }

    private void EndCombat()
    {
        HaltWalk();
        _walkBlocked = false;
        if (_miner.Combatant == _attacker)
        {
            _miner.Combatant = null;
        }

        _miner.Warmode = _previousWarMode;
        _attacker = null;
        _miner.SendMessage("Mining route resumed.");
    }

    private void BeginUnload()
    {
        if (!_unload)
        {
            _unloadStarted = Core.Now;
            _unload = true;
        }
    }

    private bool WaitForUnload()
    {
        var moved = false;
        if (PackAvailable)
        {
            if (!_miner.InRange(_packAnimal.Location, 2) || !_miner.InLOS(_packAnimal))
            {
                if (Core.Now - _unloadStarted < TimeSpan.FromSeconds(5))
                {
                    return true;
                }
            }
            else
            {
                moved = UnloadOre(_packAnimal.Backpack);
            }
        }

        _unload = false;
        if (!moved && _atCapacity)
        {
            Finish("There is no room for more ore.");
            return true;
        }

        _atCapacity = false;
        return false;
    }

    private bool UnloadOre(Container pack)
    {
        var ores = new List<BaseOre>();
        foreach (var ore in _miner.Backpack.FindItemsByType<BaseOre>())
        {
            if (ore.Movable && !ore.InSecureTrade && ore.IsAccessibleTo(_miner))
            {
                ores.Add(ore);
            }
        }

        var moved = false;
        foreach (var ore in ores)
        {
            if (pack.TryDropItem(_miner, ore, false))
            {
                moved = true;
                continue;
            }

            if (pack.MaxWeight <= 0 || ore.Weight <= 0)
            {
                continue;
            }

            var room = pack.MaxWeight - pack.TotalWeight;
            var amount = Math.Min(ore.Amount - 1, (int)(room / ore.Weight));
            if (amount <= 0)
            {
                continue;
            }

            var split = Mobile.LiftItemDupe(ore, ore.Amount - amount);
            if (split == null)
            {
                continue;
            }

            if (pack.TryDropItem(_miner, split, false))
            {
                moved = true;
            }
            else
            {
                ore.Amount += split.Amount;
                split.Delete();
            }
        }

        return moved;
    }

    internal static bool CanReceiveOre(Mobile from, Item tool, object node, Item ore)
    {
        if (ore is not BaseOre || !Routes.TryGetValue(from, out var route) || route._harvestTool != tool ||
            route._node != node)
        {
            return true;
        }

        var pack = from.Backpack;
        if (pack != null && Mobile.BodyWeight + from.TotalWeight + ore.PileWeight <= from.MaxWeight &&
            (pack.CheckHold(from, ore, false) || CanStackOre(from, pack, ore)))
        {
            return true;
        }

        route._atCapacity = true;
        route.BeginUnload();
        return false;
    }

    private static bool CanStackOre(Mobile from, Container pack, Item ore)
    {
        if (pack.CheckHold(from, ore, false, false))
        {
            foreach (var item in pack.Items)
            {
                if (item is BaseOre && item.CanStackWith(ore))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void Finish(string reason)
    {
        if (!Routes.Remove(_miner))
        {
            return;
        }

        _timer.Cancel();
        if (_miner.Target == this)
        {
            Target.Cancel(_miner);
        }

        if (_miner.NetState == _connection && !_miner.Deleted)
        {
            HaltWalk();
            _miner.SendMessage($"Mining route stopped. {reason}");
        }
    }
}
