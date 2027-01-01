using System.Collections.Generic;
using ExpandedLib.Registries;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SteelmakingExpanded.BlockStructures.BlastFurnace.Blocks;

/// <summary>
/// Solidified iron block left when a lit furnace is extinguished; drops the
/// iron bits, slag and burden it holds, and nothing when it holds none.
/// </summary>
[BlockRegister]
public partial class BlockSolidifiedIron : Block {
  public override ItemStack[] GetDrops(
    IWorldAccessor worldMap,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    if (
      worldMap.BlockAccessor.GetBlockEntity(pos)
      is not BlockEntitySolidifiedIron be
    )
      return base.GetDrops(worldMap, pos, byPlayer, dropQuantityMultiplier);

    var drops = new List<ItemStack>();
    void Add(string domain, string path, int count) {
      if (
        count > 0
        && worldMap.GetItem(new AssetLocation(domain, path)) is { } item
      )
        drops.Add(new ItemStack(item, count));
    }
    Add("game", "metalbit-iron", be.IronCount);
    Add("smex", "slag", be.SlagCount);
    Add("smex", "burden", be.BurdenCount);
    return [.. drops];
  }
}
