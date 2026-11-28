using System;
using System.Collections.Generic;
using Server.Network;
using Server.Targeting;

namespace Server.Items;

public abstract partial class BaseOre
{
    private static readonly Dictionary<Mobile, BackpackSmelting> _backpackSmelts = [];

    [Usage("SmeltBackpack")]
    [Description("Smelt backpack ore in the smallest possible batches.")]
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
        from.SendMessage("Select a forge to smelt your backpack ore. You can also select an ore pile in your backpack first.");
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
        private bool _continue;

        internal BackpackSmelting(Mobile from) : base(2, true, TargetFlags.None)
        {
            _from = from;
            _connection = from.NetState;
            _map = from.Map;
        }

        protected override void OnTarget(Mobile from, object targeted)
        {
            if (_forge == null)
            {
                if (!IsForge(targeted))
                {
                    if (targeted is BaseOre ore && TradeToolAccess.InBackpack(from, ore))
                    {
                        from.SendMessage("Now select a forge to smelt your backpack ore.");
                    }
                    else
                    {
                        from.SendMessage("Select a forge or an ore pile in your backpack.");
                    }

                    from.Target = this;
                    BeginTimeout(from, 30000);
                    return;
                }

                _forge = targeted;
                _continue = true;
                from.SendMessage("Smelting backpack ore.");
                Timer.StartTimer(_interval, _interval, Tick, out _timer);
                return;
            }

            _continue = SmeltNextBatch();
        }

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
            var otherOreRemains = false;
            var miningSkill = _from.Skills.Mining.Value;

            foreach (var ore in _from.Backpack.FindItemsByType<BaseOre>())
            {
                if (ore.Amount <= 0 || !TradeToolAccess.InBackpack(_from, ore) ||
                    ore.SmeltingDifficulty > 50.0 && ore.SmeltingDifficulty > miningSkill)
                {
                    otherOreRemains = true;
                    continue;
                }

                if (ore.ItemID != 0x19B7)
                {
                    return ore.TrySmeltAtForge(_from, _forge, 1);
                }

                if (ore.Amount >= 2)
                {
                    return ore.TrySmeltAtForge(_from, _forge, 2);
                }

                if (_singleSmallPiles.TryGetValue(ore._resource, out var first))
                {
                    return first.TrySmeltAtForge(_from, _forge, 2, ore);
                }

                _singleSmallPiles.Add(ore._resource, ore);
            }

            Finish(
                otherOreRemains || _singleSmallPiles.Count != 0
                    ? "Smelting finished. Unpaired small ore or ore you cannot smelt remains."
                    : "Smelting finished. No ore remains in your backpack."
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
