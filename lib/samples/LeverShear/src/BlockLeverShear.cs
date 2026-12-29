using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;

namespace LeverShear;

/// <summary>The shear's block: a click with a plate lays it in the jaw, a hold with an empty hand feeds it.</summary>
[BlockRegister]
public class BlockLeverShear : BlockFilledMegastructure {
  public override int StructureAngle =>
    ExOrientation.AngleFromSide(Variant?["side"]);

  private static BlockEntityLeverShear? Built(
    IWorldAccessor world,
    BlockSelection blockSel
  ) =>
    world.BlockAccessor.GetBlockEntity(blockSel.Position)
      is BlockEntityLeverShear { IsBuilt: true } shear
      ? shear
      : null;

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    Built(world, blockSel) is { } shear
      ? shear.Lay(byPlayer) || shear.Feed(byPlayer)
      : base.OnBlockInteractStart(world, byPlayer, blockSel);

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    Built(world, blockSel) is { } shear
      ? shear.Feed(byPlayer)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);
}
