using System.Collections.Generic;
using ExpandedLib.Assembling;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ExpandedLib.Blocks;

/// <summary>What stands between a player and an act.</summary>
public enum ProtectionReason {
  /// <summary>A land claim that does not give the player the right.</summary>
  Claim,

  /// <summary>Another player's padlock on a block with the game's <c>Lockable</c> behavior.</summary>
  Padlock,

  /// <summary>Another player's reinforcement on a block with the game's <c>Reinforcable</c> behavior.</summary>
  Reinforcement,
}

/// <summary>The first thing that keeps a player from an act, as <see cref="Protection.Refusal(IWorldAccessor, IPlayer?, EnumBlockAccessFlags, BlockPos)"/>
/// found it.</summary>
public sealed class ProtectionRefusal {
  internal ProtectionRefusal(
    BlockPos cell,
    EnumBlockAccessFlags act,
    ProtectionReason reason
  ) {
    Cell = cell;
    Act = act;
    Reason = reason;
  }

  /// <summary>The cell that is protected: a structure's principal when that is what refused, not the filler asked
  /// about.</summary>
  public BlockPos Cell { get; }

  /// <summary>The act that was asked for.</summary>
  public EnumBlockAccessFlags Act { get; }

  /// <summary>What refused it.</summary>
  public ProtectionReason Reason { get; }

  /// <summary>The failure code of the reason, whose line is the lang key <c>game:placefailure-{code}</c>.</summary>
  public string Code =>
    Reason switch {
      ProtectionReason.Claim => HandAssemblyServer.Claimed,
      ProtectionReason.Padlock => HandAssemblyServer.Locked,
      _ => HandAssemblyServer.Reinforced,
    };

  /// <summary>Shows <paramref name="player"/> the line of this refusal: the game's own for a claim, with its owner,
  /// and for a padlock that stops a use.</summary>
  /// <remarks>A refused use is told by the client alone, since a click is asked on both sides. A refused building or
  /// taking away is told by the side that calls, and a claim's telling sends the cell to the player again.</remarks>
  /// <param name="world">The world of the side that calls.</param>
  /// <param name="player">The refused player.</param>
  public void Tell(IWorldAccessor world, IPlayer player) {
    var client = world.Api as ICoreClientAPI;
    if (Act == EnumBlockAccessFlags.Use && client == null)
      return;
    if (Reason == ProtectionReason.Claim)
      world.Claims.TryAccess(player, Cell, Act);
    else if (Act == EnumBlockAccessFlags.Use)
      BlockLock.TellLocked(client!, world.BlockAccessor.GetBlock(Cell));
    else if (client != null)
      client.TriggerIngameError(
        world.BlockAccessor.GetBlock(Cell),
        Code,
        Lang.Get("game:placefailure-" + Code)
      );
    else if (player is IServerPlayer server)
      server.SendIngameError(
        Code,
        Lang.GetL(server.LanguageCode, "game:placefailure-" + Code)
      );
  }
}

/// <summary>Whether a player may do an act at a cell, asked of land claims, padlocks and reinforcement together, as
/// the game itself judges them.</summary>
/// <remarks>
/// <para>The act is <see cref="EnumBlockAccessFlags.Use"/> for a click that works a block, or
/// <see cref="EnumBlockAccessFlags.BuildOrBreak"/> for laying, breaking, dismantling or taking a fitted part away. A
/// claim gives the two rights apart. A padlock stops both, reinforcement alone stops only the second. The owner, the
/// owner's group and those granted the right pass, and so does a creative player where the game lets one.</para>
/// <para>A filler cell is asked about itself and about its principal. A machine that lays or clears cells passes all of
/// them.</para>
/// <para>For what happens with no player at hand ask <see cref="LandClaims"/>.</para>
/// </remarks>
public static class Protection {
  /// <summary>The first refusal of an act at one cell. Tells the player nothing.</summary>
  /// <param name="world">The world of either side.</param>
  /// <param name="player">The acting player; null for the server itself, which nothing binds.</param>
  /// <param name="act"><see cref="EnumBlockAccessFlags.Use"/> or
  /// <see cref="EnumBlockAccessFlags.BuildOrBreak"/>.</param>
  /// <param name="cell">The cell; empty or of any block.</param>
  /// <returns>Null when the player may.</returns>
  public static ProtectionRefusal? Refusal(
    IWorldAccessor world,
    IPlayer? player,
    EnumBlockAccessFlags act,
    BlockPos cell
  ) {
    if (player == null)
      return null;
    BlockPos principal = FillerReinforcementPatch.PrincipalOf(world, cell);
    if (Claimed(world, player, act, cell))
      return new(cell.Copy(), act, ProtectionReason.Claim);
    if (!principal.Equals(cell) && Claimed(world, player, act, principal))
      return new(principal.Copy(), act, ProtectionReason.Claim);
    return BlockLock.Bars(
      world,
      player,
      principal,
      takes: act != EnumBlockAccessFlags.Use
    ) switch {
      null => null,
      HandAssemblyServer.Locked => new(
        principal.Copy(),
        act,
        ProtectionReason.Padlock
      ),
      _ => new(principal.Copy(), act, ProtectionReason.Reinforcement),
    };
  }

  /// <summary>The first refusal of an act over several cells, in their order. Tells the player nothing.</summary>
  /// <param name="world">The world of either side.</param>
  /// <param name="player">The acting player; null for the server itself, which nothing binds.</param>
  /// <param name="act"><see cref="EnumBlockAccessFlags.Use"/> or
  /// <see cref="EnumBlockAccessFlags.BuildOrBreak"/>.</param>
  /// <param name="cells">The cells, as the footprint a machine is about to lay.</param>
  /// <returns>Null when the player may at every cell, and for no cells.</returns>
  public static ProtectionRefusal? Refusal(
    IWorldAccessor world,
    IPlayer? player,
    EnumBlockAccessFlags act,
    IEnumerable<BlockPos> cells
  ) {
    foreach (BlockPos cell in cells)
      if (Refusal(world, player, act, cell) is { } refusal)
        return refusal;
    return null;
  }

  /// <summary>Whether an act at one cell is refused; the player is then told why, see
  /// <see cref="ProtectionRefusal.Tell"/>.</summary>
  /// <remarks>Ask a use on both sides, before anything else answers the click. Ask building and taking away on the side
  /// that does it: the server, or the client for a placement it stops before the server hears of it.</remarks>
  /// <inheritdoc cref="Refusal(IWorldAccessor, IPlayer?, EnumBlockAccessFlags, BlockPos)" path="/param"/>
  /// <returns>True when the act must not be done.</returns>
  public static bool Refuses(
    IWorldAccessor world,
    IPlayer? player,
    EnumBlockAccessFlags act,
    BlockPos cell
  ) => Refuses(world, player, act, [cell]);

  /// <summary>Whether an act is refused at any of several cells; the player is then told the first reason, see
  /// <see cref="ProtectionRefusal.Tell"/>.</summary>
  /// <remarks>Ask on the sides <see cref="Refuses(IWorldAccessor, IPlayer?, EnumBlockAccessFlags, BlockPos)"/>
  /// names.</remarks>
  /// <inheritdoc cref="Refusal(IWorldAccessor, IPlayer?, EnumBlockAccessFlags, IEnumerable{BlockPos})" path="/param"/>
  /// <returns>True when the act must not be done; false for no cells.</returns>
  public static bool Refuses(
    IWorldAccessor world,
    IPlayer? player,
    EnumBlockAccessFlags act,
    IEnumerable<BlockPos> cells
  ) {
    if (Refusal(world, player, act, cells) is not { } refusal)
      return false;
    refusal.Tell(world, player!);
    return true;
  }

  // The land claim alone, for a block whose own click asks its padlock.
  internal static bool RefusesClaim(
    IWorldAccessor world,
    IPlayer player,
    EnumBlockAccessFlags act,
    BlockPos cell
  ) {
    if (!Claimed(world, player, act, cell))
      return false;
    new ProtectionRefusal(cell, act, ProtectionReason.Claim).Tell(
      world,
      player
    );
    return true;
  }

  private static bool Claimed(
    IWorldAccessor world,
    IPlayer player,
    EnumBlockAccessFlags act,
    BlockPos cell
  ) =>
    world.Claims.TestAccess(player, cell, act)
    != EnumWorldAccessResponse.Granted;
}
