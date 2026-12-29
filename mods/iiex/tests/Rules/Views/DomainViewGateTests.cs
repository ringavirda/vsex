using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex collectible a player can hold passes the view gates, except the findings
/// <c>known-view-findings.json</c> names with the task that fixes each.</summary>
[Collection(SharedIiex.Name)]
public class DomainViewGateTests(SharedIiex shared, ITestOutputHelper output) {
  private readonly TestWorld _world = shared.World;

  private static readonly Dictionary<string, string> Allowed = new() {
    ["iiex:orderbook [plate] G3 slot.face"] =
      "a book lies with its cover to the player",
  };

  // Fails when a gate finds an iiex collectible failing that the known-findings file does not name, or the file names
  // a finding no collectible has any more (the diagram's held sheet or the blower's held up axis, before their fix).
  [Fact]
  public void The_iiex_collectibles_pass_the_view_gates() {
    Holdable.Census census = IiexHoldable.Census;
    Holdable.Write(census);
    ViewSweep.Write(_world, "iiex", "IIEX_ITEM_VIEWS_SWEEP", census.SkipOf);
    IReadOnlyList<ViewGroup> groups = ViewGates.Groups(_world, "iiex");
    foreach (
      IGrouping<string, ViewGroup> skipped in groups
        .Select(g => (Group: g, Reasons: g.Codes.Select(census.SkipOf)))
        .Where(g => g.Reasons.All(r => r != null))
        .GroupBy(g => g.Reasons.First()!, g => g.Group)
    )
      output.WriteLine($"groups skipped, {skipped.Key}: {skipped.Count()}");

    IReadOnlyList<ViewFinding> findings = ViewGates.Findings(
      _world,
      "iiex",
      census.SkipOf
    );
    foreach (ViewFinding finding in findings)
      output.WriteLine(finding.Message);

    Assert.NotEmpty(groups);
    FindingLists.Assert(
      findings.Select(f => f.Key),
      Allowed,
      KnownViewFindings.Load()
    );
  }
}
