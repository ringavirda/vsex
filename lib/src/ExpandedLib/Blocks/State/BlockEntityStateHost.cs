using System;
using Vintagestory.API.Common;

namespace ExpandedLib.Blocks;

/// <summary>The lazy build behind every block entity's or block-entity-behaviour's
/// <c>Persisted</c> property.</summary>
internal static class BlockEntityStateHost {
  /// <summary>Returns <paramref name="backing"/>, building it on first call: a fresh
  /// <see cref="ExBlockState"/>, scanned for <see cref="PersistAttribute"/> members, then handed to
  /// <paramref name="declareState"/> for whatever <paramref name="owner"/> declares by hand. Its
  /// positions are measured from the <c>Pos</c> of <paramref name="owner"/>, or of its entity for a
  /// behaviour, as it stands at each write and read.</summary>
  public static ExBlockState GetOrCreate(
    object owner,
    ref ExBlockState? backing,
    Action<ExBlockState> declareState
  ) {
    if (backing != null)
      return backing;
    var state = new ExBlockState {
      Origin = () =>
        (
          owner as BlockEntity ?? (owner as BlockEntityBehavior)?.Blockentity
        )?.Pos,
    };
    backing = state;
    PersistScan.Declare(owner, state);
    declareState(state);
    return state;
  }
}
