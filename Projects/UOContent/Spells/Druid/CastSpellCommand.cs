using System;
using System.Collections.Generic;
using Server.Items;
using Server.Mobiles;
using Server.Multis;
using Server.Systems.FeatureFlags;
using Server.Text;

namespace Server.Spells.Druid;

public static class CastSpellCommand
{
    private static Dictionary<string, int> _spellLookup;

    public static void Initialize()
    {
        BuildLookup();
        CommandSystem.Register("cs", AccessLevel.Player, OnCastSpellCommand);
    }

    public static bool TryResolveSpellId(string rawQuery, out int spellId)
    {
        if (string.IsNullOrWhiteSpace(rawQuery))
        {
            spellId = -1;
            return false;
        }

        if (_spellLookup == null || _spellLookup.Count <= DruidSpellCatalog.SpellCount)
        {
            BuildLookup();
        }

        var normalized = NormalizeKey(rawQuery);
        if (_spellLookup.TryGetValue(normalized, out spellId))
        {
            return true;
        }

        // Common UOEX alias/typo from wiki: "volcanicerruption" -> Volcanic Eruption
        if (normalized == "volcanicerruption")
        {
            spellId = 307;
            return true;
        }

        if (normalized == "druidfamiliar" || normalized == "druidsummonfamiliar" || normalized == "naturefamiliar")
        {
            spellId = 308;
            return true;
        }

        if (normalized == "necrofamiliar" || normalized == "necromancersummonfamiliar")
        {
            spellId = 111;
            return true;
        }

        spellId = -1;
        return false;
    }

    public static bool TryCastByName(Mobile from, string rawQuery)
    {
        if (from == null || from.Deleted || !from.Alive)
        {
            return false;
        }

        if (!DesignContext.Check(from))
        {
            return false;
        }

        if (!TryResolveSpellId(rawQuery, out var spellId))
        {
            from.SendMessage($"Unknown spell '{rawQuery}'.");
            return false;
        }

        if (from is PlayerMobile { AccessLevel: < AccessLevel.Administrator } &&
            FeatureFlagManager.IsSpellBlocked(spellId, out var reason))
        {
            from.SendMessage(0x22, reason);
            return false;
        }

        var book = Spellbook.Find(from, spellId);

        // If the query is "summonfamiliar", fall back between Necromancy (111) and Druid (308) based on owned book.
        if (book?.HasSpell(spellId) != true && NormalizeKey(rawQuery) == "summonfamiliar")
        {
            var alternateId = spellId == 111 ? 308 : 111;
            var altBook = Spellbook.Find(from, alternateId);
            if (altBook?.HasSpell(alternateId) == true)
            {
                spellId = alternateId;
                book = altBook;
            }
        }

        if (book?.HasSpell(spellId) != true)
        {
            from.SendLocalizedMessage(500015); // You do not have that spell!
            return false;
        }

        var move = SpellRegistry.GetSpecialMove(spellId);
        if (move != null)
        {
            SpecialMove.SetCurrentMove(from, move);
            return true;
        }

        var spell = SpellRegistry.NewSpell(spellId, from, null);
        if (spell == null)
        {
            from.SendLocalizedMessage(502345); // This spell has been temporarily disabled.
            return false;
        }

        spell.Cast();
        return true;
    }

    [Usage("cs <spellname>")]
    [Description("Casts any spell by name from an accessible spellbook (equipped, backpack, or blessed bag).")]
    private static void OnCastSpellCommand(CommandEventArgs e)
    {
        var query = e.ArgString?.Trim();
        if (string.IsNullOrEmpty(query))
        {
            e.Mobile.SendMessage("Usage: [cs <spellname>  (e.g., [cs volcaniceruption, [cs mark, [cs naturespassage)");
            return;
        }

        TryCastByName(e.Mobile, query);
    }

    private static void BuildLookup()
    {
        var lookup = new Dictionary<string, int>(StringComparer.Ordinal);
        var types = SpellRegistry.Types;

        for (var i = 0; i < DruidSpellCatalog.Entries.Length; ++i)
        {
            var entry = DruidSpellCatalog.Entries[i];
            lookup.TryAdd(NormalizeKey(entry.Name), entry.SpellId);
            lookup.TryAdd(NormalizeKey(entry.SpellType.Name), entry.SpellId);
            lookup.TryAdd(StripSpellSuffix(NormalizeKey(entry.SpellType.Name)), entry.SpellId);
        }

        for (var id = 0; id < types.Length; ++id)
        {
            var type = types[id];
            if (type == null)
            {
                continue;
            }

            var typeKey = NormalizeKey(type.Name);
            lookup.TryAdd(typeKey, id);

            var stripped = StripSpellSuffix(typeKey);
            if (stripped.Length > 0)
            {
                lookup.TryAdd(stripped, id);
            }
        }

        _spellLookup = lookup;
    }

    private static string NormalizeKey(string input)
    {
        using var sb = ValueStringBuilder.Create(input.Length);
        for (var i = 0; i < input.Length; ++i)
        {
            var ch = input[i];
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString();
    }

    private static string StripSpellSuffix(string key) =>
        key.EndsWith("spell", StringComparison.Ordinal) && key.Length > 5 ? key[..^5] : key;
}
