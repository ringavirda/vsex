using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex selective-element path names an element of its shape, in the subtree form; the
/// rule is <see cref="SelectiveElements"/>'.</summary>
[GuardOf(typeof(SelectiveElements), nameof(SelectiveElements.Check))]
public class SelectiveElementGuards(ITestOutputHelper output) {
  private static readonly Dictionary<string, string> Allowed = new() {
    [
      "iiex/blocktypes/casting/floorflask.json: RimDeep/"
        + "*: no element RimDeep"
    ] =
      "the pit depth's stage lists are read against the floor depth's shape as well; only the pit shape carries the RimDeep group",
  };

  private static readonly Dictionary<string, string> KnownFindings = new();

  [Fact]
  public void Every_selective_path_names_a_shape_element_in_subtree_form() {
    var defs = DefinitionGoldens.Collect(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "iiex");
    SelectiveElements.Result result = SelectiveElements.Check(
      defs,
      "iiex",
      Path.Combine(RepoPaths.Assets("iiex"), "shapes")
    );
    output.WriteLine($"{result.Lists} lists, {result.Paths} paths");

    Assert.True(
      result.Lists > 0,
      "no iiex definition carries selectiveElements"
    );
    FindingLists.Assert(result.Findings, Allowed, KnownFindings);
  }
}
