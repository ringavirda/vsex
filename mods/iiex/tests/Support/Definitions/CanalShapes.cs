using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Gives a canal block built by hand the shape its surface file is found by.</summary>
internal static class CanalShapes {
  public static T Shaped<T>(T block)
    where T : BlockMoltenCanal {
    block.Shape = Shape(
      block switch {
        BlockMoltenCanalTap => "tap",
        BlockMoltenCanalStart => "start",
        _ => "straight",
      }
    );
    return block;
  }

  public static BlockMoltenCanalSlopeRunner Shaped(
    BlockMoltenCanalSlopeRunner block
  ) {
    block.Shape = Shape("sloperunner");
    return block;
  }

  private static CompositeShape Shape(string name) =>
    new() { Base = new AssetLocation($"iiex:molten/canal/{name}") };
}
