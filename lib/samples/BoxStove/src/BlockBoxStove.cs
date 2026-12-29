using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace BoxStove;

/// <summary>The stove's block: a node of the pipe network with one connector, the collar on top. A click with fuel
/// loads it and a held flame lights it.</summary>
[BlockRegister]
public class BlockBoxStove : BlockNetworkNode, IIgnitable {
  private const float IgniteSeconds = 3f;

  public override string NetworkType => "pipe";

  public override bool HasConnectorAt(BlockFacing face) =>
    face == BlockFacing.UP;

  /// <summary>Whether <paramref name="stack"/> is on the blocktype's <c>fuels</c> list.</summary>
  public bool Burns(ItemStack? stack) =>
    stack != null
    && Attributes["fuels"]
      .AsArray<string>([])
      .Any(code =>
        WildcardUtil.Match(new AssetLocation(code), stack.Collectible.Code)
      );

  /// <summary>Stands the stove cold, its door toward the player.</summary>
  public override bool TryPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack itemstack,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    string side = SuggestedHVOrientation(byPlayer, blockSel)[0].Code[..1];
    Block stand = world.GetBlock(CodeWithParts("cold", side));
    return stand.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode)
      && stand.DoPlaceBlock(world, byPlayer, blockSel, itemstack);
  }

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    Stove(world, blockSel.Position)?.Load(byPlayer) == true
    || base.OnBlockInteractStart(world, byPlayer, blockSel);

  private static BlockEntityBoxStove? Stove(
    IWorldAccessor world,
    BlockPos pos
  ) => world.BlockAccessor.GetBlockEntity(pos) as BlockEntityBoxStove;

  /// <inheritdoc/>
  public EnumIgniteState OnTryIgniteBlock(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting
  ) =>
    Stove(byEntity.World, pos) is not { CanLight: true }
      ? EnumIgniteState.NotIgnitablePreventDefault
    : secondsIgniting >= IgniteSeconds ? EnumIgniteState.IgniteNow
    : EnumIgniteState.Ignitable;

  /// <inheritdoc/>
  public void OnTryIgniteBlockOver(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting,
    ref EnumHandling handling
  ) {
    handling = EnumHandling.PreventDefault;
    Stove(byEntity.World, pos)?.Light();
  }

  /// <inheritdoc/>
  public EnumIgniteState OnTryIgniteStack(
    EntityAgent byEntity,
    BlockPos pos,
    ItemSlot slot,
    float secondsIgniting
  ) =>
    Stove(byEntity.World, pos) is not { Lit: true }
      ? EnumIgniteState.NotIgnitable
    : secondsIgniting >= IgniteSeconds ? EnumIgniteState.IgniteNow
    : EnumIgniteState.Ignitable;
}
