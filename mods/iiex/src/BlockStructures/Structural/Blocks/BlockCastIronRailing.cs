using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Structural.Blocks;

/// <summary>
/// The one railing block of a cell: it holds a railing on any of the cell's four edges and a newel post on any of the
/// four corners of its top face in its <see cref="BlockEntityCastIronRailing"/>, and is drawn, boxed and broken from
/// those parts. The parts are placed by the railing and newel items.
/// </summary>
[BlockRegister]
public class BlockCastIronRailing : Block, IClickPipelineHost {
  /// <summary>The item a part is placed from.</summary>
  public static string ItemCodeOf(RailingCell.PartKind kind) =>
    kind switch {
      RailingCell.PartKind.Straight => "iiex:castiron-railing-straight",
      _ => "iiex:castnewel",
    };

  /// <summary>Takes the right click ahead of a wrench held while sneaking, as the take-off needs.</summary>
  public BlockCastIronRailing() {
    PlacedPriorityInteract = true;
    Clicks = new ClickPipeline().Rule("takeoff", TakeOffClick);
  }

  /// <summary>One box for each part the cell holds; the whole cell for one that holds none, so it can be aimed at and broken.</summary>
  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    Holds(blockAccessor, pos)
    && ControlBoxes.Selection(this, blockAccessor, pos) is { Length: > 0 } parts
      ? parts
      : base.GetSelectionBoxes(blockAccessor, pos);

  /// <inheritdoc/>
  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    Holds(blockAccessor, pos)
    && ControlBoxes.Collision(this, blockAccessor, pos) is { } parts
      ? parts
      : base.GetCollisionBoxes(blockAccessor, pos);

  private static bool Holds(IBlockAccessor blocks, BlockPos pos) =>
    blocks.GetBlockEntity<BlockEntityCastIronRailing>(pos) != null;

  /// <inheritdoc/>
  public override Cuboidf[] GetParticleCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) => ParticleCollisionBoxes ?? GetCollisionBoxes(blockAccessor, pos);

  /// <summary>Takes the part whose box the player has aimed at and returns what was placed; the cell goes with its last part. A break with no player takes every part. Only the server changes the world.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    if (
      byPlayer == null
      || world.BlockAccessor.GetBlockEntity<BlockEntityCastIronRailing>(pos)
        is not { } be
    ) {
      base.OnBlockBroken(world, pos, byPlayer!, dropQuantityMultiplier);
      return;
    }
    if (world.Side != EnumAppSide.Server)
      return;
    string? refusal = TakeAimed(
      world,
      pos,
      be,
      byPlayer.CurrentBlockSelection?.SelectionBoxIndex ?? -1,
      byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative,
      out List<ItemStack> returned
    );
    if (refusal != null) {
      world.BlockAccessor.MarkBlockDirty(pos);
      (byPlayer as IServerPlayer)?.SendIngameError(refusal);
      return;
    }
    foreach (ItemStack stack in returned)
      world.SpawnItemEntity(stack, pos.ToVec3d().Add(0.5, 0.5, 0.5));
  }

  /// <summary>Takes the part at <paramref name="boxIndex"/> out of the cell.</summary>
  /// <param name="boxIndex">The index into the cell's selection boxes; any other value takes every part.</param>
  /// <param name="returned">What was placed, for the parts taken; empty when <paramref name="drop"/> is false.</param>
  /// <returns>Null when taken, else the failure code of a newel that two railings meet at.</returns>
  public static string? TakeAimed(
    IWorldAccessor world,
    BlockPos pos,
    BlockEntityCastIronRailing be,
    int boxIndex,
    bool drop,
    out List<ItemStack> returned
  ) {
    returned = [];
    RailingCell cell = be.Cell;
    List<RailingCell.Part> parts = cell.Parts();
    var taken = new List<RailingCell.PartKind>();
    if (boxIndex >= 0 && boxIndex < parts.Count) {
      RailingCell.Part part = parts[boxIndex];
      string? refusal = cell.TryRemove(part.Kind, part.Index, out cell);
      if (refusal != null)
        return refusal;
      taken.Add(part.Kind);
    } else {
      taken.AddRange(cell.PlacedKinds());
      cell = default;
    }
    if (drop)
      foreach (RailingCell.PartKind kind in taken)
        if (world.GetItem(new AssetLocation(ItemCodeOf(kind))) is { } item)
          returned.Add(new ItemStack(item));
    if (cell.IsEmpty)
      world.BlockAccessor.SetBlock(0, pos);
    else
      be.Set(cell);
    return null;
  }

  /// <inheritdoc/>
  public ClickPipeline Clicks { get; }

  /// <summary>A wrench in the main hand with sneak held takes the aimed part off and gives it to the player; any other click is left to the game.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private ClickAnswer TakeOffClick(StructureClick click) {
    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    BlockSelection blockSel = click.PrincipalSelection;
    if (
      !RailTakeOff.Armed(byPlayer)
      || world.BlockAccessor.GetBlockEntity<BlockEntityCastIronRailing>(
        blockSel.Position
      )
        is not { } be
    )
      return ClickAnswer.Pass;
    if (
      world.Side != EnumAppSide.Server
      || !world.Claims.TryAccess(
        byPlayer,
        blockSel.Position,
        EnumBlockAccessFlags.BuildOrBreak
      )
    )
      return ClickAnswer.Taken;
    string? refusal = TakeAimed(
      world,
      blockSel.Position,
      be,
      blockSel.SelectionBoxIndex,
      true,
      out List<ItemStack> returned
    );
    if (refusal != null)
      return ClickAnswer.Refused(refusal);
    ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    slot.Itemstack.Collectible.DamageItem(world, byPlayer.Entity, slot);
    foreach (ItemStack stack in returned)
      world.GiveOrDrop(
        byPlayer,
        stack,
        blockSel.Position.ToVec3d().Add(0.5, 0.5, 0.5),
        true
      );
    return ClickAnswer.Taken;
  }

  /// <summary>The base help and how to take a part off.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      RailTakeOff.Help(world),
    ];

  /// <summary>Every part the cell holds, as the items they were placed from.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    world.BlockAccessor.GetBlockEntity<BlockEntityCastIronRailing>(pos)
      is { } be
      ?
      [
        .. be
          .Cell.PlacedKinds()
          .Select(k => world.GetItem(new AssetLocation(ItemCodeOf(k))))
          .Where(i => i != null)
          .Select(i => new ItemStack(i)),
      ]
      : [];

  /// <summary>The item of the part aimed at.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) {
    BlockSelection? sel = (world.Api as ICoreClientAPI)
      ?.World
      .Player
      ?.CurrentBlockSelection;
    if (
      world.BlockAccessor.GetBlockEntity<BlockEntityCastIronRailing>(pos)
        is { } be
      && be.Cell.Parts() is { Count: > 0 } parts
    ) {
      RailingCell.Part part = parts[
        sel != null
        && sel.SelectionBoxIndex >= 0
        && sel.SelectionBoxIndex < parts.Count
          ? sel.SelectionBoxIndex
          : 0
      ];
      if (world.GetItem(new AssetLocation(ItemCodeOf(part.Kind))) is { } item)
        return new ItemStack(item);
    }
    return base.OnPickBlock(world, pos);
  }
}
