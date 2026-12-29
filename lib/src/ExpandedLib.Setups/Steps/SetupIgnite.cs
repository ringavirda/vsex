using System;
using System.Linq;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Scenarios;

/// <summary><c>ignite</c>: one ignition ask and what it did to the cell. Both runners ask through
/// it.</summary>
internal static class SetupIgnite {
  /// <summary>Runs <paramref name="ask"/> and returns its answer.</summary>
  /// <param name="accessor">The world's blocks.</param>
  /// <param name="at">The absolute cell the flame is held to; a structure filler stands for its
  /// principal's block and entity too.</param>
  /// <param name="ask">The block's <c>OnTryIgniteBlock</c>.</param>
  /// <param name="lit">Whether the block lit inside the ask: it answered
  /// <c>NotIgnitablePreventDefault</c> and its block or its entity's saved tree is not what it was.</param>
  public static EnumIgniteState Ask(
    IBlockAccessor accessor,
    BlockPos at,
    Func<EnumIgniteState> ask,
    out bool lit
  ) {
    byte[] before = State(accessor, at);
    EnumIgniteState state = ask();
    lit =
      state == EnumIgniteState.NotIgnitablePreventDefault
      && Changed(accessor, at, before);
    return state;
  }

  /// <summary>The block ids and saved entity trees of <paramref name="at"/> and, for a structure filler,
  /// of its principal.</summary>
  public static byte[] State(IBlockAccessor accessor, BlockPos at) {
    byte[] state = Cell(accessor, at);
    return
      accessor.GetBlockEntity(at)
        is BlockEntityStructureFiller { Principal: { } principal }
      ? [.. state, .. Cell(accessor, principal)]
      : state;
  }

  /// <summary>Whether <see cref="State"/> at <paramref name="at"/> is no longer
  /// <paramref name="before"/>.</summary>
  public static bool Changed(
    IBlockAccessor accessor,
    BlockPos at,
    byte[] before
  ) => !State(accessor, at).SequenceEqual(before);

  private static byte[] Cell(IBlockAccessor accessor, BlockPos pos) {
    var tree = new TreeAttribute();
    accessor.GetBlockEntity(pos)?.ToTreeAttributes(tree);
    return
    [
      .. BitConverter.GetBytes(accessor.GetBlock(pos).Id),
      .. tree.ToBytes(),
    ];
  }
}
