using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Server;
using Xunit;

namespace WorldAudit.Tests;

[Collection("WorldAudit Sequential")]
public class LaneAFixerTests
{
    [Fact]
    [Trait("Category", "LaneA")]
    public void TypeMigrations_AppliedToCopy_OnlyVerifiedConstructible_NoSourceMutation()
    {
        using var packs = new LegacySpawnPacks();

        var src = packs.SourceTowns;
        var beforeSrc = File.ReadAllText(src);

        // Authoritative explicit map (this is why `typeMigrations` exists; these are NOT Levenshtein<=2).
        // All targets below are verified [Constructible] in this tree (Athailon / ElderAbbein in
        // Projects/UOContent .../Athailon / .../Heartwood.cs).
        var migrations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["athialon"] = "Athailon",     // Levenshtein 2
            ["abbein"] = "ElderAbbein",    // Levenshtein 6 -> needs explicit map
            ["aneen"] = "LorekeeperAneen", // Levenshtein 12 -> needs explicit map
            ["mallew"] = "ElderMallew",    // Levenshtein 5  -> needs explicit map
            ["thisDoesNotExist"] = "Athailon"
        };

        var result = LaneAFixer.ApplyTypeMigrationsToCopy(packs.Source, packs.Output, migrations);

        // Source untouched.
        Assert.Equal(beforeSrc, File.ReadAllText(src));

        // Verified migrations applied on the copy (Trammel + Felucca).
        Assert.Contains(result.Applied, a => a.Entry.Equals("athialon", StringComparison.OrdinalIgnoreCase) && a.NewName == "Athailon");
        Assert.Contains(result.Applied, a => a.Entry.Equals("abbein", StringComparison.OrdinalIgnoreCase) && a.NewName == "ElderAbbein");
        Assert.Contains(result.Applied, a => a.Entry.Equals("aneen", StringComparison.OrdinalIgnoreCase) && a.NewName == "LorekeeperAneen");
        Assert.Contains(result.Applied, a => a.Entry.Equals("mallew", StringComparison.OrdinalIgnoreCase) && a.NewName == "ElderMallew");

        var text = File.ReadAllText(packs.OutputTowns);
        Assert.Contains("Athailon", text);
        Assert.DoesNotContain("athialon", text);
        Assert.Contains("ElderAbbein", text);
        Assert.Contains("LorekeeperAneen", text);
        Assert.Contains("ElderMallew", text);
        Assert.NotNull(AssemblyHandler.FindTypeByName("Athailon"));
        Assert.NotNull(AssemblyHandler.FindTypeByName("ElderAbbein"));
        Assert.NotNull(AssemblyHandler.FindTypeByName("LorekeeperAneen"));
        Assert.NotNull(AssemblyHandler.FindTypeByName("ElderMallew"));
    }

    [Fact]
    [Trait("Category", "LaneA")]
    public void InvalidTarget_IsSkippedAndReported_NotApplied()
    {
        using var packs = new LegacySpawnPacks();

        var migrations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["abbein"] = "NoSuchMobileXyz" // constructible target required
        };

        var result = LaneAFixer.ApplyTypeMigrationsToCopy(packs.Source, packs.Output, migrations);

        Assert.Contains(result.Skipped, s => s.Entry.Equals("abbein", StringComparison.OrdinalIgnoreCase) && s.NewName == "NoSuchMobileXyz");
        Assert.DoesNotContain(result.Applied, a => a.Entry.Equals("abbein", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Category", "LaneA")]
    public void BlindLevenshtein_ProducesWrongCandidates_ScannerDoesNotAutoApply()
    {
        // Scanner SUGGESTS constructible Lev<=2 matches; it does NOT auto-apply, and not every
        // suggestion is semantically correct. `aneen`(LorekeeperAneen) -> 'Aniel' is constructible
        // but wrong; `mallew`(ElderMallew) -> 'Miller' is constructible but wrong.
        using var packs = new LegacySpawnPacks();
        var issues = BrokenRefScanner.Scan(packs.Source, out _, out _);
        var aneen = issues.FirstOrDefault(i => i.Entry.Equals("aneen", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(aneen);
        Assert.Contains("Aniel", aneen.SuggestedMatches);
        Assert.DoesNotContain("LorekeeperAneen", aneen.SuggestedMatches); // Lev=12, not suggested
    }
}
