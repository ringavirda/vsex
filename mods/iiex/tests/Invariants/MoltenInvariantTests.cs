using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Invariant tests for the molten network: over randomized fills and flow ticks, metal is neither
/// created nor destroyed and no cell holds a negative or over-capacity amount.
/// </summary>
public class MoltenInvariantTests {
  private const string Metal = "game:ingot-iron";
  private const int Capacity = 110; // CanalDefaultUnitCapacity

  /// <summary>What breaks the canal laws in <paramref name="amounts"/>, one line each: a total
  /// other than <paramref name="expectedTotal"/>, a negative cell, a cell over
  /// <paramref name="capacity"/>; empty when none does.</summary>
  public static IReadOnlyList<string> CellFaults(
    int expectedTotal,
    IReadOnlyList<int> amounts,
    int capacity
  ) {
    var faults = new List<string>();
    int total = 0;
    for (int i = 0; i < amounts.Count; i++) {
      total += amounts[i];
      if (amounts[i] < 0)
        faults.Add($"cell {i} holds {amounts[i]}, below zero");
      else if (amounts[i] > capacity)
        faults.Add($"cell {i} holds {amounts[i]}, over its {capacity}");
    }
    if (total != expectedTotal)
      faults.Insert(0, $"total {total}, expected {expectedTotal}");
    return faults;
  }

  private static BlockMoltenCanal Canal() {
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "smex:moltencanal-straight-ns",
      1,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    return block;
  }

  [Theory]
  [InlineData(3)]
  [InlineData(11)]
  [InlineData(29)]
  [InlineData(101)]
  public void Flow_conserves_total_metal_and_respects_cell_bounds(int seed) {
    var rng = new Random(seed);
    int n = rng.Next(2, 6);

    var world = new TestWorld();
    world.RegisterNetwork("molten", s => new MoltenNetwork(s));
    var item = new Item { Code = new AssetLocation(Metal) };
    world.World.GetItem(Arg.Any<AssetLocation>()).Returns(item);

    var block = Canal();
    var cells = new BlockEntityMoltenCanal[n];
    for (int i = 0; i < n; i++) {
      var pos = new BlockPos(0, 0, i);
      cells[i] = new BlockEntityMoltenCanal { Pos = pos, Block = block };
      world.Place(pos, block, cells[i]);
      world.Attach(cells[i]);
    }
    for (int i = 0; i < n; i++)
      world.AddNode(new BlockPos(0, 0, i), "molten");

    // One shared metal, to keep the no-mix rule from blocking flow.
    int expectedTotal = 0;
    foreach (var c in cells) {
      int amt = rng.Next(0, Capacity + 1);
      int accepted = c.PushMetal(amt, new ItemStack(item, 1), world.World);
      expectedTotal += accepted;
    }

    int Total() => cells.Sum(c => c.CellAmount);
    Assert.Equal(expectedTotal, Total());

    for (int tick = 0; tick < 30; tick++) {
      world.Tick();
      IReadOnlyList<string> faults = CellFaults(
        expectedTotal,
        Array.ConvertAll(cells, c => c.CellAmount),
        Capacity
      );
      Assert.True(
        faults.Count == 0,
        $"{string.Join("; ", faults)} (seed {seed}, tick {tick})"
      );
    }
  }

  // Fails when CellFaults misses metal created, a negative cell or a cell over capacity, or
  // names a full cell.
  [Fact]
  [PlantedDefect(typeof(MoltenInvariantTests), nameof(CellFaults))]
  public void Created_metal_and_a_cell_out_of_bounds_are_named() {
    Assert.Empty(CellFaults(60, [10, 50, 0], 50));
    Assert.Equal(["total 61, expected 60"], CellFaults(60, [11, 50, 0], 50));
    Assert.Equal(["cell 1 holds -1, below zero"], CellFaults(9, [10, -1], 50));
    Assert.Equal(["cell 0 holds 51, over its 50"], CellFaults(51, [51], 50));
  }
}

internal static class MoltenInvariantExtensions {
  public static int Sum(
    this BlockEntityMoltenCanal[] cells,
    System.Func<BlockEntityMoltenCanal, int> sel
  ) {
    int t = 0;
    foreach (var c in cells)
      t += sel(c);
    return t;
  }
}
