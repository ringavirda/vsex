using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

public class SandBedSlotCellsTests {
  // Fails under a cache that ignores pos (SlotCells returns the first call's map): the second
  // position then gets the first one's cells.
  [Fact]
  public void SlotCells_follows_pos_and_matches_the_footprint_of_that_pos() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    BlockSandCastingBed block = SandBedBoxesTests.PlaceBed(world, 0, 3);
    BlockPos first = SandBedBoxesTests.Origin;
    BlockPos second = first.AddCopy(40, 0, -25);

    Assert.Equal(Expected(block, first), block.SlotCells(first));
    Assert.Equal(Expected(block, second), block.SlotCells(second));
    Assert.Equal(Expected(block, first), block.SlotCells(first));
    Assert.Equal(SandBedLayout.Slots.Length, block.SlotCells(second).Count);
  }

  private static Dictionary<BlockPos, BedSlot> Expected(
    BlockSandCastingBed block,
    BlockPos pos
  ) {
    var map = new Dictionary<BlockPos, BedSlot>();
    foreach (BedSlot slot in SandBedLayout.Slots) {
      (int dx, int dz) = SandBedLayout.HomeOf(slot);
      Vec3i at = ExOrientation.RotateOffset(dx, 0, dz, block.StructureAngle);
      map[pos.AddCopy(at.X, at.Y, at.Z)] = slot;
    }
    return map;
  }
}
