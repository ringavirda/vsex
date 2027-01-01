using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Networks.Molten.Canals;

/// <summary>Canal tap: pours the network's liquid metal downward into a shank ladle, a large tool mold or another
/// <see cref="IMoltenFillable"/> vessel beneath it.</summary>
[BlockRegister]
public partial class BlockMoltenCanalTap
  : BlockMoltenCanal,
    IFillerInteractionTarget {
  // Large molds (anvil, helve hammer), ladles and other vessels the tap takes.
  private ItemStack[]? _acceptedContents;

  #region Code-first definition

  /// <summary>The canal tap blocktype (brick skin): a burned-clay spout on a brick end.</summary>
  public static new IEnumerable<ExBlockDef> Definitions(string domain) {
    yield return CanalFamilyDef(
        domain,
        $"molten/{BrickSkin.Folder}/tap",
        BrickSkin,
        "tap",
        1,
        "*-tap-*-s",
        ["n", "w", "s", "e"],
        "iiex:molten/canal/tap",
        [
          ("*-tap-*-n", null),
          ("*-tap-*-w", 90),
          ("*-tap-*-s", 180),
          ("*-tap-*-e", 270),
        ]
      )
      .Attribute(
        MoltenSpout.AttributeKey,
        new {
          lip = new[] { 8f, 14.5f, 8.5f },
          landing = 2f,
          width = 1.5f,
          depth = 1f,
          hole = new[] { 8f, 14.5f, 8f },
        }
      )
      .Texture("burned", "game:block/clay/vessel/sides/burned")
      .CollisionBox(0.25f, 0.6875f, 0f, 0.75f, 0.9375f, 0.5f)
      .SelectionBox(0.25f, 0.6875f, 0f, 0.75f, 0.9375f, 0.5f)
      .Class<BlockMoltenCanalTap>()
      .EntityClass("iiex.BlockEntityMoltenCanalTap")
      .HandLaid(LayingTool);
  }

  #endregion

  /// <inheritdoc />
  protected override Cuboidf[] HeldBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    bool collision
  ) =>
    blockAccessor.GetBlockEntity(pos) is BlockEntityMoltenCanalTap be
      ? be.HeldBoxes(collision)
      : [];

  // Built on first use: a client has no mould fit list yet when its blocks load.
  private ItemStack[] AcceptedContents(IWorldAccessor world) =>
    _acceptedContents ??= [
      .. world.Blocks.Where(MoldFits.IsOversize).Select(b => new ItemStack(b)),
      // Collects every construction variant by class; the bare code `iiex:molten-shankladle` does not resolve.
      .. world
        .Blocks.Where(b =>
          b is BlockShankLadle && BlockShankLadle.SideOf(b) == "n"
        )
        .Select(b => new ItemStack(b)),
      .. world
        .Collectibles.Where(c => c is IMoltenFillable and not BlockShankLadle)
        .Select(c => new ItemStack(c)),
    ];

  public BlockMoltenCanalTap() => Clicks.Rule("seat", Seat);

  /// <inheritdoc/>
  protected override bool WorksMetal(StructureClick click) => !click.Shift;

  /// <summary>Sets the held ladle, mold or <see cref="IMoltenFillable"/> vessel on the tap with a plain right click,
  /// or lifts what stands there with sneak; every other click passes.</summary>
  private ClickAnswer Seat(StructureClick click) {
    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    BlockSelection blockSel = click.PrincipalSelection;
    if (
      world.BlockAccessor.GetBlockEntity(blockSel.Position)
      is not BlockEntityMoltenCanalTap be
    )
      return ClickAnswer.Pass;

    bool sneak = click.Shift;
    ItemSlot heldSlot = byPlayer.InventoryManager.ActiveHotbarSlot;
    bool settingContent =
      !sneak
      && !be.HasContent
      && (
        heldSlot.Itemstack?.Block is BlockShankLadle or BlockToolMold
        || heldSlot.Itemstack?.Collectible is IMoltenFillable
      );
    if (
      (!sneak && !settingContent)
      || !HasSolidSupportBelow(world, blockSel.Position)
      || (sneak && !be.HasContent)
    )
      return ClickAnswer.Pass;

    if (world.Side == EnumAppSide.Client)
      return ClickAnswer.Taken;

    if (settingContent) {
      ItemStack heldStack = heldSlot.Itemstack!;
      if (heldStack.Block is BlockShankLadle) {
        if (BlockShankLadle.IsWet(heldStack.Block))
          return ClickAnswer.Refused("iiex-ladlewet");
        string side = ParkSide(byPlayer, blockSel);
        if (!be.CanParkLadle(side, byPlayer))
          return ClickAnswer.Refused("iiex-ladlenoroom");
        if (be.EntityInShankCell(side)) {
          // The line is a ready sentence, which a Refused answer cannot carry.
          if (byPlayer is IServerPlayer server)
            server.SendIngameError(
              "entityintersecting",
              Lang.GetL(
                server.LanguageCode,
                "game:placefailure-entityintersecting"
              )
            );
          return ClickAnswer.Taken;
        }
        be.AddLadle(heldStack, side);
      } else if (heldStack.Collectible is IMoltenFillable) {
        be.AddVessel(heldStack, ParkSide(byPlayer, blockSel));
      } else if (MoldFits.IsOversize(heldStack.Block)) {
        be.AddMold(heldStack);
      } else {
        return ClickAnswer.Refused("iiex-moldtoosmall");
      }

      heldSlot.TakeOut(1);
      heldSlot.MarkDirty();
      ExSounds.Play(world.Api, blockSel.Position, ExSounds.Ingot, 0.7f);
      be.MarkDirty();
    } else {
      if (!CellClaims.MayTake(world, byPlayer, blockSel.Position))
        return ClickAnswer.Taken;
      if (
        !be.IsLadle
        && MoldBath.DenyHotLift(
          world,
          byPlayer,
          be.MoldMetalContent,
          be.MoldCurrentUnits,
          be.MoldSlagUnits
        )
      )
        return ClickAnswer.Taken;
      List<ItemStack> scrap = [];
      if (be.IsRuined) {
        be.EmptyCast(out ItemStack? cast, out int units, out int slag);
        scrap = MoldBath.Scrap(world, cast, units, slag);
      }

      // A liquid-filled mold may only be taken into an empty hand.
      bool liquidMold =
        !be.IsLadle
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
        return ClickAnswer.Taken;

      var stack =
        be.ParkedVessel != null ? be.RemoveVessel()
        : be.IsLadle ? be.RemoveLadle()
        : be.RemoveMold();
      be.LeftOpenByUid = byPlayer.PlayerUID;
      MoltenMoldSpill.GiveMoldStack(
        world,
        byPlayer,
        stack,
        liquidMold,
        blockSel.Position.ToVec3d().Add(0.5, 1.0, 0.5)
      );
      MoldBath.Give(
        world,
        byPlayer,
        scrap,
        blockSel.Position.ToVec3d().Add(0.5, 1.0, 0.5)
      );
      ExSounds.Play(world.Api, blockSel.Position, ExSounds.Ingot, 0.7f);
      be.MarkDirty();
    }

    return ClickAnswer.Taken;
  }

  /// <summary>The side token a ladle parked by <paramref name="byPlayer"/> wears: the way the player faces; a click that carries no hit position or eye position (a synthetic one) parks facing <c>n</c>.</summary>
  private static string ParkSide(IPlayer byPlayer, BlockSelection blockSel) =>
    blockSel.HitPosition == null || byPlayer.Entity?.LocalEyePos == null
      ? "n"
      : ExOrientation.TokenOf(
        SuggestedHVOrientation(byPlayer, blockSel)[0],
        asLetter: true
      );

  /// <summary>Whether a click with the held ladle, large mold or vessel block sets it on the tap at <paramref name="clickedCell"/>: the tap's own cell, with nothing parked, over solid support, without sneak. The cell of a parked shank is not the tap's.</summary>
  public bool TakesHeldBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(clickedCell)
      is not BlockEntityMoltenCanalTap { HasContent: false }
    )
      return false;
    EntityControls? controls = byPlayer.Entity?.Controls;
    Block? held = byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block;
    return controls is not { ShiftKey: true }
      && held is BlockShankLadle or BlockToolMold or IMoltenFillable
      && HasSolidSupportBelow(world, clickedCell);
  }

  /// <summary>The held ladle stands in the tap's cell turned the way <see cref="Seat"/> parks it, its shank in the cell opposite, refused as a wet ladle or a blocked shank cell is; a large mold or another vessel draws nothing.</summary>
  public (Block Placed, BlockPos Cell, string? Refusal)? ParkedPose(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection aimed
  ) {
    if (
      byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block
        is not BlockShankLadle ladle
      || world.BlockAccessor.GetBlockEntity(aimed.Position)
        is not BlockEntityMoltenCanalTap be
    )
      return null;
    string side = ParkSide(byPlayer, aimed);
    if (world.GetBlock(ladle.CodeFacing(side)) is not { } placed)
      return null;
    string? refusal =
      BlockShankLadle.IsWet(ladle) ? "game:ingameerror-iiex-ladlewet"
      : !be.CanParkLadle(side, byPlayer) ? "game:ingameerror-iiex-ladlenoroom"
      : be.EntityInShankCell(side) ? "game:placefailure-entityintersecting"
      : null;
    return (placed, aimed.Position.Copy(), refusal);
  }

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

  /// <summary>True when the cell directly below the tap is solid, excluding invisible megablock fillers.</summary>
  internal static bool HasSolidSupportBelow(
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

    var result = new List<WorldInteraction>(interactions);

    if (!HasSolidSupportBelow(world, selection.Position))
      return result.ToArray();

    if (!hasContent) {
      result.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-tap-placecontent",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = AcceptedContents(world),
        }
      );
    } else {
      result.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-tap-removecontent",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
        }
      );
    }

    return result.ToArray();
  }

  /// <inheritdoc/>
  public override bool DoPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ItemStack byItemStack
  ) {
    bool placed = base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack);
    if (
      placed
      && world.BlockAccessor.GetBlockEntity(blockSel.Position)
        is BlockEntityMoltenCanalTap be
    )
      be.LeftOpenByUid = byPlayer?.PlayerUID ?? "";
    return placed;
  }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    // A parked ladle, mold or vessel is stored on the block entity, not as a separate block.
    var be =
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityMoltenCanalTap;
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;

    if (world.Side == EnumAppSide.Server && be?.HasContent == true) {
      if (be.IsRuined) {
        be.EmptyCast(out ItemStack? cast, out int units, out int slag);
        MoldBath.Release(
          world,
          pos,
          cast,
          units,
          slag,
          byPlayer?.PlayerUID ?? ""
        );
      }
      ItemStack? parked =
        be.ParkedVessel != null ? be.RemoveVessel()
        : be.IsLadle ? be.RemoveLadle()
        : (be.MoldStack != null ? be.RemoveMold() : null);
      if (parked != null)
        world.SpawnItemEntity(parked, pos.ToVec3d().Add(0.5, 0.5, 0.5));
    }
  }

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var drops = base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier);
    return
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityMoltenCanalTap tap
      && tap.SpillDrop(world) is { } bits
      ? [.. drops, bits]
      : drops;
  }

  // AllowedOrientations and GetFallbackOrientation come from the def's variant group; the tap's
  // first-listed orientation "n" is also its fallback.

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
