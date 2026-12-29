using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Heat;

/// <summary>A second fuel bed on a block entity that already hosts a <see cref="BEBehaviorFuelBed"/>. A
/// blocktype names it <c>iiex.BEBehaviorFireplaceBed</c>; it takes the same properties, and saves under
/// <c>fireplaceUnits</c>, <c>fireplaceLit</c> and <c>fireplaceFuel</c>, so both beds survive a reload. A
/// search for <see cref="BEBehaviorFuelBed"/> finds this one too.</summary>
[BlockEntityBehaviorRegister(
  "iiex.BEBehaviorFireplaceBed",
  PrefixModId = false
)]
public class BEBehaviorSecondFuelBed(BlockEntity blockentity)
  : BEBehaviorFuelBed(blockentity) {
  protected override string StateKey => "fireplace";
}
