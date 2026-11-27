using System;
using System.Buffers;
using System.Text;
using Server.Buffers;
using Server.Engines.ModernProtocol;
using Server.Items;
using Server.Network;

namespace Server.Engines.AccountStash;

/// <summary>
/// Server-authoritative <c>0x07 StashTabSync</c> handler (ADR-002 §3.3).
/// Metadata-only: manages <see cref="BankTabBag"/> lifecycle and tab presentation inside a player's
/// open <see cref="BankBox"/> without adding any custom item-move RPCs.
/// </summary>
public static class StashTabSyncHandler
{
    public const byte SubOpRequestSnapshot = 0x01;
    public const byte SubOpSnapshot = 0x02;
    public const byte SubOpCreateTab = 0x03;
    public const byte SubOpUpdateTab = 0x04;
    public const byte SubOpDeleteTab = 0x05;

    public const int SnapshotHeaderSize = 6; // u8 subOp + u32 bankBoxSerial + u8 tabCount
    public const int MaxSnapshotPayloadBytes =
        SnapshotHeaderSize + BankTabMetadata.MaxTabsPerPlayer * (10 + BankTabMetadata.MaxTabNameBytes);

    [CallPriority(12)]
    public static void Configure() => RegisterHandlers();

    internal static void RegisterHandlers()
    {
        ModernProtocolRouter.RegisterHandler(
            ModernProtocolPackets.OpStashTabSync,
            ModernClientCaps.Cap_StashTabs,
            HandleIncoming
        );
    }

    /// <summary>
    /// Serializes a <c>0x02 Snapshot</c> payload into <paramref name="destination"/> and returns the byte count written.
    /// Exact ADR-002 §3.3 wire layout:
    /// <c>(u8 subOp=0x02, u32 bankBoxSerial, u8 tabCount [&lt;=16], [tabCount * (u8 tabIndex, u32 containerSerial, u16 iconId, u16 hue, u8 nameLen [&lt;=32], utf8[nameLen])])</c>.
    /// </summary>
    public static int WriteSnapshotPayload(Span<byte> destination, Mobile owner, BankBox bank)
    {
        var tabs = BankTabMetadata.GetValidTabs(owner);
        var tabCount = Math.Min(tabs.Count, BankTabMetadata.MaxTabsPerPlayer);
        var bankSerial = bank is { Deleted: false } ? bank.Serial.Value : 0u;

        var writer = new SpanWriter(destination);
        writer.Write(SubOpSnapshot);
        writer.Write(bankSerial);
        writer.Write((byte)tabCount);

        Span<byte> utf8Buf = stackalloc byte[BankTabMetadata.MaxTabNameBytes];

        for (var i = 0; i < tabCount; i++)
        {
            var tab = tabs[i];
            var nameLen = EncodeTruncatedUtf8(tab.TabName, utf8Buf);

            writer.Write((byte)i);
            writer.Write(tab.BagSerial.Value);
            writer.Write(tab.IconGraphic);
            writer.Write((ushort)(tab.Hue & 0x3FFF));
            writer.Write((byte)nameLen);
            for (var b = 0; b < nameLen; b++)
            {
                writer.Write(utf8Buf[b]);
            }
        }

        return writer.BytesWritten;
    }

    /// <summary>
    /// Pushes an authoritative <c>0x02 Snapshot</c> frame to <paramref name="ns"/> if <c>Cap_StashTabs</c> is enabled.
    /// </summary>
    public static bool SendSnapshot(NetState ns, Mobile owner, BankBox bank)
    {
        if (ns == null || owner == null || owner.Deleted)
        {
            return false;
        }

        var rented = STArrayPool<byte>.Shared.Rent(MaxSnapshotPayloadBytes);
        try
        {
            var bytesWritten = WriteSnapshotPayload(rented.AsSpan(0, MaxSnapshotPayloadBytes), owner, bank);
            return ModernProtocolPackets.TrySendFrame(
                ns,
                ModernClientCaps.Cap_StashTabs,
                ModernProtocolPackets.OpStashTabSync,
                rented.AsSpan(0, bytesWritten)
            );
        }
        finally
        {
            STArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static void HandleIncoming(NetState ns, ModernClientCaps caps, SpanReader reader)
    {
        if (ns?.Mobile is not { Deleted: false } from || !caps.HasCap(ModernClientCaps.Cap_StashTabs))
        {
            return;
        }

        if (reader.Remaining < 1)
        {
            return;
        }

        var subOp = reader.ReadByte();
        switch (subOp)
        {
            case SubOpRequestSnapshot:
            {
                HandleRequestSnapshot(ns, from, ref reader);
                break;
            }
            case SubOpCreateTab:
            {
                HandleCreateTab(ns, from, ref reader);
                break;
            }
            case SubOpUpdateTab:
            {
                HandleUpdateTab(ns, from, ref reader);
                break;
            }
            case SubOpDeleteTab:
            {
                HandleDeleteTab(ns, from, ref reader);
                break;
            }
        }
    }

    private static bool CanAccessBank(Mobile from, BankBox bank) =>
        from is { Deleted: false, Alive: true }
        && bank is { Deleted: false, Opened: true }
        && bank.IsAccessibleTo(from);

    private static void HandleRequestSnapshot(NetState ns, Mobile from, ref SpanReader reader)
    {
        if (reader.Remaining != 0)
        {
            return;
        }

        var bank = from.FindBankNoCreate();
        if (!CanAccessBank(from, bank))
        {
            return;
        }

        SendSnapshot(ns, from, bank);
    }

    private static void HandleCreateTab(NetState ns, Mobile from, ref SpanReader reader)
    {
        // (u16 iconId, u16 hue, u8 nameLen [<=32], utf8[nameLen])
        if (reader.Remaining < 5)
        {
            return;
        }

        var iconId = reader.ReadUInt16();
        var hue = reader.ReadUInt16();
        var nameLen = reader.ReadByte();
        if (nameLen > BankTabMetadata.MaxTabNameBytes || reader.Remaining != nameLen)
        {
            return;
        }

        Span<byte> nameBytes = stackalloc byte[BankTabMetadata.MaxTabNameBytes];
        for (var i = 0; i < nameLen; i++)
        {
            nameBytes[i] = reader.ReadByte();
        }

        var bank = from.FindBankNoCreate();
        if (!CanAccessBank(from, bank))
        {
            RejectMutation(ns, from, bank, "You must have your bank box open to create a stash tab.");
            return;
        }

        if (!BankTabMetadata.TrySanitizeTabName(nameBytes.Slice(0, nameLen), out var tabName))
        {
            RejectMutation(ns, from, bank, "That stash tab name is invalid.");
            return;
        }

        var existingTabs = BankTabMetadata.GetValidTabs(from);
        if (existingTabs.Count >= BankTabMetadata.MaxTabsPerPlayer)
        {
            RejectMutation(ns, from, bank, "You have reached the maximum of 16 bank stash tabs.");
            return;
        }

        var cleanIcon = iconId == 0 ? BankTabMetadata.DefaultIconGraphic : iconId;
        var cleanHue = (ushort)(hue & 0x3FFF);
        // Keep BankTabBag.ItemID fixed to DefaultIconGraphic so untrusted iconId never corrupts stock clients.
        var bag = new BankTabBag(from, tabName, cleanHue);

        if (!bank.CheckHold(from, bag, false, true))
        {
            bag.Delete();
            RejectMutation(ns, from, bank, "Your bank box does not have enough room for another stash tab.");
            return;
        }

        bank.DropItem(bag);
        if (bag.Parent != bank)
        {
            bag.Delete();
            RejectMutation(ns, from, bank, "Could not place the new stash tab inside your bank box.");
            return;
        }

        if (!BankTabMetadata.TryAddTab(from, bag, tabName, cleanIcon, cleanHue, out _))
        {
            bag.Delete();
            RejectMutation(ns, from, bank, "You have reached the maximum of 16 bank stash tabs.");
            return;
        }

        SendSnapshot(ns, from, bank);
    }

    private static void HandleUpdateTab(NetState ns, Mobile from, ref SpanReader reader)
    {
        // (u8 tabIndex, u16 iconId, u16 hue, u8 nameLen [<=32], utf8[nameLen])
        if (reader.Remaining < 6)
        {
            return;
        }

        var tabIndex = reader.ReadByte();
        var iconId = reader.ReadUInt16();
        var hue = reader.ReadUInt16();
        var nameLen = reader.ReadByte();
        if (nameLen > BankTabMetadata.MaxTabNameBytes || reader.Remaining != nameLen)
        {
            return;
        }

        Span<byte> nameBytes = stackalloc byte[BankTabMetadata.MaxTabNameBytes];
        for (var i = 0; i < nameLen; i++)
        {
            nameBytes[i] = reader.ReadByte();
        }

        var bank = from.FindBankNoCreate();
        if (!CanAccessBank(from, bank))
        {
            RejectMutation(ns, from, bank, "You must have your bank box open to rename a stash tab.");
            return;
        }

        if (!BankTabMetadata.TrySanitizeTabName(nameBytes.Slice(0, nameLen), out var tabName))
        {
            RejectMutation(ns, from, bank, "That stash tab name is invalid.");
            return;
        }

        if (!BankTabMetadata.TryUpdateTab(from, tabIndex, tabName, iconId, hue, out var bag))
        {
            RejectMutation(ns, from, bank, "That stash tab could not be found.");
            return;
        }

        bag.Name = tabName;
        bag.Hue = hue & 0x3FFF;
        bag.InvalidateProperties();
        SendSnapshot(ns, from, bank);
    }

    private static void HandleDeleteTab(NetState ns, Mobile from, ref SpanReader reader)
    {
        // (u8 tabIndex)
        if (reader.Remaining != 1)
        {
            return;
        }

        var tabIndex = reader.ReadByte();
        var bank = from.FindBankNoCreate();
        if (!CanAccessBank(from, bank))
        {
            RejectMutation(ns, from, bank, "You must have your bank box open to delete a stash tab.");
            return;
        }

        if (!BankTabMetadata.TryGetTabBag(from, tabIndex, out var bag))
        {
            RejectMutation(ns, from, bank, "That stash tab could not be found.");
            return;
        }

        if (bag.Items.Count > 0)
        {
            RejectMutation(ns, from, bank, "You must empty a stash tab before deleting it.");
            return;
        }

        if (!BankTabMetadata.TryRemoveTab(from, tabIndex, out var removedBag))
        {
            RejectMutation(ns, from, bank, "That stash tab could not be deleted.");
            return;
        }

        if (removedBag is { Deleted: false })
        {
            removedBag.Delete();
        }

        SendSnapshot(ns, from, bank);
    }

    private static void RejectMutation(NetState ns, Mobile from, BankBox bank, string message)
    {
        from.SendMessage(0x22, message);
        SendSnapshot(ns, from, bank);
    }

    private static int EncodeTruncatedUtf8(string text, Span<byte> destination)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var span = text.AsSpan();
        var len = span.Length;
        while (len > 0 && Encoding.UTF8.GetByteCount(span.Slice(0, len)) > destination.Length)
        {
            len--;
        }

        return len > 0 ? Encoding.UTF8.GetBytes(span.Slice(0, len), destination) : 0;
    }
}
