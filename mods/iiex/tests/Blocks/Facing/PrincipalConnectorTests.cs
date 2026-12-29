using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>A network node that is also a megablock principal declares no connector on a face that meets
/// a plain cell of its own footprint, one hosting no port or behaviour: a joint to it joins nothing.</summary>
public class PrincipalConnectorTests(ITestOutputHelper output) {
  private static IEnumerable<string> Findings(IEnumerable<Block> blocks) {
    foreach (Block block in blocks) {
      if (block is not (BlockNetworkNode node and IFillerHost host))
        continue;
      HashSet<BlockPos> cells =
      [
        .. StructureFillers
          .FootprintCells(host, FacingWorld.Pos, host.StructureAngle)
          .Where(c => c.PortFace == null && (c.Behaviors?.Length ?? 0) == 0)
          .Select(c => c.Pos),
      ];
      foreach (BlockFacing face in BlockFacing.ALLFACES)
        if (
          (
            node.HasConnectorAt(face)
            || (node.GetConnectorFaces()?.Contains(face) ?? false)
          ) && cells.Contains(FacingWorld.Pos.AddCopy(face))
        )
          yield return $"{block.Code}: {face.Code}";
    }
  }

  // Fails when a megablock principal that is a network node gains a connector on a face meeting its own
  // footprint, such as the twin-tub blower with its orientation face back or the nail cutter's north face.
  [Fact]
  public void No_principal_joins_a_cell_of_its_own_footprint() {
    ExBlockDef[] defs =
    [
      .. DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExBlockDef>()
        .Where(def =>
          typeof(IronIndustryExpandedModSystem)
            .Assembly.GetTypes()
            .Any(t =>
              typeof(BlockNetworkNode).IsAssignableFrom(t)
              && typeof(IFillerHost).IsAssignableFrom(t)
              && ((string?)def.ToJson()["class"] ?? "").EndsWith(
                "." + t.Name,
                StringComparison.Ordinal
              )
            )
        ),
    ];
    var w = new FacingWorld(defs);
    Block[] judged =
    [
      .. w.Defined.Where(b => b is BlockNetworkNode and IFillerHost),
    ];
    string[] findings = [.. Findings(judged)];
    output.WriteLine(
      $"{judged.Length} principal variants judged, {findings.Length} findings"
    );
    foreach (string finding in findings)
      output.WriteLine("  " + finding);

    Assert.True(
      judged.Length >= 4,
      $"the guard judged {judged.Length} principal variants, below its floor of 4"
    );
    Assert.Empty(findings);
  }
}
