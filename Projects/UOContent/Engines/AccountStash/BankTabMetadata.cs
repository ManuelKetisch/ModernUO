using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Unicode;
using ModernUO.CodeGeneratedEvents;
using Server.Items;
using Server.Mobiles;

namespace Server.Engines.AccountStash;

/// <summary>
/// Persisted metadata entry for one <see cref="BankTabBag"/> living inside a player's <see cref="BankBox"/>.
/// </summary>
public sealed class BankTabEntry
{
    public BankTabEntry(Serial bagSerial, string tabName, ushort iconGraphic, ushort hue, int sortOrder)
    {
        BagSerial = bagSerial;
        TabName = tabName;
        IconGraphic = iconGraphic;
        Hue = hue;
        SortOrder = sortOrder;
    }

    public Serial BagSerial { get; }

    public string TabName { get; set; }

    public ushort IconGraphic { get; set; }

    public ushort Hue { get; set; }

    public int SortOrder { get; set; }
}

/// <summary>
/// Stores per-player ordered <see cref="BankTabBag"/> metadata via <see cref="GenericPersistence"/>.
/// Never stores item state itself; orphaned or deleted bag serials are pruned automatically on load and access.
/// </summary>
public sealed class BankTabMetadata : GenericPersistence
{
    public const int MaxTabsPerPlayer = 16;
    public const int MaxTabNameBytes = 32;
    public const ushort DefaultIconGraphic = 0x0E76;

    private static readonly Dictionary<Serial, List<BankTabEntry>> _tabsByOwner = new();
    private static readonly BankTabEntry[] _emptyTabs = [];

    internal BankTabMetadata() : base("BankTabMetadata", 10)
    {
    }

    public static void Configure() => _ = new BankTabMetadata();

    [OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]
    public static void OnPlayerDeleted(PlayerMobile player)
    {
        if (player != null)
        {
            _tabsByOwner.Remove(player.Serial);
        }
    }

    /// <summary>
    /// Validates and sanitizes a raw UTF-8 tab name from untrusted wire input per ADR-002 §3.3.
    /// Rejects invalid UTF-8 sequences, oversized payloads (&gt; 32 B), control characters, and empty names.
    /// </summary>
    public static bool TrySanitizeTabName(ReadOnlySpan<byte> utf8Bytes, out string sanitized)
    {
        sanitized = null;

        if (utf8Bytes.IsEmpty || utf8Bytes.Length > MaxTabNameBytes || !Utf8.IsValid(utf8Bytes))
        {
            return false;
        }

        Span<char> decoded = stackalloc char[MaxTabNameBytes];
        if (!Encoding.UTF8.TryGetChars(utf8Bytes, decoded, out var charCount))
        {
            return false;
        }

        Span<char> filtered = stackalloc char[MaxTabNameBytes];
        var outLen = 0;

        for (var i = 0; i < charCount; i++)
        {
            var ch = decoded[i];
            if (ch < 0x20 || ch == 0x7F || char.IsControl(ch))
            {
                continue;
            }

            filtered[outLen++] = ch;
        }

        var trimmed = filtered.Slice(0, outLen).Trim();
        if (trimmed.IsEmpty)
        {
            return false;
        }

        if (Encoding.UTF8.GetByteCount(trimmed) > MaxTabNameBytes)
        {
            return false;
        }

        sanitized = new string(trimmed);
        return true;
    }

    /// <summary>
    /// Returns the ordered list of valid, live <see cref="BankTabEntry"/> records for <paramref name="owner"/>,
    /// pruning any deleted bags or bags no longer parented directly inside <paramref name="owner"/>'s <see cref="BankBox"/>.
    /// </summary>
    public static IReadOnlyList<BankTabEntry> GetValidTabs(Mobile owner)
    {
        if (owner == null || owner.Deleted)
        {
            return _emptyTabs;
        }

        if (!_tabsByOwner.TryGetValue(owner.Serial, out var list) || list.Count == 0)
        {
            return _emptyTabs;
        }

        var bank = owner.FindBankNoCreate();
        PruneAndCompact(owner.Serial, bank, list);

        return list.Count == 0 ? _emptyTabs : list;
    }

    internal static bool TryAddTab(
        Mobile owner,
        BankTabBag bag,
        string tabName,
        ushort iconGraphic,
        ushort hue,
        out BankTabEntry entry
    )
    {
        entry = null;

        if (owner == null || owner.Deleted || bag == null || bag.Deleted || string.IsNullOrEmpty(tabName))
        {
            return false;
        }

        var bank = owner.FindBankNoCreate();
        if (bank == null || bag.Parent != bank)
        {
            return false;
        }

        if (!_tabsByOwner.TryGetValue(owner.Serial, out var list))
        {
            list = new List<BankTabEntry>(4);
            _tabsByOwner[owner.Serial] = list;
        }
        else
        {
            PruneAndCompact(owner.Serial, bank, list);
            if (!_tabsByOwner.ContainsKey(owner.Serial))
            {
                _tabsByOwner[owner.Serial] = list;
            }
        }

        if (list.Count >= MaxTabsPerPlayer)
        {
            return false;
        }

        var cleanIcon = iconGraphic == 0 ? DefaultIconGraphic : iconGraphic;
        var cleanHue = (ushort)(hue & 0x3FFF);
        entry = new BankTabEntry(bag.Serial, tabName, cleanIcon, cleanHue, list.Count);
        list.Add(entry);
        return true;
    }

    internal static bool TryUpdateTab(
        Mobile owner,
        int tabIndex,
        string tabName,
        ushort iconGraphic,
        ushort hue,
        out BankTabBag bag
    )
    {
        bag = null;

        if (owner == null || owner.Deleted || tabIndex < 0 || string.IsNullOrEmpty(tabName))
        {
            return false;
        }

        var bank = owner.FindBankNoCreate();
        if (bank == null || !_tabsByOwner.TryGetValue(owner.Serial, out var list))
        {
            return false;
        }

        PruneAndCompact(owner.Serial, bank, list);

        if (tabIndex >= list.Count)
        {
            return false;
        }

        var entry = list[tabIndex];
        if (World.FindItem(entry.BagSerial) is not BankTabBag { Deleted: false } found || found.Parent != bank)
        {
            PruneAndCompact(owner.Serial, bank, list);
            return false;
        }

        var cleanIcon = iconGraphic == 0 ? entry.IconGraphic : iconGraphic;
        var cleanHue = (ushort)(hue & 0x3FFF);

        entry.TabName = tabName;
        entry.IconGraphic = cleanIcon;
        entry.Hue = cleanHue;

        bag = found;
        return true;
    }

    internal static bool TryGetTabBag(Mobile owner, int tabIndex, out BankTabBag bag)
    {
        bag = null;

        if (owner == null || owner.Deleted || tabIndex < 0)
        {
            return false;
        }

        var bank = owner.FindBankNoCreate();
        if (bank == null || !_tabsByOwner.TryGetValue(owner.Serial, out var list))
        {
            return false;
        }

        PruneAndCompact(owner.Serial, bank, list);

        if (tabIndex >= list.Count)
        {
            return false;
        }

        var entry = list[tabIndex];
        if (World.FindItem(entry.BagSerial) is BankTabBag { Deleted: false } found && found.Parent == bank)
        {
            bag = found;
            return true;
        }

        PruneAndCompact(owner.Serial, bank, list);
        return false;
    }

    internal static bool TryRemoveTab(Mobile owner, int tabIndex, out BankTabBag bag)
    {
        bag = null;

        if (owner == null || owner.Deleted || tabIndex < 0)
        {
            return false;
        }

        var bank = owner.FindBankNoCreate();
        if (bank == null || !_tabsByOwner.TryGetValue(owner.Serial, out var list))
        {
            return false;
        }

        PruneAndCompact(owner.Serial, bank, list);

        if (tabIndex >= list.Count)
        {
            return false;
        }

        var entry = list[tabIndex];
        bag = World.FindItem(entry.BagSerial) as BankTabBag;
        list.RemoveAt(tabIndex);
        CompactSortOrder(owner.Serial, list);
        return true;
    }

    internal static void NotifyBagDeleted(BankTabBag bag)
    {
        if (bag == null)
        {
            return;
        }

        var bagSerial = bag.Serial;
        var owner = bag.Owner;
        if (owner != null && _tabsByOwner.TryGetValue(owner.Serial, out var ownerList))
        {
            if (RemoveBySerial(owner.Serial, ownerList, bagSerial))
            {
                return;
            }
        }

        Serial emptyOwnerKey = Serial.Zero;
        foreach (var (ownerSerial, list) in _tabsByOwner)
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].BagSerial == bagSerial)
                {
                    list.RemoveAt(i);
                    for (var j = 0; j < list.Count; j++)
                    {
                        list[j].SortOrder = j;
                    }

                    if (list.Count == 0)
                    {
                        emptyOwnerKey = ownerSerial;
                    }

                    break;
                }
            }
        }

        if (emptyOwnerKey != Serial.Zero)
        {
            _tabsByOwner.Remove(emptyOwnerKey);
        }
    }

    internal static void ClearAllForTesting() => _tabsByOwner.Clear();

    public override void Serialize(IGenericWriter writer)
    {
        writer.WriteEncodedInt(0);

        var validOwners = new List<(Mobile Owner, List<(BankTabBag Bag, BankTabEntry Entry)> Tabs)>(_tabsByOwner.Count);

        foreach (var (ownerSerial, list) in _tabsByOwner)
        {
            var owner = World.FindMobile(ownerSerial);
            if (owner == null || owner.Deleted)
            {
                continue;
            }

            var bank = owner.FindBankNoCreate();
            if (bank == null || bank.Deleted)
            {
                continue;
            }

            var validTabs = new List<(BankTabBag Bag, BankTabEntry Entry)>(list.Count);
            for (var i = 0; i < list.Count && validTabs.Count < MaxTabsPerPlayer; i++)
            {
                var entry = list[i];
                if (World.FindItem(entry.BagSerial) is BankTabBag { Deleted: false } bag && bag.Parent == bank)
                {
                    validTabs.Add((bag, entry));
                }
            }

            if (validTabs.Count > 0)
            {
                validOwners.Add((owner, validTabs));
            }
        }

        writer.WriteEncodedInt(validOwners.Count);
        for (var i = 0; i < validOwners.Count; i++)
        {
            var (owner, tabs) = validOwners[i];
            writer.Write(owner);
            writer.WriteEncodedInt(tabs.Count);
            for (var j = 0; j < tabs.Count; j++)
            {
                var (bag, entry) = tabs[j];
                writer.Write(bag);
                writer.Write(entry.TabName);
                writer.Write(entry.IconGraphic);
                writer.Write(entry.Hue);
                writer.WriteEncodedInt(j);
            }
        }
    }

    public override void Deserialize(IGenericReader reader)
    {
        _tabsByOwner.Clear();

        var version = reader.ReadEncodedInt();
        if (version != 0)
        {
            return;
        }

        var ownerCount = reader.ReadEncodedInt();
        for (var i = 0; i < ownerCount; i++)
        {
            var owner = reader.ReadEntity<Mobile>();
            var tabCount = reader.ReadEncodedInt();
            var bank = owner is { Deleted: false } ? owner.FindBankNoCreate() : null;
            List<BankTabEntry> loaded = null;

            for (var j = 0; j < tabCount; j++)
            {
                var bag = reader.ReadEntity<BankTabBag>();
                var tabName = reader.ReadString();
                var iconGraphic = reader.ReadUShort();
                var hue = reader.ReadUShort();
                var sortOrder = reader.ReadEncodedInt();

                if (owner == null || owner.Deleted || bank == null || bank.Deleted ||
                    bag == null || bag.Deleted || bag.Parent != bank)
                {
                    continue;
                }

                loaded ??= new List<BankTabEntry>(Math.Min(tabCount, MaxTabsPerPlayer));
                if (loaded.Count >= MaxTabsPerPlayer)
                {
                    continue;
                }

                var cleanName = string.IsNullOrWhiteSpace(tabName) ? $"Tab {loaded.Count + 1}" : tabName;
                var cleanIcon = iconGraphic == 0 ? DefaultIconGraphic : iconGraphic;
                loaded.Add(new BankTabEntry(bag.Serial, cleanName, cleanIcon, (ushort)(hue & 0x3FFF), sortOrder));
            }

            if (owner != null && loaded is { Count: > 0 })
            {
                loaded.Sort(static (a, b) => a.SortOrder.CompareTo(b.SortOrder));
                for (var k = 0; k < loaded.Count; k++)
                {
                    loaded[k].SortOrder = k;
                }

                _tabsByOwner[owner.Serial] = loaded;
            }
        }
    }

    private static void PruneAndCompact(Serial ownerSerial, BankBox bank, List<BankTabEntry> list)
    {
        var changed = false;

        for (var i = list.Count - 1; i >= 0; i--)
        {
            var entry = list[i];
            if (bank == null || bank.Deleted ||
                World.FindItem(entry.BagSerial) is not BankTabBag { Deleted: false } bag ||
                bag.Parent != bank)
            {
                list.RemoveAt(i);
                changed = true;
            }
        }

        if (changed)
        {
            CompactSortOrder(ownerSerial, list);
        }
    }

    private static bool RemoveBySerial(Serial ownerSerial, List<BankTabEntry> list, Serial bagSerial)
    {
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (list[i].BagSerial == bagSerial)
            {
                list.RemoveAt(i);
                CompactSortOrder(ownerSerial, list);
                return true;
            }
        }

        return false;
    }

    private static void CompactSortOrder(Serial ownerSerial, List<BankTabEntry> list)
    {
        if (list.Count == 0)
        {
            _tabsByOwner.Remove(ownerSerial);
            return;
        }

        for (var i = 0; i < list.Count; i++)
        {
            list[i].SortOrder = i;
        }
    }
}
