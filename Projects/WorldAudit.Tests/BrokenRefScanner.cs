using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Server;
using Server.Engines.Spawners;
using Server.Json;
using Server.Mobiles;

namespace WorldAudit.Tests;

/// <summary>
/// Phase-1 slice P1-B: deterministic <c>BROKEN_REF</c> scan. Reads every spawn pack under a root,
/// parses <see cref="SpawnerDto"/>, resolves each entry via <see cref="AssemblyHandler.FindTypeByName"/>,
/// and emits structured <see cref="AuditIssue"/>s. Levenshtein ≤2 candidates are computed against
/// constructible <see cref="Mobile"/> names; nothing is auto-applied here (Lane A applies later,
/// only for verified <c>[Constructible]</c> matches).
/// </summary>
public static class BrokenRefScanner
{
    public const string BrokenRefBucket = "1. BROKEN_REF";

    public sealed record AuditIssue(
        string Bucket,
        string Pack,
        Guid SpawnerGuid,
        string Map,
        int X,
        int Y,
        int Z,
        string Entry,
        string Reason,
        List<string> SuggestedMatches,
        string Lane);

    /// <summary>Scan a directory tree of <c>*.json</c> spawn packs.</summary>
    public static List<AuditIssue> Scan(string spawnsRoot, out int packsScanned, out int entriesScanned)
    {
        var issues = new List<AuditIssue>();
        packsScanned = 0;
        entriesScanned = 0;

        var constructibleMobiles = ConstructibleMobileNames();

        foreach (var pack in Directory.EnumerateFiles(spawnsRoot, "*.json", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            List<SpawnerDto> definitions;
            try
            {
                definitions = JsonConfig.Deserialize<List<SpawnerDto>>(pack, SpawnerJsonSerializer.Options);
            }
            catch (Exception e) when (e is IOException or JsonException or NotSupportedException)
            {
                // Not a spawner pack (e.g. config JSON); skip non-conforming files.
                continue;
            }

            if (definitions == null || definitions.Count == 0)
            {
                continue;
            }

            packsScanned++;

            foreach (var def in definitions)
            {
                var entries = def.EntryView;
                if (entries == null)
                {
                    continue;
                }

                var packName = Path.GetRelativePath(spawnsRoot, pack).Replace('\\', '/');
                var map = def.Map?.Name ?? "?";

                foreach (var entry in entries)
                {
                    var name = entry.SpawnedName;
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    entriesScanned++;

                    if (AssemblyHandler.FindTypeByName(name) != null)
                    {
                        continue;
                    }

                    var suggestions = Suggest(name, constructibleMobiles);
                    issues.Add(new AuditIssue(
                        BrokenRefBucket,
                        packName,
                        def.Guid,
                        map,
                        def.Location.X,
                        def.Location.Y,
                        def.Location.Z,
                        name,
                        "AssemblyHandler.FindTypeByName returned null (would set EntryFlags.InvalidType).",
                        suggestions,
                        suggestions.Count > 0 ? "LaneA" : "LaneB"
                    ));
                }
            }
        }

        return issues;
    }

    /// <summary>Levenshtein ≤ 2 candidates (plus exact case-insensitive) over constructible mobile names.</summary>
    public static List<string> Suggest(string name, List<string> constructibleMobiles)
    {
        var result = new List<string>();
        foreach (var candidate in constructibleMobiles)
        {
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { candidate };
            }

            if (Levenshtein(name, candidate) <= 2)
            {
                result.Add(candidate);
            }
        }

        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    public static List<string> ConstructibleMobileNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asm in AssemblyHandler.Assemblies)
        {
            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types.Where(t => t != null).ToArray();
            }

            foreach (var type in types)
            {
                if (type == null || type.IsAbstract || !typeof(Mobile).IsAssignableFrom(type))
                {
                    continue;
                }

                var constructible = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                    .Any(c => c.GetCustomAttribute<ConstructibleAttribute>() != null);
                if (constructible)
                {
                    names.Add(type.Name);
                }
            }
        }

        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Case-insensitive Levenshtein distance.</summary>
    public static int Levenshtein(string a, string b)
    {
        a = a.ToLowerInvariant();
        b = b.ToLowerInvariant();
        var n = a.Length;
        var m = b.Length;
        if (n == 0)
        {
            return m;
        }

        if (m == 0)
        {
            return n;
        }

        var prev = new int[m + 1];
        var cur = new int[m + 1];
        for (var j = 0; j <= m; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= n; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= m; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }

            (prev, cur) = (cur, prev);
        }

        return prev[m];
    }

    public static void WriteReport(IEnumerable<AuditIssue> issues, string outputPath)
    {
        var json = JsonSerializer.Serialize(issues, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(outputPath, json);
    }
}
