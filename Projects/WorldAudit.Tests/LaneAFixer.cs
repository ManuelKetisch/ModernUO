using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Server;
using Server.Engines.Spawners;
using Server.Json;

namespace WorldAudit.Tests;

/// <summary>
/// Lane A (0 AI tokens): apply <b>authoritative</b> renames to a caller-provided output copy.
/// <para>
/// Source of truth is an explicit <c>typeMigrations</c> map (e.g. <c>manifest.json</c>:
/// <c>athialon→Athailon</c>, <c>abbein→ElderAbbein</c>, …). A migration is applied only if the
/// target resolves to a <c>[Constructible]</c> <see cref="Server.Mobiles.Mobile"/>; otherwise it is
/// skipped and reported. <b>Blind Levenshtein auto-apply is intentionally NOT done</b>: empirically
/// it produces constructible-but-wrong renames (<c>aneen→Aniel</c>, <c>mallew→Miller</c>,
/// <c>DryadA→Dryad</c>). Blind-Levenshtein matches are surfaced separately by
/// <see cref="BrokenRefScanner"/> as candidates for human/review confirmation.
/// </para>
/// Source packs are never mutated; nothing is committed.
/// </summary>
public static class LaneAFixer
{
    public sealed record AppliedRename(string Pack, Guid SpawnerGuid, string Entry, string NewName);
    public sealed record SkippedMigration(string Entry, string NewName, string Reason);

    public sealed record LaneAResult(
        List<AppliedRename> Applied,
        List<SkippedMigration> Skipped,
        List<BrokenRefScanner.AuditIssue> RemainingIssues,
        int LaneARemaining);

    /// <summary>
    /// Copy <paramref name="sourceRoot"/> → <paramref name="outputRoot"/>, apply explicit
    /// <paramref name="typeMigrations"/> on the copy, rescan, report remaining issues + skipped
    /// migrations. Source is never written.
    /// </summary>
    public static LaneAResult ApplyTypeMigrationsToCopy(
        string sourceRoot,
        string outputRoot,
        IReadOnlyDictionary<string, string> typeMigrations)
    {
        CopyDirectory(sourceRoot, outputRoot);

        var applied = new List<AppliedRename>();
        var skipped = new List<SkippedMigration>();

        // Validate migration targets are resolvable constructible mobiles before applying.
        var constructible = new HashSet<string>(BrokenRefScanner.ConstructibleMobileNames(), StringComparer.OrdinalIgnoreCase);

        var validMigrations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (from, to) in typeMigrations)
        {
            if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
            {
                skipped.Add(new SkippedMigration(from, to, "empty key/value"));
                continue;
            }

            if (!constructible.Contains(to) || AssemblyHandler.FindTypeByName(to) == null)
            {
                skipped.Add(new SkippedMigration(from, to, "target not a resolvable [Constructible] mobile"));
                continue;
            }

            validMigrations[from] = to;
        }

        foreach (var packPath in Directory.EnumerateFiles(outputRoot, "*.json", SearchOption.AllDirectories))
        {
            var packRel = Path.GetRelativePath(outputRoot, packPath).Replace('\\', '/');
            var result = ApplyToPack(packPath, packRel, validMigrations);
            applied.AddRange(result.Applied);
        }

        var remaining = BrokenRefScanner.Scan(outputRoot, out _, out _);
        return new LaneAResult(applied, skipped, remaining, remaining.Count(i => i.Lane == "LaneA"));
    }

    private static (List<AppliedRename> Applied, bool Changed) ApplyToPack(
        string packPath,
        string packRel,
        IReadOnlyDictionary<string, string> validMigrations)
    {
        var applied = new List<AppliedRename>();

        List<SpawnerDto> definitions;
        try
        {
            definitions = JsonConfig.Deserialize<List<SpawnerDto>>(packPath, SpawnerJsonSerializer.Options);
        }
        catch (Exception e) when (e is IOException or JsonException or NotSupportedException)
        {
            return (applied, false);
        }

        if (definitions == null || definitions.Count == 0)
        {
            return (applied, false);
        }

        var changed = false;
        foreach (var def in definitions)
        {
            if (def.EntryView == null)
            {
                continue;
            }

            foreach (var entry in def.EntryView)
            {
                if (entry?.SpawnedName == null)
                {
                    continue;
                }

                if (validMigrations.TryGetValue(entry.SpawnedName, out var newName)
                    && !string.Equals(entry.SpawnedName, newName, StringComparison.Ordinal))
                {
                    var old = entry.SpawnedName;
                    entry.SpawnedName = newName;
                    applied.Add(new AppliedRename(packRel, def.Guid, old, newName));
                    changed = true;
                }
            }
        }

        if (changed)
        {
            File.WriteAllText(packPath, JsonSerializer.Serialize(definitions, SpawnerJsonSerializer.Options));
        }

        return (applied, changed);
    }

    private static void CopyDirectory(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(dir.Replace(source, dest));
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = file.Replace(source, dest);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
    }
}
