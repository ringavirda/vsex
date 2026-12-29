using System.Collections.Generic;
using ExpandedLib.Assembling;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockNetworkEnergy.Blocks;

/// <summary>
/// A cast-iron main shaft cell with a size 1 or size 2 pulley fitted. It is the shaft's own cell and block
/// entity drawn with the pulley, swapped in by <see cref="BEBehaviorPulley"/> and swapped back when the pulley
/// is taken off with the crowbar; it keeps the shaft's orientation and never turns into a bevel.
/// </summary>
[BlockRegister]
public class BlockCastIronPulleyShaft : BlockCastIronShaft {
  public override void OnLoaded(ICoreAPI api) {
    // The base turns the boxes to the orientation.
    ShaftFittings.Apply(api, this, Variant["fit"]);
    base.OnLoaded(api);
  }

  /// <summary>A wrench leaves a fitted shaft as it is: its axis is the axis of the ring a size 2 pulley holds.</summary>
  protected override bool CanWrenchRotate(IWorldAccessor world, BlockPos pos) =>
    false;

  /// <summary>A wrench on a fitted pulley tells the holder the crowbar takes the pulley off; a fixed piece and a
  /// bare cell go the base way.</summary>
  public override void Rotate(
    EntityAgent byEntity,
    BlockSelection blockSel,
    int dir
  ) {
    IWorldAccessor world = byEntity.World;
    if (
      world.Side == EnumAppSide.Server
      && byEntity is EntityPlayer { Player: IServerPlayer player }
      && world
        .BlockAccessor.GetBlockEntity(blockSel.Position)
        ?.GetBehavior<BEBehaviorPulley>()
        is { Fitted: true }
      && world
        .BlockAccessor.GetBlockEntity(blockSel.Position)
        ?.GetBehavior<BEBehaviorAssembled>()
        is not { Fixed: true }
    ) {
      player.SendIngameError("iiex-pulley-crowbar");
      return;
    }
    base.Rotate(byEntity, blockSel, dir);
  }

  /// <summary>What the bare shaft gives back (<see cref="ShaftStrain.ShaftOf"/>); the pulley itself drops from <see cref="BEBehaviorPulley"/>.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) => ShaftStrain.ShaftOf(world, pos, BareShaft(world));

  /// <summary>The bare shaft, so a fitted cell is never handed out from the creative inventory.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    BareShaft(world) ?? base.OnPickBlock(world, pos);

  /// <summary>The fitted cell's own name, not that of the bare shaft <see cref="OnPickBlock"/> hands out.</summary>
  public override string GetPlacedBlockName(
    IWorldAccessor world,
    BlockPos pos
  ) => new ItemStack(this).GetName();

  /// <summary>Leaves the cell standing while its pulley's break clears the ring round it.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    if (
      world
        .BlockAccessor.GetBlockEntity(pos)
        ?.GetBehavior<BEBehaviorPulley>() is { Breaking: true }
    )
      return;
    base.OnNeighbourBlockChange(world, pos, neibpos);
  }

  /// <summary>Adds the belt gesture of the pulley: stringing a belt while it is unbelted, taking the belt off with a free hand while sneaking once it is belted.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    List<WorldInteraction> help =
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
    ];
    if (
      world
        .BlockAccessor.GetBlockEntity(selection.Position)
        ?.GetBehavior<BEBehaviorPulley>()
      is not { Fitted: true } pulley
    )
      return [.. help];
    if (pulley.Belted)
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-pulley-beltoff",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
          RequireFreeHand = true,
        }
      );
    else {
      ItemStack[] belts = world.GetItem(
        new AssetLocation("iiex:" + BeltItemDefinitions.Code)
      )
        is { } belt
        ? [new ItemStack(belt)]
        : [];
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-pulley-belt",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = belts,
        }
      );
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-pulley-beltcrossed",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
          Itemstacks = belts,
        }
      );
    }
    return [.. help];
  }

  /// <summary>The fitted pulley and the one key its fit spent; read on the client as on the server.</summary>
  /// <returns>The removal; null when no pulley is fitted in the cell.</returns>
  public override HandFitRemoval? FittedAt(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at
  ) =>
    accessor.GetBlockEntity(principal)?.GetBehavior<BEBehaviorPulley>()
      is { Fitted: true } pulley
    && pulley.PulleyStack() is { } stack
      ? new HandFitRemoval([stack], 1)
      : null;

  /// <summary>Takes the pulley off and swaps the cell back to the bare shaft; the server gives the pulley and the
  /// key, and the shaft's own joint keys stay in its record. A creative take-off gives the pulley alone and takes
  /// no key out of the record.</summary>
  /// <returns>True when the pulley came off; false with none fitted.</returns>
  public override bool TakeOff(
    IWorldAccessor world,
    BlockPos principal,
    HandFitPoint at,
    IPlayer player
  ) =>
    world
      .BlockAccessor.GetBlockEntity(principal)
      ?.GetBehavior<BEBehaviorPulley>()
      is { } pulley
    && pulley.TakeOff(
      keepJoint: player.WorldData.CurrentGameMode == EnumGameMode.Creative
    );

  private ItemStack? BareShaft(IWorldAccessor world) =>
    world.GetBlock(CodeWithPath("mpenergy-shaft-main-ns")) is { } shaft
      ? new ItemStack(shaft)
      : null;
}
