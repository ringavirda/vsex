using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Events;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace ExpandedLib.DevTools;

/// <summary>What a press of the right button sent to the server.</summary>
public enum HandSent {
  /// <summary>Nothing: the block and the held item both refused the click on the client.</summary>
  Nothing,

  /// <summary>The start of a block's interaction.</summary>
  Block,

  /// <summary>The start of the held item's use.</summary>
  Item,

  /// <summary>The placement of the held block.</summary>
  Placement,
}

/// <summary>What a click or a break is aimed at.</summary>
/// <param name="Selection">The cell, box, face and point the step names. Read only.</param>
/// <param name="Control">Whether the box of <paramref name="Selection"/> must be the one hit; false takes
/// any box of the cell.</param>
/// <param name="Face">Whether the face must be the one hit.</param>
/// <param name="Hit">Whether the point must be the one hit.</param>
/// <param name="Keys">The keys held with the button: any of <c>sneak</c>, <c>ctrl</c> and
/// <c>sprint</c>.</param>
/// <param name="Slot">The active hotbar slot the server holds, from 0.</param>
/// <param name="Held">The code of the stack the server holds in that slot, or null for an empty one. The
/// hand presses no button before the client holds it too.</param>
/// <param name="Count">The size of that stack, 0 for an empty slot.</param>
/// <param name="Tap">Whether the button is let go as soon as the client has handled the press.</param>
public sealed record HandAim(
  BlockSelection Selection,
  bool Control,
  bool Face,
  bool Hit,
  IReadOnlyList<string> Keys,
  int Slot,
  string? Held,
  int Count,
  bool Tap
) {
  /// <summary>Seconds from the press after which the hand lets the button go by its own clock; 0 keeps it
  /// down until <see cref="IScenarioHand.Stop"/>.</summary>
  public double HoldSeconds { get; init; }
}

/// <summary>One control of an open window as a setup's <c>press</c> names it.</summary>
/// <param name="Key">The key of the element in the window's composer: a button, a tab strip, a text input or
/// a list of rows.</param>
public sealed record HandClick(string Key) {
  /// <summary>The row or tab clicked, from 0; null for the element itself or when <see cref="Code"/> names
  /// the row.</summary>
  public int? Row { get; init; }

  /// <summary>The code of a stack the clicked row shows, the first such row that has <see cref="Zone"/>; null
  /// when the row is not chosen by code.</summary>
  public string? Code { get; init; }

  /// <summary>The name of the row's zone clicked; null for the row itself.</summary>
  public string? Zone { get; init; }

  /// <summary>The text that replaces what a text input holds; null for a click alone.</summary>
  public string? Text { get; init; }
}

/// <summary>One act asked of an <see cref="IScenarioHand"/>. The hand ends it from its own thread, once, with
/// <see cref="Finish"/>, <see cref="Refuse"/> or <see cref="Fail"/>; the runner reads it on the server's
/// thread and nothing but <see cref="Done"/> before that is true.</summary>
public sealed class HandAct {
  private volatile bool _done;

  /// <summary>Whether the act has ended.</summary>
  public bool Done => _done;

  /// <summary>What the press sent; <see cref="HandSent.Nothing"/> for an act that is no press.</summary>
  public HandSent Sent { get; private set; }

  /// <summary>The code of the block the client's hand assembly offers to fix once the act has ended, as
  /// <see cref="ScenarioHands.Offered"/> reads it, or null when it offers none.</summary>
  public string? Offered { get; private set; }

  /// <summary>The code of the error line the client showed the player for the press, or null when it showed
  /// none before the act ended.</summary>
  public string? Line { get; private set; }

  /// <summary>Why the hand pressed nothing, or null when it did the act. The server then does the act and
  /// lists it as not by hand.</summary>
  public string? Unable { get; private set; }

  /// <summary>Why the act went wrong after the hand began it, or null. It fails the step.</summary>
  public string? Failure { get; private set; }

  /// <summary>Ends the act as done.</summary>
  /// <param name="sent">What the press sent.</param>
  /// <param name="offered">What <see cref="Offered"/> reads.</param>
  /// <param name="line">What <see cref="Line"/> reads.</param>
  public void Finish(
    HandSent sent = HandSent.Nothing,
    string? offered = null,
    string? line = null
  ) {
    Sent = sent;
    Offered = offered;
    Line = line;
    _done = true;
  }

  /// <summary>Ends the act before any button was pressed.</summary>
  /// <param name="reason">Why the hand cannot do it.</param>
  public void Refuse(string reason) {
    Unable = reason;
    _done = true;
  }

  /// <summary>Ends the act as failed.</summary>
  /// <param name="reason">What went wrong.</param>
  public void Fail(string reason) {
    Failure = reason;
    _done = true;
  }
}

/// <summary>The hand of a joined player, which does a setup's acts by the client's own mouse and keys. Every
/// member is called on the server's thread and returns at once; the client answers through the act, frames
/// later.</summary>
public interface IScenarioHand {
  /// <summary>Stands and aims the player and presses the right button.</summary>
  /// <returns>An act done once the client has handled the press, with what it sent.</returns>
  HandAct Start(HandAim aim);

  /// <summary>Stands and aims the player as <see cref="Start"/> does and presses no button.</summary>
  /// <returns>An act done once the client's hand assembly has read the aim, with what it offers.</returns>
  HandAct Look(HandAim aim);

  /// <summary>Keeps the aim of the last <see cref="Start"/> on its target while its button is down.</summary>
  /// <param name="secondsHeld">Server seconds since the server answered the press.</param>
  /// <returns>An act done at once, failed when the client no longer aims at the target.</returns>
  HandAct Step(double secondsHeld);

  /// <summary>Lets go every button and key the hand holds; does nothing when it holds none.</summary>
  HandAct Stop();

  /// <summary>Places the held block by a right click on a neighbour of the cell, from where
  /// <see cref="ScenarioHands.WouldPlace"/> answers <paramref name="code"/> and
  /// <paramref name="at"/>.</summary>
  /// <param name="code">The code the block must have once placed.</param>
  /// <param name="at">The absolute cell the block must stand in.</param>
  /// <param name="aim">The hand's slot, stack and keys; its selection is the cell itself.</param>
  HandAct Place(string code, BlockPos at, HandAim aim);

  /// <summary>Holds the left button on the block until the client has broken it.</summary>
  HandAct Break(HandAim aim);

  /// <summary>Stands and aims the player as <see cref="Start"/> does, right-clicks and waits until the
  /// block entity's window is open. A click that opens none fails the act.</summary>
  HandAct Open(HandAim aim);

  /// <summary>Picks up the stack of a hotbar slot in the open window of the block entity, clicks each of
  /// <paramref name="slots"/> in turn while any of it is left on the cursor, and puts the rest back.
  /// Refuses when no window of that block entity is open.</summary>
  /// <param name="aim">The block entity's cell as its selection, and the active hotbar slot with the
  /// stack it holds; the hand clicks nothing before the client holds it too.</param>
  /// <param name="slots">Slot indices of the block entity's inventory, in the order clicked.</param>
  HandAct Put(HandAim aim, IReadOnlyList<int> slots);

  /// <summary>Clicks a slot of the open window and then an empty hotbar slot. Refuses when no window of
  /// that block entity is open.</summary>
  /// <param name="aim">The block entity's cell as its selection, and the empty active hotbar slot.</param>
  /// <param name="slot">A slot index of the block entity's inventory.</param>
  HandAct Take(HandAim aim, int slot);

  /// <summary>Works the controls of the open window of the block entity in order, each once it is shown.
  /// Refuses when no window of that block entity is open.</summary>
  /// <param name="at">The absolute cell of the block entity.</param>
  /// <param name="clicks">The controls, at least one.</param>
  HandAct Press(BlockPos at, IReadOnlyList<HandClick> clicks) =>
    Without("window control");

  /// <summary>Carries the stack of the active hotbar slot into a slot of the player's own crafting grid,
  /// opening the inventory window when it is closed.</summary>
  /// <param name="slot">The active hotbar slot, from 0.</param>
  /// <param name="code">The code of the stack the server holds there; the hand clicks nothing before the
  /// client holds it too.</param>
  /// <param name="count">The size of that stack.</param>
  /// <param name="cell">The grid's slot index, from 0, by rows of three.</param>
  HandAct Lay(int slot, string code, int count, int cell) =>
    Without("crafting grid");

  /// <summary>Takes the product of the player's own crafting grid into the empty active hotbar slot and
  /// closes the inventory window.</summary>
  /// <param name="slot">The active hotbar slot, from 0.</param>
  HandAct Make(int slot) => Without("crafting grid");

  private static HandAct Without(string what) {
    var act = new HandAct();
    act.Refuse($"the hand works no {what}");
    return act;
  }

  /// <summary>Presses Escape on the open window of the block entity. Refuses when none is open.</summary>
  /// <param name="at">The absolute cell of the block entity.</param>
  HandAct Shut(BlockPos at);

  /// <summary>Why the running case's <c>expect</c> labelled <paramref name="label"/> is over before this hand
  /// can read it. Such an expect is not read and is listed as not by hand.</summary>
  /// <param name="label">The step's label as a fail line names it: a step number, or
  /// <c>d{event}@{second}.{step}</c> inside <c>during</c>.</param>
  /// <returns>The reason, or null for an expect the hand's run is held to.</returns>
  string? Unseen(string label) => null;

  /// <summary>Presses the key of a hotbar slot.</summary>
  /// <param name="slot">The slot, 0 to 9.</param>
  HandAct Select(int slot);
}

/// <summary>Where a client registers the hand that plays setups when <c>EXMOD_HAND</c> is
/// <c>client</c>.</summary>
public static class ScenarioHands {
  /// <summary>The environment variable that names whose hand plays a run: <c>client</c> for the registered
  /// one, anything else for the server's.</summary>
  public const string Switch = "EXMOD_HAND";

  private static volatile IScenarioHand? _registered;

  /// <summary>The client's hand, or null when no client registered one. Read when a run starts.</summary>
  public static IScenarioHand? Registered {
    get => _registered;
    set => _registered = value;
  }

  /// <summary>The block the client's hand assembly shows it would fix.</summary>
  /// <param name="capi">The client asked, on its main thread.</param>
  /// <returns>The block's code, or null when no placement is offered.</returns>
  public static string? Offered(ICoreClientAPI capi) =>
    PlacingProjections
      .Of(capi)
      .Select(source => source.Drawn())
      .Where(drawn =>
        (string?)drawn?["projection"] == "assembly" && drawn["ghost"] == null
      )
      .Select(drawn => (string?)drawn!["code"])
      .FirstOrDefault();

  /// <summary>The cells the client's held-item previews show the next click would change.</summary>
  /// <param name="capi">The client asked, on its main thread.</param>
  /// <returns>The cells in world positions; empty when no preview is up or the click is refused
  /// outright.</returns>
  public static IReadOnlyList<BlockPos> Changing(ICoreClientAPI capi) =>
    [
      .. PlacingProjections
        .Of(capi)
        .Select(source => source.Drawn())
        .Where(drawn => (string?)drawn?["projection"] == "course")
        .SelectMany(drawn => (JArray)drawn!["cells"]!)
        .Select(cell => new BlockPos(
          (int)cell[0]!,
          (int)cell[1]!,
          (int)cell[2]!
        )),
    ];

  /// <summary>Where a click that names a hit point may land: the named point, then each point of a box's
  /// surface that differs from it along the axis of <paramref name="face"/> alone, nearest first. The other
  /// two axes are those of <paramref name="named"/> in every point.</summary>
  /// <param name="boxes">The selection boxes that may be clicked, in block units relative to the cell. A box
  /// that <paramref name="named"/> lies beside, on either of the two kept axes, gives no point. Read
  /// only.</param>
  /// <param name="named">The hit point asked for, in the same units. Read only.</param>
  /// <param name="face">The face the click names; its normal is the axis a point may leave
  /// <paramref name="named"/> along.</param>
  /// <returns>Never empty: the first point is <paramref name="named"/> itself.</returns>
  public static IReadOnlyList<Vec3d> HitPoints(
    IEnumerable<Cuboidf> boxes,
    Vec3d named,
    BlockFacing face
  ) {
    int free =
      face.Axis == EnumAxis.X ? 0
      : face.Axis == EnumAxis.Y ? 1
      : 2;
    double[] want = [named.X, named.Y, named.Z];
    var found = new List<double>();
    foreach (Cuboidf box in boxes) {
      float[] low = [box.X1, box.Y1, box.Z1];
      float[] high = [box.X2, box.Y2, box.Z2];
      if (
        Enumerable
          .Range(0, 3)
          .All(i =>
            i == free || (want[i] >= low[i] - 1e-4 && want[i] <= high[i] + 1e-4)
          )
      )
        found.AddRange([low[free], high[free]]);
    }
    return
    [
      named.Clone(),
      .. found
        .Distinct()
        .Where(at => Math.Abs(at - want[free]) > 1e-4)
        .OrderBy(at => Math.Abs(at - want[free]))
        .Select(at =>
        {
          double[] point = [.. want];
          point[free] = at;
          return new Vec3d(point[0], point[1], point[2]);
        }),
    ];
  }

  /// <summary>What a right click that places the block in <paramref name="player"/>'s active slot would
  /// leave, with the player's present yaw and aim and the stand it has turned the block to.</summary>
  /// <param name="world">The world of the side that asks; read only.</param>
  /// <param name="player">The player who would click.</param>
  /// <param name="selection">What the click lands on, not offset. Read only.</param>
  /// <returns>The code and cell of the placed block, or null when the slot holds no block, the held machine
  /// has no form there or an attaching block finds no support. A block with a placement behaviour of the game
  /// is named in the variant that behaviour picks, and an axle or a wind or water wheel that meets a
  /// mechanical connector in the one that joins it; a ladder, an omni-rotatable block and any other block class that turns itself are named as
  /// held. Room and claims are not checked.</returns>
  public static (string Code, BlockPos At)? WouldPlace(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) {
    if (
      player.InventoryManager.ActiveHotbarSlot?.Itemstack?.Block is not { } held
    )
      return null;
    BlockSelection placing =
      CollectibleBehaviorMegablockPreview.PlacingSelection(
        world,
        held,
        selection
      );
    Block? placed =
      MegablockFootprint.Of(held) != null
        ? MegablockStands.Shown(world, player, held, placing)
        : (
          held is BlockAxle axle ? Joined(world, axle, placing.Position) : null
        )
          ?? (
            held is BlockWindmillRotor rotor
              ? Faced(world, rotor, placing.Position)
              : null
          )
          ?? Turned(world, player, held, placing);
    return placed == null
      ? null
      : (
        placed.Code.ToString(),
        CollectibleBehaviorMegablockPreview
          .Seated(world, held, placed, placing)
          .Position.Copy()
      );
  }

  /// <summary>The clicks that turn the held machine of <paramref name="player"/> from the stand shown to
  /// <paramref name="code"/>: the sprint click first when <c>Mirror</c> is true, then <c>Turns</c> plain
  /// clicks.</summary>
  /// <param name="world">The client's world; read only.</param>
  /// <param name="player">The player who would click.</param>
  /// <param name="hit">What the clicks land on, not offset. Read only.</param>
  /// <param name="code">The full block code wanted.</param>
  /// <returns>Null when the held block is not turned, the aimed block takes it or it claims the aim, or
  /// <paramref name="code"/> is no stand of it or one the site forbids.</returns>
  public static (int Turns, bool Mirror)? ClicksTo(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection hit,
    string code
  ) {
    if (
      player.InventoryManager.ActiveHotbarSlot?.Itemstack?.Block is not { } held
      || CollectibleBehaviorMegablockPreview.Claimed(world, held, player, hit)
      || CollectibleBehaviorMegablockPreview.Taken(world, player, hit)
    )
      return null;
    BlockSelection placing =
      CollectibleBehaviorMegablockPreview.PlacingSelection(world, held, hit);
    List<MegablockStand> stands = MegablockStands.Of(
      world,
      held,
      placing.Position
    );
    int to = stands.FindIndex(s => s.Block.Code.ToString() == code);
    if (to < 0)
      return null;
    Block? shown = MegablockStands.Shown(world, player, held, placing);
    int from = stands.FindIndex(s => s.Block.Code.Equals(shown?.Code));
    if (from < 0)
      return null;
    IMegablockFootprint footprint = MegablockFootprint.Of(held)!;
    bool Allowed(Block stand) => footprint.StandAllowed(world, stand, placing);
    if (!Allowed(stands[to].Block))
      return null;
    bool mirror = stands[to].Mirrored != stands[from].Mirrored;
    MegablockStand at = mirror
      ? MegablockStands.Flipped(stands, stands[from], Allowed)
      : stands[from];
    for (int turns = 0; turns < stands.Count; turns++) {
      if (at.Block == stands[to].Block)
        return (turns, mirror);
      at = MegablockStands.Next(stands, at, Allowed);
    }
    return null;
  }

  // The variant BlockAxle.TryPlaceBlock takes ahead of its behaviours; null where no neighbour connects.
  private static Block? Joined(
    IWorldAccessor world,
    BlockAxle held,
    BlockPos pos
  ) =>
    Connector(world, held, pos, BlockFacing.ALLFACES) is not { } face
      ? null
      : world.GetBlock(
        held.CodeWithVariant(
          "rotation",
          $"{face.Opposite.Code[0]}{face.Code[0]}"
        )
      )
        ?? world.GetBlock(
          held.CodeWithVariant(
            "rotation",
            $"{face.Code[0]}{face.Opposite.Code[0]}"
          )
        );

  // The variant BlockWindmillRotor.TryPlaceBlock takes ahead of its behaviours; null where no neighbour connects.
  private static Block? Faced(
    IWorldAccessor world,
    BlockWindmillRotor held,
    BlockPos pos
  ) =>
    Connector(world, held, pos, BlockFacing.HORIZONTALS) is not { } face
      ? null
      : world.GetBlock(held.CodeWithVariant("side", face.Opposite.Code));

  // The first of the faces with a neighbour that has a mechanical connector toward the cell.
  private static BlockFacing? Connector(
    IWorldAccessor world,
    BlockMPBase held,
    BlockPos pos,
    BlockFacing[] faces
  ) =>
    faces.FirstOrDefault(face => {
      BlockPos next = pos.AddCopy(face);
      return world.BlockAccessor.GetBlock(next) is IMechanicalPowerBlock power
        && power.HasMechPowerConnectorAt(world, next, face.Opposite, held);
    });

  // The variant the first placement behaviour of the game on the block would place.
  private static Block? Turned(
    IWorldAccessor world,
    IPlayer player,
    Block held,
    BlockSelection placing
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    foreach (BlockBehavior behavior in held.BlockBehaviors)
      switch (behavior) {
        case ILookAwarePlacement look:
          return look.GetLookAwareBlockVariant(
            player,
            player.InventoryManager.ActiveHotbarSlot.Itemstack,
            placing
          );
        case BlockBehaviorExOrientable { IsNetworkOriented: false } own:
          return own.OrientedBlock(world, player, placing);
        case BlockBehaviorHorizontalAttachable:
          BlockFacing? side = BlockFacing
            .HORIZONTALS.Prepend(placing.Face)
            .FirstOrDefault(face =>
              face.IsHorizontal && Holds(blocks, held, placing.Position, face)
            );
          return side == null
            ? null
            : blocks.GetBlock(held.CodeWithParts(side.Opposite.Code));
        case BlockBehaviorOmniAttachable attach:
          BlockFacing? on = BlockFacing
            .ALLFACES.Prepend(placing.Face)
            .FirstOrDefault(face =>
              Holds(blocks, held, placing.Position, face)
            );
          return on == null
            ? null
            : blocks.GetBlock(held.CodeWithVariant(attach.facingCode, on.Code));
        case BlockBehaviorHorUDOrientable:
          BlockFacing[] look2 = Block.SuggestedHVOrientation(player, placing);
          return blocks.GetBlock(
            held.CodeWithParts((look2[1] ?? BlockFacing.UP).Code, look2[0].Code)
          );
        case BlockBehaviorSlab:
          bool up =
            (placing.HitPosition.Y > 0.5 && placing.Face.IsHorizontal)
            || placing.Face == BlockFacing.DOWN;
          return blocks.GetBlock(held.CodeWithParts(up ? "up" : "down"));
      }
    return held;
  }

  private static bool Holds(
    IBlockAccessor blocks,
    Block held,
    BlockPos at,
    BlockFacing face
  ) {
    BlockPos support = at.AddCopy(face.Opposite);
    return blocks
      .GetBlock(support)
      .CanAttachBlockAt(blocks, held, support, face);
  }
}
