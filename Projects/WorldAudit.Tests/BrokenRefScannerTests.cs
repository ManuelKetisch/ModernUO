using System;
using System.IO;
using System.Linq;
using Server;
using Xunit;

namespace WorldAudit.Tests;

[Collection("WorldAudit Sequential")]
public class BrokenRefScannerTests
{
    [Fact]
    [Trait("Category", "BrokenRef")]
    public void Scan_AllPacks_EmitsStructuredReport_AndFindsKnownBrokenRefs()
    {
        var spawnsRoot = Path.Combine(Core.BaseDirectory, "Data", "Spawns");
        Assert.True(Directory.Exists(spawnsRoot), $"Missing {spawnsRoot}");

        var issues = BrokenRefScanner.Scan(spawnsRoot, out var packsScanned, out var entriesScanned);

        Assert.True(packsScanned > 0, "No spawn packs scanned.");
        Assert.True(entriesScanned > 0, "No entries scanned.");
        Assert.All(issues, i => Assert.Equal(BrokenRefScanner.BrokenRefBucket, i.Bucket));

        using var packs = new LegacySpawnPacks();
        var legacyIssues = BrokenRefScanner.Scan(packs.Source, out _, out _);
        var entries = legacyIssues.Select(i => i.Entry).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("athialon", entries);      // -> Athailon (LaneA suggestion)
        Assert.Contains("genericguard", entries);   // no class (LaneB)
        Assert.Contains("Garamon", entries);        // no class (LaneB)

        // Lane A only when a Levenshtein<=2 verified-[Constructible] match exists.
        var athialon = legacyIssues.First(i => i.Entry.Equals("athialon", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("LaneA", athialon.Lane);
        Assert.Contains("Athailon", athialon.SuggestedMatches);

        var outPath = Path.Combine(packs.Root, "audit-report.json");
        BrokenRefScanner.WriteReport(issues, outPath);
        Assert.True(File.Exists(outPath));

    }

    [Fact]
    public void Levenshtein_Basic()
    {
        Assert.Equal(2, BrokenRefScanner.Levenshtein("athialon", "athailon")); // transposition = 2 (non-Damerau)
        Assert.Equal(0, BrokenRefScanner.Levenshtein("Athailon", "athailon"));
        Assert.True(BrokenRefScanner.Levenshtein("abbein", "ElderAbbein") > 2);
    }
}
