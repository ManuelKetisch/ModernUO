/*************************************************************************
 * ModernUO                                                              *
 * Copyright 2019-2026 - ModernUO Development Team                       *
 * Email: hi@modernuo.com                                                *
 * File: ContextMenu.cs                                                  *
 *                                                                       *
 * This program is free software: you can redistribute it and/or modify  *
 * it under the terms of the GNU General Public License as published by  *
 * the Free Software Foundation, either version 3 of the License, or     *
 * (at your option) any later version.                                   *
 *                                                                       *
 * You should have received a copy of the GNU General Public License     *
 * along with this program. If not, see <http://www.gnu.org/licenses/>.  *
 ************************************************************************/

using Server.Collections;
using Server.ContextMenus;

namespace Server.Mobiles;

public abstract partial class BaseAI
{
    public virtual void GetContextMenuEntries(Mobile from, ref PooledRefList<ContextMenuEntry> list)
    {
        if (!from.Alive || !Mobile.Controlled || !from.InRange(Mobile, 16))
        {
            return;
        }

        if (from == Mobile.ControlMaster)
        {
            AddControlMasterEntries(ref list);
        }
        else if (Mobile.IsPetFriend(from))
        {
            AddPetFriendEntries(ref list);
        }
    }

    private void AddControlMasterEntries(ref PooledRefList<ContextMenuEntry> list)
    {
        var isDeadPet = Mobile.IsDeadPet;

        list.Add(new InternalEntry(3006111, 14, OrderType.Attack, !isDeadPet)); // Command: Kill
        list.Add(new InternalEntry(3006108, 14, OrderType.Follow, true));       // Command: Follow
        list.Add(new InternalEntry(3006107, 14, OrderType.Guard, !isDeadPet));  // Command: Guard
        list.Add(new InternalEntry(3006112, 14, OrderType.Stop, true));         // Command: Stop
        list.Add(new InternalEntry(3006114, 14, OrderType.Stay, true));         // Command: Stay

        if (Mobile.CanDrop)
        {
            list.Add(new InternalEntry(3006109, 14, OrderType.Drop, !isDeadPet)); // Command: Drop
        }

        list.Add(new InternalEntry(PetRenameGump.MenuCliloc, Server.Misc.RenameRequests.PetRange,
            OrderType.Rename, !Mobile.Summoned));

        if (!Mobile.Summoned && Mobile is not GrizzledMare)
        {
            list.Add(new InternalEntry(3006110, 14, OrderType.Friend, true));         // Add Friend
            list.Add(new InternalEntry(3006099, 14, OrderType.Unfriend, true));       // Remove Friend
            list.Add(new InternalEntry(3006113, 14, OrderType.Transfer, !isDeadPet)); // Transfer
        }

        list.Add(new InternalEntry(3006118, 14, OrderType.Release, true)); // Release
        list.Add(new TacticalDirectiveEntry(Mobile, !isDeadPet));
    }

    internal sealed class TacticalDirectiveEntry : ContextMenuEntry
    {
        // Cliloc 3006168 ("Toggle Special Moves") serves as the stock-client tactical stance toggle entry.
        public const int EntryCliloc = 3006168;

        public PetTacticalDirective NextDirective { get; }

        public TacticalDirectiveEntry(BaseCreature pet, bool enabled) : base(EntryCliloc, 14)
        {
            NextDirective = GetNextDirective(pet.TacticalDirective);
            Enabled = enabled;
        }

        public static PetTacticalDirective GetNextDirective(PetTacticalDirective current) =>
            current switch
            {
                PetTacticalDirective.Aggressive => PetTacticalDirective.Defensive,
                PetTacticalDirective.Defensive => PetTacticalDirective.Passive,
                PetTacticalDirective.Passive => PetTacticalDirective.DodgeTelegraph,
                PetTacticalDirective.DodgeTelegraph => PetTacticalDirective.TauntHold,
                _ => PetTacticalDirective.Aggressive
            };

        public override void OnClick(Mobile from, IEntity target)
        {
            if (!from.CheckAlive() || target is not BaseCreature bc || bc.Deleted || !bc.Controlled || bc.IsDeadPet)
            {
                return;
            }

            if (from != bc.ControlMaster)
            {
                return;
            }

            if (bc.CheckControlChance(from))
            {
                bc.TrySetTacticalDirective(from, GetNextDirective(bc.TacticalDirective), notifyOwner: true);
            }
        }
    }

    private void AddPetFriendEntries(ref PooledRefList<ContextMenuEntry> list)
    {
        var isDeadPet = Mobile.IsDeadPet;

        list.Add(new InternalEntry(3006108, 14, OrderType.Follow, true));     // Command: Follow
        list.Add(new InternalEntry(3006112, 14, OrderType.Stop, !isDeadPet)); // Command: Stop
        list.Add(new InternalEntry(3006114, 14, OrderType.Stay, true));       // Command: Stay
    }
}
