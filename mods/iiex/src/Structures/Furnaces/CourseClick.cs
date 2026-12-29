using ExpandedLib.Blocks;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>A further chimney course raised under the head of a shaft top by hand. <see cref="CapClick"/> takes it
/// down.</summary>
internal static class CourseClick {
  /// <summary>A held band or hoop on the head of a built part raises one course, or is refused by the part. Outside
  /// creative mode it takes one iron from the hand, and the course's brick and mortar from anywhere in the
  /// inventory.</summary>
  internal static ClickAnswer Raise(StructureClick click) {
    ItemSlot? held = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (
      held?.Itemstack?.Collectible is not { } item
      || item is not (ItemBand or ItemHoop)
      || CapClick.Head(
        click.World,
        click.PrincipalSelection.Position,
        click.ClickedCell
      )
        is not { Block: BlockShaftTop top } part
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
    CourseAnswer answer = top.TakesCourse(
      part,
      CourseIrons.Of(item),
      click.Player
    );
    if (answer.Refusal is { } refusal)
      return
        refusal == CellClaims.Code
        && CellClaims.Refuse(click.World, click.Player, part.CourseToLay)
        ? ClickAnswer.Taken
        : ClickAnswer.Refused(refusal);
    if (!OffHandHammer.Held(click.Player.Entity, creative))
      return ClickAnswer.Refused(
        item is ItemHoop ? ItemHoop.NoHammerCode : ItemBand.NoHammerCode
      );
    string? brick = null;
    if (!creative) {
      brick = PartIronClick.PayingBrick(click.Player, answer);
      if (brick == null)
        return ClickAnswer.Refused(
          "iiex-cupola-coursebrick",
          answer.Bricks,
          ItemName(click.World, answer.BrickCode ?? PartBrick.Default),
          answer.Mortar
        );
    }
    if (click.World.Side == EnumAppSide.Server) {
      part.RaiseCourse(brick);
      if (brick != null) {
        held.TakeOut(1);
        PartIronClick.Pay(click.Player, answer, brick);
      }
      held.MarkDirty();
    }
    return ClickAnswer.Taken;
  }

  private static string ItemName(IWorldAccessor world, string code) =>
    world.GetItem(new AssetLocation(code)) is { } item
      ? new ItemStack(item).GetName()
      : Lang.Get(code);

  /// <summary>The block info line on a cell of the part: what a further course costs on the head, or what a hoop on
  /// a bare chimney course costs besides itself.</summary>
  /// <returns>The line, localised; null where the part takes no course now, or the iron alone pays.</returns>
  internal static string? Info(
    BlockEntityTunnelDoor part,
    BlockPos cell,
    IPlayer? player
  ) {
    if (part.Block is not BlockShaftTop top)
      return null;
    foreach (CourseIron iron in Offered) {
      if (part.IronAt(cell) == CourseIron.None) {
        CourseAnswer hooping = part.Asks(cell, iron);
        if (hooping.Refusal == null && PartIronClick.Costs(hooping))
          return Line(IiexLang.TunneldoorHoopcourse, hooping, iron);
      }
      if (!top.IsHead(part, cell))
        continue;
      CourseAnswer raising = top.TakesCourse(part, iron, player);
      if (raising.Refusal == null)
        return Line(IiexLang.TunneldoorNextcourse, raising, iron);
    }
    return null;

    string Line(string key, CourseAnswer cost, CourseIron iron) =>
      Lang.Get(
        key,
        $"{cost.Bricks}x {(cost.BrickCode is { } brick ? ItemName(part.Api.World, brick) : Lang.Get(IiexLang.TunneldoorAnybrick))}",
        $"{cost.Mortar}x {ItemName(part.Api.World, PartIronClick.MortarCode)}",
        $"1x {ItemName(part.Api.World, CourseIrons.ItemCode(iron)!)}"
      );
  }

  // The irons a chimney course may be raised or bound with.
  private static readonly CourseIron[] Offered =
  [
    CourseIron.ThinHoop,
    CourseIron.SmallBand,
  ];

  /// <summary>The hint on a cell of the head: the iron a further course takes.</summary>
  /// <returns>Empty off the head and where the part takes no course now.</returns>
  internal static WorldInteraction[] Help(
    IWorldAccessor world,
    BlockPos principal,
    BlockPos cell,
    IPlayer? player
  ) {
    if (
      CapClick.Head(world, principal, cell)
      is not { Block: BlockShaftTop top } part
    )
      return [];
    foreach (CourseIron iron in Offered)
      if (
        top.TakesCourse(part, iron, player).Refusal == null
        && world.GetItem(new AssetLocation(CourseIrons.ItemCode(iron)!))
          is { } item
      )
        return
        [
          new WorldInteraction
          {
            ActionLangCode = "iiex:blockhelp-cupolatop-raisecourse",
            MouseButton = EnumMouseButton.Right,
            Itemstacks = [new ItemStack(item)],
          },
        ];
    return [];
  }
}
