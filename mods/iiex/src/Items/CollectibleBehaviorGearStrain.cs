using System.Text;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Items;

/// <summary>Names the strain of a bevel or line gear that has been run over its rating, in the words its cell
/// uses.</summary>
[CollectibleBehaviorRegister]
public class CollectibleBehaviorGearStrain(CollectibleObject collObj)
  : CollectibleBehavior(collObj) {
  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
    ShaftStrain.Append(
      dsc,
      inSlot.Itemstack,
      collObj.Code.FirstCodePart() == LineGearItemDefinitions.Code
        ? "iiex:linegear-strain"
        : "iiex:bevel-strain"
    );
  }
}
