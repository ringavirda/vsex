using System.Runtime.CompilerServices;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Shared;

/// <summary>A shovel held on loose stock with the left button: gravel's time and sound, the block standing through
/// it.</summary>
/// <remarks>Presses and strikes are kept per player entity, so the client's and the server's are apart.</remarks>
internal static class ShovelDig {
  private static readonly ConditionalWeakTable<EntityPlayer, BlockPos> Presses =
    new();

  private static readonly ConditionalWeakTable<
    EntityPlayer,
    BlockSelection
  > Strikes = new();

  /// <summary>Whether the slot holds a shovel; false for a null or empty slot.</summary>
  public static bool IsShovel(ItemSlot? slot) =>
    slot?.Itemstack?.Collectible?.Tool == EnumTool.Shovel;

  /// <summary>
  /// Breaking progress for a shovel on loose stock: as long as vanilla gravel takes with that shovel, whichever
  /// cell is struck.
  /// </summary>
  /// <param name="remaining">Seconds of resistance left on the struck cell.</param>
  /// <param name="dt">Seconds since the last call.</param>
  /// <param name="shovelOnGravel">The shovel's mining speed on gravel.</param>
  /// <param name="struckResistance">The resistance the struck cell's break starts from, the scale of <paramref name="remaining"/>.</param>
  /// <param name="gravelResistance">Vanilla gravel's resistance.</param>
  /// <returns>The resistance left after this step.</returns>
  public static float Progress(
    float remaining,
    float dt,
    float shovelOnGravel,
    float struckResistance,
    float gravelResistance
  ) => remaining - dt * shovelOnGravel * struckResistance / gravelResistance;

  /// <summary><see cref="Progress"/> of the shovel in <paramref name="slot"/> on the block of <paramref name="sel"/>, whose
  /// resistance its fillers' breaks start from too.</summary>
  /// <param name="world">The world of the dig.</param>
  /// <param name="player">The digging player.</param>
  /// <param name="sel">The selection the block was asked with.</param>
  /// <param name="slot">The slot holding the shovel.</param>
  /// <param name="gravel">Vanilla gravel.</param>
  /// <param name="remaining">Seconds of resistance left on the struck cell.</param>
  /// <param name="dt">Seconds since the last call.</param>
  public static float Step(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection sel,
    ItemSlot slot,
    Block gravel,
    float remaining,
    float dt
  ) =>
    Progress(
      remaining,
      dt,
      slot.Itemstack.Collectible.GetMiningSpeed(
        slot.Itemstack,
        sel,
        gravel,
        player
      ),
      world
        .BlockAccessor.GetBlock(sel.Position)
        .GetResistance(world.BlockAccessor, sel.Position),
      gravel.Resistance
    );

  /// <summary>Vanilla gravel, or null in a world without it.</summary>
  public static Block? Gravel(IWorldAccessor world) =>
    world.GetBlock(new AssetLocation("game:gravel-granite"));

  /// <summary>Marks the left button now held as one that digs at the principal, until <see cref="End"/>. Does nothing
  /// for a player without an entity.</summary>
  /// <returns>Whether the press digs there for the first time, or again after digging at another principal.</returns>
  public static bool Begin(IPlayer player, BlockPos principal) {
    if (
      player.Entity is not { } entity
      || (Presses.TryGetValue(entity, out BlockPos? at) && at.Equals(principal))
    )
      return false;
    Presses.AddOrUpdate(entity, principal.Copy());
    return true;
  }

  /// <summary>Whether the left button now held has dug at a principal, whichever it was. No machine that is dug breaks
  /// under such a press.</summary>
  public static bool Holds(IPlayer player) =>
    player.Entity is { } entity && Presses.TryGetValue(entity, out _);

  /// <summary>Ends the player's press; does nothing when there is none.</summary>
  public static void End(IPlayer player) {
    if (player.Entity is { } entity)
      Presses.Remove(entity);
  }

  /// <summary>Keeps the selection a client sent with a break, for <see cref="StruckBy"/> to read in the break that
  /// follows.</summary>
  public static void Strike(IPlayer player, BlockSelection sel) {
    if (player.Entity is { } entity)
      Strikes.AddOrUpdate(entity, sel.Clone());
  }

  /// <summary>What the player's break of a structure struck: the selection the client sent, else the player's own
  /// aim. The server's aim is its own ray, which can lie on another box than the client's.</summary>
  /// <param name="world">The world of the break.</param>
  /// <param name="player">The breaking player.</param>
  /// <param name="principal">The structure's principal.</param>
  /// <returns>The selection with its box's id, its position the struck cell; null when neither lies on the
  /// structure. A sent selection is given once.</returns>
  public static BlockSelection? StruckBy(
    IWorldAccessor world,
    IPlayer player,
    BlockPos principal
  ) {
    BlockSelection? sel = null;
    if (
      player.Entity is { } entity
      && Strikes.TryGetValue(entity, out BlockSelection? sent)
    ) {
      Strikes.Remove(entity);
      if (IsOn(world, principal, sent.Position))
        sel = sent;
    }
    if (
      sel == null
      && player.CurrentBlockSelection is { Position: not null } aim
      && IsOn(world, principal, aim.Position)
    )
      sel = aim.Clone();
    if (sel is { SelectionBoxId: null }) {
      IBlockAccessor blocks = world.BlockAccessor;
      Cuboidf[] boxes =
        blocks.GetBlock(sel.Position).GetSelectionBoxes(blocks, sel.Position)
        ?? [];
      if (
        sel.SelectionBoxIndex >= 0
        && sel.SelectionBoxIndex < boxes.Length
        && boxes[sel.SelectionBoxIndex] is CuboidfWithId box
      )
        sel.SelectionBoxId = box.Id;
    }
    return sel;
  }

  private static bool IsOn(
    IWorldAccessor world,
    BlockPos principal,
    BlockPos cell
  ) =>
    cell.Equals(principal)
    || (
      world.BlockAccessor.GetBlockEntity(cell)
        is BlockEntityStructureFiller { Principal: { } linked }
      && linked.Equals(principal)
    );
}

/// <summary>Tells <see cref="ShovelDig"/> of each released left button, and on the server of each break a client
/// sends.</summary>
public class ShovelDigModSystem : ModSystem {
  // The period at which the engine reads the mouse into the player's controls.
  private const int ReleaseCheckMs = 20;

  /// <inheritdoc/>
  public override void StartClientSide(ICoreClientAPI api) =>
    api.Event.RegisterGameTickListener(
      _ => {
        // The client raises no InWorldAction for a button let go on a mount.
        if (
          !api.Input.InWorldMouseButton.Left && api.World.Player is { } player
        )
          ShovelDig.End(player);
      },
      ReleaseCheckMs
    );

  /// <inheritdoc/>
  public override void StartServerSide(ICoreServerAPI api) {
    api.Event.BreakBlock += (
      IServerPlayer player,
      BlockSelection selection,
      ref float _,
      ref EnumHandling _
    ) => ShovelDig.Strike(player, selection);
    api.Event.PlayerNowPlaying += player =>
      player.InWorldAction += (
        EnumEntityAction action,
        bool on,
        ref EnumHandling _
      ) => Released(player, action, on);
  }

  private static void Released(IPlayer player, EnumEntityAction action, bool on) {
    if (action == EnumEntityAction.LeftMouseDown && !on)
      ShovelDig.End(player);
  }
}
