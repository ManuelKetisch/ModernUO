using System;
using ModernUO.Serialization;
using Server.Engines.BritanniaEconomy;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;

namespace Server.Items;

[SerializationGenerator(0)]
public partial class BritanniaDollarLedger : Item
{
    public const long MaxBalance = 2_000_000_000L;

    [SerializableField(0)]
    [InvalidateProperties]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private long _dollars;

    [Constructible]
    public BritanniaDollarLedger(long initialDollars = 0) : this(0x2254, initialDollars)
    {
    }

    protected BritanniaDollarLedger(int itemId, long initialDollars) : base(itemId)
    {
        Hue = BritanniaDollar.DollarHue;
        LootType = LootType.Blessed;
        _dollars = Math.Clamp(initialDollars, 0L, MaxBalance);
    }

    public override string DefaultName => "Britannia dollar ledger";
    public override double DefaultWeight => 1.0;

    public bool IsActiveFor(PlayerMobile player) =>
        !Deleted && player is { Deleted: false, Backpack: not null } && Parent == player.Backpack;

    public long AddDollars(long amount)
    {
        if (Deleted || amount <= 0)
        {
            return 0;
        }

        var space = MaxBalance - _dollars;
        if (space <= 0)
        {
            return 0;
        }

        var accepted = Math.Min(amount, space);
        Dollars = _dollars + accepted;
        return accepted;
    }

    public bool TryConsumeDollars(long amount)
    {
        if (Deleted || amount <= 0 || _dollars < amount)
        {
            return false;
        }

        Dollars = _dollars - amount;
        return true;
    }

    public long ConsumeUpTo(long amount)
    {
        if (Deleted || amount <= 0 || _dollars <= 0)
        {
            return 0;
        }

        var taken = Math.Min(_dollars, amount);
        Dollars = _dollars - taken;
        return taken;
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Britannia Dollars"}\t{_dollars:N0}");
        list.Add(1060658, $"{"Auto-Collect"}\t{"Keep in top-level backpack"}");
    }

    public override bool OnDragDrop(Mobile from, Item dropped)
    {
        if (from is not PlayerMobile player || !IsAccessibleTo(player))
        {
            return false;
        }

        if (dropped is not BritanniaDollar bd || bd.Deleted)
        {
            player.SendMessage("Only Britannia dollars can be deposited here.");
            return false;
        }

        var added = AddDollars(bd.Amount);
        if (added <= 0)
        {
            player.SendMessage("Your Britannia dollar ledger is full.");
            return false;
        }

        if (added >= bd.Amount)
        {
            bd.Delete();
        }
        else
        {
            bd.Amount -= (int)added;
        }

        player.PlaySound(0x2E6);
        player.SendMessage($"Deposited {added:N0} Britannia dollars. Balance: {_dollars:N0} BD.");
        return true;
    }

    public override void OnDoubleClick(Mobile from)
    {
        if (from is not PlayerMobile player)
        {
            return;
        }

        if (!IsChildOf(player.Backpack) && !IsChildOf(player.FindBankNoCreate()))
        {
            player.SendLocalizedMessage(1042001); // That must be in your pack for you to use it.
            return;
        }

        BritanniaDollarLedgerGump.DisplayTo(player, this);
    }

    public long DepositAllFromBackpack(PlayerMobile player)
    {
        if (Deleted || player?.Backpack == null)
        {
            return 0;
        }

        long totalDeposited = 0;
        using var stacks = player.Backpack.ListItemsByType<BritanniaDollar>(true);
        for (var i = 0; i < stacks.Count; i++)
        {
            var stack = stacks[i];
            if (stack.Deleted || !stack.Movable)
            {
                continue;
            }

            var added = AddDollars(stack.Amount);
            if (added <= 0)
            {
                break;
            }

            totalDeposited += added;
            if (added >= stack.Amount)
            {
                stack.Delete();
            }
            else
            {
                stack.Amount -= (int)added;
                break;
            }
        }

        if (totalDeposited > 0)
        {
            player.PlaySound(0x2E6);
            player.SendMessage($"Deposited {totalDeposited:N0} Britannia dollars.");
        }
        else
        {
            player.SendMessage("No physical Britannia dollars found in your backpack.");
        }

        return totalDeposited;
    }

    public bool TryWithdrawStack(PlayerMobile player, int amount)
    {
        if (Deleted || player is not { Deleted: false, Alive: true, Backpack: not null })
        {
            return false;
        }

        var clamped = (int)Math.Clamp(amount, 0, Math.Min(BritanniaDollar.MaxStack, _dollars));
        if (clamped <= 0)
        {
            player.SendMessage("You do not have enough Britannia dollars stored here.");
            return false;
        }

        var stack = new BritanniaDollar(clamped);
        if (!player.Backpack.TryDropItem(player, stack, false))
        {
            stack.Delete();
            player.SendMessage("Your backpack cannot hold the withdrawn Britannia dollars.");
            return false;
        }

        Dollars = _dollars - clamped;
        player.PlaySound(0x2E6);
        player.SendMessage($"Withdrew {clamped:N0} Britannia dollars.");
        return true;
    }

    private sealed class BritanniaDollarLedgerGump : DynamicGump
    {
        private const int LabelHue = 0x481;
        private const int CustomTextId = 1;

        private readonly PlayerMobile _player;
        private readonly BritanniaDollarLedger _ledger;

        private BritanniaDollarLedgerGump(PlayerMobile player, BritanniaDollarLedger ledger) : base(80, 80)
        {
            _player = player;
            _ledger = ledger;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, BritanniaDollarLedger ledger)
        {
            if (player is not { Deleted: false, NetState: not null } || ledger is not { Deleted: false })
            {
                return;
            }

            player.CloseGump<BritanniaDollarLedgerGump>();
            player.SendGump(new BritanniaDollarLedgerGump(player, ledger));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            var earned = BritanniaEconomyState.GetLifetimeBdEarned(_player.Account);
            var spent = BritanniaEconomyState.GetLifetimeBdSpent(_player.Account);
            var next100 = ((earned / 100) + 1) * 100;

            builder.AddPage();
            builder.AddBackground(0, 0, 400, 330, 0x13BE);
            builder.AddAlphaRegion(10, 10, 380, 310);

            builder.AddLabel(22, 16, LabelHue, "Britannia Dollar Ledger");
            builder.AddLabel(22, 42, 0x59, $"Stored Balance: {_ledger.Dollars:N0} BD");
            builder.AddLabel(22, 64, LabelHue, $"Account Lifetime: {earned:N0} earned  |  {spent:N0} spent");
            builder.AddLabel(22, 86, 0x35, $"Next 100 BD Milestone: {earned:N0} / {next100:N0} BD");

            var status = _ledger.IsActiveFor(_player)
                ? "Auto-Collect: ACTIVE (top-level backpack)"
                : "Auto-Collect: INACTIVE (move to top-level pack)";
            builder.AddLabel(22, 110, _ledger.IsActiveFor(_player) ? 0x44 : 0x22, status);

            builder.AddButton(22, 142, 4005, 4007, 1);
            builder.AddLabel(58, 144, LabelHue, "Deposit all BD from backpack");

            builder.AddButton(22, 174, 4005, 4007, 2);
            builder.AddLabel(58, 176, LabelHue, "Withdraw 10 BD");

            builder.AddButton(205, 174, 4005, 4007, 3);
            builder.AddLabel(241, 176, LabelHue, "Withdraw 50 BD");

            builder.AddButton(22, 206, 4005, 4007, 4);
            builder.AddLabel(58, 208, LabelHue, "Withdraw 100 BD");

            builder.AddButton(205, 206, 4005, 4007, 5);
            builder.AddLabel(241, 208, LabelHue, "Withdraw Max Stack");

            builder.AddLabel(22, 242, LabelHue, "Custom Withdraw (1 - 60,000):");
            builder.AddBackground(22, 264, 140, 26, 0xBB8);
            builder.AddTextEntry(28, 268, 128, 20, 0, CustomTextId, "25");
            builder.AddButton(172, 266, 4005, 4007, 6);
            builder.AddLabel(208, 268, LabelHue, "Withdraw");

            builder.AddLabel(22, 298, 0x3B2, "Enter the White Moongate at Trinsic Bank to spend BD.");
        }

        public override void OnResponse(NetState sender, in RelayInfo info)
        {
            if (sender.Mobile != _player || _ledger.Deleted || !_player.CheckAlive() || info.ButtonID == 0)
            {
                return;
            }

            if (!_ledger.IsChildOf(_player.Backpack) && !_ledger.IsChildOf(_player.FindBankNoCreate()))
            {
                _player.SendLocalizedMessage(1042001);
                return;
            }

            switch (info.ButtonID)
            {
                case 1:
                    {
                        _ledger.DepositAllFromBackpack(_player);
                        break;
                    }
                case 2:
                    {
                        _ledger.TryWithdrawStack(_player, 10);
                        break;
                    }
                case 3:
                    {
                        _ledger.TryWithdrawStack(_player, 50);
                        break;
                    }
                case 4:
                    {
                        _ledger.TryWithdrawStack(_player, 100);
                        break;
                    }
                case 5:
                    {
                        _ledger.TryWithdrawStack(_player, BritanniaDollar.MaxStack);
                        break;
                    }
                case 6:
                    {
                        var text = info.GetTextEntry(CustomTextId)?.Trim();
                        if (int.TryParse(text, out var custom) && custom > 0)
                        {
                            _ledger.TryWithdrawStack(_player, custom);
                        }
                        else
                        {
                            _player.SendMessage("Enter a valid positive number to withdraw.");
                        }

                        break;
                    }
            }

            DisplayTo(_player, _ledger);
        }
    }
}
