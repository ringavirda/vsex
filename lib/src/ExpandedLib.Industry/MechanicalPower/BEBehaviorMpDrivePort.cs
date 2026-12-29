using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.MechanicalPower;

/// <summary>
/// A machine's port on a footprint cell, coupling only while the principal is an <see cref="IMpDriveHost"/> whose
/// <see cref="IMpDriveHost.DriveOpen"/> is true; closed, or with no principal, it draws its connectors and joins no
/// neighbour. A filler cell declares it as <c>exlib.BEBehaviorMpDrivePort</c>, with a face and "mpshaft".
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorMpDrivePort(BlockEntity blockentity)
  : BEBehaviorNetworkMember(blockentity) {
  /// <inheritdoc/>
  public override bool IsConnectionBroken(IBlockAccessor world, BlockPos pos) =>
    Blockentity is not BlockEntityStructureFiller { Principal: { } principal }
    || world.GetBlockEntity(principal) is not IMpDriveHost { DriveOpen: true };

  /// <inheritdoc/>
  public override bool DrawnConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => HasConnectorAt(world, pos, face);
}
