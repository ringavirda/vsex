using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Products.BlockEntities;
using IronIndustryExpanded.BlockStructures.Products.Blocks;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>The crucible floor, for tests: registers a shaft furnace's <c>iiex:hearthmetal-*</c>
/// window block with its entity factory.</summary>
public static class HearthRig {
  /// <summary>A pool window block entity.</summary>
  public static BlockEntity NewHearth() => new BlockEntityHearthMetal();

  /// <summary>Registers the window block for <paramref name="code"/> and the factory that gives it its entity.</summary>
  public static void Register(TestWorld world, string code, int blockId) {
    world.RegisterBlockEntityFactory("iiex.BlockEntityHearthMetal", NewHearth);
    Block block = TestBlocks.Configure(new BlockHearthMetal(), code, blockId);
    block.EntityClass = "iiex.BlockEntityHearthMetal";
    world.Register(block);
  }
}
