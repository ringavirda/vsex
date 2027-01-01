using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using IronIndustryExpanded.Networks.Pipes.Segments;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>
/// The crowbar's verb on a hooped or banded brick or a part cell carrying course iron: the course goes back
/// bare, a lined brick keeping its lining, and each kind of iron it wore goes to the player once.
/// </summary>
public static class BrickUnhoop {
  /// <summary>The cells a crowbar click on the cell at <paramref name="pos"/> would turn back.</summary>
  /// <returns>On a shaft top, every cell of the clicked course that wears an iron; on an ironed cell of the cupola's hearth part, that cell, which stands for its course. Elsewhere every cell that wears an iron and every plain banded brick of the ring holding <paramref name="pos"/>, see <see cref="CourseRing.At"/>. Off a ring, of the clicked cell's course: round a cold blast furnace the cells its layout draws at that height, elsewhere the bricks beside each other, the course passing its fittings as <see cref="BlockHoopedBrick.CourseOf"/>: the hooped bricks of the clicked hoop's width, or else the banded bricks, plain ones too, and banded passthroughs; with them the part cells that carry any iron. Empty when the block at <paramref name="pos"/> is none of these or the course is wider than <see cref="BrickCourse.Reach"/>.</returns>
  public static IReadOnlyList<BlockPos> Cells(
    IBlockAccessor blocks,
    BlockPos pos
  ) {
    if (!IsCourseCell(blocks, pos))
      return [];
    if (CourseIrons.At(blocks, pos) is BlockEntityTunnelDoor top)
      return
      [
        .. top.Course(pos).Where(p => Worn(blocks, p) != CourseIron.None),
      ];
    if (CourseIrons.At(blocks, pos) is BlockEntityCupolaFurnace)
      return [pos];
    CourseRing? ring = CourseRing.Owned(blocks, pos);
    if (ring == null && FurnaceCourse.Drawn(blocks, pos) == null)
      ring = CourseRing.At(blocks, pos);
    if (ring != null)
      return Ironed(
        blocks,
        [
          .. ring.Cells(pos.Y)
            .Where(p =>
              IsPlain(blocks, p) || Worn(blocks, p) != CourseIron.None
            ),
        ]
      );
    List<BlockPos>? course = FurnaceCourse.ForIron(
      blocks,
      pos,
      _ => true,
      foreign =>
        BlockHoopedBrick.CourseOf(
          blocks,
          pos,
          p => IsCourseBrick(blocks.GetBlock(p)),
          foreign
        )
    );
    if (course == null)
      return [];
    CourseIron clicked = Worn(blocks, pos);
    bool hooped = clicked is CourseIron.Hoop or CourseIron.ThinHoop;
    return Ironed(
      blocks,
      [
        .. course.Where(p =>
        {
          CourseIron worn = Worn(blocks, p);
          if (IsPlain(blocks, p))
            return !hooped;
          return worn != CourseIron.None
            && (
              CourseIrons.At(blocks, p) != null
              || (
                hooped
                  ? worn == clicked
                  : worn is CourseIron.Band or CourseIron.SmallBand
              )
            );
        }),
      ]
    );
  }

  // Plain banded bricks alone hold no band: the trowel lays them unpaid on a lining corner.
  private static IReadOnlyList<BlockPos> Ironed(
    IBlockAccessor blocks,
    List<BlockPos> cells
  ) => cells.All(p => IsPlain(blocks, p)) ? [] : cells;

  /// <summary>Whether a cell of the course holding <paramref name="pos"/> wears the band.</summary>
  /// <param name="others">Whether the cell at <paramref name="pos"/> itself is left out.</param>
  internal static bool WearsBand(
    IBlockAccessor blocks,
    BlockPos pos,
    bool others = false
  ) =>
    Cells(blocks, pos)
      .Any(p =>
        Worn(blocks, p) == CourseIron.Band && !(others && p.Equals(pos))
      );

  /// <summary>Whether the brick at <paramref name="pos"/> is a plain banded brick, which shows no strap.</summary>
  internal static bool IsPlain(IBlockAccessor blocks, BlockPos pos) =>
    blocks.GetBlock(pos) is BlockBandedBrick { Kind: BandedBrick.Plain };

  private static bool IsCourseBrick(Block block) =>
    block is BlockHoopedBrick or BlockBandedBrick;

  // A lined brick with no iron of its own answers for no course, though it touches one.
  private static bool IsCourseCell(IBlockAccessor blocks, BlockPos pos) =>
    Worn(blocks, pos) != CourseIron.None
    || blocks.GetBlock(pos) is var block
      && IsCourseBrick(block)
      && block
        is not BlockBandedBrick {
          Kind: BandedBrick.Lined
            or BandedBrick.LinedCorner
            or BandedBrick.LinedTop,
        };

  /// <summary>The iron the brick or part cell at <paramref name="pos"/> wears.</summary>
  internal static CourseIron Worn(IBlockAccessor blocks, BlockPos pos) {
    if (CourseIrons.At(blocks, pos) is { } part)
      return part.IronAt(pos);
    return blocks.GetBlock(pos) switch {
      BlockHoopedBrick hooped => HoopedBrick.IsThin(hooped.Kind)
        ? CourseIron.ThinHoop
        : CourseIron.Hoop,
      BlockBandedBrick banded when BandedBrick.IsThin(banded.Kind) =>
        CourseIron.SmallBand,
      BlockBandedBrick { Kind: BandedBrick.Plain } => CourseIron.None,
      BlockBandedBrick banded => BandedBrick.IsPicked(banded.Kind)
      || banded.Kind == BandedBrick.LinedFace
        ? CourseIron.Band
        : CourseIron.None,
      { } block when BandedPassthrough.PlainOf(block) != null =>
        CourseIron.Band,
      _ => CourseIron.None,
    };
  }

  /// <summary>Exchanges the hooped or banded brick or banded passthrough at <paramref name="at"/> for its bare
  /// block, a lined one keeping its lining; no iron is given.</summary>
  /// <returns>False when the block there is none of these or its bare block does not exist.</returns>
  internal static bool Bare(IWorldAccessor world, BlockPos at) {
    Block block = world.BlockAccessor.GetBlock(at);
    string? plain = block switch {
      BlockHoopedBrick { Kind: HoopedBrick.LinedFace } hooped =>
        BandedBrick.Code(
          BandedBrick.Lined,
          hooped.Brick,
          hooped.LastCodePart()
        ),
      BlockBandedBrick { Kind: BandedBrick.LinedFace } banded =>
        BandedBrick.Code(
          BandedBrick.Lined,
          banded.Brick,
          banded.LastCodePart()
        ),
      BlockHoopedBrick hooped => BandedBrick.PlacedCode(hooped.Brick),
      BlockBandedBrick banded => BandedBrick.PlacedCode(banded.Brick),
      _ => BandedPassthrough.PlainOf(block)?.ToString(),
    };
    Block? next =
      plain == null ? null : world.GetBlock(new AssetLocation(plain));
    if (next == null)
      return false;
    world.BlockAccessor.ExchangeBlock(next.BlockId, at);
    world.BlockAccessor.MarkBlockDirty(at);
    return true;
  }

  /// <summary>Claims a crowbar click on a hooped or banded brick when the player may build or break there and <see cref="Cells"/> finds something to turn back.</summary>
  public static bool Start(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    CrowbarHold.Claim(world, byPlayer, blockSel)
    && Cells(world.BlockAccessor, blockSel.Position) is { Count: > 0 } cells
    && MayChange(world, byPlayer, cells);

  /// <summary>Whether the land claims let <paramref name="player"/> build at every one of <paramref name="cells"/>, and at
  /// the whole course of a part that carries one of them; the game tells him of the first that does not.</summary>
  internal static bool MayChange(
    IWorldAccessor world,
    IPlayer player,
    IEnumerable<BlockPos> cells
  ) =>
    cells
      .SelectMany(cell =>
        (IEnumerable<BlockPos>)
          [
            cell,
            .. CourseIrons.At(world.BlockAccessor, cell)?.Course(cell) ?? [],
          ]
      )
      .Distinct()
      .All(cell =>
        world.Claims.TryAccess(player, cell, EnumBlockAccessFlags.BuildOrBreak)
      );

  /// <summary>Whether the crowbar hold on a brick goes on, see <see cref="CrowbarHold.Holding"/>; it ends at once when <see cref="Cells"/> finds nothing to turn back.</summary>
  public static bool Step(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    CrowbarHold.Holding(secondsUsed, byPlayer)
    && Cells(world.BlockAccessor, blockSel.Position).Count > 0;

  /// <summary>Ends the hold: after more than half a second, or at once in creative mode, turns the course back through <see cref="TryUnhoop"/>.</summary>
  public static void Stop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (
      CrowbarHold.Claim(world, byPlayer, blockSel)
      && CrowbarHold.Released(secondsUsed, byPlayer)
      && MayChange(
        world,
        byPlayer,
        Cells(world.BlockAccessor, blockSel.Position)
      )
    )
      TryUnhoop(world, byPlayer, blockSel.Position);
  }

  /// <summary>The crowbar interaction hint for the brick at <paramref name="pos"/>.</summary>
  /// <returns>One interaction naming the hoop or the band; empty when <see cref="Cells"/> finds nothing to turn back.</returns>
  public static WorldInteraction[] Help(IWorldAccessor world, BlockPos pos) =>
    Cells(world.BlockAccessor, pos).Count == 0
      ? []
      :
      [
        CrowbarHold.Help(
          world,
          Worn(world.BlockAccessor, pos)
            is CourseIron.Hoop
              or CourseIron.ThinHoop
            ? "iiex:blockhelp-hoopedbrick-unhoop"
            : "iiex:blockhelp-bandedbrick-unband"
        ),
      ];

  /// <summary>Turns the course holding the brick at <paramref name="pos"/> back to plain bricks, a lined and ironed brick to its lined kind; server only.</summary>
  /// <remarks>What a part's course cost besides its iron (<see cref="ICourseIron.Returns"/>) and one of each kind of iron the cells wore goes to the inventory, or drops at the brick when it is full, and the crowbar in the active slot loses one durability; neither happens in creative mode. The iron's break sound plays at the brick.</remarks>
  /// <returns>True when a course was turned back; false for a client, a cell that carries no iron, a course with nothing to turn or whose plain bricks do not exist, or a course a part keeps its iron on, see <see cref="ICourseIron.KeepsIron"/>, whose refusal is sent to the player.</returns>
  public static bool TryUnhoop(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos
  ) {
    if (world.Side != EnumAppSide.Server)
      return false;
    IBlockAccessor blocks = world.BlockAccessor;
    IReadOnlyList<BlockPos> cells = Cells(blocks, pos);
    if (cells.Count == 0)
      return false;
    foreach (BlockPos at in cells)
      if (CourseIrons.At(blocks, at)?.KeepsIron(at) is { } kept) {
        (byPlayer as IServerPlayer)?.SendIngameError(
          kept,
          Lang.Get("placefailure-" + kept)
        );
        return false;
      }
    List<CourseIron> irons =
    [
      .. cells
        .Select(p => Worn(blocks, p))
        .Where(iron => iron != CourseIron.None)
        .Distinct(),
    ];
    IReadOnlyList<(string Code, int Count)> paid =
      CourseIrons.At(blocks, cells[0])?.Returns(cells[0]) ?? [];
    bool exchanged = false;
    foreach (BlockPos at in cells) {
      if (CourseIrons.At(blocks, at) is { } part) {
        part.Set(at, CourseIron.None);
        exchanged = true;
        continue;
      }
      exchanged |= Bare(world, at);
    }
    if (!exchanged)
      return false;
    foreach (BlockPos at in cells)
      blocks.TriggerNeighbourBlockUpdate(at);
    CourseJoins.Draw(world, pos);
    CourseRing.Changed(world, pos);
    CrowbarHold.PlayBreak(world, pos, ExSounds.MetalBreak);
    if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative) {
      foreach (
        (string code, int count) in irons
          .Select(iron => (CourseIrons.ItemCode(iron)!, 1))
          .Concat(paid)
      ) {
        if (world.GetItem(new AssetLocation(code)) is not { } item)
          continue;
        ItemStack stack = new(item, count);
        world.GiveOrDrop(byPlayer, stack, pos.ToVec3d().Add(0.5, 0.6, 0.5));
      }
      ItemSlot? slot = byPlayer.InventoryManager.ActiveHotbarSlot;
      slot?.Itemstack?.Collectible.DamageItem(world, byPlayer.Entity, slot, 1);
    }
    return true;
  }
}
