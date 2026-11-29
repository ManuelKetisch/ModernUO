using System.Buffers;
using System.Collections.Generic;
using Server.Misc;
using Server.Mobiles;
using Server.Network;
using Server.Targeting;

namespace Server.Engines.ModernProtocol;

internal static class CompanionOrderHandler
{
    private const int MaxCompanions = 16;
    private const int OrderRange = 14;

    internal enum Command : byte
    {
        Kill = 0,
        Follow = 1,
        FollowMe = 2,
        Guard = 3,
        Stay = 4,
        Stop = 5,
        Come = 6,
        Drop = 7,
        Friend = 8,
        Unfriend = 9,
        Transfer = 10,
        Rename = 11,
        Release = 12
    }

    [CallPriority(12)]
    public static void Configure() => ModernProtocolRouter.RegisterHandler(
        ModernProtocolPackets.OpCompanionOrders,
        HandleIncoming
    );

    private static void HandleIncoming(NetState state, ModernClientCaps caps, SpanReader reader)
    {
        if (state?.Mobile is not PlayerMobile { Alive: true, Deleted: false } owner ||
            owner.Map == null || owner.Map == Map.Internal || reader.Remaining < 2)
        {
            return;
        }

        var command = (Command)reader.ReadByte();
        var count = reader.ReadByte();
        if (count is 0 or > MaxCompanions || reader.Remaining != count * sizeof(uint) ||
            (command is Command.Transfer or Command.Rename or Command.Release && count != 1))
        {
            return;
        }

        var order = command switch
        {
            Command.Kill => OrderType.Attack,
            Command.Follow or Command.FollowMe => OrderType.Follow,
            Command.Guard => OrderType.Guard,
            Command.Stay => OrderType.Stay,
            Command.Stop => OrderType.Stop,
            Command.Come => OrderType.Come,
            Command.Drop => OrderType.Drop,
            Command.Friend => OrderType.Friend,
            Command.Unfriend => OrderType.Unfriend,
            Command.Transfer => OrderType.Transfer,
            Command.Rename => OrderType.Rename,
            Command.Release => OrderType.Release,
            _ => OrderType.None
        };

        if (order == OrderType.None)
        {
            return;
        }

        var pets = new List<BaseCreature>(count);
        for (var i = 0; i < count; i++)
        {
            if (World.FindMobile((Serial)reader.ReadUInt32()) is BaseCreature pet &&
                CanOrder(owner, pet, order) && !pets.Contains(pet))
            {
                pets.Add(pet);
            }
        }

        if (pets.Count == 0)
        {
            owner.SendMessage("None of the selected companions can follow that order. Check that they are nearby.");
            return;
        }

        if (command is Command.Kill or Command.Follow or Command.Friend or Command.Unfriend or Command.Transfer)
        {
            if (owner.HasTrade && order is (OrderType.Friend or OrderType.Transfer))
            {
                owner.SendLocalizedMessage(order == OrderType.Transfer ? 1010507 : 1070947);
                return;
            }

            if (owner.Target != null)
            {
                owner.SendMessage("Finish or cancel your current target first.");
                return;
            }

            owner.SendMessage(command switch
            {
                Command.Kill => "Target an enemy for the selected companions.",
                Command.Follow => "Target someone for the selected companions to follow.",
                Command.Friend => "Target the player to add as a friend.",
                Command.Unfriend => "Target the player to remove as a friend.",
                _ => "Target the player to transfer the companion to."
            });
            owner.Target = new CompanionOrderTarget(pets, order);
            return;
        }

        foreach (var pet in pets)
        {
            if (order == OrderType.Release)
            {
                InternalEntry.HandleReleaseOrder(owner, pet);
            }
            else if (pet.CheckControlChance(owner))
            {
                pet.IssueOrder(order, owner, command == Command.FollowMe ? owner : null);
            }
        }
    }

    private static bool CanOrder(Mobile owner, BaseCreature pet, OrderType order) =>
        pet is { Deleted: false, Controlled: true, Commandable: true, AIObject: not null } &&
        pet.ControlMaster == owner && owner.Map == pet.Map && owner.InRange(pet, OrderRange) &&
        owner.CanSee(pet) && !(pet.IsDeadPet && BaseAI.IsDeadPetOrder(order)) &&
        (order switch
        {
            OrderType.Drop => pet.CanDrop && !pet.Summoned,
            OrderType.Friend or OrderType.Unfriend or OrderType.Transfer => !pet.Summoned && pet is not GrizzledMare,
            OrderType.Rename => RenameRequests.CanRenamePet(owner, pet),
            _ => true
        });

    private sealed class CompanionOrderTarget(List<BaseCreature> pets, OrderType order)
        : Target(-1, false, order == OrderType.Attack ? TargetFlags.Harmful : TargetFlags.None)
    {
        protected override void OnTarget(Mobile from, object targeted)
        {
            if (targeted is not Mobile target || !from.CheckAlive())
            {
                return;
            }

            if (from.HasTrade && order is (OrderType.Friend or OrderType.Transfer))
            {
                from.SendLocalizedMessage(order == OrderType.Transfer ? 1010507 : 1070947);
                return;
            }

            foreach (var pet in pets)
            {
                if (CanOrder(from, pet, order))
                {
                    pet.AIObject.EndPickTarget(from, target, order);
                }
            }
        }
    }
}
