using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// The membership of the belly helve's ring cell on the "mpshaft" run: the cell couples the main on its two ends
/// only once the principal's ring stage is paid, and leaves the two halves of the main apart before that.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorBellyHelveRing(BlockEntity blockentity)
  : BEBehaviorMpDrivePort(blockentity);
