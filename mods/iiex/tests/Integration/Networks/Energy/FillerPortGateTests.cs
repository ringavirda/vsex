using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A machine's port on a footprint cell couples from the stage that fits its drive, and not before.</summary>
[Collection(ItemViewsCollection.Name)]
public class FillerPortGateTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private TestWorld World => shared.World;

  // Fails when the port ignores DriveOpen, when a machine's DriveOpen does not follow its stage, or when a closed
  // port stops drawing its connector.
  [Theory]
  [InlineData("iiex:mpenergy-flywheel-normal-ns")]
  [InlineData("iiex:forming-bellyhelve-n")]
  [InlineData("iiex:forming-nailcutter-s")]
  public void A_port_is_closed_before_its_machines_stage_and_open_after(
    string code
  ) {
    BlockPos principal = shared.Cell(8).AddCopy(4, 1, 4);
    Block machine = World.World.GetBlock(new AssetLocation(code));
    machine.DoPlaceBlock(
      World.World,
      World.Player().Player,
      new BlockSelection { Position = principal.Copy(), Face = BlockFacing.UP },
      new ItemStack(machine)
    );
    BlockEntity entity = World.World.BlockAccessor.GetBlockEntity(principal)!;
    object construction = ReflectionHelpers.GetField(
      entity.GetBehavior<ExRightClickConstructable>()!,
      "rcc"
    )!;
    var stages = (ExConstructionStage[])
      construction.GetType().GetField("Stages")!.GetValue(construction)!;
    int opens = System.Array.FindIndex(stages, s => s.OpensPorts);
    var completed = construction.GetType().GetField("CurrentCompletedStage")!;
    (BlockPos cell, BEBehaviorMpDrivePort port) = Port(principal);
    BlockFacing face = System.Array.Find(
      BlockFacing.ALLFACES,
      f => port.HasConnectorAt(World.World.BlockAccessor, cell, f)
    )!;

    completed.SetValue(construction, opens - 1);
    Assert.True(port.IsConnectionBroken(World.World.BlockAccessor, cell));
    Assert.True(port.DrawnConnectorAt(World.World.BlockAccessor, cell, face));

    completed.SetValue(construction, opens);
    Assert.False(port.IsConnectionBroken(World.World.BlockAccessor, cell));
  }

  // Fails when a port with no principal, or with a principal that hosts no drive, reads open.
  [Fact]
  public void A_port_with_no_host_is_closed() {
    BlockPos cell = shared.Cell(8);
    var bare = new BlockEntityBellyHelve();
    var unlinked = new BlockEntityStructureFiller();
    var orphan = new BlockEntityStructureFiller { Principal = cell.UpCopy() };
    foreach (BlockEntity host in new BlockEntity[] { bare, unlinked, orphan })
      Assert.True(
        new BEBehaviorBenchPort(host).IsConnectionBroken(
          World.World.BlockAccessor,
          cell
        )
      );
  }

  private (BlockPos, BEBehaviorMpDrivePort) Port(BlockPos principal) {
    for (int x = -4; x <= 4; x++)
      for (int y = 0; y <= 4; y++)
        for (int z = -4; z <= 4; z++) {
          BlockPos cell = principal.AddCopy(x, y, z);
          if (
            World.World.BlockAccessor.GetBlockEntity(cell)
              is BlockEntityStructureFiller { Principal: { } owner } filler
            && owner.Equals(principal)
            && filler.GetBehavior<BEBehaviorMpDrivePort>() is { } port
          )
            return (cell, port);
        }
    throw new Xunit.Sdk.XunitException("The machine hosts no drive port.");
  }
}
