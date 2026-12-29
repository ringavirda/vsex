using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Energy.Shafts;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;

/// <summary>
/// The membership of the breast wheel's port cell on the "mpshaft" run: the cell joins the shaft at the gear-side
/// wall once the principal's rim gearing stage is paid, and stands apart from it before.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorBreastWheelPort(BlockEntity blockentity)
  : BEBehaviorFlushPortMember(blockentity) {
  /// <inheritdoc/>
  public override bool IsConnectionBroken(IBlockAccessor world, BlockPos pos) =>
    Blockentity is not BlockEntityStructureFiller { Principal: { } principal }
    || world.GetBlockEntity(principal)
      is not BlockEntityBreastWheel { PinionFitted: true };

  /// <inheritdoc/>
  public override bool DrawnConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => HasConnectorAt(world, pos, face);
}
