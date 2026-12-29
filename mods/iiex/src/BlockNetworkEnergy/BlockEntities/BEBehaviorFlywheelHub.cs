using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// The membership of the flywheel's hub cell on the "mpshaft" run: the cell couples the shafts at the wheel's two
/// ends only once the principal's axle stage is paid, and leaves them as two runs before that. On a server load the
/// node takes the run the wheel saved.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorFlywheelHub(BlockEntity blockentity)
  : BEBehaviorMpDrivePort(blockentity) {
  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    if (
      api.Side == EnumAppSide.Server
      && Blockentity is BlockEntityStructureFiller { Principal: { } principal }
      && api.World.BlockAccessor.GetBlockEntity(principal)
        is BlockEntityFlywheel wheel
    )
      wheel.RestoreRun(NetworkSystem!, NodeKey.Centre(Pos));
  }
}
