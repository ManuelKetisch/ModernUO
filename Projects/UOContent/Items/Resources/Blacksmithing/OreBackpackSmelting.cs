using System;
using System.Collections.Generic;
using Server.Mobiles;
using Server.Network;
using Server.Targeting;

namespace Server.Items;

public abstract partial class BaseOre
{
    private static readonly Dictionary<Mobile, BackpackSmelting> _backpackSmelts = [];

    [Usage("SmeltBackpack")]
    [Description("Smelt ore from your backpack or a nearby owned pack animal in the smallest possible batches.")]
    private static void SmeltBackpack_OnCommand(CommandEventArgs e)
    {
        var from = e.Mobile;
        if (!from.CheckAlive())
        {
            return;
        }

        if (_backpackSmelts.ContainsKey(from) || from.Target != null)
        {
            from.SendMessage("Finish your current action before smelting backpack ore.");
            return;
        }

        var smelt = new BackpackSmelting(from);
        _backpackSmelts.Add(from, smelt);
        from.SendMessage("Select a forge to smelt your backpack ore. For pack animal ore, select the animal or its ore first.");
        from.Target = smelt;
        smelt.BeginTimeout(from, 30000);
    }

    [Usage("StopSmelting")]
    [Description("Stop smelting backpack ore.")]
    private static void StopSmelting_OnCommand(CommandEventArgs e)
    {
        if (_backpackSmelts.TryGetValue(e.Mobile, out var smelt))
        {
            smelt.Finish("Smelting stopped.");
        }
    }

    private sealed class BackpackSmelting : Target
    {
        private static readonly TimeSpan _interval = TimeSpan.FromSeconds(1.1);
        private readonly Mobile _from;
        private readonly NetState _connection;
        private readonly Map _map;
        private readonly Dictionary<CraftResource, BaseOre> _singleSmallPiles = [];
        private TimerExecutionToken _timer;
        private object _forge;
        private BaseCreature _packAnimal;
        private bool _continue;

        internal BackpackSmelting(Mobile from) : base(2, true, TargetFlags.None)
        {
            _from = from;
            _connection = from.NetState;
            _map = from.Map;
            AllowNonlocal = true;
        }

        protected override bool CanTarget(Mobile from, Item item, ref Point3D loc, ref Map map)
        {
            if (from.AccessLevel == AccessLevel.Player && item.RootParent is Mobile root && root != from &&
                (item is not BaseOre ore || AccessiblePack(root as BaseCreature) is not { } pack ||
                 !IsAccessibleOre(ore, pack)))
            {
                OnNonlocalTarget(from, item);
                return false;
            }

            return base.CanTarget(from, item, ref loc, ref map);
        }

        protected override void OnTarget(Mobile from, object targeted)
        {
            if (_forge == null)
            {
                if (!IsForge(targeted))
                {
                    if (SelectSource(targeted))
                    {
                        from.SendMessage(_packAnimal == null
                            ? "Now select a forge to smelt your backpack ore."
                            : "Now select a world forge to smelt ore in your pack animal's backpack.");
                    }
                    else
                    {
                        from.SendMessage("Select a forge, your pack animal, or ore from either backpack.");
                    }

                    from.Target = this;
                    BeginTimeout(from, 30000);
                    return;
                }

                if (_packAnimal != null && targeted is MobileForge { Parent: not null })
                {
                    from.SendMessage("Pack animal ore requires a world forge. Select a forge nearby.");
                    from.Target = this;
                    BeginTimeout(from, 30000);
                    return;
                }

                _forge = targeted;
                _continue = true;
                from.SendMessage(_packAnimal == null ? "Smelting backpack ore." : "Smelting your pack animal's ore.");
                Timer.StartTimer(_interval, _interval, Tick, out _timer);
                return;
            }

            _continue = SmeltNextBatch();
        }

        private bool SelectSource(object targeted)
        {
            if (targeted is BaseOre ownOre && TradeToolAccess.InBackpack(_from, ownOre))
            {
                _packAnimal = null;
                return true;
            }

            var animal = targeted as BaseCreature ?? (targeted as BaseOre)?.RootParent as BaseCreature;
            if (AccessiblePack(animal) is not { } pack ||
                targeted is BaseOre ore && !IsAccessibleOre(ore, pack))
            {
                return false;
            }

            _packAnimal = animal;
            return true;
        }

        private StrongBackpack AccessiblePack(BaseCreature animal) =>
            animal is { Alive: true, Deleted: false, Controlled: true, IsDeadPet: false, Backpack: StrongBackpack pack } &&
            animal.ControlMaster == _from && animal.Map == _map && _from.InRange(animal.Location, 2) &&
            _from.CanSee(animal) && _from.InLOS(animal) ? pack : null;

        private bool IsAccessibleOre(BaseOre ore, Container pack) =>
            ore is { Deleted: false, Movable: true, IsLockedDown: false, IsSecure: false } &&
            ore.IsChildOf(pack) && ore.GetSecureTradeCont() == null && ore.IsAccessibleTo(_from);

        protected override void OnTargetFinish(Mobile from)
        {
            if (!_continue && from.Target != this)
            {
                Finish("Smelting stopped.");
            }
        }

        private void Tick()
        {
            if (_from.Deleted || !_from.Alive || _from.NetState != _connection || _from.Map != _map ||
                _from.Backpack == null || _from.Target != null)
            {
                Finish("Smelting stopped.");
                return;
            }

            if (!ForgeStillThere())
            {
                Finish("Smelting stopped. The forge is no longer available.");
                return;
            }

            _continue = false;
            Invoke(_from, _forge);
        }

        private bool ForgeStillThere()
        {
            if (_forge is not StaticTarget forge)
            {
                return true;
            }

            var baseZ = forge.Z - TileData.ItemTable[forge.ItemID].CalcHeight;
            foreach (var tile in _map.Tiles.GetStaticAndMultiTiles(forge.X, forge.Y))
            {
                if (tile.ID == forge.ItemID && tile.Z == baseZ)
                {
                    return true;
                }
            }

            return false;
        }

        private bool SmeltNextBatch()
        {
            _singleSmallPiles.Clear();
            var pack = _packAnimal == null ? _from.Backpack : AccessiblePack(_packAnimal);
            if (pack == null)
            {
                Finish("Smelting stopped. Your pack animal must stay within reach.");
                return false;
            }

            var destination = _packAnimal == null ? null : pack;
            var otherOreRemains = false;
            var miningSkill = _from.Skills.Mining.Value;

            foreach (var ore in pack.FindItemsByType<BaseOre>())
            {
                if (ore.Amount <= 0 || !IsAccessibleOre(ore, pack) ||
                    ore.SmeltingDifficulty > 50.0 && ore.SmeltingDifficulty > miningSkill)
                {
                    otherOreRemains = true;
                    continue;
                }

                if (ore.ItemID != 0x19B7)
                {
                    return ore.TrySmeltAtForge(_from, _forge, 1, destination: destination);
                }

                if (ore.Amount >= 2)
                {
                    return ore.TrySmeltAtForge(_from, _forge, 2, destination: destination);
                }

                if (_singleSmallPiles.TryGetValue(ore._resource, out var first))
                {
                    return first.TrySmeltAtForge(_from, _forge, 2, ore, destination);
                }

                _singleSmallPiles.Add(ore._resource, ore);
            }

            Finish(
                otherOreRemains || _singleSmallPiles.Count != 0
                    ? "Smelting finished. Unpaired small ore or ore you cannot smelt remains."
                    : _packAnimal == null ? "Smelting finished. No ore remains in your backpack."
                        : "Smelting finished. No ore remains in your pack animal's backpack."
            );
            return false;
        }

        internal void Finish(string message)
        {
            if (!_backpackSmelts.Remove(_from))
            {
                return;
            }

            _timer.Cancel();
            if (_from.Target == this)
            {
                Cancel(_from);
            }

            if (!_from.Deleted && _from.NetState == _connection)
            {
                _from.SendMessage(message);
            }
        }
    }
}
