using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// The membership of a fastener bench's hosted shaft port on the "mpshaft" run: the cell couples the main that meets
/// its face only once the principal's drive stage is paid, and leaves that main apart before that.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorBenchPort(BlockEntity blockentity)
  : BEBehaviorMpDrivePort(blockentity);
