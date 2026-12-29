using ExpandedLib.Registries;
using ExpandedLib.Storage;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Forming.Items;

/// <summary>Refuses a Shift+right-click that would set a stock piece over one block on the ground, naming the storage
/// rack. A click the game's ground storage would not take passes on to the block aimed at, so a forge or a machine
/// still answers it. List it ahead of GroundStorable.</summary>
[CollectibleBehaviorRegister]
public class CollectibleBehaviorStockFits(CollectibleObject collObj)
  : ExFitsOneBlock(collObj) {
  /// <summary>The line shown on a refusal.</summary>
  public const string TooLongKey = "iiex:ground-toolong";

  private const int ReplaceableByStorage = 6000;

  /// <inheritdoc/>
  public override void Initialize(JsonObject properties) {
    base.Initialize(
      new JsonObject(
        new Newtonsoft.Json.Linq.JObject { ["langKey"] = TooLongKey }
      )
    );
  }

  /// <inheritdoc/>
  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handHandling,
    ref EnumHandling handling
  ) {
    if (blockSel == null || !LandsOnGround(byEntity.World, blockSel))
      return;
    base.OnHeldInteractStart(
      slot,
      byEntity,
      blockSel,
      entitySel,
      firstEvent,
      ref handHandling,
      ref handling
    );
  }

  // The conditions of CollectibleBehaviorGroundStorable.Interact.
  private static bool LandsOnGround(IWorldAccessor world, BlockSelection sel) {
    IBlockAccessor blocks = world.BlockAccessor;
    BlockPos above = sel.Position.UpCopy();
    if (
      blocks.GetBlockEntity(sel.Position) is BlockEntityGroundStorage
      || blocks.GetBlockEntity(above) is BlockEntityGroundStorage
    )
      return true;
    return sel.Face == BlockFacing.UP
      && world.GetBlock(new AssetLocation("groundstorage")) is { } storage
      && blocks
        .GetBlock(sel.Position)
        .CanAttachBlockAt(blocks, storage, sel.Position, BlockFacing.UP)
      && blocks.GetBlock(above).Replaceable >= ReplaceableByStorage;
  }
}
