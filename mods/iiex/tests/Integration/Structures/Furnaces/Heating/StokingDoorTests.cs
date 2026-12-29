using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The crucible and reheat furnaces keep the game's coke oven door as their stoking door.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class StokingDoorTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static string Wanted(StructureRig rig, BlockPos cell) =>
    rig.Cells.Single(c => c.Pos.Equals(cell)).Wanted;

  // Fails when another block is wanted at K of the crucible furnace, where the door is the damper, or of the reheat
  // furnace.
  [Fact]
  public void Crucible_furnace_keeps_its_stoking_door() {
    var crucible = new BlockEntityCrucibleFurnace();
    StructureRig crucibleRig = Stand(
      crucible,
      BlockCrucibleFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cruciblecore-tier1",
      "north"
    );
    var reheat = new BlockEntityHeatingFurnace();
    StructureRig reheatRig = Stand(
      reheat,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );

    Assert.StartsWith(
      "game:cokeovendoor",
      Wanted(
        crucibleRig,
        crucible.CellsWithRole(FurnaceCellRoles.Damper).Single()
      )
    );
    Assert.StartsWith(
      "game:cokeovendoor",
      Wanted(reheatRig, reheatRig.Cell(-5, 1, 1))
    );
  }
}
