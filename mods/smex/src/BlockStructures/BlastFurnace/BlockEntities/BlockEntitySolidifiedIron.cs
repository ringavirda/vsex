using System.Text;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;

/// <summary>
/// Block entity for the solidified-iron block; tracks the iron bits, slag and
/// burden it will drop.
/// </summary>
[BlockEntityRegister]
public class BlockEntitySolidifiedIron : BlockEntity {
  /// <summary>Number of iron bits stored, used to scale the break drop.</summary>
  public int IronCount { get; set; } = 2;

  /// <summary>Number of slag items frozen in with the iron; 0 for a block saved before slag was kept.</summary>
  public int SlagCount { get; set; }

  /// <summary>Burden of the pile the iron froze over; 0 for a block saved before burden was kept.</summary>
  public int BurdenCount { get; set; }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    dsc.AppendLine(Lang.Get("smex:solidifiediron-info-count", IronCount));
    if (SlagCount > 0)
      dsc.AppendLine(Lang.Get("smex:slag-info-count", SlagCount));
    if (BurdenCount > 0)
      dsc.AppendLine(Lang.Get("smex:solidifiediron-info-burden", BurdenCount));
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetInt("ironCount", IronCount);
    if (SlagCount > 0)
      tree.SetInt("slagCount", SlagCount);
    if (BurdenCount > 0)
      tree.SetInt("burdenCount", BurdenCount);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    IronCount = tree.GetInt("ironCount", 2);
    SlagCount = tree.GetInt("slagCount");
    BurdenCount = tree.GetInt("burdenCount");
  }
}
