using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Helpers;

/// <summary>Relights cells whose block light follows a block entity's state.</summary>
public static class GlowRelight {
  /// <summary>Moves each cell's light from the old glow to the new one in one lighting step, so no cell reads
  /// dark between the two. A rising or same-brightness glow exchanges the cell for itself; one that goes out takes
  /// the old light out; one that falls but stays lit takes the old light, a level brighter, out of an open
  /// neighbour (no block light, no absorption), or out of the cell and exchanges it when none is open.</summary>
  /// <param name="accessor">The server or the client accessor the cells live in.</param>
  /// <param name="oldGlow">The block-light value (0-24) the cells last lit at; the hue and saturation removed are 8 and 7.</param>
  /// <param name="newGlow">The block-light value the cells light at now; the block must already read it.</param>
  /// <param name="cells">The lit cells.</param>
  /// <returns>True when the glow changed and the cells were relit; false, with nothing sent, when it did not.</returns>
  public static bool Apply(
    IBlockAccessor accessor,
    byte oldGlow,
    byte newGlow,
    params BlockPos[] cells
  ) => Apply(accessor, [8, 7, oldGlow], [8, 7, newGlow], cells);

  /// <summary>As <see cref="Apply(IBlockAccessor, byte, byte, BlockPos[])"/>, for a light of any hue and saturation.</summary>
  /// <param name="accessor">The server or the client accessor the cells live in.</param>
  /// <param name="oldHsv">The hue, saturation and brightness the cells last lit at; brightness 0 for dark.</param>
  /// <param name="newHsv">The hue, saturation and brightness the cells light at now; the block must already read
  /// it.</param>
  /// <param name="cells">The lit cells.</param>
  /// <returns>True when the light changed and the cells were relit; false, with nothing sent, when it did not.</returns>
  public static bool Apply(
    IBlockAccessor accessor,
    byte[] oldHsv,
    byte[] newHsv,
    params BlockPos[] cells
  ) {
    if (oldHsv.AsSpan().SequenceEqual(newHsv))
      return false;
    foreach (BlockPos cell in cells)
      Relight(accessor, oldHsv, newHsv, cell);
    return true;
  }

  /// <summary>Relights the cells of a client entity from the glow its tree brought; does nothing on the server. The
  /// server's own relight reaches the client up to a tenth of a second before the tree does, and the client answers
  /// it at the glow it still holds, so a rise or a fall is lit again here. A cell that goes dark is left alone when
  /// that packet has already taken its light out.</summary>
  /// <param name="be">The entity whose tree was read.</param>
  /// <param name="oldGlow">The block-light value (0-24) before the tree; the hue and saturation are 8 and 7.</param>
  /// <param name="newGlow">The block-light value the tree brought; the block must already read it.</param>
  /// <param name="cells">The lit cells.</param>
  public static void Follow(
    BlockEntity be,
    byte oldGlow,
    byte newGlow,
    params BlockPos[] cells
  ) => Follow(be, [8, 7, oldGlow], [8, 7, newGlow], cells);

  /// <summary>As <see cref="Follow(BlockEntity, byte, byte, BlockPos[])"/>, for a light of any hue and
  /// saturation.</summary>
  /// <param name="be">The entity whose tree was read.</param>
  /// <param name="oldHsv">The hue, saturation and brightness before the tree; brightness 0 for dark.</param>
  /// <param name="newHsv">The hue, saturation and brightness the tree brought; the block must already read it.</param>
  /// <param name="cells">The lit cells.</param>
  public static void Follow(
    BlockEntity be,
    byte[] oldHsv,
    byte[] newHsv,
    params BlockPos[] cells
  ) {
    if (be.Api?.Side != EnumAppSide.Client)
      return;
    IBlockAccessor accessor = be.Api.World.BlockAccessor;
    foreach (BlockPos cell in cells)
      if (
        newHsv[2] > 0
        || accessor.GetLightLevel(cell, EnumLightLevelType.OnlyBlockLight)
          >= oldHsv[2]
      )
        Apply(accessor, oldHsv, newHsv, cell);
  }

  private static void Relight(
    IBlockAccessor accessor,
    byte[] oldHsv,
    byte[] newHsv,
    BlockPos cell
  ) {
    if (newHsv[2] == 0) {
      if (oldHsv[2] > 0)
        accessor.RemoveBlockLight(oldHsv, cell);
      return;
    }
    if (newHsv[2] < oldHsv[2]) {
      if (OpenNeighbour(accessor, cell) is { } open) {
        accessor.RemoveBlockLight(
          [oldHsv[0], oldHsv[1], (byte)(oldHsv[2] + 1)],
          open
        );
        return;
      }
      accessor.RemoveBlockLight(oldHsv, cell);
    }
    accessor.ExchangeBlock(accessor.GetBlock(cell).Id, cell);
  }

  /// <summary>The first neighbour of <paramref name="cell"/> that neither lights nor absorbs light, or null.</summary>
  private static BlockPos? OpenNeighbour(IBlockAccessor accessor, BlockPos cell) {
    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      BlockPos side = cell.AddCopy(face);
      if (
        accessor.GetBlock(side) is { } block
        && block.GetLightAbsorption(accessor, side) == 0
        && block.GetLightHsv(accessor, side)[2] == 0
      )
        return side;
    }
    return null;
  }

  /// <summary>Takes the light a glow published out of the cells when its block entity goes. The engine asks the
  /// removed block for its old light after the entity is gone, so it removes none of it. Server only; a chunk
  /// unload leaves the light.</summary>
  /// <param name="be">The block entity being removed.</param>
  /// <param name="hold">The entity's glow hold; a pending fall ends.</param>
  /// <param name="lit">The block-light value (0-24) the cells last lit at; set to 0.</param>
  /// <param name="cells">The cells lit at <paramref name="lit"/>.</param>
  public static void Clear(
    BlockEntity be,
    GlowHold hold,
    ref byte lit,
    params BlockPos[] cells
  ) {
    if (be.Api?.Side != EnumAppSide.Server)
      return;
    hold.End(be);
    if (lit > 0)
      Clear(be, [8, 7, lit], cells);
    lit = 0;
  }

  /// <summary>Takes a fixed light out of the cells when its block entity goes, for a block whose light is a
  /// state and not a temperature. Server only; a chunk unload leaves the light.</summary>
  /// <param name="be">The block entity being removed.</param>
  /// <param name="hsv">The hue, saturation and brightness the cells were lit with.</param>
  /// <param name="cells">The lit cells.</param>
  public static void Clear(BlockEntity be, byte[] hsv, params BlockPos[] cells) {
    if (be.Api?.Side != EnumAppSide.Server)
      return;
    foreach (BlockPos cell in cells)
      be.Api.World.BlockAccessor.RemoveBlockLight(hsv, cell);
  }
}
