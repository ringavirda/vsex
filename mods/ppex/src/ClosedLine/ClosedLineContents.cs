using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using Vintagestory.API.Common;

namespace PipesAndPowerExpanded.ClosedLine;

/// <summary>
/// The metal carried inside a ppex or smex stack the closed line takes away, as items: a smex tool
/// mold and a molten barrel keep theirs in the stack through <see cref="MoltenContents"/>.
/// </summary>
public static class ClosedLineContents {
  /// <summary>Metal units one ingot is worth.</summary>
  public const int UnitsPerIngot = 100;

  /// <summary>The ingots and bits the metal in all of <paramref name="stack"/> is worth, liquid or
  /// set, at the metal's own temperature: an ingot for each <see cref="UnitsPerIngot"/> units and a
  /// bit for each <see cref="MetalRegistry.UnitsPerBitOf"/> of the rest, less than one bit
  /// lost.</summary>
  /// <param name="single">Whether everything comes as one stack: all bits when the metal is no whole
  /// number of ingots.</param>
  /// <returns>New stacks, which may exceed their item's stack size; empty when the stack holds no
  /// metal, or one whose items are ppex's, smex's or unknown.</returns>
  public static List<ItemStack> Of(
    IWorldAccessor world,
    ItemStack stack,
    bool single = false
  ) {
    var (metal, units) = MoltenContents.Read(
      stack,
      MoltenContents.MoldUnitsKey,
      world
    );
    if (units <= 0)
      (metal, units) = MoltenContents.Read(
        stack,
        MoltenContents.BarrelUnitsKey,
        world
      );
    if (
      metal?.Collectible is not { } carrier
      || units <= 0
      || ClosedLineModSystem.IsOldLine(carrier.Code)
    )
      return [];

    units *= stack.StackSize;
    AssetLocation bitCode = MetalRegistry.SolidDropOf(carrier.Code);
    Item? bit = ClosedLineModSystem.IsOldLine(bitCode)
      ? null
      : world.GetItem(bitCode);
    int perBit = Math.Max(1, MetalRegistry.UnitsPerBitOf(carrier.Code));
    int ingots = carrier.Code.Path.StartsWith(
      "ingot-",
      StringComparison.Ordinal
    )
      ? units / UnitsPerIngot
      : 0;
    int bits = bit == null ? 0 : (units - ingots * UnitsPerIngot) / perBit;
    if (single && ingots > 0 && bits > 0) {
      ingots = 0;
      bits = units / perBit;
    }

    float temperature = MoltenMetal.GetTemperature(world, metal);
    var worth = new List<ItemStack>();
    if (ingots > 0)
      worth.Add(new ItemStack(carrier, ingots));
    if (bits > 0)
      worth.Add(new ItemStack(bit, bits));
    foreach (ItemStack item in worth)
      MoltenMetal.SetTemperature(world, item, temperature);
    return worth;
  }
}
