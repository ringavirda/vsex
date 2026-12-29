using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>The cap set on a shaft top's head by hand, and the crowbar that takes off the cap, then the further
/// courses.</summary>
internal static class CapClick {
  /// <summary>A held cap on the head of a built part is set, or refused by the part. Outside creative mode it
  /// leaves the hand.</summary>
  internal static ClickAnswer Set(StructureClick click) {
    ItemSlot? held = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (
      held?.Itemstack?.Collectible.Code is not { } code
      || Head(click.World, click.PrincipalSelection.Position, click.ClickedCell)
        is not { Block: BlockShaftTop top } part
      || code.ToString() != top.CapCode
    )
      return ClickAnswer.Pass;
    if (
      !click.World.Claims.TryAccess(
        click.Player,
        click.ClickedCell,
        EnumBlockAccessFlags.BuildOrBreak
      )
    )
      return ClickAnswer.Taken;
    bool creative =
      click.Player.WorldData.CurrentGameMode == EnumGameMode.Creative;
    if (part.CapRefusal(click.Player) is { } refusal)
      return
        refusal == CellClaims.Code
        && CellClaims.Refuse(click.World, click.Player, part.CapToLay)
        ? ClickAnswer.Taken
        : ClickAnswer.Refused(refusal);
    if (!OffHandHammer.Held(click.Player.Entity, creative))
      return ClickAnswer.Refused("iiex-cupola-capnohammer");
    if (click.World.Side == EnumAppSide.Server) {
      part.SetCap(true);
      if (!creative)
        held.TakeOut(1);
      held.MarkDirty();
    }
    return ClickAnswer.Taken;
  }

  /// <summary>Starts the crowbar's hold on a head with a cap or a further course.</summary>
  internal static ClickAnswer Start(StructureClick click) =>
    Fitted(click.World, click.PrincipalSelection.Position, click.ClickedCell)
      != null
    && CrowbarHold.Claim(
      click.World,
      click.Player,
      PartIronClick.CellSel(click.PrincipalSelection, click.ClickedCell)
    )
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  /// <summary>The part at <paramref name="principal"/> with a cap or a further course when
  /// <paramref name="cell"/> is of its head; else null.</summary>
  internal static BlockEntityTunnelDoor? Fitted(
    IWorldAccessor world,
    BlockPos principal,
    BlockPos cell
  ) =>
    Head(world, principal, cell) is { } part
    && (part.IsCapped || part.ChimneyCourses > 0)
      ? part
      : null;

  /// <summary>Ends the crowbar's hold: after more than half a second, or at once in creative mode, the cap or
  /// else the top course comes off and goes to the player, or drops at the cell when the inventory is full. Server
  /// only.</summary>
  internal static void Stop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityTunnelDoor part,
    BlockSelection cellSel
  ) {
    if (
      world.Side != EnumAppSide.Server
      || !CrowbarHold.Claim(world, byPlayer, cellSel)
      || !CrowbarHold.Released(secondsUsed, byPlayer)
    )
      return;
    IReadOnlyList<(string Code, int Count)> back = part.Fittings;
    if (part.IsCapped)
      part.SetCap(false);
    else
      part.LowerCourse();
    CrowbarHold.PlayBreak(world, cellSel.Position, ExSounds.MetalBreak);
    if (byPlayer.WorldData.CurrentGameMode == EnumGameMode.Creative)
      return;
    foreach ((string code, int count) in back) {
      if (world.GetItem(new AssetLocation(code)) is not { } item)
        continue;
      ItemStack stack = new(item, count);
      world.GiveOrDrop(
        byPlayer,
        stack,
        cellSel.Position.ToVec3d().Add(0.5, 0.6, 0.5)
      );
    }
    ItemSlot? slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    slot?.Itemstack?.Collectible.DamageItem(world, byPlayer.Entity, slot, 1);
  }

  /// <summary>The hints on a cell of the head: the crowbar where the cap or a further course stands, and the cap
  /// where it would be taken.</summary>
  /// <returns>Empty off the head and where the part takes no cap now.</returns>
  internal static WorldInteraction[] Help(
    IWorldAccessor world,
    BlockPos principal,
    BlockPos cell,
    IPlayer? player
  ) {
    if (Head(world, principal, cell) is not { } part)
      return [];
    if (part.IsCapped)
      return [CrowbarHold.Help(world, "iiex:blockhelp-cupolatop-removecap")];
    List<WorldInteraction> help = [];
    if (part.ChimneyCourses > 0)
      help.Add(
        CrowbarHold.Help(world, "iiex:blockhelp-cupolatop-removecourse")
      );
    if (part.CapRefusal(player) == null && Cap(world, part) is { } stack)
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-cupolatop-setcap",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = [stack],
        }
      );
    return [.. help];
  }

  /// <summary>The cells a held cap tints when aimed at <paramref name="aimed"/>: the cap's cells, to be taken or
  /// refusing, or the aimed one where the part refuses; both empty off a head.</summary>
  internal static (
    IReadOnlyList<BlockPos> Change,
    IReadOnlyList<BlockPos> Refuse
  ) Preview(IWorldAccessor world, BlockPos aimed, IPlayer? player) {
    if (
      world.BlockAccessor.GetBlockEntity(aimed)
        is not BlockEntityStructureFiller { Principal: { } principal }
      || Head(world, principal, aimed)
        is not { Block: BlockShaftTop top, IsConstructed: true } part
      || top.CapCells(part) is not { Count: > 0 } cap
    )
      return ([], []);
    return part.CapRefusal(player) switch {
      null => ([.. cap.Select(c => c.Pos)], []),
      BlockEntityTunnelDoor.CapBlockedCode or CellClaims.Code => (
        [],
        [.. cap.Select(c => c.Pos)]
      ),
      _ => ([], [aimed]),
    };
  }

  /// <summary>The part at <paramref name="principal"/> when <paramref name="cell"/> is of its head; else
  /// null.</summary>
  internal static BlockEntityTunnelDoor? Head(
    IWorldAccessor world,
    BlockPos principal,
    BlockPos cell
  ) =>
    world.BlockAccessor.GetBlockEntity(principal)
      is BlockEntityTunnelDoor { Block: BlockShaftTop top } part
    && top.IsHead(part, cell)
      ? part
      : null;

  private static ItemStack? Cap(
    IWorldAccessor world,
    BlockEntityTunnelDoor part
  ) =>
    (part.Block as BlockShaftTop)?.CapCode is { } code
    && world.GetItem(new AssetLocation(code)) is { } item
      ? new ItemStack(item)
      : null;
}
