using System;
using System.Collections.Generic;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Targeting;

namespace Server.Engines.Harvest;

internal sealed class HarvestRoute : Target
{
    private const int SearchRange = 16;
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan WalkTimeout = TimeSpan.FromSeconds(12);
    private static readonly Dictionary<Mobile, HarvestRoute> Routes = [];
    private readonly HarvestSystem _system;
    private readonly HarvestDefinition _definition;
    private bool IsLumber => _system is Lumberjacking;
    private string Name => IsLumber ? "Lumber route" : "Mining route";
    private string Resource => IsLumber ? "wood" : "ore";
    private static string RequiredTool(bool lumber) => lumber
        ? "Equip a usable lumberjacking axe."
        : "Keep a usable shovel or pickaxe in your backpack.";

    private readonly PlayerMobile _player;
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

    private HarvestRoute(PlayerMobile player, HarvestSystem system)
        : base(system.GetDefinition().MaxRange, true, TargetFlags.None)
    {
        _player = player;
        _system = system;
        _definition = system.GetDefinition();
        _map = player.Map;
        _connection = player.NetState;
        _packAnimal = FindPackAnimal();
        CheckLOS = false;
        DisallowMultis = true;
    }

    public static void Configure()
    {
        CommandSystem.Register("MineRoute", AccessLevel.Player, args => Start(args, Mining.System));
        CommandSystem.Register("LumberRoute", AccessLevel.Player, args => Start(args, Lumberjacking.System));
        CommandSystem.Register("LumberRoutePulse", AccessLevel.Player, Pulse);
        CommandSystem.Register("LumberRouteBlocked", AccessLevel.Player, Blocked);
        CommandSystem.Register("StopLumberRoute", AccessLevel.Player, Stop);
        CommandSystem.Register("MineRoutePulse", AccessLevel.Player, Pulse);
        CommandSystem.Register("MineRouteBlocked", AccessLevel.Player, Blocked);
        CommandSystem.Register("StopMineRoute", AccessLevel.Player, Stop);
    }

    private static void Start(CommandEventArgs args, HarvestSystem system)
    {
        var lumber = system is Lumberjacking;
        var name = lumber ? "Lumber route" : "Mining route";
        if (args.Mobile is not PlayerMobile { Alive: true, NetState: not null, Map: not null } player ||
            player.Map == Map.Internal || !SoloProgression.Enabled)
        {
            args.Mobile.SendMessage($"{name} stopped. Solo mode and a living character are required.");
            return;
        }

        if (Routes.ContainsKey(player))
        {
            player.SendMessage($"{name} stopped. Finish or stop the current route first.");
            return;
        }

        if (player.Target != null || player.Holding != null || FindTool(player, lumber) == null)
        {
            player.SendMessage($"{name} stopped. Clear your current target or held item. {RequiredTool(lumber)}");
            return;
        }

        var route = new HarvestRoute(player, system);
        Routes.Add(player, route);
        player.SendMessage(lumber
            ? "Lumber route: select a nearby tree."
            : "Mining route: select a nearby mountain or cave ore tile.");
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
            LandTarget land when _definition.Validate(land.TileID, true) => land,
            StaticTarget tile when _definition.Validate(tile.ItemID, false) => tile,
            Static tree when IsLumber && IsTree(tree) => tree,
            _ => null
        };
        if (_node == null)
        {
            Finish(IsLumber
                ? "Choose a tree that can be harvested."
                : "Choose ordinary mountain or cave ore terrain. Use Mining for a single deep ore seam.");
            return;
        }

        _stand = from.Location;
        _lastContact = Core.Now;
        if (PackAvailable)
        {
            _packAnimal.ControlTarget = _player;
            _packAnimal.ControlOrder = OrderType.Follow;
        }

        _player.SendMessage(PackAvailable
            ? $"{Name} started with {_packAnimal.Name}."
            : $"{Name} started. No owned pack animal is nearby.");
        Timer.StartTimer(TickInterval, TickInterval, Tick, out _timer);
    }

    protected override void OnTargetFinish(Mobile from)
    {
        if (_node == null)
        {
            Finish(IsLumber ? "No tree was selected." : "No ore tile was selected.");
        }
    }

    private static bool IsLumberAxe(Item item) =>
        item is BaseAxe { HarvestSystem: Lumberjacking, UsesRemaining: > 0 };

    private static Item FindTool(Mobile player, bool lumber)
    {
        if (lumber)
        {
            var rightHand = player.FindItemOnLayer(Layer.OneHanded);
            var leftHand = player.FindItemOnLayer(Layer.TwoHanded);
            return IsLumberAxe(rightHand) ? rightHand : IsLumberAxe(leftHand) ? leftHand : null;
        }

        if (player.Backpack == null)
        {
            return null;
        }

        foreach (var item in player.Backpack.FindItems())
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
        foreach (var creature in _map.GetMobilesInRange<BaseCreature>(_player.Location, SearchRange))
        {
            if (!CanUsePack(creature))
            {
                continue;
            }

            var distance = Distance(_player.Location, creature.Location);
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
        creature.Map == _map && creature.ControlMaster == _player;

    private bool PackAvailable => CanUsePack(_packAnimal);

    private static int Distance(IPoint2D a, IPoint2D b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    private Point2D Bank(IPoint2D p) => new(p.X / _definition.BankWidth, p.Y / _definition.BankHeight);
    private HarvestBank GetBank(IPoint2D p) => _definition.GetBank(_map, p.X, p.Y);

    private void Tick()
    {
        if (_player.Deleted || !_player.Alive || _player.Map != _map || _player.NetState != _connection ||
            _player.Backpack == null || _player.Target != null || _player.Holding != null)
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

        // Both harvest systems lock the system, even when the tool changes.
        if (!_player.CanBeginAction(_system))
        {
            return;
        }
        _harvestTool = null;

        if (_node != null && GetBank(_node)?.Current < _definition.ConsumedPerHarvest)
        {
            _visitedBanks.Add(Bank(_node));
            _node = null;
            _stand = null;
            BeginUnload();
        }

        if (Mobile.BodyWeight + _player.TotalWeight >= _player.MaxWeight)
        {
            _atCapacity = true;
            BeginUnload();
        }

        if (_unload && WaitForUnload())
        {
            return;
        }

        var tool = FindTool(_player, IsLumber);
        if (tool == null)
        {
            Finish(RequiredTool(IsLumber));
            return;
        }

        if (_node == null && !FindNextNode())
        {
            Finish(IsLumber ? "No reachable fresh tree was found nearby." : "No reachable fresh ore bank was found nearby.");
            return;
        }

        if (_stand != _player.Location && !WalkTo(_stand.Value, 0))
        {
            return;
        }

        _harvestTool = tool;
        new HarvestTarget(tool, _system).Invoke(_player, _node);
        if (_player.CanBeginAction(_system) && !_atCapacity)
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
        var current = _player.Location;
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

                if (!IsLumber)
                {
                    var land = _map.Tiles.GetLandTile(x, y);
                    if (_definition.Validate(land.ID & TileData.MaxLandValue, true))
                    {
                        nodes.Add(new LandTarget(new Point3D(x, y, land.Z), _map));
                    }
                }

                foreach (var tile in _map.Tiles.GetStaticTiles(x, y))
                {
                    if (_definition.Validate(tile.ID, false))
                    {
                        nodes.Add(new StaticTarget(new Point3D(x, y, tile.Z), tile.ID, tile.Hue));
                    }
                }
            }
        }

        if (IsLumber)
        {
            foreach (var tree in _map.GetItemsInRange<Static>(current, SearchRange))
            {
                if (IsTree(tree) && !_visitedBanks.Contains(Bank(tree)))
                {
                    nodes.Add(tree);
                }
            }
        }

        nodes.Sort((a, b) => Distance(current, a).CompareTo(Distance(current, b)));
        foreach (var node in nodes)
        {
            if (_rejectedTiles.Contains(new Point3D(node)) || GetBank(node)?.Current < _definition.ConsumedPerHarvest ||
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

    private bool IsTree(Static tree) =>
        !tree.Movable && tree.Visible && tree.Parent == null && _definition.Validate(tree.ItemID, false);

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

        for (var x = Math.Max(0, node.X - _definition.MaxRange); x <= Math.Min(_map.Width - 1, node.X + _definition.MaxRange); ++x)
        {
            for (var y = Math.Max(0, node.Y - _definition.MaxRange); y <= Math.Min(_map.Height - 1, node.Y + _definition.MaxRange); ++y)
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
        if (Distance(_player.Location, destination) <= range)
        {
            return true;
        }

        _destination = destination;
        _walkRange = range;
        _walkStarted = Core.Now;
        _walkBlocked = false;
        _player.SendMessage($"{Name}: walk {++_walkId} {destination.X} {destination.Y} {destination.Z} {range}.");
        return false;
    }

    private bool WaitingForWalk()
    {
        if (_destination is not { } destination)
        {
            return false;
        }

        if (Distance(_player.Location, destination) <= _walkRange)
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
            _player.SendMessage($"{Name}: halt.");
        }
    }

    private bool IsAttacker(BaseCreature creature) =>
        creature is { Alive: true, Deleted: false, Controlled: false } &&
        creature.Map == _map && _player.InRange(creature.Location, SearchRange) && _player.CanSee(creature) &&
        _player.CanBeHarmful(creature, false);

    private BaseCreature FindAttacker()
    {
        foreach (var creature in _map.GetMobilesInRange<BaseCreature>(_player.Location, SearchRange))
        {
            if ((creature.Combatant == _player || PackAvailable && creature.Combatant == _packAnimal) &&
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
            _previousWarMode = _player.Warmode;
            _combatStarted = Core.Now;
            _player.SendMessage($"{Name} paused to defend against {_attacker.Name}.");
        }

        if (Core.Now - _combatStarted >= TimeSpan.FromSeconds(45))
        {
            Finish("The attacker is still active. Continue the fight manually.");
            return true;
        }

        var enemy = _attacker;
        var inReach = _player.InRange(enemy.Location, _player.Weapon?.MaxRange ?? 1) && _player.InLOS(enemy);
        if (inReach)
        {
            HaltWalk();
            _player.Warmode = true;
            if (_player.Combatant != enemy)
            {
                _player.Attack(enemy);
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
        if (_player.Combatant == _attacker)
        {
            _player.Combatant = null;
        }

        _player.Warmode = _previousWarMode;
        _attacker = null;
        _player.SendMessage($"{Name} resumed.");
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
            if (!_player.InRange(_packAnimal.Location, 2) || !_player.InLOS(_packAnimal))
            {
                if (Core.Now - _unloadStarted < TimeSpan.FromSeconds(5))
                {
                    return true;
                }
            }
            else
            {
                moved = UnloadResources(_packAnimal.Backpack);
            }
        }

        _unload = false;
        if (!moved && _atCapacity)
        {
            Finish($"There is no room for more {Resource}.");
            return true;
        }

        _atCapacity = false;
        return false;
    }

    private bool UnloadResources(Container pack)
    {
        var resources = new List<Item>();
        foreach (var item in _player.Backpack.FindItems())
        {
            if (IsResource(item) && item.Movable && !item.InSecureTrade && item.IsAccessibleTo(_player))
            {
                resources.Add(item);
            }
        }

        var moved = false;
        foreach (var item in resources)
        {
            if (pack.TryDropItem(_player, item, false))
            {
                moved = true;
                continue;
            }

            if (pack.MaxWeight <= 0 || item.Weight <= 0)
            {
                continue;
            }

            var room = pack.MaxWeight - pack.TotalWeight;
            var amount = Math.Min(item.Amount - 1, (int)(room / item.Weight));
            if (amount <= 0)
            {
                continue;
            }

            var split = Mobile.LiftItemDupe(item, item.Amount - amount);
            if (split == null)
            {
                continue;
            }

            if (pack.TryDropItem(_player, split, false))
            {
                moved = true;
            }
            else
            {
                item.Amount += split.Amount;
                split.Delete();
            }
        }

        return moved;
    }

    private bool IsResource(Item item) => IsLumber ? item is Log or ExcelsiorLog or GradeALog : item is BaseOre;

    internal static bool CanReceiveResource(Mobile from, Item tool, object node, Item item)
    {
        if (!Routes.TryGetValue(from, out var route) || route._harvestTool != tool || route._node != node ||
            !route.IsResource(item))
        {
            return true;
        }

        var pack = from.Backpack;
        if (pack != null && Mobile.BodyWeight + from.TotalWeight + item.PileWeight <= from.MaxWeight &&
            (pack.CheckHold(from, item, false) || CanStackResource(from, pack, item)))
        {
            return true;
        }

        route._atCapacity = true;
        route.BeginUnload();
        return false;
    }

    private static bool CanStackResource(Mobile from, Container pack, Item resource)
    {
        if (pack.CheckHold(from, resource, false, false))
        {
            foreach (var item in pack.Items)
            {
                if (item.CanStackWith(resource))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void Finish(string reason)
    {
        if (!Routes.Remove(_player))
        {
            return;
        }

        _timer.Cancel();
        if (_player.Target == this)
        {
            Target.Cancel(_player);
        }

        if (_player.NetState == _connection && !_player.Deleted)
        {
            HaltWalk();
            _player.SendMessage($"{Name} stopped. {reason}");
        }
    }
}
