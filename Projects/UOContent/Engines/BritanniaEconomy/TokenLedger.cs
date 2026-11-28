using System;
using ModernUO.Serialization;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;

namespace Server.Items;

[SerializationGenerator(0)]
public partial class TokenLedger : Item
{
    public const long MaxBalance = 2_000_000_000L;

    [SerializableField(0)]
    [InvalidateProperties]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private long _tokens;

    [Constructible]
    public TokenLedger(long initialTokens = 0) : base(0x2253)
    {
        Hue = BritanniaToken.TokenHue;
        LootType = LootType.Blessed;
        _tokens = Math.Clamp(initialTokens, 0L, MaxBalance);
    }

    public override string DefaultName => "token ledger";
    public override double DefaultWeight => 1.0;

    public bool IsActiveFor(PlayerMobile player) =>
        !Deleted && player is { Deleted: false, Backpack: not null } && Parent == player.Backpack;

    public long AddTokens(long amount)
    {
        if (Deleted || amount <= 0)
        {
            return 0;
        }

        var space = MaxBalance - _tokens;
        if (space <= 0)
        {
            return 0;
        }

        var accepted = Math.Min(amount, space);
        Tokens = _tokens + accepted;
        return accepted;
    }

    public bool TryConsumeTokens(long amount)
    {
        if (Deleted || amount <= 0 || _tokens < amount)
        {
            return false;
        }

        Tokens = _tokens - amount;
        return true;
    }

    public long ConsumeUpTo(long amount)
    {
        if (Deleted || amount <= 0 || _tokens <= 0)
        {
            return 0;
        }

        var taken = Math.Min(_tokens, amount);
        Tokens = _tokens - taken;
        return taken;
    }

    public override void GetProperties(IPropertyList list)
    {
        base.GetProperties(list);
        list.Add(1060658, $"{"Tokens"}\t{_tokens:N0}");
        list.Add(1060658, $"{"Auto-Collect"}\t{"Keep in top-level backpack"}");
    }

    public override bool OnDragDrop(Mobile from, Item dropped)
    {
        if (from is not PlayerMobile player || !IsAccessibleTo(player))
        {
            return false;
        }

        if (dropped is not BritanniaToken token || token.Deleted)
        {
            player.SendMessage("Only Britannia tokens can be deposited into the token ledger.");
            return false;
        }

        var added = AddTokens(token.Amount);
        if (added <= 0)
        {
            player.SendMessage("Your token ledger is full.");
            return false;
        }

        if (added >= token.Amount)
        {
            token.Delete();
        }
        else
        {
            token.Amount -= (int)added;
        }

        player.PlaySound(0x2E6);
        player.SendMessage($"Deposited {added:N0} Britannia tokens. Balance: {_tokens:N0}.");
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

        TokenLedgerGump.DisplayTo(player, this);
    }

    public long DepositAllFromBackpack(PlayerMobile player)
    {
        if (Deleted || player?.Backpack == null)
        {
            return 0;
        }

        long totalDeposited = 0;
        using var stacks = player.Backpack.ListItemsByType<BritanniaToken>(true);
        for (var i = 0; i < stacks.Count; i++)
        {
            var stack = stacks[i];
            if (stack.Deleted || !stack.Movable)
            {
                continue;
            }

            var added = AddTokens(stack.Amount);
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
            player.SendMessage($"Deposited {totalDeposited:N0} Britannia tokens into your ledger.");
        }
        else
        {
            player.SendMessage("No Britannia tokens found in your backpack to deposit.");
        }

        return totalDeposited;
    }

    public bool TryWithdrawStack(PlayerMobile player, int amount)
    {
        if (Deleted || player is not { Deleted: false, Alive: true, Backpack: not null })
        {
            return false;
        }

        var clamped = (int)Math.Clamp(amount, 0, Math.Min(BritanniaToken.MaxStack, _tokens));
        if (clamped <= 0)
        {
            player.SendMessage("You do not have enough tokens in this ledger.");
            return false;
        }

        var stack = new BritanniaToken(clamped);
        if (!player.Backpack.TryDropItem(player, stack, false))
        {
            stack.Delete();
            player.SendMessage("Your backpack cannot hold the withdrawn token stack.");
            return false;
        }

        Tokens = _tokens - clamped;
        player.PlaySound(0x2E6);
        player.SendMessage($"Withdrew {clamped:N0} Britannia tokens.");
        return true;
    }

    private sealed class TokenLedgerGump : DynamicGump
    {
        private const int LabelHue = 0x481;
        private const int AccentHue = 0x59;
        private const int CustomTextId = 1;

        private readonly PlayerMobile _player;
        private readonly TokenLedger _ledger;

        private TokenLedgerGump(PlayerMobile player, TokenLedger ledger) : base(80, 80)
        {
            _player = player;
            _ledger = ledger;
        }

        public override bool Singleton => true;

        public static void DisplayTo(PlayerMobile player, TokenLedger ledger)
        {
            if (player is not { Deleted: false, NetState: not null } || ledger is not { Deleted: false })
            {
                return;
            }

            player.CloseGump<TokenLedgerGump>();
            player.SendGump(new TokenLedgerGump(player, ledger));
        }

        protected override void BuildLayout(ref DynamicGumpBuilder builder)
        {
            builder.AddPage();
            builder.AddBackground(0, 0, 380, 300, 0x13BE);
            builder.AddAlphaRegion(10, 10, 360, 280);

            builder.AddLabel(22, 16, AccentHue, "Britannia Token Ledger");
            builder.AddLabel(22, 44, LabelHue, $"Ledger Balance: {_ledger.Tokens:N0} Tokens");

            var status = _ledger.IsActiveFor(_player)
                ? "Auto-Collect: ACTIVE (top-level backpack)"
                : "Auto-Collect: INACTIVE (move to top-level pack)";
            builder.AddLabel(22, 68, _ledger.IsActiveFor(_player) ? 0x44 : 0x22, status);

            builder.AddButton(22, 102, 4005, 4007, 1);
            builder.AddLabel(58, 104, LabelHue, "Deposit all tokens from backpack");

            builder.AddButton(22, 134, 4005, 4007, 2);
            builder.AddLabel(58, 136, LabelHue, "Withdraw 100 Tokens");

            builder.AddButton(200, 134, 4005, 4007, 3);
            builder.AddLabel(236, 136, LabelHue, "Withdraw 1,000");

            builder.AddButton(22, 166, 4005, 4007, 4);
            builder.AddLabel(58, 168, LabelHue, "Withdraw 10,000");

            builder.AddButton(200, 166, 4005, 4007, 5);
            builder.AddLabel(236, 168, LabelHue, "Withdraw Max Stack");

            builder.AddLabel(22, 206, LabelHue, "Custom Withdraw (1 - 60,000):");
            builder.AddBackground(22, 228, 140, 26, 0xBB8);
            builder.AddTextEntry(28, 232, 128, 20, 0, CustomTextId, "1000");
            builder.AddButton(172, 230, 4005, 4007, 6);
            builder.AddLabel(208, 232, LabelHue, "Withdraw");

            builder.AddLabel(22, 266, 0x3B2, "Spend at the Turquoise Token Stone (Trinsic Bank).");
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
                        _ledger.TryWithdrawStack(_player, 100);
                        break;
                    }
                case 3:
                    {
                        _ledger.TryWithdrawStack(_player, 1000);
                        break;
                    }
                case 4:
                    {
                        _ledger.TryWithdrawStack(_player, 10000);
                        break;
                    }
                case 5:
                    {
                        _ledger.TryWithdrawStack(_player, BritanniaToken.MaxStack);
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
