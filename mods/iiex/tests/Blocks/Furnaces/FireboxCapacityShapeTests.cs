using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>A furnace's charge capacity counts its marked cells, not the bounding box around them.</summary>
public class FireboxCapacityShapeTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>Reads a stood machine's charge capacity through the protected property.</summary>
  private static int CapacityOf(BlockEntityFurnaceCore furnace) =>
    (int)ReflectionHelpers.GetProperty(furnace, "ChargeCapacityUnits")!;

  /// <summary>Two chambers a cell apart: three columns across the box, two chargeable.</summary>
  private static ExBlockDef SplitChamberOven() =>
    ExBlockDef
      .Create("iiex", "splitchamberoven")
      .Class<BlockCokeOvenCore>()
      .EntityClass<BlockEntityCokeOven>()
      .MultiblockLayout(s =>
        s.Origin(-1, 0)
          .Core('C')
          .Legend('#', VanillaCodes.FireBricks)
          .Legend('c', IiexCodes.ChargeShaft)
          .Legend('C', IiexBlocks.FurnaceCokeovencore.Any)
          .Role('c', FurnaceCellRoles.Chargeable)
          .Layer(0, "# C #")
          .Layer(1, "c # c")
      );

  /// <summary>A furnace whose chargeable cells are split by a wall counts the cells, not the box around them.</summary>
  [Fact]
  public void A_split_chamber_counts_its_cells_and_not_the_box_around_them() {
    var oven = new BlockEntityCokeOven();
    Stand(
      oven,
      SplitChamberOven(),
      Anchor,
      "iiex:furnace-cokeovencore",
      "north"
    );

    var xs = oven.ChargeableCells.Select(c => c.X).ToList();
    int box =
      (xs.Max() - xs.Min() + 1)
      * oven.ChargeableCells.Select(c => c.Y).Distinct().Count()
      * oven.ChargeableCells.Select(c => c.Z).Distinct().Count();
    Assert.Equal(3, box);
    Assert.Equal(2, oven.ChargeableCells.Count);

    Assert.Equal(2 * oven.ChargeUnitsPerBlock, CapacityOf(oven));
  }

  /// <summary>The coke oven's one chamber counts its nine cells.</summary>
  [Fact]
  public void The_coke_oven_counts_its_chamber_cells() {
    var oven = new BlockEntityCokeOven();
    Stand(
      oven,
      BlockCokeOvenCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cokeovencore",
      "north"
    );

    Assert.Equal(9, oven.ChargeableCells.Count);
    Assert.Equal(9 * oven.ChargeUnitsPerBlock, CapacityOf(oven));
  }

  /// <summary>A firebox with adjacent cells has its box and count agree, so capacity is unchanged.</summary>
  [Fact]
  public void A_solid_firebox_is_unchanged_by_counting_cells() {
    var furnace = new BlockEntityHeatingFurnace();
    Stand(
      furnace,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );

    Assert.Equal(2, furnace.FireboxCells.Count);
    Assert.Equal(2 * IiexValues.FireboxMixPerCell, CapacityOf(furnace));
  }
}
