using System;
using System.Collections.Generic;
using System.IO;
using ModernUO.CodeGeneratedEvents;
using Server.Accounting;
using Server.Collections;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.BritanniaEconomy;

public sealed class AccountEconomyRecord
{
    public long LifetimeBdEarned { get; set; }
    public long LifetimeBdSpent { get; set; }
    public int NextUniDyeMilestoneIndex { get; set; }
    public int NextBlessMilestoneIndex { get; set; }
    public int NextRebateMilestoneIndex { get; set; }
    public int PendingUniDyeMilestones { get; set; }
    public int PendingBlessMilestones { get; set; }
    public int PendingRebateMilestones { get; set; }
    public int BonusHouseSlots { get; set; }
    public int BonusCharacterSlots { get; set; }
    public int BonusStashTabs { get; set; }

    public bool IsDefault =>
        LifetimeBdEarned == 0 &&
        LifetimeBdSpent == 0 &&
        NextUniDyeMilestoneIndex == 0 &&
        NextBlessMilestoneIndex == 0 &&
        NextRebateMilestoneIndex == 0 &&
        PendingUniDyeMilestones == 0 &&
        PendingBlessMilestones == 0 &&
        PendingRebateMilestones == 0 &&
        BonusHouseSlots == 0 &&
        BonusCharacterSlots == 0 &&
        BonusStashTabs == 0;
}

public sealed class CharacterEconomyRecord
{
    public ulong TypeHash { get; set; }
    public long CreatedTicks { get; set; }

    public int BonusStrCap { get; set; }
    public int BonusDexCap { get; set; }
    public int BonusIntCap { get; set; }
    public int BonusStatTotalCap { get; set; }
    public int? SoloStatScrollBonus { get; set; }
    public int BonusPetSlots { get; set; }
    public int BonusBackpackWeight { get; set; }
    public int CraftBdPoints { get; set; }
    public int VendorSellBdPoints { get; set; }

    // Runtime-only anti-exploit rolling windows (not serialized; wraparound-safe ticks).
    public int HourlyTrashTokens { get; set; }
    public long TrashWindowStartTick { get; set; }
    public bool TrashWindowInitialized { get; set; }

    public int HourlyCraftBd { get; set; }
    public long CraftWindowStartTick { get; set; }
    public bool CraftWindowInitialized { get; set; }

    public int HourlySellBd { get; set; }
    public long SellWindowStartTick { get; set; }
    public bool SellWindowInitialized { get; set; }

    public bool IsPersistentDefault =>
        BonusStrCap == 0 &&
        BonusDexCap == 0 &&
        BonusIntCap == 0 &&
        BonusStatTotalCap == 0 &&
        SoloStatScrollBonus == null &&
        BonusPetSlots == 0 &&
        BonusBackpackWeight == 0 &&
        CraftBdPoints == 0 &&
        VendorSellBdPoints == 0;
}

/// <summary>
/// Side-table persistence for per-account and per-character Britannia economy progression.
/// Avoids PlayerMobile schema migrations and protects character records with (TypeHash, CreatedTicks) identity checks.
/// </summary>
public sealed class BritanniaEconomyPersistence : GenericPersistence
{
    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(BritanniaEconomyPersistence));

    public const string PersistenceName = "BritanniaEconomy";
    public const int PersistencePriority = 10;

    internal const uint FileMagic = 0x42524543; // "BREC"
    internal const int CurrentVersion = 2;

    private static readonly Dictionary<string, AccountEconomyRecord> _accounts = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<Serial, CharacterEconomyRecord> _characters = new();

    internal BritanniaEconomyPersistence() : base(PersistenceName, PersistencePriority)
    {
    }

    public static BritanniaEconomyPersistence Instance { get; private set; }

    public static void Configure()
    {
        Instance ??= new BritanniaEconomyPersistence();
    }

    [OnEvent(nameof(PlayerMobile.PlayerLoginEvent))]
    public static void OnPlayerLogin(PlayerMobile player)
    {
        BritanniaEconomyState.ApplyCharacterBonuses(player);
    }

    [OnEvent(nameof(PlayerMobile.PlayerDeletedEvent))]
    public static void OnPlayerDeleted(PlayerMobile player)
    {
        if (player != null)
        {
            _characters.Remove(player.Serial);
        }
    }

    internal static AccountEconomyRecord GetOrCreateAccount(string username)
    {
        if (string.IsNullOrEmpty(username))
        {
            return null;
        }

        if (!_accounts.TryGetValue(username, out var record))
        {
            record = new AccountEconomyRecord();
            _accounts[username] = record;
        }

        return record;
    }

    internal static AccountEconomyRecord FindAccount(string username) =>
        !string.IsNullOrEmpty(username) && _accounts.TryGetValue(username, out var record)
            ? record
            : null;

    internal static CharacterEconomyRecord GetOrCreateCharacter(PlayerMobile player)
    {
        if (player is not { Deleted: false } || player.Serial == Serial.Zero)
        {
            return null;
        }

        var typeHash = AssemblyHandler.GetTypeHash(player.GetType());
        var createdTicks = player.Created.Ticks;

        if (_characters.TryGetValue(player.Serial, out var existing))
        {
            if (existing.TypeHash == typeHash && existing.CreatedTicks == createdTicks)
            {
                return existing;
            }
        }

        var created = new CharacterEconomyRecord
        {
            TypeHash = typeHash,
            CreatedTicks = createdTicks
        };
        _characters[player.Serial] = created;
        return created;
    }

    internal static CharacterEconomyRecord FindCharacter(PlayerMobile player)
    {
        if (player is not { Deleted: false } || player.Serial == Serial.Zero)
        {
            return null;
        }

        if (!_characters.TryGetValue(player.Serial, out var existing))
        {
            return null;
        }

        var typeHash = AssemblyHandler.GetTypeHash(player.GetType());
        return existing.TypeHash == typeHash && existing.CreatedTicks == player.Created.Ticks
            ? existing
            : null;
    }

    public override void Serialize(IGenericWriter writer)
    {
        // Strictly read-only during snapshot serialization.
        writer.Write(FileMagic);
        writer.Write(CurrentVersion);

        var accountCount = 0;
        foreach (var (_, record) in _accounts)
        {
            if (!record.IsDefault)
            {
                accountCount++;
            }
        }

        writer.WriteEncodedInt(accountCount);
        foreach (var (username, record) in _accounts)
        {
            if (record.IsDefault)
            {
                continue;
            }

            writer.Write(username);
            writer.Write(record.LifetimeBdEarned);
            writer.Write(record.LifetimeBdSpent);
            writer.WriteEncodedInt(record.NextUniDyeMilestoneIndex);
            writer.WriteEncodedInt(record.NextBlessMilestoneIndex);
            writer.WriteEncodedInt(record.NextRebateMilestoneIndex);
            writer.WriteEncodedInt(record.PendingUniDyeMilestones);
            writer.WriteEncodedInt(record.PendingBlessMilestones);
            writer.WriteEncodedInt(record.PendingRebateMilestones);
            writer.WriteEncodedInt(record.BonusHouseSlots);
            writer.WriteEncodedInt(record.BonusCharacterSlots);
            writer.WriteEncodedInt(record.BonusStashTabs);
        }

        var characterCount = 0;
        foreach (var (_, record) in _characters)
        {
            if (!record.IsPersistentDefault)
            {
                characterCount++;
            }
        }

        writer.WriteEncodedInt(characterCount);
        foreach (var (serial, record) in _characters)
        {
            if (record.IsPersistentDefault)
            {
                continue;
            }

            writer.Write(serial);
            writer.Write(record.TypeHash);
            writer.Write(record.CreatedTicks);
            writer.WriteEncodedInt(record.BonusStrCap);
            writer.WriteEncodedInt(record.BonusDexCap);
            writer.WriteEncodedInt(record.BonusIntCap);
            writer.WriteEncodedInt(record.BonusStatTotalCap);
            writer.WriteEncodedInt(record.BonusPetSlots);
            writer.WriteEncodedInt(record.BonusBackpackWeight);
            writer.WriteEncodedInt(record.CraftBdPoints);
            writer.WriteEncodedInt(record.VendorSellBdPoints);
            writer.WriteEncodedInt((record.SoloStatScrollBonus ?? -1) + 1);
        }
    }

    public override void Deserialize(IGenericReader reader)
    {
        _accounts.Clear();
        _characters.Clear();

        try
        {
            var magic = reader.ReadUInt();
            if (magic != FileMagic)
            {
                throw new InvalidDataException(
                    $"Corrupt {PersistenceName} header: expected magic 0x{FileMagic:X8}, found 0x{magic:X8}."
                );
            }

            var version = reader.ReadInt();
            if (version is < 1 or > CurrentVersion)
            {
                throw new InvalidDataException(
                    $"Unsupported {PersistenceName} version {version} (supported 1 through {CurrentVersion})."
                );
            }

            var accountCount = reader.ReadEncodedInt();
            if (accountCount < 0)
            {
                throw new InvalidDataException($"Invalid {PersistenceName} account count {accountCount}.");
            }

            for (var i = 0; i < accountCount; i++)
            {
                var username = reader.ReadString();
                var record = new AccountEconomyRecord
                {
                    LifetimeBdEarned = reader.ReadLong(),
                    LifetimeBdSpent = reader.ReadLong(),
                    NextUniDyeMilestoneIndex = reader.ReadEncodedInt(),
                    NextBlessMilestoneIndex = reader.ReadEncodedInt(),
                    NextRebateMilestoneIndex = reader.ReadEncodedInt(),
                    PendingUniDyeMilestones = reader.ReadEncodedInt(),
                    PendingBlessMilestones = reader.ReadEncodedInt(),
                    PendingRebateMilestones = reader.ReadEncodedInt(),
                    BonusHouseSlots = reader.ReadEncodedInt(),
                    BonusCharacterSlots = reader.ReadEncodedInt(),
                    BonusStashTabs = reader.ReadEncodedInt()
                };

                if (!string.IsNullOrEmpty(username) && !record.IsDefault)
                {
                    _accounts[username] = record;
                }
            }

            var characterCount = reader.ReadEncodedInt();
            if (characterCount < 0)
            {
                throw new InvalidDataException($"Invalid {PersistenceName} character count {characterCount}.");
            }

            for (var i = 0; i < characterCount; i++)
            {
                var serial = reader.ReadSerial();
                var record = new CharacterEconomyRecord
                {
                    TypeHash = reader.ReadULong(),
                    CreatedTicks = reader.ReadLong(),
                    BonusStrCap = reader.ReadEncodedInt(),
                    BonusDexCap = reader.ReadEncodedInt(),
                    BonusIntCap = reader.ReadEncodedInt(),
                    BonusStatTotalCap = reader.ReadEncodedInt(),
                    BonusPetSlots = reader.ReadEncodedInt(),
                    BonusBackpackWeight = reader.ReadEncodedInt(),
                    CraftBdPoints = reader.ReadEncodedInt(),
                    VendorSellBdPoints = reader.ReadEncodedInt()
                };

                if (version >= 2)
                {
                    var storedBonus = reader.ReadEncodedInt();
                    if (storedBonus < 0 || storedBonus > SoloProgression.MaxStatScrollBonus + 1)
                    {
                        throw new InvalidDataException($"Invalid {PersistenceName} stat scroll bonus {storedBonus}.");
                    }

                    record.SoloStatScrollBonus = storedBonus == 0 ? null : storedBonus - 1;
                }

                if (serial != Serial.Zero && !record.IsPersistentDefault)
                {
                    _characters[serial] = record;
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            _accounts.Clear();
            _characters.Clear();
            _logger.Error(ex, "Failed to deserialize {PersistenceName}; discarding corrupt payload.", PersistenceName);
            throw;
        }
    }

    public override void PostDeserialize()
    {
        base.PostDeserialize();

        if (_characters.Count > 0)
        {
            using var staleCharacters = PooledRefList<Serial>.Create();
            foreach (var (serial, record) in _characters)
            {
                var entity = World.FindMobile(serial);
                if (entity is not PlayerMobile { Deleted: false } player ||
                    AssemblyHandler.GetTypeHash(player.GetType()) != record.TypeHash ||
                    player.Created.Ticks != record.CreatedTicks)
                {
                    staleCharacters.Add(serial);
                }
            }

            for (var i = 0; i < staleCharacters.Count; i++)
            {
                _characters.Remove(staleCharacters[i]);
            }

            if (staleCharacters.Count > 0)
            {
                _logger.Information(
                    "Pruned {Count} orphaned character entries from {PersistenceName}.",
                    staleCharacters.Count,
                    PersistenceName
                );
            }
        }

        if (_accounts.Count > 0)
        {
            using var staleAccounts = PooledRefList<string>.Create();
            foreach (var (username, _) in _accounts)
            {
                if (Accounts.GetAccount(username) == null)
                {
                    staleAccounts.Add(username);
                }
            }

            for (var i = 0; i < staleAccounts.Count; i++)
            {
                _accounts.Remove(staleAccounts[i]);
            }

            if (staleAccounts.Count > 0)
            {
                _logger.Information(
                    "Pruned {Count} orphaned account entries from {PersistenceName}.",
                    staleAccounts.Count,
                    PersistenceName
                );
            }
        }
    }

    internal static void ClearAllForTesting()
    {
        _accounts.Clear();
        _characters.Clear();
    }

    internal static int AccountCountForTesting => _accounts.Count;
    internal static int CharacterCountForTesting => _characters.Count;

    internal static void InjectRawCharacterForTesting(Serial serial, CharacterEconomyRecord record)
    {
        _characters[serial] = record;
    }
}
