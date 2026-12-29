using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex layout open to the sky marks where snow settles and what it lies on; the
/// rule is <see cref="OpenLayoutCells"/>'.</summary>
[GuardOf(typeof(OpenLayoutCells), nameof(OpenLayoutCells.Check))]
public class OpenLayoutCellGuards(ITestOutputHelper output) {
  /// <summary>Finding, and why it stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  /// <summary>Finding, and the defect it records.</summary>
  private static readonly Dictionary<string, string> KnownFindings = new() {
    [
      "iiex/blocktypes/furnace/cruciblecore.json: (0,1,0) snow settles in carries no nosnow"
    ] =
      "the crucible furnace marks its core but not the cell above it, where snow settles",
    [
      "iiex/blocktypes/furnace/heatingcore.json: (0,1,0) snow settles in carries no nosnow"
    ] =
      "the heating furnace marks its core but not the cell above it, where snow settles",
  };

  [Fact]
  public void Every_open_column_marks_where_snow_settles_and_lies() {
    var defs = DefinitionGoldens.Collect(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "iiex");
    OpenLayoutCells.Result result = OpenLayoutCells.Check(
      defs.OfType<ExBlockDef>()
    );
    output.WriteLine(
      $"{result.Layouts} layouts, {result.Cells} cells required"
    );

    Assert.True(result.Layouts > 0, "no iiex definition carries a layout");
    FindingLists.Assert(result.Findings, Allowed, KnownFindings);
  }
}
