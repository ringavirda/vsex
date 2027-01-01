using System;
using System.Collections.Concurrent;
using ExpandedLib.Definitions;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Helpers;

/// <summary>Asks a block or item that may be another mod's for its boxes, meshes, names, colours and interaction
/// help. An ask that throws is logged once per code and kind of ask, and the plain answer stands in.</summary>
/// <remarks>A <see cref="RetryTesselationException"/> passes through: the game tesselates the chunk again on it.
/// Safe on any thread.</remarks>
internal static class ForeignAsk {
  private static readonly ConcurrentDictionary<
    (string Code, string What),
    byte
  > Reported = new();

  /// <summary>Lets every code be logged again; run when a world starts loading.</summary>
  internal static void ResetForWorld() => Reported.Clear();

  /// <summary>Runs an ask that has no method here.</summary>
  /// <param name="code">The code of what is asked, named in the log line; null names none.</param>
  /// <param name="what">What is asked for, as the log line names it.</param>
  /// <param name="state">Handed to <paramref name="ask"/>, so that it can be a static lambda and allocates
  /// nothing.</param>
  /// <param name="ask">The ask; runs on the caller's thread.</param>
  /// <param name="fallback">The answer when <paramref name="ask"/> throws.</param>
  internal static T Of<TState, T>(
    AssetLocation? code,
    string what,
    TState state,
    System.Func<TState, T> ask,
    T fallback
  ) {
    try {
      return ask(state);
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(code, what, e);
      return fallback;
    }
  }

  /// <summary>The display name of <paramref name="stack"/>, else its code.</summary>
  /// <returns>Empty for a null stack.</returns>
  internal static string NameOf(ItemStack? stack) {
    if (stack == null)
      return "";
    try {
      return stack.GetName();
    } catch (Exception e) when (e is not RetryTesselationException) {
      AssetLocation? code = stack.Collectible?.Code;
      Failed(code, "name", e);
      return code?.ToString() ?? "";
    }
  }

  /// <summary>The display name of <paramref name="asked"/> as a stack of one, else its code.</summary>
  internal static string NameOf(CollectibleObject asked) {
    try {
      return new ItemStack(asked).GetName();
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(asked.Code, "name", e);
      return asked.Code?.ToString() ?? "";
    }
  }

  /// <summary>The name of the block standing at <paramref name="at"/>, else its code.</summary>
  internal static string NameAt(IWorldAccessor world, BlockPos at) =>
    NameAt(world, world.BlockAccessor.GetBlock(at), at);

  /// <summary>The name of <paramref name="block"/> standing at <paramref name="at"/>, else its code.</summary>
  internal static string NameAt(IWorldAccessor world, Block block, BlockPos at) {
    try {
      return block.GetPlacedBlockName(world, at);
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(block.Code, "name", e);
      return block.Code?.ToString() ?? "";
    }
  }

  /// <summary>The selection boxes of <paramref name="block"/> at <paramref name="at"/>, else the ones its JSON
  /// gives.</summary>
  /// <returns>Empty where the block answers null.</returns>
  internal static Cuboidf[] SelectionBoxes(
    Block block,
    IBlockAccessor accessor,
    BlockPos at
  ) {
    try {
      return block.GetSelectionBoxes(accessor, at) ?? [];
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(block.Code, "selection boxes", e);
      return block.SelectionBoxes ?? [];
    }
  }

  /// <summary>The collision boxes of <paramref name="block"/> at <paramref name="at"/>, else the ones its JSON
  /// gives.</summary>
  /// <returns>Empty where the block answers null.</returns>
  internal static Cuboidf[] CollisionBoxes(
    Block block,
    IBlockAccessor accessor,
    BlockPos at
  ) {
    try {
      return block.GetCollisionBoxes(accessor, at) ?? [];
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(block.Code, "collision boxes", e);
      return block.CollisionBoxes ?? [];
    }
  }

  /// <summary>The boxes a ray meets at <paramref name="at"/>, else none.</summary>
  /// <param name="tester">Gives the boxes.</param>
  /// <param name="block">The block standing there, named in the log line; null names none.</param>
  /// <param name="at">The cell, dimension included.</param>
  internal static Cuboidf[] IntersectionBoxes(
    IWorldIntersectionSupplier tester,
    Block? block,
    BlockPos at
  ) {
    try {
      return tester.GetBlockIntersectionBoxes(at) ?? [];
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(block?.Code, "selection boxes", e);
      return [];
    }
  }

  /// <summary>The colour of <paramref name="block"/> at <paramref name="at"/>, ARGB.</summary>
  /// <returns>Null when the ask throws.</returns>
  internal static int? Color(Block block, ICoreClientAPI? capi, BlockPos at) {
    try {
      return block.GetColor(capi, at);
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(block.Code, "colour", e);
      return null;
    }
  }

  /// <summary>The colour the outline of <paramref name="block"/> is drawn in, else vanilla's.</summary>
  internal static Vec4f SelectionColor(
    Block block,
    ICoreClientAPI capi,
    BlockPos at
  ) {
    try {
      return block.GetSelectionColor(capi, at);
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(block.Code, "selection colour", e);
      return new Vec4f(0f, 0f, 0f, 0.5f);
    }
  }

  /// <summary>The key <paramref name="source"/> caches the mesh of the piece in <paramref name="held"/> under, else
  /// the piece's code.</summary>
  /// <param name="source">The piece's own mesh source.</param>
  /// <param name="held">A slot holding the piece.</param>
  internal static string MeshKey(IContainedMeshSource source, ItemSlot held) {
    try {
      return source.GetMeshCacheKey(held);
    } catch (Exception e) when (e is not RetryTesselationException) {
      AssetLocation? code = held.Itemstack?.Collectible?.Code;
      Failed(code, "mesh key", e);
      return code?.ToString() ?? "";
    }
  }

  /// <summary>The mesh <paramref name="source"/> makes of the piece in <paramref name="held"/>.</summary>
  /// <param name="source">The piece's own mesh source.</param>
  /// <param name="held">A slot holding the piece.</param>
  /// <param name="atlas">The atlas its textures go on.</param>
  /// <returns>Null when the ask throws.</returns>
  internal static MeshData? Mesh(
    IContainedMeshSource source,
    ItemSlot held,
    ITextureAtlasAPI atlas
  ) {
    try {
      return source.GenMesh(held, atlas, null!);
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(held.Itemstack?.Collectible?.Code, "mesh", e);
      return null;
    }
  }

  /// <summary>The help lines <paramref name="behavior"/> gives for the item held in <paramref name="held"/>, else
  /// none.</summary>
  internal static WorldInteraction[] HeldHelp(
    CollectibleBehavior behavior,
    ItemSlot held
  ) {
    EnumHandling handling = EnumHandling.PassThrough;
    try {
      return behavior.GetHeldInteractionHelp(held, ref handling) ?? [];
    } catch (Exception e) when (e is not RetryTesselationException) {
      Failed(behavior.collObj?.Code, "interaction help", e);
      return [];
    }
  }

  private static void Failed(AssetLocation? code, string what, Exception e) {
    string named = code?.ToString() ?? "";
    if (Reported.TryAdd((named, what), 0))
      ExDefinitions.Logger?.Error(
        "The {0} of {1} could not be read, a plain answer stands in: {2}",
        what,
        named,
        e
      );
  }
}
