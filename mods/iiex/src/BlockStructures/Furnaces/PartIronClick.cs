using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>The hoop, the band and the crowbar on a part's own course, for the cupola's hearth part and the shaft
/// tops.</summary>
internal static class PartIronClick {
  /// <summary>Whether <paramref name="part"/> is a part of the cupola, which takes a hoop as well as a
  /// band.</summary>
  internal static bool IsCupola(ICourseIron? part) =>
    part
      is BlockEntityCupolaFurnace
        or BlockEntityTunnelDoor { Block: BlockCupolaTop };

  /// <summary>Puts on the course at <paramref name="cell"/> the first of <paramref name="offered"/> the part
  /// takes, as a click does, and keeps the brick a paid course records; nothing is taken from anyone. Server
  /// only.</summary>
  internal static void Fit(
    ICourseIron part,
    BlockPos cell,
    params CourseIron[] offered
  ) {
    foreach (CourseIron iron in offered) {
      CourseAnswer answer = part.Asks(cell, iron);
      if (answer.Refusal != null)
        continue;
      part.Set(cell, iron);
      if (Costs(answer) && part is BlockEntityTunnelDoor top)
        top.StorePaid(cell, answer.BrickCode ?? PartBrick.Codes[0]);
      return;
    }
  }

  internal const string MortarCode = "game:mortar";

  /// <summary>Whether the course of <paramref name="answer"/> is paid with brick or mortar besides its
  /// iron.</summary>
  internal static bool Costs(CourseAnswer answer) =>
    answer.Bricks > 0 || answer.Mortar > 0;

  /// <summary>A held band or hoop on a part's course goes on that course alone, or is refused by the part. Outside
  /// creative mode it takes one iron from the hand, and the course's brick and mortar from anywhere in the
  /// inventory.</summary>
  internal static ClickAnswer Iron(StructureClick click) {
    ItemSlot? held = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (
      held?.Itemstack?.Collectible is not { } item
      || item is not (ItemBand or ItemHoop)
      || CourseIrons.At(click.World.BlockAccessor, click.ClickedCell)
        is not { } part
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
    CourseIron iron = CourseIrons.Of(item);
    bool creative =
      click.Player.WorldData.CurrentGameMode == EnumGameMode.Creative;
    CourseAnswer answer = part.Asks(click.ClickedCell, iron);
    if (answer.Refusal is { } refusal)
      return ClickAnswer.Refused(refusal);
    if (!OffHandHammer.Held(click.Player.Entity, creative))
      return ClickAnswer.Refused(
        item is ItemHoop ? ItemHoop.NoHammerCode : ItemBand.NoHammerCode
      );
    string? brick = null;
    if (Costs(answer) && !creative) {
      brick = PayingBrick(click.Player, answer);
      if (brick == null)
        return ClickAnswer.Refused(
          "iiex-cupola-fewbrick",
          answer.Bricks,
          answer.Mortar
        );
    }
    if (click.World.Side == EnumAppSide.Server) {
      part.Set(click.ClickedCell, iron);
      if (!creative) {
        held.TakeOut(1);
        if (brick != null)
          Pay(click.Player, answer, brick);
      }
      if (Costs(answer) && part is BlockEntityTunnelDoor top)
        top.StorePaid(click.ClickedCell, brick ?? "");
      held.MarkDirty();
    }
    return ClickAnswer.Taken;
  }

  /// <summary>Takes the brick, of the kind <paramref name="brick"/>, and the mortar of
  /// <paramref name="cost"/> from the inventory.</summary>
  internal static void Pay(IPlayer player, CourseAnswer cost, string brick) {
    ExInventory.Take(player, s => Is(s, brick), cost.Bricks);
    ExInventory.Take(player, s => Is(s, MortarCode), cost.Mortar);
  }

  /// <summary>The one kind of brick that pays the course.</summary>
  /// <returns>Its item code; null when the inventory is short of it or of mortar.</returns>
  internal static string? PayingBrick(IPlayer player, CourseAnswer cost) {
    string[] kinds = cost.BrickCode is { } own ? [own] : PartBrick.Codes;
    return ExInventory.Count(player, s => Is(s, MortarCode)) < cost.Mortar
      ? null
      : kinds.FirstOrDefault(kind =>
        ExInventory.Count(player, s => Is(s, kind)) >= cost.Bricks
      );
  }

  private static bool Is(ItemStack stack, string code) =>
    stack.Collectible.Code.ToString() == code;

  /// <summary>The selection of the clicked cell, on the face the click met.</summary>
  internal static BlockSelection CellSel(
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => new() { Position = clickedCell, Face = principalSel.Face };

  /// <summary>Starts the crowbar's hold on the clicked cell, see <see cref="BrickUnhoop.Start"/>.</summary>
  internal static ClickAnswer Unhoop(StructureClick click) =>
    BrickUnhoop.Start(
      click.World,
      click.Player,
      CellSel(click.PrincipalSelection, click.ClickedCell)
    )
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;
}
