using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;

namespace Server.Engines.Traits;

/// <summary>
/// A keyed modifier stored inside a <see cref="TraitBag"/> (e.g. relic affix or stat bonus).
/// </summary>
public readonly record struct TraitAffix(string Key, int Value, string Tag = null);

/// <summary>
/// Generation-guarded side-table entry binding a <see cref="TraitBag"/> to a specific entity instance.
/// </summary>
public struct TraitEntry
{
    public ulong TypeHash;
    public long CreatedTicks;
    public TraitBag Bag;

    public TraitEntry(ulong typeHash, long createdTicks, TraitBag bag)
    {
        TypeHash = typeHash;
        CreatedTicks = createdTicks;
        Bag = bag;
    }
}

/// <summary>
/// Extensible ARPG trait container attached to an entity via <see cref="TraitStore"/>.
/// Holds sockets, relic tier/affixes, and encounter or cosmetic tags without altering core entity schemas.
/// </summary>
public sealed class TraitBag
{
    private const byte SerializationVersion = 1;
    public const int MaxAllowedSockets = 16;
    public const int MaxAllowedAffixes = 256;
    public const int MaxAllowedTags = 256;
    private const int InitialCollectionCapacityCap = 32;

    private int _maxSockets;
    private List<string> _sockets;
    private int _relicTier;
    private Dictionary<string, TraitAffix> _affixes;
    private HashSet<string> _tags;

    public int MaxSockets
    {
        get => _maxSockets;
        set
        {
            var clamped = Math.Clamp(value, 0, MaxAllowedSockets);
            _maxSockets = clamped;

            if (_sockets != null && _sockets.Count > clamped)
            {
                _sockets.RemoveRange(clamped, _sockets.Count - clamped);
            }
        }
    }

    public int FilledSocketCount => _sockets?.Count ?? 0;

    public IReadOnlyList<string> Sockets => _sockets ?? (IReadOnlyList<string>)Array.Empty<string>();

    public int RelicTier
    {
        get => _relicTier;
        set => _relicTier = Math.Max(0, value);
    }

    public IReadOnlyDictionary<string, TraitAffix> Affixes =>
        _affixes ?? (IReadOnlyDictionary<string, TraitAffix>)ReadOnlyDictionary<string, TraitAffix>.Empty;

    public IReadOnlyCollection<string> Tags => _tags ?? (IReadOnlyCollection<string>)Array.Empty<string>();

    public bool IsEmpty =>
        _maxSockets == 0
        && (_sockets == null || _sockets.Count == 0)
        && _relicTier == 0
        && (_affixes == null || _affixes.Count == 0)
        && (_tags == null || _tags.Count == 0);

    public bool TryAddSocket(string gemOrRuneId)
    {
        if (string.IsNullOrWhiteSpace(gemOrRuneId))
        {
            return false;
        }

        if (_maxSockets <= 0 || FilledSocketCount >= _maxSockets)
        {
            return false;
        }

        _sockets ??= new List<string>(_maxSockets);
        _sockets.Add(gemOrRuneId);
        return true;
    }

    public bool RemoveSocketAt(int index)
    {
        if (_sockets == null || index < 0 || index >= _sockets.Count)
        {
            return false;
        }

        _sockets.RemoveAt(index);
        return true;
    }

    public void ClearSockets() => _sockets?.Clear();

    public void SetAffix(string key, int value, string tag = null)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Affix key cannot be null or whitespace.", nameof(key));
        }

        _affixes ??= new Dictionary<string, TraitAffix>(StringComparer.Ordinal);
        _affixes[key] = new TraitAffix(key, value, tag);
    }

    public bool TryGetAffix(string key, out TraitAffix affix)
    {
        if (_affixes != null && !string.IsNullOrEmpty(key) && _affixes.TryGetValue(key, out affix))
        {
            return true;
        }

        affix = default;
        return false;
    }

    public bool RemoveAffix(string key) =>
        _affixes != null && !string.IsNullOrEmpty(key) && _affixes.Remove(key);

    public bool AddTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        _tags ??= new HashSet<string>(StringComparer.Ordinal);
        return _tags.Add(tag);
    }

    public bool HasTag(string tag) =>
        _tags != null && !string.IsNullOrEmpty(tag) && _tags.Contains(tag);

    public bool RemoveTag(string tag) =>
        _tags != null && !string.IsNullOrEmpty(tag) && _tags.Remove(tag);

    public void Serialize(IGenericWriter writer)
    {
        writer.Write(SerializationVersion);

        writer.WriteEncodedInt(_maxSockets);
        var socketCount = _sockets?.Count ?? 0;
        writer.WriteEncodedInt(socketCount);
        for (var i = 0; i < socketCount; i++)
        {
            writer.Write(_sockets[i]);
        }

        writer.WriteEncodedInt(_relicTier);

        var affixCount = _affixes?.Count ?? 0;
        writer.WriteEncodedInt(affixCount);
        if (_affixes != null)
        {
            foreach (var (_, affix) in _affixes)
            {
                writer.Write(affix.Key);
                writer.Write(affix.Value);
                writer.Write(affix.Tag);
            }
        }

        var tagCount = _tags?.Count ?? 0;
        writer.WriteEncodedInt(tagCount);
        if (_tags != null)
        {
            foreach (var tag in _tags)
            {
                writer.Write(tag);
            }
        }
    }

    public static TraitBag Deserialize(IGenericReader reader)
    {
        var version = reader.ReadByte();
        if (version != SerializationVersion)
        {
            throw new InvalidDataException($"Unsupported TraitBag version {version}.");
        }

        var bag = new TraitBag();

        var maxSockets = reader.ReadEncodedInt();
        var socketCount = reader.ReadEncodedInt();
        if (maxSockets < 0 || maxSockets > MaxAllowedSockets || socketCount < 0 || socketCount > maxSockets)
        {
            throw new InvalidDataException(
                $"Invalid TraitBag socket counts: max={maxSockets}, filled={socketCount}."
            );
        }

        bag._maxSockets = maxSockets;
        if (socketCount > 0)
        {
            bag._sockets = new List<string>(socketCount);
            for (var i = 0; i < socketCount; i++)
            {
                var gemOrRuneId = reader.ReadString();
                if (!string.IsNullOrWhiteSpace(gemOrRuneId))
                {
                    bag._sockets.Add(gemOrRuneId);
                }
            }
        }

        var relicTier = reader.ReadEncodedInt();
        if (relicTier < 0)
        {
            throw new InvalidDataException($"Invalid TraitBag relic tier: {relicTier}.");
        }

        bag._relicTier = relicTier;

        var affixCount = reader.ReadEncodedInt();
        if (affixCount < 0 || affixCount > MaxAllowedAffixes)
        {
            throw new InvalidDataException($"Invalid TraitBag affix count: {affixCount}.");
        }

        if (affixCount > 0)
        {
            bag._affixes = new Dictionary<string, TraitAffix>(
                Math.Min(affixCount, InitialCollectionCapacityCap),
                StringComparer.Ordinal
            );
            for (var i = 0; i < affixCount; i++)
            {
                var key = reader.ReadString();
                var value = reader.ReadInt();
                var tag = reader.ReadString();

                if (!string.IsNullOrWhiteSpace(key))
                {
                    bag._affixes[key] = new TraitAffix(key, value, tag);
                }
            }
        }

        var tagCount = reader.ReadEncodedInt();
        if (tagCount < 0 || tagCount > MaxAllowedTags)
        {
            throw new InvalidDataException($"Invalid TraitBag tag count: {tagCount}.");
        }

        if (tagCount > 0)
        {
            bag._tags = new HashSet<string>(
                Math.Min(tagCount, InitialCollectionCapacityCap),
                StringComparer.Ordinal
            );
            for (var i = 0; i < tagCount; i++)
            {
                var tag = reader.ReadString();
                if (!string.IsNullOrWhiteSpace(tag))
                {
                    bag._tags.Add(tag);
                }
            }
        }

        return bag;
    }
}
