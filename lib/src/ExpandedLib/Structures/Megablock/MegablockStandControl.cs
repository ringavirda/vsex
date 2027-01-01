using System;
using System.Collections.Generic;
using ExpandedLib.Assembling;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>The client's control of a held megablock's stand: the right button turns it, with sprint mirrors it,
/// and with sneak sends the stand shown ahead of the game's own placement. A plain or sprint press goes to the aimed
/// block first, and turns only when that takes no part in it. Draws nothing. Used from one thread.</summary>
/// <param name="channel">What the asks are sent on.</param>
internal sealed class MegablockStandControl(IClientNetworkChannel channel) {
  private readonly PlacingPress _press = new();

  // Whether the press held is this control's, so the game's own use of its repeats is skipped.
  private bool _own;

  // Whether the press read last is the first of its button down.
  private bool _first;

  /// <summary>The in-world action handler: a right button press with a turned machine in hand, unless another
  /// handler has taken it. A plain press is left to the game, which comes to <see cref="TakeUnanswered"/> when
  /// nothing else takes it; its repeats are skipped once that has turned.</summary>
  public void OnAction(
    IWorldAccessor world,
    IPlayer? player,
    EnumEntityAction action,
    bool on,
    ref EnumHandling handled
  ) {
    if (action != EnumEntityAction.InWorldRightMouseDown)
      return;
    if (!on) {
      _press.Release();
      return;
    }
    if (
      handled == EnumHandling.PassThrough
      && player != null
      && Press(world, player)
    )
      handled = EnumHandling.PreventDefault;
  }

  /// <summary>Reads a frame: the button up ends the press, and a chosen stand whose block has left the active
  /// slot is dropped.</summary>
  /// <param name="world">The world read.</param>
  /// <param name="player">The local player; null before one is there.</param>
  /// <param name="down">Whether the right button is down now.</param>
  public void Frame(IWorldAccessor world, IPlayer? player, bool down) {
    _press.Frame(down);
    if (player == null)
      return;
    MegablockStands.Keep(world, player);
  }

  /// <summary>Takes a plain press that neither the aimed block nor the held item's own behaviours took: the
  /// first of a button down turns, a repeat of it changes nothing.</summary>
  /// <param name="world">The world of the press <see cref="OnAction"/> has just read.</param>
  /// <param name="player">The local player.</param>
  /// <returns>Whether the game's own placement is to be skipped.</returns>
  public bool TakeUnanswered(IWorldAccessor world, IPlayer player) {
    BlockSelection? selection = player.CurrentBlockSelection;
    if (
      !Chooses(world, player, selection) || Stood(world, player) is not { } held
    )
      return false;
    if (_first) {
      _own = true;
      Choose(world, held, player, selection!);
    }
    return true;
  }

  /// <summary>Whether a plain or sprint press at <paramref name="selection"/> turns the held block
  /// once the aimed block has passed it. False with sneak, for a block with no stand to choose, and where the held block or the aimed one claims the aim.</summary>
  /// <param name="world">The world read.</param>
  /// <param name="player">The pressing player.</param>
  /// <param name="selection">The block aimed at; null for none.</param>
  internal static bool Chooses(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection? selection
  ) =>
    Stood(world, player) is { } held
    && !player.Entity.Controls.ShiftKey
    && !PassesOn(world, held, player, selection);

  // Whether the game's own use of the press is to be skipped.
  private bool Press(IWorldAccessor world, IPlayer player) {
    if (Stood(world, player) is not { } held)
      return false;
    _first = !_press.Held;
    if (_first) {
      _press.Take();
      _own = false;
    }
    if (!player.Entity.Controls.ShiftKey)
      return _own;
    // Every repeat of a sneak press places again, so each sends its own ask.
    if (player.CurrentBlockSelection is { } selection)
      Ask(world, held, player, selection);
    return false;
  }

  // The held block when it has a stand to choose.
  private static Block? Stood(IWorldAccessor world, IPlayer player) =>
    player.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block is { } held
    && MegablockStands.Of(world, held, player.Entity.Pos.AsBlockPos).Count > 0
      ? held
      : null;

  private static bool PassesOn(
    IWorldAccessor world,
    Block held,
    IPlayer player,
    BlockSelection? selection
  ) =>
    selection == null
    || CollectibleBehaviorMegablockPreview.Claimed(
      world,
      held,
      player,
      selection
    )
    || CollectibleBehaviorMegablockPreview.Taken(world, player, selection);

  private void Choose(
    IWorldAccessor world,
    Block held,
    IPlayer player,
    BlockSelection selection
  ) {
    BlockSelection placing =
      CollectibleBehaviorMegablockPreview.PlacingSelection(
        world,
        held,
        selection
      );
    List<MegablockStand> stands = MegablockStands.Of(
      world,
      held,
      placing.Position
    );
    Block? shown = MegablockStands.Shown(world, player, held, placing);
    int from = stands.FindIndex(s => s.Block.Code.Equals(shown?.Code));
    if (from < 0)
      return;
    IMegablockFootprint footprint = MegablockFootprint.Of(held)!;
    bool Allowed(Block stand) => footprint.StandAllowed(world, stand, placing);
    MegablockStand to = player.Entity.Controls.CtrlKey
      ? MegablockStands.Flipped(stands, stands[from], Allowed)
      : MegablockStands.Next(stands, stands[from], Allowed);
    MegablockStands.Choose(world, player, held, to.Block);
  }

  private void Ask(
    IWorldAccessor world,
    Block held,
    IPlayer player,
    BlockSelection selection
  ) {
    BlockSelection placing =
      CollectibleBehaviorMegablockPreview.PlacingSelection(
        world,
        held,
        selection
      );
    if (MegablockStands.Shown(world, player, held, placing) is not { } stand)
      return;
    // The cell the game places in: it knows no standing structure of the held type and no lift.
    BlockPos cell = world
      .BlockAccessor.GetBlock(selection.Position)
      .IsReplacableBy(held)
      ? selection.Position
      : selection.Position.AddCopy(selection.Face);
    channel.SendPacket(
      new MegablockStandAsk {
        X = cell.X,
        Y = cell.Y,
        Z = cell.Z,
        Dimension = cell.dimension,
        Held = held.Code.ToString(),
        Stand = stand.Code.ToString(),
      }
    );
  }
}
