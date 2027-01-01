using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SteelmakingExpanded.BlockNetworkMolten.Blocks;

/// <summary>
/// Canal tap: pours the network's liquid metal downward into a molten barrel or a
/// large tool mold placed beneath it. Sneak + right-click adds/removes the
/// barrel/mold; Ctrl + right-click toggles pouring on and off.
/// </summary>
[BlockRegister]
public partial class BlockMoltenCanalTap : BlockMoltenCanal {
  // Barrel + large molds (anvil, helve hammer) that can be cast in the tap.
  private ItemStack[]? _acceptedContents;

  /// <summary>The block, asked before the block held while sneaking, so a barrel or mold goes into it and not
  /// against its side.</summary>
  public BlockMoltenCanalTap() {
    PlacedPriorityInteract = true;
  }

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);

    var list = new List<ItemStack>();
    var barrel = api.World.GetBlock(new AssetLocation("smex:moltenbarrel"));
    if (barrel != null)
      list.Add(new ItemStack(barrel));
    foreach (var block in api.World.Blocks)
      if (MoldKinds.IsLarge(block))
        list.Add(new ItemStack(block));
    _acceptedContents = list.ToArray();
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
      is not BlockEntityMoltenCanalTap be
    )
      return false;

    // Sneak (ShiftKey) + RMB places/removes the barrel; the opposite modifier
    // (CtrlKey) + RMB toggles pouring. Plain RMB chips out a clogged (solidified)
    // cell with a chisel + hammer, exactly like a canal or the start block.
    bool sneak = byPlayer.Entity.Controls.ShiftKey;
    bool opposite = byPlayer.Entity.Controls.CtrlKey;
    if (!sneak && !opposite)
      return be.Solidified && TryChiselClear(world, byPlayer, blockSel, be);

    if (world.Side == EnumAppSide.Client)
      return true;

    if (sneak) {
      if (!HasSolidSupportBelow(world, blockSel.Position))
        return false;

      if (be.HasContent) {
        // A mold full of still-liquid metal may only be taken into an empty
        // hand - anywhere else in the inventory it instantly spills.
        bool liquidMold =
          !be.IsBarrel
          && MoltenMoldSpill.IsLiquidContent(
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

        var stack = be.IsBarrel ? be.RemoveBarrel() : be.RemoveMold();
        MoltenMoldSpill.GiveMoldStack(
          world,
          byPlayer,
          stack,
          liquidMold,
          blockSel.Position.ToVec3d().Add(0.5, 1.0, 0.5)
        );
      } else {
        var heldSlot = byPlayer.InventoryManager.ActiveHotbarSlot;
        if (heldSlot?.Itemstack is not { } heldStack)
          return false;

        if (heldStack.Block is BlockMoltenBarrel) {
          be.AddBarrel(heldStack);
        } else if (MoldKinds.IsLarge(heldStack.Block)) {
          be.AddMold(heldStack);
        } else if (heldStack.Block is BlockToolMold) {
          (byPlayer as IServerPlayer)?.SendIngameError("smex-moldtoosmall");
          return false;
        } else {
          return false;
        }

        heldSlot.TakeOut(1);
        heldSlot.MarkDirty();
      }
      ExSounds.Play(world.Api, blockSel.Position, ExSounds.Ingot, 0.7f);
      be.MarkDirty(true);
    } else {
      be.TryTogglePouring();
    }

    return true;
  }

  /// <summary>Whether a sneak click is not for this block, so the client goes on to build the held block or use
  /// the held item: only a vessel in hand, or a parked one with no block in hand, is. False without sneak.</summary>
  protected bool PassesSneak(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos
  ) =>
    byPlayer.Entity.Controls.ShiftKey
    && !(
      CanPark(world, pos)
      && (
        byPlayer.InventoryManager.ActiveHotbarSlot?.Itemstack?.Block is { } held
          ? IsVessel(held)
          : HasParked(world, pos)
      )
    );

  /// <summary>Whether a sneak click with <paramref name="held"/> in hand is meant for this block, taken or
  /// refused.</summary>
  protected virtual bool IsVessel(Block held) =>
    held is BlockMoltenBarrel or BlockToolMold;

  /// <summary>Whether a vessel stands at <paramref name="pos"/>.</summary>
  protected virtual bool HasParked(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityMoltenCanalTap { HasContent: true };

  /// <summary>Whether a vessel can stand at <paramref name="pos"/>.</summary>
  protected virtual bool CanPark(IWorldAccessor world, BlockPos pos) =>
    HasSolidSupportBelow(world, pos);

  /// <summary>
  /// A barrel or mold can only be parked under the tap when the cell directly below is a real solid
  /// surface to rest on. Invisible mega-block fillers are deliberately excluded: they are solid for
  /// collision but are an internal part of another structure, not a stand you can set a vessel on.
  /// </summary>
  private static bool HasSolidSupportBelow(
    IWorldAccessor world,
    BlockPos tapPos
  ) {
    Block below = world.BlockAccessor.GetBlock(tapPos.DownCopy());
    return below.SideSolid[BlockFacing.UP.Index]
      && below is not BlockStructureFiller;
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var interactions =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];

    bool hasContent =
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is BlockEntityMoltenCanalTap be
      && be.HasContent;

    var result = new List<WorldInteraction>(interactions)
    {
      new()
      {
        ActionLangCode = "smex:blockhelp-canal-togglepour",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "sprint",
      },
    };

    if (!HasSolidSupportBelow(world, selection.Position))
      return result.ToArray();

    if (!hasContent) {
      result.Add(
        new WorldInteraction {
          ActionLangCode = "smex:blockhelp-tap-placecontent",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "sneak",
          Itemstacks = _acceptedContents,
        }
      );
    } else {
      result.Add(
        new WorldInteraction {
          ActionLangCode = "smex:blockhelp-tap-removecontent",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "sneak",
        }
      );
    }

    return result.ToArray();
  }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    BlockEntity? piece = world.BlockAccessor.GetBlockEntity(pos);
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (
      byPlayer is not { WorldData.CurrentGameMode: EnumGameMode.Creative }
      && !BlockBreak.Stands(this, world, pos)
    )
      DropParked(world, pos, piece);
  }

  public override void OnBlockExploded(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    EnumBlastType blastType,
    string ignitedByPlayerUid
  ) {
    base.OnBlockExploded(
      world,
      pos,
      explosionCenter,
      blastType,
      ignitedByPlayerUid
    );
    if (!BlockBreak.StandsBlast(this, world, pos))
      DropParked(world, pos, world.BlockAccessor.GetBlockEntity(pos));
  }

  // The parked barrel or mold is held by the block entity, not by a block of its own.
  private void DropParked(
    IWorldAccessor world,
    BlockPos pos,
    BlockEntity? piece
  ) {
    if (world.Side == EnumAppSide.Server && TakeParked(piece) is { } parked)
      world.SpawnItemEntity(parked, pos.ToVec3d().Add(0.5, 0.5, 0.5));
  }

  /// <summary>Takes the parked barrel or mold off <paramref name="piece"/>, whose block may be gone.</summary>
  /// <returns>The vessel with its metal; null when none is parked.</returns>
  protected virtual ItemStack? TakeParked(BlockEntity? piece) {
    if (piece is not BlockEntityMoltenCanalTap be)
      return null;
    if (be.IsBarrel)
      return be.RemoveBarrel();
    return be.MoldStack != null ? be.RemoveMold() : null;
  }

  public override Dictionary<string, string[]> AllowedOrientations { get; } =
    new() { { "tap", ["n", "s", "w", "e"] } };

  protected override string GetFallbackOrientation(string? type) =>
    type switch {
      "tap" => "n",
      _ => "n",
    };

  protected override void GetRotations(
    string orientation,
    out float rotX,
    out float rotY,
    out float rotZ
  ) {
    rotX = 0;
    rotY = 0;
    rotZ = 0;

    switch (orientation) {
      case "n":
        rotY = 0;
        break;
      case "s":
        rotY = 180;
        break;
      case "w":
        rotY = 90;
        break;
      case "e":
        rotY = 270;
        break;
      default:
        base.GetRotations(orientation, out rotX, out rotY, out rotZ);
        break;
    }
  }
}
