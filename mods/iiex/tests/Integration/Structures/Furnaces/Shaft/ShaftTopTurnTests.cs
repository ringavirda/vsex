using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A shaft furnace's top part turns freely about the throat: the hearth at each of its four turns forms
/// with the top at each of its four, and the charging door reads from the cell the top stands on.</summary>
public class ShaftTopTurnTests {
  private static string Letter(int angle) =>
    ExOrientation.SideFromAngle(angle, asLetter: true);

  private static (
    BlockEntityShaftFurnace Furnace,
    BlockEntityTunnelDoor Door
  ) Stand(bool cupola, int angle, int quarter) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    string hearth = cupola
      ? "iiex:furnace-cupolahearth"
      : "iiex:furnace-coldblasthearth";
    BlockEntityShaftFurnace furnace = cupola
      ? new BlockEntityCupolaFurnace()
      : new BlockEntityBlastFurnaceCold();
    furnace.Pos = new BlockPos(100 + angle + quarter, 16, 0);
    furnace.Block = TestBlocks.Configure(
      cupola ? new BlockCupolaHearth() : (Block)new BlockColdBlastHearth(),
      $"{hearth}-{Letter(angle)}",
      1,
      ("side", ExOrientation.SideFromAngle(angle))
    );
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    if (furnace is BlockEntityBlastFurnaceCold blast)
      FurnaceLayoutRig.BandHearth(blast);
    else
      FurnaceLayoutRig.HoopHearth(world, (BlockEntityCupolaFurnace)furnace);
    StructureRig rig = StructureRig.Around(
      world,
      furnace,
      (
        cupola
          ? BlockCupolaHearth.Definitions("iiex")
          : BlockColdBlastHearth.Definitions("iiex")
      ).Single(),
      angle
    );

    int topAngle = angle + quarter * 90;
    string top = cupola
      ? "iiex:furnace-cupolatop"
      : "iiex:furnace-coldblasttop";
    Block block = TestBlocks.Configure(
      cupola ? new BlockCupolaTop() : (Block)new BlockColdBlastTop(),
      $"{top}-{Letter(topAngle)}",
      80,
      ("side", Letter(topAngle))
    );
    Vec3i at = ExOrientation.RotateOffset(
      cupola ? 1 : -1,
      cupola ? 5 : 10,
      0,
      quarter * 90
    );
    BlockPos cell = rig.Cell(at.X, at.Y, at.Z);
    var door = new BlockEntityTunnelDoor { Pos = cell.Copy(), Block = block };
    rig.Occupy(cell, block, door);
    world.Attach(door);
    door.OnBlockPlaced();
    if (cupola)
      FurnaceLayoutRig.HoopTop(world, door);
    else
      FurnaceLayoutRig.BandTop(door);
    rig.Complete();
    return (furnace, door);
  }

  // Fails when the layout's free-turn flag on the top part is off (a turned top leaves its cell missing) or
  // ChargeDoorEntity looks only at the drawn door cell (the door reads null with the top turned).
  [Theory]
  [InlineData(false, 0, 0)]
  [InlineData(false, 0, 1)]
  [InlineData(false, 0, 2)]
  [InlineData(false, 0, 3)]
  [InlineData(false, 90, 0)]
  [InlineData(false, 90, 1)]
  [InlineData(false, 90, 2)]
  [InlineData(false, 90, 3)]
  [InlineData(false, 180, 0)]
  [InlineData(false, 180, 1)]
  [InlineData(false, 180, 2)]
  [InlineData(false, 180, 3)]
  [InlineData(false, 270, 0)]
  [InlineData(false, 270, 1)]
  [InlineData(false, 270, 2)]
  [InlineData(false, 270, 3)]
  [InlineData(true, 0, 0)]
  [InlineData(true, 0, 1)]
  [InlineData(true, 0, 2)]
  [InlineData(true, 0, 3)]
  [InlineData(true, 90, 0)]
  [InlineData(true, 90, 1)]
  [InlineData(true, 90, 2)]
  [InlineData(true, 90, 3)]
  [InlineData(true, 180, 0)]
  [InlineData(true, 180, 1)]
  [InlineData(true, 180, 2)]
  [InlineData(true, 180, 3)]
  [InlineData(true, 270, 0)]
  [InlineData(true, 270, 1)]
  [InlineData(true, 270, 2)]
  [InlineData(true, 270, 3)]
  public void A_top_at_each_turn_forms_and_its_door_reads(
    bool cupola,
    int angle,
    int quarter
  ) {
    var (furnace, door) = Stand(cupola, angle, quarter);

    Assert.True(furnace.StructureComplete);
    Assert.Same(door, furnace.ChargeDoorEntity);
    Assert.Equal(
      BlockFacing.FromNormal(
        new Vec3i(door.Pos.X - furnace.Pos.X, 0, door.Pos.Z - furnace.Pos.Z)
      ),
      furnace.DoorMouthFace
    );
  }
}
