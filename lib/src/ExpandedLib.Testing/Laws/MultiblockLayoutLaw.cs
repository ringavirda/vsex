using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using Vintagestory.API.Common;

namespace ExpandedLib.Testing;

/// <summary>A block that carries a <c>multiblockStructure</c> attribute has a block entity that
/// carries <see cref="BEBehaviorMultiblockLayout"/>, so its layout is checked.</summary>
public static class MultiblockLayoutLaw {
  internal const string Name = "multiblock layout";

  /// <summary>Sets every variant of each block of <paramref name="domain"/> with the attribute at a
  /// fresh cell of <paramref name="world"/> and reads the entity standing there.</summary>
  /// <remarks>A finding is a variant with no block entity after placement, or with one that carries
  /// no <see cref="BEBehaviorMultiblockLayout"/>. A placement that throws or logs is
  /// <see cref="InfoLaw"/>'s finding.</remarks>
  /// <param name="world">A world holding every variant of the blocks judged
  /// (<see cref="BlockLaws.Run"/> stands one).</param>
  /// <param name="domain">The domain whose blocks are placed.</param>
  /// <returns>The law's blocktypes, variants placed and findings, each keyed by the variant's
  /// code.</returns>
  public static BlockLaws.Law Run(TestWorld world, string domain) {
    var findings = new List<string>();
    var sites = new BlockLaws.Sites();
    int blocks = 0,
      cases = 0;
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, domain)
    ) {
      Block[] layouts =
      [
        .. type.Where(b => b.Attributes?["multiblockStructure"].Exists == true),
      ];
      if (layouts.Length == 0)
        continue;
      blocks++;
      foreach (Block block in layouts) {
        cases++;
        var step = new BlockLaws.EntityCase(
          world,
          block,
          sites.Next(),
          findings
        );
        step.Place(judged: false);
        if (step.Entity is not { } entity)
          findings.Add(
            $"{block.Code} has a multiblock layout and no block entity"
          );
        else if (entity.GetBehavior<BEBehaviorMultiblockLayout>() == null)
          findings.Add(
            $"{block.Code} has a multiblock layout and its {entity.GetType().Name} does not check it"
          );
      }
    }
    return new BlockLaws.Law(Name, blocks, cases, findings);
  }
}
