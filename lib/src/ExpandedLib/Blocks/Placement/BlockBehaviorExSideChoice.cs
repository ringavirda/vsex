using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>Declares the two hands of a two-handed block; a placement nobody has mirrored puts down the drawn one
/// where the block's <see cref="Structures.IMegablockFootprint.StandAllowed"/> takes a stand of it, or takes none of either
/// hand.</summary>
/// <remarks>The two hands are mirror images of each other: two states of one variant group or, without a <c>key</c>,
/// two block types with the same variant groups. Both carry this behaviour with the same properties: <c>key</c>,
/// <c>drawn</c>, <c>mirror</c> and <c>face</c>.
/// The placement, the placement preview and the drop read it, so they agree.</remarks>
[BlockBehaviorRegister("ExSideChoice", PrefixModId = false)]
public class BlockBehaviorExSideChoice : BlockBehavior {
  private bool _reported;

  /// <summary>Attaches the behaviour to <paramref name="block"/>.</summary>
  /// <param name="block">The block carrying the behaviour.</param>
  public BlockBehaviorExSideChoice(Block block)
    : base(block) { }

  /// <summary>The variant group that tells the hands apart; the <c>key</c> property, empty without one: the
  /// hands are then told apart by the first part of the block's code.</summary>
  public string VariantKey { get; private set; } = "";

  /// <summary>The state or first code part of the drawn hand: the one held, dropped and picked. The <c>drawn</c>
  /// property, empty without one.</summary>
  public string Drawn { get; private set; } = "";

  /// <summary>The state or first code part of the mirrored hand; the <c>mirror</c> property, empty without one.</summary>
  public string Mirror { get; private set; } = "";

  /// <summary>The horizontal face of the north-facing drawn hand that the mirrored hand has opposite. The
  /// <c>face</c> property; north when it names no horizontal face.</summary>
  public BlockFacing Face { get; private set; } = BlockFacing.NORTH;

  /// <summary>Whether this block is the mirrored hand.</summary>
  public bool IsMirrored =>
    Mirror.Length > 0
    && (
      VariantKey.Length == 0
        ? block.FirstCodePart()
        : block.Variant?[VariantKey]
    ) == Mirror;

  /// <inheritdoc/>
  public override void Initialize(JsonObject properties) {
    base.Initialize(properties);

    VariantKey = properties?["key"].AsString("") ?? "";
    Drawn = properties?["drawn"].AsString("") ?? "";
    Mirror = properties?["mirror"].AsString("") ?? "";
    Face = ExOrientation.FacingFromSide(properties?["face"].AsString())
      is { IsHorizontal: true } face
      ? face
      : BlockFacing.NORTH;
  }

  /// <summary>The drawn hand of this block, itself when it is the drawn one or has no drawn hand.</summary>
  /// <param name="world">The world the hand is looked up in.</param>
  public Block DrawnHand(IWorldAccessor world) =>
    Hand(world, block, Drawn) ?? block;

  /// <summary>The drawn hand of <paramref name="of"/>; <paramref name="of"/> itself without this
  /// behaviour.</summary>
  internal static Block DrawnHandOf(IWorldAccessor world, Block of) =>
    of.GetBehavior<BlockBehaviorExSideChoice>()?.DrawnHand(world) ?? of;

  /// <summary>The drawn hand of <paramref name="turned"/>, the one a placement nobody has mirrored puts down;
  /// <paramref name="turned"/> itself when it is missing. A missing mirrored hand is logged, once.</summary>
  internal Block PlacedHand(IWorldAccessor world, Block turned) {
    if (Hand(world, turned, Mirror) == null)
      ReportMissing(world);
    return Hand(world, turned, Drawn) ?? turned;
  }

  // Null when the block has no such group, the state is empty or no block wears it.
  internal Block? Hand(IWorldAccessor world, Block of, string state) {
    if (state.Length == 0)
      return null;
    if (VariantKey.Length == 0)
      return world.BlockAccessor.GetBlock(of.CodeWithPart(state));
    return of.Variant?[VariantKey] == null
      ? null
      : world.BlockAccessor.GetBlock(of.WithVariant(VariantKey, state));
  }

  private void ReportMissing(IWorldAccessor world) {
    if (_reported)
      return;
    _reported = true;
    world.Logger.Error(
      "[exlib] {0} declares ExSideChoice but has no '{1}' state '{2}' - the drawn hand is placed.",
      block.Code,
      VariantKey.Length == 0 ? "code" : VariantKey,
      Mirror
    );
  }
}
