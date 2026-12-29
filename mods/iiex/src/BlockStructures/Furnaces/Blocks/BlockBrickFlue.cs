using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>A flue block of brick. It carries no block entity, keeps the form it was laid in whatever its
/// neighbours do, and drops itself.</summary>
[BlockRegister]
public class BlockBrickFlue : Block {
  /// <summary>Whether <paramref name="block"/> is a flue block standing upright, open below and above.</summary>
  /// <param name="block">Any block.</param>
  /// <returns>False for every block that is not a brick flue.</returns>
  public static bool IsUpright(Block block) =>
    block is BlockBrickFlue
    && block.Variant["orientation"] == BrickFlueDefinitions.Upright;
}
