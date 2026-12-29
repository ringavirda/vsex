using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>No two iiex definitions share a location; the rule is <see cref="DefinitionLocations"/>'.</summary>
[GuardOf(typeof(DefinitionLocations), nameof(DefinitionLocations.Check))]
public class DefinitionLocationGuards(ITestOutputHelper output) {
  /// <summary>Finding, and why it stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  /// <summary>Finding, and the defect it records.</summary>
  private static readonly Dictionary<string, string> KnownFindings = new();

  [Fact]
  public void Every_definition_holds_a_location_of_its_own() {
    var defs = DefinitionGoldens.Collect(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "iiex");
    DefinitionLocations.Result result = DefinitionLocations.Check(defs);
    output.WriteLine($"{result.Definitions} definitions read");

    Assert.True(result.Definitions > 0, "no iiex definition is declared");
    FindingLists.Assert(result.Findings, Allowed, KnownFindings);
  }
}
