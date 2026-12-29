using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every string iiex source compares with a variant value names a state some definition
/// declares; the rule is <see cref="VariantLiterals"/>'.</summary>
[GuardOf(typeof(VariantLiterals), nameof(VariantLiterals.Check))]
public class VariantLiteralGuards(ITestOutputHelper output) {
  private static readonly Dictionary<string, string> Allowed = new() {
    [
      "BlockStructures/Furnaces/BlockEntities/BlockEntityCrucibleFurnace.cs: Variant[\"state\"] against \"opened\": not a state of state, which declares empty, loaded"
    ] =
      "the damper cell holds the vanilla coke-oven door, whose state group is closed and opened (survival/blocktypes/metal/cokeovendoor.json)",
  };

  private static readonly Dictionary<string, string> KnownFindings = new();

  [Fact]
  public void Every_compared_literal_is_a_declared_state() {
    var defs = DefinitionGoldens.Collect(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "iiex");
    VariantLiterals.Result result = VariantLiterals.Check(
      defs,
      Path.Combine(RepoPaths.Mod("iiex"), "src")
    );
    output.WriteLine($"{result.Comparisons} comparisons");

    Assert.True(
      result.Comparisons > 0,
      "no iiex source compares a variant literal"
    );
    FindingLists.Assert(result.Findings, Allowed, KnownFindings);
  }
}
