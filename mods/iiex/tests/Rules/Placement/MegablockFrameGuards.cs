using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex megablock's drawn mesh at rest, in every loaded variant, held to the cells it
/// declares. The rule is <see cref="MegablockFrames"/>'s; the reaches past it that the drawings
/// accept are in <c>megablock-reaches.json</c>.</summary>
[GuardOf(typeof(MegablockFrames), nameof(MegablockFrames.Run))]
public class MegablockFrameGuards {
  // Fails when a drawn part reaches past its cells' limit with no reach entry, or an entry names no
  // element or is reached by no variant.
  [Fact]
  public void Every_megablock_mesh_lands_in_the_cells_it_declares() {
    var defs = DefinitionGoldens.Collect(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "iiex");
    BlockLaws.Law law = MegablockFrames.Run(
      "iiex",
      defs,
      [
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(IronIndustryExpandedModSystem).Assembly,
      ],
      Path.Combine(
        RepoPaths.Mod("iiex"),
        "tests",
        "Rules",
        "Lists",
        "megablock-reaches.json"
      ),
      world => {
        IndustryModule.RegisterNetworkTypes(world.Networks);
        SeamLumpItems.Register(world);
      },
      drawn: Drawn
    );
    Assert.True(
      law.Blocks >= 18,
      $"the law judged {law.Blocks} iiex megablock types, below its floor of 18"
    );
    Assert.True(
      law.Findings.Count == 0,
      string.Join("\n", law.Findings.Prepend(law.ToString()))
    );
  }

  // A shaft top's groups over its bare, hooped and banded courses in the form it is placed in; the other groups of its
  // shape are the older form's or a loose course's.
  private static IReadOnlyCollection<string>? Drawn(Block block) {
    if (block is not BlockShaftTop top)
      return null;
    using var world = new TestWorld();
    var drawn = new SortedSet<string>(StringComparer.Ordinal);
    foreach ((int hoops, int bands) in new[] { (0, 0), (31, 0), (0, 31) }) {
      var part = new BlockEntityTunnelDoor {
        Pos = new BlockPos(0, 0, 0, 0),
        Block = block,
      };
      var tree = new TreeAttribute();
      part.ToTreeAttributes(tree);
      tree.SetInt("hoops", hoops);
      tree.SetInt("bands", bands);
      tree.SetBool("grown", true);
      part.FromTreeAttributes(tree, world.World);
      IEnumerable<string> groups = top switch {
        BlockCupolaTop cupola => CupolaTopLayout
          .StageGroups.SelectMany(stage => stage)
          .Concat(cupola.IronGroups(part)),
        _ => ColdBlastTopLayout.StageGroups.Concat(
          ColdBlastTopLayout.BandGroups
        ),
      };
      drawn.UnionWith(groups.Except(top.HiddenGroups(part)));
    }
    return drawn;
  }

  // Fails when a top's older form or a course it does not draw is measured with it (mutant: Drawn keeps the hidden
  // groups), or a hooped course's group is left out (mutant: the hooped state dropped).
  [Fact]
  public void A_shaft_top_is_measured_in_the_groups_it_draws() {
    var cold = TestBlocks.Configure(
      new BlockColdBlastTop(),
      "iiex:furnace-coldblasttop-n",
      80,
      ("side", "n")
    );
    var cupola = TestBlocks.Configure(
      new BlockCupolaTop(),
      "iiex:furnace-cupolatop-n",
      81,
      ("side", "n")
    );

    Assert.Equal(
      [.. ColdBlastTopLayout.StageGroups, .. ColdBlastTopLayout.BandGroups],
      Drawn(cold)!
        .OrderBy(g => g.StartsWith("Band", StringComparison.Ordinal))
        .ThenBy(g => g, StringComparer.Ordinal)
    );
    Assert.Superset(
      new HashSet<string> { "SquareY8", "TaperY8", "RoundHead", "SquareHead" },
      Drawn(cupola)!.ToHashSet()
    );
    Assert.DoesNotContain("RoundCourse", Drawn(cupola)!);
  }

  // Fails when the slag trough is drawn past the collision box pinned over it, which reaches 7 voxels out of the
  // tap cell (mutation: that box cut to 4 voxels), or when the box is gone and the trough stands in no declared box.
  [Fact]
  public void The_slag_trough_stands_in_its_tap_cells_collision_box() {
    using TestWorld world = BlockLaws.Stand(
      BlockColdBlastHearth.Definitions("iiex").OfType<ExBlockDef>(),
      [
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(IronIndustryExpandedModSystem).Assembly,
      ],
      w => {
        IndustryModule.RegisterNetworkTypes(w.Networks);
        SeamLumpItems.Register(w);
      }
    );
    var block = (BlockColdBlastHearth)
      world.World.GetBlock(new AssetLocation("iiex:furnace-coldblasthearth-n"));

    string Misfit(float voxels) =>
      MegablockFrames.Misfit(
        MegablockFrames.ShapeFile("iiex:furnace/coldblasthearth"),
        (int)System.Math.Round(block.Shape.rotateY),
        block,
        block.StructureAngle,
        voxels / 16f
      ) ?? "";

    Assert.DoesNotContain("SlagTrough", Misfit(0f));
  }
}
