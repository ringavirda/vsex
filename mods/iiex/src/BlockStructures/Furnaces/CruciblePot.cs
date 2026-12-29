using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>
/// Builds the two pots a crucible hearth hands back: the empty fired one and the pourable one a
/// finished heat makes. Nothing here is ever stored, only handed over.
/// </summary>
public static class CruciblePot {
  /// <summary>The two stack attributes vanilla's smelted container carries: what metal, and how
  /// much of it.</summary>
  public const string ContentsKey = "output";

  public const string UnitsKey = "units";

  /// <summary>What a finished pot holds: the metal def's own <c>moltenItem</c>.</summary>
  public const string MoltenItemCode = "iiex:ingot-cruciblesteel";

  /// <summary>The empty fired pot, at <paramref name="firings"/> heats already given.</summary>
  public static ItemStack? Burned(IWorldAccessor world, int firings) {
    Block? pot = world.GetBlock(
      new AssetLocation(
        IiexBlocks.Steelcrucible.WithType(IiexBlocks.Steelcrucible.Type.Burned)
      )
    );
    if (pot == null)
      return null;

    var stack = new ItemStack(pot);
    CrucibleFiring.Set(stack, firings);
    return stack;
  }

  /// <summary>The pourable pot, built to vanilla's own smelted-container contract.</summary>
  public static ItemStack? Molten(IWorldAccessor world, int firings, int units) {
    if (
      world.GetBlock(
        new AssetLocation(
          IiexBlocks.Steelcrucible.WithType(
            IiexBlocks.Steelcrucible.Type.Smelted
          )
        )
      )
      is not BlockSmeltedContainer pourable
    )
      return null;

    Item? ingot = world.GetItem(new AssetLocation(MoltenItemCode));
    if (ingot == null)
      return null;

    var stack = new ItemStack(pourable);
    stack.Attributes.SetItemstack(ContentsKey, new ItemStack(ingot));
    stack.Attributes.SetInt(UnitsKey, units);
    stack.Collectible.SetTemperature(
      world,
      stack,
      IiexValues.CrucibleMeltingPointC
    );
    CrucibleFiring.Set(stack, firings + 1);
    return stack;
  }
}
