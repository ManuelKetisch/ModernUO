using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using Server.Collections;
using Server.Engines.WeaponLeveling;
using Server.Items;
using Server.Mobiles;
using Server.Network;

namespace Server.Engines.ModernProtocol;

/// <summary>
/// Locked <c>0x06 StructuredItemTooltip</c> slot kind enum (ADR-002 §3.4.1).
/// </summary>
public enum TooltipSlotKind : byte
{
    None = 0,
    OneHandedWeapon = 1,
    TwoHandedWeapon = 2,
    Shield = 3,
    Helmet = 4,
    Neck = 5,
    Arms = 6,
    Gloves = 7,
    Chest = 8,
    Legs = 9,
    Shoes = 10,
    CloakOrQuiver = 11,
    Waist = 12,
    Talisman = 13,
    Ring = 14,
    Bracelet = 15,
    Earrings = 16,
    Utility = 17,
    Robe = 18
}

/// <summary>
/// Locked <c>0x06 StructuredItemTooltip</c> rarity enum (ADR-002 §3.4.2).
/// </summary>
public enum TooltipRarity : byte
{
    Common = 0,
    Uncommon = 1,
    Rare = 2,
    Epic = 3,
    Legendary = 4,
    Mythic = 5
}

/// <summary>
/// Locked <c>0x06 StructuredItemTooltip</c> stat identifier table (ADR-002 §3.4.3).
/// </summary>
public enum TooltipStatId : ushort
{
    // Weapon Core (0x0001..0x001F)
    WeaponDamageRange = 0x0001,
    WeaponSpeedMs = 0x0002,
    WeaponHandedness = 0x0003,
    WeaponMaxRange = 0x0004,
    WeaponMinThrowRange = 0x0005,
    WeaponSkill = 0x0006,
    PhysDamagePct = 0x0007,
    FireDamagePct = 0x0008,
    ColdDamagePct = 0x0009,
    PoisonDamagePct = 0x000A,
    EnergyDamagePct = 0x000B,
    ChaosDamagePct = 0x000C,
    DirectDamagePct = 0x000D,
    WeaponBalanced = 0x000E,
    WeaponVelocity = 0x000F,
    PoisonCharges = 0x0010,

    // Shared AosAttribute (0x0020..0x003F)
    RegenHits = 0x0020,
    RegenStam = 0x0021,
    RegenMana = 0x0022,
    DefendChance = 0x0023,
    AttackChance = 0x0024,
    BonusStr = 0x0025,
    BonusDex = 0x0026,
    BonusInt = 0x0027,
    BonusHits = 0x0028,
    BonusStam = 0x0029,
    BonusMana = 0x002A,
    WeaponDamage = 0x002B,
    WeaponSpeed = 0x002C,
    SpellDamage = 0x002D,
    CastRecovery = 0x002E,
    CastSpeed = 0x002F,
    LowerManaCost = 0x0030,
    LowerRegCost = 0x0031,
    ReflectPhysical = 0x0032,
    EnhancePotions = 0x0033,
    Luck = 0x0034,
    SpellChanneling = 0x0035,
    NightSight = 0x0036,
    IncreasedKarmaLoss = 0x0037,

    // Weapon & Armor Attributes (0x0040..0x005F)
    LowerStatReq = 0x0040,
    SelfRepair = 0x0041,
    HitLeechHits = 0x0042,
    HitLeechStam = 0x0043,
    HitLeechMana = 0x0044,
    HitLowerAttack = 0x0045,
    HitLowerDefend = 0x0046,
    HitMagicArrow = 0x0047,
    HitHarm = 0x0048,
    HitFireball = 0x0049,
    HitLightning = 0x004A,
    HitDispel = 0x004B,
    HitColdArea = 0x004C,
    HitFireArea = 0x004D,
    HitPoisonArea = 0x004E,
    HitEnergyArea = 0x004F,
    HitPhysicalArea = 0x0050,
    UseBestSkill = 0x0051,
    MageWeapon = 0x0052,
    DurabilityBonus = 0x0053,
    MageArmor = 0x0054,

    // Elemental Resists (0x0060..0x006F)
    PhysicalResist = 0x0060,
    FireResist = 0x0061,
    ColdResist = 0x0062,
    PoisonResist = 0x0063,
    EnergyResist = 0x0064,

    // Durability, Metadata, Slayers, Excelsior & Traits (0x0070..0x008F)
    Durability = 0x0070,
    StrengthReq = 0x0071,
    ArtifactRarity = 0x0072,
    QuiverDamageMod = 0x0073,
    TalismanKiller = 0x0074,
    TalismanProtection = 0x0075,
    TalismanExceptional = 0x0076,
    TalismanSuccess = 0x0077,
    Slayer = 0x0078,
    WeaponLevel = 0x0079,
    MaterialGrade = 0x007A,
    TraitSockets = 0x007B,
    TraitRelicTier = 0x007C,

    // Skill Bonuses (0x0100 + (u16)SkillName)
    SkillBonusBase = 0x0100
}

public readonly record struct TooltipStatEntry(TooltipStatId StatId, int Value, int MaxValue = 0);

/// <summary>
/// Bidirectional <c>0x06 StructuredItemTooltip</c> handler (ADR-002 §3.3, §3.4, §4.5, §4.6).
/// Supplements stock <c>0xD6</c> OPL with lossless typed stats, monotonic per-item <c>revisionSeq</c>,
/// deterministic priority truncation, and strict visibility/ownership authorization.
/// </summary>
public static class StructuredTooltipHandler
{
    public const int RequestPayloadSize = 4;
    public const int SnapshotHeaderSize = 16;
    public const int StatEntrySize = 10;

    /// <summary>
    /// Protocol ceiling from ADR-002 §3.3 (<c>64</c> entries).
    /// </summary>
    public const int MaxProtocolStats = 64;

    /// <summary>
    /// Enforced total wire frame budget (<c>512 B</c> including 5-byte envelope):
    /// <c>5 + 16 + 49 * 10 = 511 B &lt;= 512 B</c>, guaranteeing zero-allocation <c>stackalloc</c> framing.
    /// </summary>
    public const int MaxFrameBytes = 512;

    public const int MaxEncodedStats =
        (MaxFrameBytes - ModernProtocolPackets.EnvelopeHeaderSize - SnapshotHeaderSize) / StatEntrySize;

    private static readonly ConditionalWeakTable<Item, RevisionEntry> _revisions = new();

    private sealed class RevisionEntry
    {
        public uint RevisionSeq;
        public ulong LastContentHash;
    }

    [CallPriority(12)]
    public static void Configure() => RegisterHandlers();

    internal static void RegisterHandlers()
    {
        ModernProtocolRouter.RegisterHandler(
            ModernProtocolPackets.OpStructuredItemTooltip,
            ModernClientCaps.Cap_StructuredTooltip,
            HandleRequest
        );
    }

    public static TooltipStatId SkillBonusStatId(SkillName skill) =>
        (TooltipStatId)((ushort)TooltipStatId.SkillBonusBase + (ushort)skill);

    /// <summary>
    /// Explicitly bumps an item's monotonic <c>revisionSeq</c> so future <c>0x06</c> snapshots invalidate
    /// cached client tooltips even when stock <c>0xD6</c> <c>oplHash</c> is unchanged.
    /// </summary>
    public static uint BumpRevision(Item item)
    {
        if (item == null)
        {
            return 0u;
        }

        var entry = _revisions.GetOrCreateValue(item);
        entry.RevisionSeq = entry.RevisionSeq == uint.MaxValue ? 1u : entry.RevisionSeq + 1u;
        return entry.RevisionSeq;
    }

    /// <summary>
    /// Strict server-side authorization check for <c>0x06</c> item inspection requests (ADR-002 §4.5).
    /// Prevents leaking hidden items, GM items, closed bank boxes, locked containers, out-of-range world
    /// objects, or other players' private backpack/bank contents.
    /// </summary>
    public static bool CanInspectItem(Mobile from, Item item)
    {
        if (from == null || from.Deleted || item == null || item.Deleted)
        {
            return false;
        }

        if (!from.CanSee(item))
        {
            return false;
        }

        if (from.AccessLevel >= AccessLevel.GameMaster)
        {
            return true;
        }

        // Reject items on another map or internal storage unless inside an accessible container on the same map.
        var root = item.RootParent;
        if (root == null)
        {
            return item.Map == from.Map && from.InRange(item.Location, item.GetUpdateRange(from));
        }

        // Walk every ancestor container to block closed banks, invalid trades, locked/secure/unopened containers, and hidden parents.
        var current = item.Parent;
        while (current != null)
        {
            if (current is BankBox bank)
            {
                if (bank.Owner != from || !bank.Opened)
                {
                    return false;
                }
            }
            else if (current is SecureTradeContainer tradeCont)
            {
                var trade = tradeCont.Trade;
                if (trade == null || !trade.Valid || (trade.From.Mobile != from && trade.To.Mobile != from))
                {
                    return false;
                }
            }
            else if (current is LockableContainer { Locked: true })
            {
                return false;
            }
            else if (current is BaseContainer { IsSecure: true } secure && !secure.IsAccessibleTo(from))
            {
                return false;
            }

            if (current is Container cont && root is Item && !cont.IsPublicContainer && cont.Openers?.Contains(from) != true)
            {
                return false;
            }

            if (current is Item parentItem)
            {
                if (!from.CanSee(parentItem))
                {
                    return false;
                }

                current = parentItem.Parent;
            }
            else
            {
                break;
            }
        }

        if (root is Mobile owner)
        {
            if (owner == from)
            {
                return true;
            }

            if (owner.Map != from.Map || !Utility.InUpdateRange(from.Location, owner.Location) || !from.CanSee(owner))
            {
                return false;
            }

            // Directly equipped visible gear on another mobile is publicly inspectable (excluding BankBox/Backpack).
            if (item.Parent == owner)
            {
                return item.Layer is not Layer.Bank and not Layer.Backpack;
            }

            // Items for sale inside a PlayerVendor container are inspectable within range.
            return owner is PlayerVendor;
        }

        if (root is Item rootItem)
        {
            return rootItem.Map == from.Map
                && from.InRange(rootItem.Location, rootItem.GetUpdateRange(from))
                && from.CanSee(rootItem);
        }

        return false;
    }

    public static TooltipSlotKind ClassifySlotKind(Item item)
    {
        if (item == null)
        {
            return TooltipSlotKind.None;
        }

        if (item is BaseWeapon weapon)
        {
            return weapon.Layer == Layer.TwoHanded
                ? TooltipSlotKind.TwoHandedWeapon
                : TooltipSlotKind.OneHandedWeapon;
        }

        if (item is BaseShield)
        {
            return TooltipSlotKind.Shield;
        }

        if (item is BaseQuiver)
        {
            return TooltipSlotKind.CloakOrQuiver;
        }

        if (item is BaseTalisman)
        {
            return TooltipSlotKind.Talisman;
        }

        // Spellbooks set Layer.OneHanded; classify utility types before inspecting Layer.
        if (item is Spellbook or BaseInstrument or BaseTool or Container)
        {
            return TooltipSlotKind.Utility;
        }

        return item.Layer switch
        {
            Layer.OneHanded => TooltipSlotKind.OneHandedWeapon,
            Layer.TwoHanded => TooltipSlotKind.Shield,
            Layer.Helm => TooltipSlotKind.Helmet,
            Layer.Neck => TooltipSlotKind.Neck,
            Layer.Arms => TooltipSlotKind.Arms,
            Layer.Gloves => TooltipSlotKind.Gloves,
            Layer.InnerTorso or Layer.MiddleTorso or Layer.Shirt => TooltipSlotKind.Chest,
            Layer.OuterTorso => TooltipSlotKind.Robe,
            Layer.Pants or Layer.InnerLegs or Layer.OuterLegs => TooltipSlotKind.Legs,
            Layer.Shoes => TooltipSlotKind.Shoes,
            Layer.Cloak => TooltipSlotKind.CloakOrQuiver,
            Layer.Waist => TooltipSlotKind.Waist,
            Layer.Talisman => TooltipSlotKind.Talisman,
            Layer.Ring => TooltipSlotKind.Ring,
            Layer.Bracelet => TooltipSlotKind.Bracelet,
            Layer.Earrings => TooltipSlotKind.Earrings,
            _ => TooltipSlotKind.None
        };
    }

    /// <summary>
    /// Builds and writes a complete <c>0x06 Snapshot</c> payload for <paramref name="item"/> into
    /// <paramref name="destination"/>, enforcing deterministic ADR-002 §4.6 priority truncation within
    /// <see cref="MaxEncodedStats"/> (<c>&lt;= 512 B</c> total frame).
    /// </summary>
    public static int WriteSnapshotPayload(Span<byte> destination, Item item, out uint revisionSeq)
    {
        var stats = PooledRefList<TooltipStatEntry>.Create(64);
        try
        {
            var slotKind = ClassifySlotKind(item);
            var rarity = CollectStatsAndClassifyRarity(item, ref stats);

            var encodedCount = Math.Min(stats.Count, Math.Min(MaxEncodedStats, MaxProtocolStats));
            var oplHash = ObjectPropertyList.Enabled ? (uint)item.PropertyList.Hash : 0u;
            revisionSeq = ResolveRevisionSeq(item, oplHash, slotKind, rarity, ref stats, encodedCount);

            var writer = new SpanWriter(destination);
            writer.Write(item.Serial.Value);
            writer.Write(revisionSeq);
            writer.Write(oplHash);
            writer.Write((byte)slotKind);
            writer.Write((byte)rarity);
            writer.Write((ushort)encodedCount);

            for (var i = 0; i < encodedCount; i++)
            {
                var entry = stats[i];
                writer.Write((ushort)entry.StatId);
                writer.Write(entry.Value);
                writer.Write(entry.MaxValue);
            }

            return writer.BytesWritten;
        }
        finally
        {
            stats.Dispose();
        }
    }

    public static bool SendSnapshot(NetState ns, Item item)
    {
        if (ns == null || item == null || item.Deleted)
        {
            return false;
        }

        const int maxPayload = SnapshotHeaderSize + MaxEncodedStats * StatEntrySize;
        Span<byte> payload = stackalloc byte[maxPayload];
        var bytesWritten = WriteSnapshotPayload(payload, item, out _);

        return ModernProtocolPackets.TrySendFrame(
            ns,
            ModernClientCaps.Cap_StructuredTooltip,
            ModernProtocolPackets.OpStructuredItemTooltip,
            payload.Slice(0, bytesWritten)
        );
    }

    private static void HandleRequest(NetState ns, ModernClientCaps caps, SpanReader reader)
    {
        if (ns?.Mobile is not { Deleted: false } from || !caps.HasCap(ModernClientCaps.Cap_StructuredTooltip))
        {
            return;
        }

        if (reader.Remaining != RequestPayloadSize)
        {
            return;
        }

        var serial = (Serial)reader.ReadUInt32();
        if (!serial.IsItem)
        {
            return;
        }

        var item = World.FindItem(serial);
        if (!CanInspectItem(from, item))
        {
            return;
        }

        SendSnapshot(ns, item);
    }

    private static uint ResolveRevisionSeq(
        Item item,
        uint oplHash,
        TooltipSlotKind slotKind,
        TooltipRarity rarity,
        ref PooledRefList<TooltipStatEntry> stats,
        int encodedCount
    )
    {
        // FNV-1a 64-bit over the exact wire content so any stat/rarity/OPL mutation bumps revisionSeq monotonically.
        var hash = 0xCBF29CE484222325UL;
        hash = MixHash(hash, oplHash);
        hash = MixHash(hash, (ulong)slotKind);
        hash = MixHash(hash, (ulong)rarity);
        hash = MixHash(hash, (ulong)encodedCount);

        for (var i = 0; i < encodedCount; i++)
        {
            hash = MixHash(hash, (ushort)stats[i].StatId);
            hash = MixHash(hash, (uint)stats[i].Value);
            hash = MixHash(hash, (uint)stats[i].MaxValue);
        }

        var entry = _revisions.GetOrCreateValue(item);
        if (entry.RevisionSeq == 0u)
        {
            entry.RevisionSeq = 1u;
            entry.LastContentHash = hash;
        }
        else if (entry.LastContentHash != hash)
        {
            entry.RevisionSeq = entry.RevisionSeq == uint.MaxValue ? 1u : entry.RevisionSeq + 1u;
            entry.LastContentHash = hash;
        }

        return entry.RevisionSeq;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong MixHash(ulong hash, ulong value)
    {
        hash ^= value;
        hash *= 0x100000001B3UL;
        return hash;
    }

    private static TooltipRarity CollectStatsAndClassifyRarity(
        Item item,
        ref PooledRefList<TooltipStatEntry> stats
    )
    {
        var notableAffixes = 0;
        var totalResists = 0;
        var artifactRarity = 0;
        var weaponLevel = 0;
        var isExceptional = false;
        var slayerCount = 0;

        // Tier 1: Weapon Core (0x0001..0x0010)
        if (item is BaseWeapon weapon)
        {
            if (weapon.MinDamage > 0 || weapon.MaxDamage > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.WeaponDamageRange, weapon.MinDamage, weapon.MaxDamage));
            }

            if (Core.ML && weapon.MlSpeed > 0.0f)
            {
                var ms = (int)Math.Round(weapon.MlSpeed * 1000.0f, MidpointRounding.AwayFromZero);
                stats.Add(new TooltipStatEntry(TooltipStatId.WeaponSpeedMs, ms, 0));
            }
            else if (weapon.Speed > 0.0f)
            {
                var scaled = (int)Math.Round(weapon.Speed * 1000.0f, MidpointRounding.AwayFromZero);
                stats.Add(new TooltipStatEntry(TooltipStatId.WeaponSpeedMs, scaled, 1));
            }

            stats.Add(
                new TooltipStatEntry(
                    TooltipStatId.WeaponHandedness,
                    weapon.Layer == Layer.TwoHanded ? 2 : 1
                )
            );

            if (weapon.MaxRange > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.WeaponMaxRange, weapon.MaxRange));
            }

            if (weapon is BaseThrown thrown && thrown.MinThrowRange > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.WeaponMinThrowRange, thrown.MinThrowRange));
            }

            stats.Add(new TooltipStatEntry(TooltipStatId.WeaponSkill, (int)weapon.Skill));

            weapon.GetDamageTypes(
                null,
                out var phys,
                out var fire,
                out var cold,
                out var pois,
                out var nrgy,
                out var chaos,
                out var direct
            );
            AddIfNonZero(ref stats, TooltipStatId.PhysDamagePct, phys);
            AddIfNonZero(ref stats, TooltipStatId.FireDamagePct, fire);
            AddIfNonZero(ref stats, TooltipStatId.ColdDamagePct, cold);
            AddIfNonZero(ref stats, TooltipStatId.PoisonDamagePct, pois);
            AddIfNonZero(ref stats, TooltipStatId.EnergyDamagePct, nrgy);
            AddIfNonZero(ref stats, TooltipStatId.ChaosDamagePct, chaos);
            AddIfNonZero(ref stats, TooltipStatId.DirectDamagePct, direct);

            if (weapon is BaseRanged ranged)
            {
                if (ranged.Balanced)
                {
                    stats.Add(new TooltipStatEntry(TooltipStatId.WeaponBalanced, 1));
                    notableAffixes++;
                }

                if (ranged.Velocity > 0)
                {
                    stats.Add(new TooltipStatEntry(TooltipStatId.WeaponVelocity, ranged.Velocity));
                    notableAffixes++;
                }
            }

            if (weapon.PoisonCharges > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.PoisonCharges, weapon.PoisonCharges));
            }

            if (weapon.Quality == WeaponQuality.Exceptional)
            {
                isExceptional = true;
            }

            artifactRarity = Math.Max(artifactRarity, weapon.ArtifactRarity);
            weaponLevel = weapon.WeaponLevel;
        }

        // Tier 2: Elemental Resists (0x0060..0x0064)
        var physRes = item.PhysicalResistance;
        var fireRes = item.FireResistance;
        var coldRes = item.ColdResistance;
        var poisRes = item.PoisonResistance;
        var nrgyRes = item.EnergyResistance;

        AddIfNonZero(ref stats, TooltipStatId.PhysicalResist, physRes);
        AddIfNonZero(ref stats, TooltipStatId.FireResist, fireRes);
        AddIfNonZero(ref stats, TooltipStatId.ColdResist, coldRes);
        AddIfNonZero(ref stats, TooltipStatId.PoisonResist, poisRes);
        AddIfNonZero(ref stats, TooltipStatId.EnergyResist, nrgyRes);
        totalResists = Math.Max(0, physRes) + Math.Max(0, fireRes) + Math.Max(0, coldRes)
            + Math.Max(0, poisRes) + Math.Max(0, nrgyRes);

        // Tier 3: Shared AosAttribute (0x0020..0x0037)
        if (item is IAosItem { Attributes: { IsEmpty: false } attrs })
        {
            notableAffixes += AppendAosAttributes(ref stats, attrs);
        }

        // Tier 4: Weapon & Armor Attributes (0x0040..0x0054)
        if (item is BaseWeapon { WeaponAttributes: { IsEmpty: false } weaponAttrs })
        {
            notableAffixes += AppendWeaponAttributes(ref stats, weaponAttrs);
        }
        else if (item is BaseArmor armor)
        {
            if (armor.ArmorAttributes is { IsEmpty: false } armorAttrs)
            {
                notableAffixes += AppendArmorAttributes(ref stats, armorAttrs);
            }

            if (armor.Quality == ArmorQuality.Exceptional)
            {
                isExceptional = true;
            }

            artifactRarity = Math.Max(artifactRarity, armor.ArtifactRarity);
        }
        else if (item is BaseClothing clothing)
        {
            if (clothing.ClothingAttributes is { IsEmpty: false } clothingAttrs)
            {
                notableAffixes += AppendArmorAttributes(ref stats, clothingAttrs);
            }

            if (clothing.Quality == ClothingQuality.Exceptional)
            {
                isExceptional = true;
            }

            artifactRarity = Math.Max(artifactRarity, clothing.ArtifactRarity);
        }

        // Tier 5: Durability, Metadata, Slayers, Excelsior & Traits (0x0070..0x007C)
        AppendDurabilityAndMetadata(
            item,
            ref stats,
            ref notableAffixes,
            ref artifactRarity,
            ref slayerCount
        );

        // Tier 6: Skill Bonuses (0x0100 + SkillName)
        var skillBonuses = GetSkillBonuses(item);
        if (skillBonuses is { IsEmpty: false })
        {
            for (var i = 0; i < 5; i++)
            {
                if (skillBonuses.GetValues(i, out var skill, out var bonus) && bonus != 0.0)
                {
                    var tenths = (int)Math.Round(bonus * 10.0, MidpointRounding.AwayFromZero);
                    if (tenths != 0)
                    {
                        stats.Add(new TooltipStatEntry(SkillBonusStatId(skill), tenths));
                        notableAffixes++;
                    }
                }
            }
        }

        return ClassifyRarity(notableAffixes, totalResists, artifactRarity, weaponLevel, slayerCount, isExceptional);
    }

    private static int AppendAosAttributes(ref PooledRefList<TooltipStatEntry> stats, AosAttributes attrs)
    {
        var count = 0;
        count += AddAosStat(ref stats, TooltipStatId.RegenHits, attrs.RegenHits);
        count += AddAosStat(ref stats, TooltipStatId.RegenStam, attrs.RegenStam);
        count += AddAosStat(ref stats, TooltipStatId.RegenMana, attrs.RegenMana);
        count += AddAosStat(ref stats, TooltipStatId.DefendChance, attrs.DefendChance);
        count += AddAosStat(ref stats, TooltipStatId.AttackChance, attrs.AttackChance);
        count += AddAosStat(ref stats, TooltipStatId.BonusStr, attrs.BonusStr);
        count += AddAosStat(ref stats, TooltipStatId.BonusDex, attrs.BonusDex);
        count += AddAosStat(ref stats, TooltipStatId.BonusInt, attrs.BonusInt);
        count += AddAosStat(ref stats, TooltipStatId.BonusHits, attrs.BonusHits);
        count += AddAosStat(ref stats, TooltipStatId.BonusStam, attrs.BonusStam);
        count += AddAosStat(ref stats, TooltipStatId.BonusMana, attrs.BonusMana);
        count += AddAosStat(ref stats, TooltipStatId.WeaponDamage, attrs.WeaponDamage);
        count += AddAosStat(ref stats, TooltipStatId.WeaponSpeed, attrs.WeaponSpeed);
        count += AddAosStat(ref stats, TooltipStatId.SpellDamage, attrs.SpellDamage);
        count += AddAosStat(ref stats, TooltipStatId.CastRecovery, attrs.CastRecovery);
        count += AddAosStat(ref stats, TooltipStatId.CastSpeed, attrs.CastSpeed);
        count += AddAosStat(ref stats, TooltipStatId.LowerManaCost, attrs.LowerManaCost);
        count += AddAosStat(ref stats, TooltipStatId.LowerRegCost, attrs.LowerRegCost);
        count += AddAosStat(ref stats, TooltipStatId.ReflectPhysical, attrs.ReflectPhysical);
        count += AddAosStat(ref stats, TooltipStatId.EnhancePotions, attrs.EnhancePotions);
        count += AddAosStat(ref stats, TooltipStatId.Luck, attrs.Luck);
        count += AddAosStat(ref stats, TooltipStatId.SpellChanneling, attrs.SpellChanneling != 0 ? 1 : 0);
        count += AddAosStat(ref stats, TooltipStatId.NightSight, attrs.NightSight != 0 ? 1 : 0);
        AddIfNonZero(ref stats, TooltipStatId.IncreasedKarmaLoss, attrs.IncreasedKarmaLoss);
        return count;
    }

    private static int AppendWeaponAttributes(ref PooledRefList<TooltipStatEntry> stats, AosWeaponAttributes attrs)
    {
        var count = 0;
        count += AddAosStat(ref stats, TooltipStatId.LowerStatReq, attrs.LowerStatReq);
        count += AddAosStat(ref stats, TooltipStatId.SelfRepair, attrs.SelfRepair);
        count += AddAosStat(ref stats, TooltipStatId.HitLeechHits, attrs.HitLeechHits);
        count += AddAosStat(ref stats, TooltipStatId.HitLeechStam, attrs.HitLeechStam);
        count += AddAosStat(ref stats, TooltipStatId.HitLeechMana, attrs.HitLeechMana);
        count += AddAosStat(ref stats, TooltipStatId.HitLowerAttack, attrs.HitLowerAttack);
        count += AddAosStat(ref stats, TooltipStatId.HitLowerDefend, attrs.HitLowerDefend);
        count += AddAosStat(ref stats, TooltipStatId.HitMagicArrow, attrs.HitMagicArrow);
        count += AddAosStat(ref stats, TooltipStatId.HitHarm, attrs.HitHarm);
        count += AddAosStat(ref stats, TooltipStatId.HitFireball, attrs.HitFireball);
        count += AddAosStat(ref stats, TooltipStatId.HitLightning, attrs.HitLightning);
        count += AddAosStat(ref stats, TooltipStatId.HitDispel, attrs.HitDispel);
        count += AddAosStat(ref stats, TooltipStatId.HitColdArea, attrs.HitColdArea);
        count += AddAosStat(ref stats, TooltipStatId.HitFireArea, attrs.HitFireArea);
        count += AddAosStat(ref stats, TooltipStatId.HitPoisonArea, attrs.HitPoisonArea);
        count += AddAosStat(ref stats, TooltipStatId.HitEnergyArea, attrs.HitEnergyArea);
        count += AddAosStat(ref stats, TooltipStatId.HitPhysicalArea, attrs.HitPhysicalArea);
        count += AddAosStat(ref stats, TooltipStatId.UseBestSkill, attrs.UseBestSkill != 0 ? 1 : 0);

        if (attrs.MageWeapon > 0)
        {
            var penalty = Math.Clamp(30 - attrs.MageWeapon, 0, 29);
            stats.Add(new TooltipStatEntry(TooltipStatId.MageWeapon, penalty));
            count++;
        }

        AddIfNonZero(ref stats, TooltipStatId.DurabilityBonus, attrs.DurabilityBonus);
        return count;
    }

    private static int AppendArmorAttributes(ref PooledRefList<TooltipStatEntry> stats, AosArmorAttributes attrs)
    {
        var count = 0;
        count += AddAosStat(ref stats, TooltipStatId.LowerStatReq, attrs.LowerStatReq);
        count += AddAosStat(ref stats, TooltipStatId.SelfRepair, attrs.SelfRepair);
        AddIfNonZero(ref stats, TooltipStatId.DurabilityBonus, attrs.DurabilityBonus);
        count += AddAosStat(ref stats, TooltipStatId.MageArmor, attrs.MageArmor != 0 ? 1 : 0);
        return count;
    }

    private static void AppendDurabilityAndMetadata(
        Item item,
        ref PooledRefList<TooltipStatEntry> stats,
        ref int notableAffixes,
        ref int artifactRarity,
        ref int slayerCount
    )
    {
        if (item is BaseWeapon weapon)
        {
            if (weapon.MaxHitPoints > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.Durability, weapon.HitPoints, weapon.MaxHitPoints));
            }

            AddIfNonZero(ref stats, TooltipStatId.StrengthReq, weapon.StrRequirement);
            AddIfNonZero(ref stats, TooltipStatId.ArtifactRarity, weapon.ArtifactRarity);

            if (weapon.IsWeaponLevelingEnabled)
            {
                stats.Add(
                    new TooltipStatEntry(
                        TooltipStatId.WeaponLevel,
                        weapon.WeaponLevel,
                        WeaponLevelingRules.MaximumLevel
                    )
                );
            }

            if (weapon.Resource != CraftResource.None && weapon.Resource != CraftResource.Iron)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.MaterialGrade, (int)weapon.Resource));
            }
        }
        else if (item is BaseArmor armor)
        {
            if (armor.MaxHitPoints > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.Durability, armor.HitPoints, armor.MaxHitPoints));
            }

            AddIfNonZero(ref stats, TooltipStatId.StrengthReq, armor.StrRequirement);
            AddIfNonZero(ref stats, TooltipStatId.ArtifactRarity, armor.ArtifactRarity);

            if (armor.Resource != CraftResource.None && armor.Resource != CraftResource.Iron)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.MaterialGrade, (int)armor.Resource));
            }
        }
        else if (item is BaseClothing clothing)
        {
            if (clothing.MaxHitPoints > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.Durability, clothing.HitPoints, clothing.MaxHitPoints));
            }

            AddIfNonZero(ref stats, TooltipStatId.StrengthReq, clothing.StrRequirement);
            AddIfNonZero(ref stats, TooltipStatId.ArtifactRarity, clothing.ArtifactRarity);

            if (clothing.Resource != CraftResource.None)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.MaterialGrade, (int)clothing.Resource));
            }
        }
        else if (item is BaseJewel jewel)
        {
            if (jewel.MaxHitPoints > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.Durability, jewel.HitPoints, jewel.MaxHitPoints));
            }

            if (jewel.Resource != CraftResource.None && jewel.Resource != CraftResource.Iron)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.MaterialGrade, (int)jewel.Resource));
            }
        }
        else if (item is BaseQuiver quiver)
        {
            AddIfNonZero(ref stats, TooltipStatId.QuiverDamageMod, quiver.DamageIncrease);
        }
        else if (item is BaseTalisman talisman)
        {
            if (talisman.Killer is { IsEmpty: false } killer && killer.Amount != 0)
            {
                var cliloc = killer.Name?.Number ?? 0;
                stats.Add(new TooltipStatEntry(TooltipStatId.TalismanKiller, killer.Amount, cliloc));
                notableAffixes++;
            }

            if (talisman.Protection is { IsEmpty: false } prot && prot.Amount != 0)
            {
                var cliloc = prot.Name?.Number ?? 0;
                stats.Add(new TooltipStatEntry(TooltipStatId.TalismanProtection, prot.Amount, cliloc));
                notableAffixes++;
            }

            if (talisman.ExceptionalBonus > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.TalismanExceptional, talisman.ExceptionalBonus));
                notableAffixes++;
            }

            if (talisman.SuccessBonus > 0)
            {
                stats.Add(new TooltipStatEntry(TooltipStatId.TalismanSuccess, talisman.SuccessBonus));
                notableAffixes++;
            }
        }

        if (item is ISlayer slayerItem)
        {
            if (slayerItem.Slayer != SlayerName.None)
            {
                var entry = SlayerGroup.GetEntryByName(slayerItem.Slayer);
                if (entry != null)
                {
                    stats.Add(new TooltipStatEntry(TooltipStatId.Slayer, entry.Title));
                    slayerCount++;
                    notableAffixes++;
                }
            }

            if (slayerItem.Slayer2 != SlayerName.None)
            {
                var entry = SlayerGroup.GetEntryByName(slayerItem.Slayer2);
                if (entry != null)
                {
                    stats.Add(new TooltipStatEntry(TooltipStatId.Slayer, entry.Title));
                    slayerCount++;
                    notableAffixes++;
                }
            }
        }
    }

    private static AosSkillBonuses GetSkillBonuses(Item item) =>
        item switch
        {
            BaseWeapon w => w.SkillBonuses,
            BaseArmor a => a.SkillBonuses,
            BaseJewel j => j.SkillBonuses,
            BaseClothing c => c.SkillBonuses,
            BaseTalisman t => t.SkillBonuses,
            Spellbook s => s.SkillBonuses,
            _ => null
        };

    private static TooltipRarity ClassifyRarity(
        int notableAffixes,
        int totalResists,
        int artifactRarity,
        int weaponLevel,
        int slayerCount,
        bool isExceptional
    )
    {
        if (artifactRarity >= 15 || weaponLevel >= 80)
        {
            return TooltipRarity.Mythic;
        }

        if (artifactRarity >= 10 || weaponLevel >= 50 || slayerCount >= 2)
        {
            return TooltipRarity.Legendary;
        }

        if (artifactRarity is >= 1 and <= 9 || notableAffixes >= 5 || totalResists >= 45 || weaponLevel >= 20 || slayerCount >= 1)
        {
            return TooltipRarity.Epic;
        }

        if (notableAffixes >= 3 || totalResists >= 25)
        {
            return TooltipRarity.Rare;
        }

        if (notableAffixes >= 1 || totalResists >= 10 || isExceptional)
        {
            return TooltipRarity.Uncommon;
        }

        return TooltipRarity.Common;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddIfNonZero(ref PooledRefList<TooltipStatEntry> stats, TooltipStatId id, int value)
    {
        if (value != 0)
        {
            stats.Add(new TooltipStatEntry(id, value));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int AddAosStat(ref PooledRefList<TooltipStatEntry> stats, TooltipStatId id, int value)
    {
        if (value != 0)
        {
            stats.Add(new TooltipStatEntry(id, value));
            return 1;
        }

        return 0;
    }
}
