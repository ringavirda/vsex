using ExpandedLib.Industry.Molten;
using Vintagestory.API.Common;

namespace SteelmakingExpanded.BlockNetworkMolten;

/// <summary>The temperature of metal run onto metal of its own kind.</summary>
public static class MoltenMix {
  /// <summary>The mean of two temperatures in deg C, weighted by the units at each, which
  /// come to more than 0 together.</summary>
  public static float Temperature(
    float units,
    float temp,
    float added,
    float addedTemp
  ) => (units * temp + added * addedTemp) / (units + added);

  /// <summary>Sets <paramref name="content"/>, the stack of <paramref name="units"/> units, to its
  /// temperature once <paramref name="added"/> units at <paramref name="addedTemp"/> deg C are in it.
  /// The caller books the units.</summary>
  public static void Heat(
    IWorldAccessor world,
    ItemStack content,
    int units,
    int added,
    float addedTemp
  ) =>
    MoltenMetal.SetTemperature(
      world,
      content,
      Temperature(
        units,
        MoltenMetal.GetTemperature(world, content),
        added,
        addedTemp
      )
    );
}
