using System.Collections.Generic;
using ExpandedLib.Assembling;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>The client's control of a held megablock's stand: the right button turns it, with sprint mirrors it,
/// and with sneak sends the stand shown ahead of the game's own placement. Draws nothing. Used from one
/// thread.</summary>
internal sealed class MegablockStandControl(IClientNetworkChannel channel) {
  private readonly PlacingPress _press = new();

  // Whether the press held is this control's, so the game's own use of its repeats is skipped.
  private bool _own;

  /// <summary>The in-world action handler: a right button press with a turned machine in hand, unless another
  /// handler has taken it.</summary>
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
    if (player != null)
      MegablockStands.Keep(world, player);
  }

  // Whether the game's own use of the press is to be skipped.
  private bool Press(IWorldAccessor world, IPlayer player) {
    if (
      player.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block
        is not { } held
      || MegablockStands.Of(world, held, player.Entity.Pos.AsBlockPos).Count
        == 0
    )
      return false;
    BlockSelection? selection = player.CurrentBlockSelection;
    bool sneak = player.Entity.Controls.ShiftKey;
    if (_press.Held) {
      if (!sneak)
        return _own || !PassesOn(world, held, player, selection);
    } else {
      _press.Take();
      _own = !sneak && !PassesOn(world, held, player, selection);
      if (_own)
        Choose(world, held, player, selection!);
    }
    // Every repeat of a sneak press places again, so each sends its own ask.
    if (sneak && selection != null)
      Ask(world, held, player, selection);
    return !sneak && _own;
  }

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

  private static void Choose(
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
