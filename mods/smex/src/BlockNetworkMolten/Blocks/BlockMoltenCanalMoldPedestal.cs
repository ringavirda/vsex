using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using SteelmakingExpanded.Molds;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SteelmakingExpanded.BlockNetworkMolten.Blocks;

/// <summary>
/// Mold pedestal: a canal endpoint that holds a small tool mold and fills it from
/// the network's liquid metal. Sneak + right-click places/removes the mold;
/// Ctrl + right-click toggles pouring.
/// </summary>
[BlockRegister]
public partial class BlockMoltenCanalMoldPedestal : BlockMoltenCanalTap {
  public override Dictionary<string, string[]> AllowedOrientations { get; } =
    new() { { "moldpedestal", ["n", "s", "w", "e"] } };

  private ItemStack[]? _acceptedMolds;

  /// <inheritdoc/>
  protected override bool IsVessel(Block held) => held is BlockToolMold;

  /// <inheritdoc/>
  protected override bool HasParked(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityMoltenCanalMoldPedestal { IsMold: true };

  /// <inheritdoc/>
  protected override bool CanPark(IWorldAccessor world, BlockPos pos) => true;

  /// <inheritdoc/>
  protected override ItemStack? TakeParked(BlockEntity? piece) =>
    piece
      is BlockEntityMoltenCanalMoldPedestal {
        IsMold: true,
        MoldStack: not null
      } be
      ? be.RemoveMold()
      : null;

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);

    var moldList = new List<ItemStack>();
    foreach (var block in api.World.Blocks) {
      if (MoldKinds.FitsPedestal(block))
        moldList.Add(new ItemStack(block));
    }
    _acceptedMolds = moldList.ToArray();
  }

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (PassesSneak(world, byPlayer, blockSel.Position))
      return false;

    if (BlockLock.Refuses(world, byPlayer, blockSel))
      return true;

    if (BlockLock.HoldsProtection(byPlayer))
      return false;

    if (
      world.BlockAccessor.GetBlockEntity(blockSel.Position)
      is not BlockEntityMoltenCanalMoldPedestal be
    )
      return false;

    // Sneak (ShiftKey) + RMB places/removes the mold; the opposite modifier
    // (CtrlKey) + RMB toggles pouring. Plain RMB chips out a clogged (solidified)
    // cell with a chisel + hammer, exactly like a canal or the start block.
    bool sneak = byPlayer.Entity.Controls.ShiftKey;
    bool opposite = byPlayer.Entity.Controls.CtrlKey;
    if (!sneak && !opposite)
      return be.Solidified && TryChiselClear(world, byPlayer, blockSel, be);

    if (world.Side == EnumAppSide.Client)
      return true;

    if (opposite) {
      be.TryTogglePouring();
      return true;
    }

    if (!be.IsMold) {
      var heldSlot = byPlayer.InventoryManager.ActiveHotbarSlot;
      if (heldSlot?.Itemstack?.Block is not BlockToolMold)
        return false;

      if (!MoldKinds.FitsPedestal(heldSlot.Itemstack.Block)) {
        (byPlayer as IServerPlayer)?.SendIngameError("smex-moldtoolarge");
        return false;
      }

      if (MoldGating.IsToolMoldDisabled(heldSlot.Itemstack.Block.Code)) {
        (byPlayer as IServerPlayer)?.SendIngameError("smex-molddisabled");
        return false;
      }

      be.AddMold(heldSlot.Itemstack);
      heldSlot.TakeOut(1);
      heldSlot.MarkDirty();
    } else {
      // A mold full of still-liquid metal may only be taken into an empty
      // hand - anywhere else in the inventory it instantly spills.
      bool liquidMold = MoltenMoldSpill.IsLiquidContent(
        world,
        be.MoldMetalContent,
        be.MoldCurrentUnits
      );
      if (
        liquidMold
        && MoltenMoldSpill.DenyLiquidPickup(
          world,
          byPlayer,
          be.MoldMetalContent,
          be.MoldCurrentUnits
        )
      )
        return true;

      var moldStack = be.RemoveMold();
      MoltenMoldSpill.GiveMoldStack(
        world,
        byPlayer,
        moldStack,
        liquidMold,
        blockSel.Position.ToVec3d().Add(0.5, 1.0, 0.5)
      );
    }
    ExSounds.Play(world.Api, blockSel.Position, ExSounds.Ingot, 0.7f);
    be.MarkDirty(true);
    return true;
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    bool isMold =
      world.BlockAccessor.GetBlockEntity(selection.Position)
      is BlockEntityMoltenCanalMoldPedestal { IsMold: true };

    var toggle = new WorldInteraction {
      ActionLangCode = "smex:blockhelp-canal-togglepour",
      MouseButton = EnumMouseButton.Right,
      HotKeyCode = "sprint",
    };

    var result = new List<WorldInteraction>();
    if (!isMold)
      result.Add(
        new WorldInteraction {
          ActionLangCode = "smex:blockhelp-pedestal-placemold",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "sneak",
          Itemstacks = _acceptedMolds,
        }
      );
    else
      result.Add(
        new WorldInteraction {
          ActionLangCode = "smex:blockhelp-pedestal-removemold",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "sneak",
        }
      );
    result.Add(toggle);

    // A clogged (solidified, hardened) pedestal cell is chipped clear like a canal - advertise it.
    WorldInteraction? chisel = ChiselClearInteraction(
      world,
      selection.Position
    );
    if (chisel != null)
      result.Add(chisel);

    return result.ToArray();
  }
}
