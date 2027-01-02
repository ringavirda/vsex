using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>One variant of a held megablock: which way it faces, and which hand.</summary>
internal readonly record struct MegablockStand(
  Block Block,
  BlockFacing Facing,
  bool Mirrored
);

/// <summary>The stands a held megablock can be placed in, and the moves between them.</summary>
internal static class MegablockStands {
  private static readonly string[] Tokens =
  [
    "n",
    "e",
    "s",
    "w",
    "north",
    "east",
    "south",
    "west",
    "ns",
    "we",
    "sn",
    "ew",
  ];

  private static readonly ConcurrentDictionary<
    (IWorldAccessor World, string Player),
    MegablockStandAsk
  > Asks = new();

  private static readonly ConcurrentDictionary<
    (IWorldAccessor World, string Player),
    (Block Held, Block Stand)
  > Choices = new();

  /// <summary>Holds <paramref name="ask"/> for the next placement of <paramref name="player"/>, in place of any
  /// ask still held.</summary>
  public static void Ask(
    IWorldAccessor world,
    IPlayer player,
    MegablockStandAsk ask
  ) => Asks[(world, player.PlayerUID)] = ask;

  /// <summary>Removes the ask held for <paramref name="player"/>, whatever <paramref name="cell"/> is.</summary>
  /// <param name="world">The world the placement is in.</param>
  /// <param name="player">The placing player; null for a placement nobody makes.</param>
  /// <param name="cell">The placing cell, not lifted.</param>
  /// <returns>The ask where its cell is <paramref name="cell"/>, else null.</returns>
  public static MegablockStandAsk? Take(
    IWorldAccessor world,
    IPlayer? player,
    BlockPos cell
  ) =>
    player != null
    && Asks.TryRemove((world, player.PlayerUID), out MegablockStandAsk? ask)
    && ask.X == cell.X
    && ask.Y == cell.Y
    && ask.Z == cell.Z
    && ask.Dimension == cell.dimension
      ? ask
      : null;

  /// <summary>Holds <paramref name="stand"/> as what <paramref name="player"/> has turned
  /// <paramref name="held"/> to, in place of any choice still held.</summary>
  public static void Choose(
    IWorldAccessor world,
    IPlayer player,
    Block held,
    Block stand
  ) => Choices[(world, player.PlayerUID)] = (held, stand);

  /// <summary>The stand <paramref name="player"/> has turned <paramref name="held"/> to, or null.</summary>
  public static Block? Chosen(
    IWorldAccessor world,
    IPlayer player,
    Block held
  ) =>
    Choices.TryGetValue((world, player.PlayerUID), out var choice)
    && ReferenceEquals(choice.Held, held)
      ? choice.Stand
      : null;

  /// <summary>Drops the choice of <paramref name="player"/> once its block is no longer in the active
  /// slot.</summary>
  public static void Keep(IWorldAccessor world, IPlayer player) {
    var key = (world, player.PlayerUID);
    if (
      Choices.TryGetValue(key, out var choice)
      && !ReferenceEquals(
        player.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible,
        choice.Held
      )
    )
      Choices.TryRemove(key, out _);
  }

  /// <summary>Drops every held ask and choice; run when a world starts loading.</summary>
  internal static void ResetForWorld() {
    Asks.Clear();
    Choices.Clear();
  }

  /// <summary>The variant a placement of <paramref name="held"/> puts down: the stand <paramref name="asked"/>
  /// names, where the item it was asked with is in the active slot and the stand is one of <see cref="Of"/>'s,
  /// else, without an ask, the stand <see cref="Chosen"/> holds, else what the block's
  /// <see cref="IMegablockFootprint.PlacedBlock"/> returns.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="player">The player placing.</param>
  /// <param name="held">The block placed; it answers <see cref="MegablockFootprint.Of"/>.</param>
  /// <param name="placing">The placement selection, offset across the aimed face and lifted.</param>
  /// <param name="asked">The ask <see cref="Take"/> returned; null for none.</param>
  /// <returns>Null when the footprint names no variant.</returns>
  public static Block? Shown(
    IWorldAccessor world,
    IPlayer player,
    Block held,
    BlockSelection placing,
    MegablockStandAsk? asked = null
  ) {
    if (
      asked != null
      && asked.Held
        == player.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible.Code.ToString()
    )
      foreach (MegablockStand stand in Of(world, held, placing.Position))
        if (stand.Block.Code.ToString() == asked.Stand)
          return stand.Block;
    if (asked == null && Chosen(world, player, held) is { } chosen)
      return chosen;
    return MegablockFootprint.Of(held)!.PlacedBlock(world, player, placing);
  }

  /// <summary>The stands of <paramref name="held"/>: the drawn hand's, then the mirrored one's, each clockwise
  /// from north by facing.</summary>
  /// <param name="world">The world the variants are looked up in.</param>
  /// <param name="held">Any variant of the machine.</param>
  /// <param name="at">The principal cell its footprint is counted at.</param>
  /// <returns>Empty for a block that is not turned: <c>placed.turned</c> false, no
  /// <see cref="MegablockFootprint.Of"/>, a <see cref="HandAssemblySpec"/>, a footprint of one cell, or fewer than
  /// two horizontal <c>side</c> or <c>orientation</c> states.</returns>
  public static List<MegablockStand> Of(
    IWorldAccessor world,
    Block held,
    BlockPos at
  ) {
    string key = held.Variant?["side"] != null ? "side" : "orientation";
    if (
      held.Variant?[key] == null
      || held.Attributes?["placed"]["turned"].AsBool(true) == false
      || MegablockFootprint.Of(held) is not { } footprint
      || HandAssemblySpec.Of(held) != null
      || !footprint.ReservedCellsAt(world, at).Any(c => !c.Pos.Equals(at))
    )
      return [];

    Block drawn = held;
    Block? mirrored = null;
    if (held.GetBehavior<BlockBehaviorExSideChoice>() is { } hands) {
      drawn = hands.PlacedHand(world, held);
      mirrored = hands.Hand(world, held, hands.Mirror);
    }
    List<MegablockStand> stands = Turns(world, drawn, key, mirrored: false);
    if (stands.Count < 2)
      return [];
    if (mirrored != null)
      stands.AddRange(Turns(world, mirrored, key, mirrored: true));
    return stands;
  }

  /// <summary>The world side the front of <paramref name="stand"/> looks to: the <c>placed.front</c> attribute,
  /// a side of the north-facing drawn hand, turned by the block's <see cref="IFillerHost.StructureAngle"/>; without
  /// one, the side a network node's token names, or the side opposite any other block's.</summary>
  public static BlockFacing Facing(Block stand) {
    if (
      ExOrientation.FacingFromSide(
        stand.Attributes?["placed"]["front"].AsString()
      ) is { IsHorizontal: true } front
    ) {
      if (
        stand.GetBehavior<BlockBehaviorExSideChoice>()
          is { IsMirrored: true } hands
        && front.Axis == hands.Face.Axis
      )
        front = front.Opposite;
      return ExOrientation.RotateFacing(
        front,
        stand is IFillerHost host
          ? host.StructureAngle
          : IFillerHost.AngleOf(stand)
      );
    }
    BlockFacing named = ExOrientation.FacingFromSide(TokenOf(stand)[..1])!;
    return stand is BlockNetworkNode ? named : named.Opposite;
  }

  /// <summary>The variant a placement nobody has turned puts down: of <see cref="Of"/>'s stands the one facing the
  /// player, else what <c>ExOrientable</c> in player mode turns to, else <paramref name="held"/>.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="player">The player placing.</param>
  /// <param name="held">The block placed.</param>
  /// <param name="placing">The placement selection, offset across the aimed face and lifted.</param>
  /// <returns>Null when the variant facing the player is missing.</returns>
  public static Block? Free(
    IWorldAccessor world,
    IPlayer player,
    Block held,
    BlockSelection placing
  ) {
    List<MegablockStand> stands = Of(world, held, placing.Position);
    if (stands.Count == 0)
      return
        held.GetBehavior<BlockBehaviorExOrientable>()
          is { IsNetworkOriented: false } turn
        ? turn.OrientedBlock(world, player, placing)
        : held;
    IMegablockFootprint footprint = MegablockFootprint.Of(held)!;
    return Free(
      stands,
      Block.SuggestedHVOrientation(player, placing)[0].Opposite,
      stand => footprint.StandAllowed(world, stand, placing)
    )?.Block;
  }

  /// <summary>The stand facing <paramref name="toward"/>, a two-way one by its axis, among the drawn hand's that
  /// <paramref name="allowed"/> takes, else the first of those; where it takes no drawn stand, the same over the
  /// mirrored hand's; where it takes none at all, over every drawn stand.</summary>
  /// <returns>Null when no drawn stand, allowed or not, faces <paramref name="toward"/>.</returns>
  public static MegablockStand? Free(
    IReadOnlyList<MegablockStand> stands,
    BlockFacing toward,
    System.Func<Block, bool> allowed
  ) {
    bool Faces(MegablockStand stand) =>
      TokenOf(stand.Block) is "ns" or "we" or "sn" or "ew"
        ? stand.Facing.Axis == toward.Axis
        : stand.Facing == toward;

    if (!stands.Any(s => !s.Mirrored && Faces(s)))
      return null;
    List<MegablockStand> open =
    [
      .. stands.Where(s => !s.Mirrored && allowed(s.Block)),
    ];
    if (open.Count == 0)
      open = [.. stands.Where(s => s.Mirrored && allowed(s.Block))];
    if (open.Count == 0)
      open = [.. stands.Where(s => !s.Mirrored)];
    foreach (MegablockStand stand in open)
      if (Faces(stand))
        return stand;
    return open[0];
  }

  /// <summary>The stand one turn clockwise of <paramref name="from"/>, seen from above, of the same hand, over
  /// those <paramref name="allowed"/> takes, or all of them when it takes none.</summary>
  public static MegablockStand Next(
    IReadOnlyList<MegablockStand> stands,
    MegablockStand from,
    System.Func<Block, bool> allowed
  ) =>
    Open(stands, from.Mirrored, allowed)
      .OrderBy(s => (Clockwise(s.Facing) - Clockwise(from.Facing) + 3) % 4)
      .First();

  /// <summary>The other hand of <paramref name="from"/>: in the same <c>side</c> or <c>orientation</c> state, or,
  /// for a block whose <c>placed.worked</c> attribute is true, in the state that keeps its facing where one
  /// does, among those <paramref name="allowed"/> takes, else the first of those; all of them when it takes no
  /// stand of either hand.</summary>
  /// <returns><paramref name="from"/> when there is no other hand, or <paramref name="allowed"/> takes stands of
  /// the hand of <paramref name="from"/> alone.</returns>
  public static MegablockStand Flipped(
    IReadOnlyList<MegablockStand> stands,
    MegablockStand from,
    System.Func<Block, bool> allowed
  ) {
    List<MegablockStand> other =
    [
      .. stands.Where(s => s.Mirrored != from.Mirrored),
    ];
    List<MegablockStand> open = [.. other.Where(s => allowed(s.Block))];
    if (open.Count == 0) {
      if (stands.Any(s => allowed(s.Block)))
        return from;
      open = other;
    }
    bool worked = from.Block.Attributes?["placed"]["worked"].AsBool() ?? false;
    MegablockStand? kept = null;
    foreach (MegablockStand stand in open) {
      if (worked && stand.Facing == from.Facing)
        return stand;
      if (TokenOf(stand.Block) == TokenOf(from.Block))
        kept = stand;
    }
    return kept ?? (open.Count < other.Count ? open[0] : from);
  }

  private static List<MegablockStand> Open(
    IReadOnlyList<MegablockStand> stands,
    bool mirrored,
    System.Func<Block, bool> allowed
  ) {
    List<MegablockStand> hand = [.. stands.Where(s => s.Mirrored == mirrored)];
    List<MegablockStand> open = [.. hand.Where(s => allowed(s.Block))];
    return open.Count > 0 ? open : hand;
  }

  private static List<MegablockStand> Turns(
    IWorldAccessor world,
    Block hand,
    string key,
    bool mirrored
  ) {
    var stands = new List<MegablockStand>();
    // The game keeps a placeholder without variants for every code a world has held and no mod registers any more.
    foreach (string token in Tokens)
      if (
        world.BlockAccessor.GetBlock(hand.WithVariant(key, token)) is { IsMissing: false } turned
      )
        stands.Add(new MegablockStand(turned, Facing(turned), mirrored));
    return [.. stands.OrderBy(s => Clockwise(s.Facing))];
  }

  private static int Clockwise(BlockFacing facing) =>
    System.Array.IndexOf(BlockFacing.HORIZONTALS, facing);

  private static string TokenOf(Block stand) =>
    stand.Variant["side"] ?? stand.Variant["orientation"];
}
