using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex construction stage stores a wildcard key its refund can resolve; the rule is
/// <see cref="StageWildcards"/>'.</summary>
[GuardOf(typeof(StageWildcards), nameof(StageWildcards.Check))]
public class StageWildcardGuards(ITestOutputHelper output) {
  /// <summary>Finding, and why it stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  /// <summary>Finding, and the defect it records.</summary>
  private static readonly Dictionary<string, string> KnownFindings = new();

  [Fact]
  public void Every_stage_wildcard_stores_a_key_its_refund_resolves() {
    Premise.Covers(
      DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .Select(DefinitionGoldens.RelativePath),
      "iiex"
    );
    StageWildcards.Result result = StageWildcards.Check(
      "iiex",
      ("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
    );
    output.WriteLine($"{result.Blocks} blocks, {result.Stages} stages");

    Assert.True(result.Blocks > 0, "no iiex block carries construction stages");
    FindingLists.Assert(result.Findings, Allowed, KnownFindings);
  }
}
