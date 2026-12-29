using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// The membership of the take-off's iron cell on the "mpshaft" run: the cell carries the main through the block once
/// the principal's main length is fitted, and leaves the two shafts as two runs before that.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorTakeoffRun(BlockEntity blockentity)
  : BEBehaviorFlushPortMember(blockentity) {
  /// <inheritdoc/>
  public override bool IsConnectionBroken(IBlockAccessor world, BlockPos pos) =>
    Blockentity is not BlockEntityStructureFiller { Principal: { } principal }
    || world.GetBlockEntity(principal)
      is not BlockEntityTakeoff { MainFitted: true };

  /// <inheritdoc/>
  public override bool DrawnConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => HasConnectorAt(world, pos, face);
}
