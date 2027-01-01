using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Helpers;

/// <summary>Hands a stack to a player or drops it, and finds where a stack comes to rest on a block.</summary>
public static class ExDrops {
  /// <summary>How far above the top of a box, in blocks, <see cref="OnTop"/> puts a point it lifts.</summary>
  public const float Rise = 0.01f;

  /// <summary>Puts <paramref name="stack"/> in the player's inventory and spawns what found no room there at
  /// <paramref name="at"/>. Server-side.</summary>
  /// <param name="world">The world the rest is spawned in.</param>
  /// <param name="player">The player given to; null, or one with no inventory manager, drops the whole stack.</param>
  /// <param name="stack">The stack to give; null or an empty one gives and drops nothing. Its size is what was
  /// dropped, 0 when all of it went in, so a stack still held elsewhere is passed as a clone.</param>
  /// <param name="at">Where the rest is spawned, in world coordinates.</param>
  /// <param name="slotNotifyEffect">Whether the slots that took some of it flash on the player's screen.</param>
  /// <returns>True when all of the stack went into the inventory; false when any was dropped, and for a null or
  /// empty stack.</returns>
  public static bool GiveOrDrop(
    this IWorldAccessor world,
    IPlayer? player,
    ItemStack? stack,
    Vec3d at,
    bool slotNotifyEffect = false
  ) {
    if (player?.InventoryManager.Give(stack, slotNotifyEffect) == true)
      return true;
    if (stack is { StackSize: > 0 })
      world.SpawnItemEntity(stack, at);
    return false;
  }

  /// <summary>Puts as much of <paramref name="stack"/> in the inventory as fits; the rest stays on the
  /// stack. Server-side.</summary>
  /// <param name="inventory">The inventory given to; null takes nothing.</param>
  /// <param name="stack">The stack to give, left with the size that found no room; null or an empty one gives
  /// nothing.</param>
  /// <param name="slotNotifyEffect">Whether the slots that took some of it flash on the player's screen.</param>
  /// <returns>True when all of the stack went in; false when any is left, and for a null or empty stack.</returns>
  public static bool Give(
    this IPlayerInventoryManager? inventory,
    ItemStack? stack,
    bool slotNotifyEffect = false
  ) {
    if (inventory == null || stack is not { StackSize: > 0 })
      return false;
    // The game answers true when any part of the stack fits.
    inventory.TryGiveItemstack(stack, slotNotifyEffect);
    return stack.StackSize <= 0;
  }

  /// <summary><paramref name="at"/> raised out of the collision boxes of the cell it lies in. An item entity spawned
  /// inside a box falls through it.</summary>
  /// <param name="accessor">The blocks the boxes are read from.</param>
  /// <param name="at">A point in world coordinates. Boxes of neighbouring cells that reach into its cell are not
  /// read.</param>
  /// <returns>A new point at the same x and z: <see cref="Rise"/> above the box the point was in, and above any box
  /// that stands there in turn, else at the same height. A box's side faces count as inside it, its top does
  /// not.</returns>
  public static Vec3d OnTop(this IBlockAccessor accessor, Vec3d at) {
    var cell = new BlockPos(
      (int)Math.Floor(at.X),
      (int)Math.Floor(at.Y),
      (int)Math.Floor(at.Z)
    );
    Cuboidf[] boxes = ForeignAsk.CollisionBoxes(
      accessor.GetBlock(cell),
      accessor,
      cell
    );
    double x = at.X - cell.X;
    double y = at.Y - cell.Y;
    double z = at.Z - cell.Z;
    bool lifted;
    do {
      lifted = false;
      foreach (Cuboidf box in boxes)
        if (
          x >= box.X1
          && x <= box.X2
          && z >= box.Z1
          && z <= box.Z2
          && y >= box.Y1
          && y < box.Y2
        ) {
          y = box.Y2 + Rise;
          lifted = true;
        }
    } while (lifted);
    return new Vec3d(at.X, cell.Y + y, at.Z);
  }
}
