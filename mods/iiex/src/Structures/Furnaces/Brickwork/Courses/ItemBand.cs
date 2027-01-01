using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using IronIndustryExpanded.Networks.Pipes.Segments;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>
/// A wrought band: straps the outer faces of a brick course, or the eight cells of a ring by their place; the small band takes a ring only.
/// Round a cold blast furnace and in a smoke stack's base a course is the cells the layout draws at that height, and no brick beside them.
/// An open lined side takes it and keeps the lining. A lone brick is refused; a part with course iron answers for its cells, see <see cref="ICourseIron"/>.
/// </summary>
[ItemRegister]
public class ItemBand : Item {
  /// <summary>The refusal code for a lone brick, a course wider than <see cref="BrickCourse.Reach"/>, or a course with no brick showing a face outside, resolved through <c>placefailure-</c>.</summary>
  public const string NothingToBandCode = "iiex-bandnothing";

  /// <summary>The refusal code for an off hand that holds no hammer, resolved through <c>placefailure-</c>.</summary>
  public const string NoHammerCode = "iiex-bandnohammer";

  /// <summary>The refusal code for an empty hand, resolved through <c>placefailure-</c>.</summary>
  public const string TooFewCode = "iiex-bandtoofew";

  /// <summary>The refusal code for a small band off a ring, resolved through <c>placefailure-</c>.</summary>
  public const string SmallOffRingCode = "iiex-bandsmall";

  private sealed record Plan(
    List<(BlockPos Pos, Block Banded)> Picked,
    List<(BlockPos Pos, Block Banded)> Passthroughs,
    List<(
      ICourseIron Part,
      BlockPos Cell,
      IReadOnlyList<BlockPos> Course
    )> Parts
  ) {
    public string? Refusal { get; set; }

    public bool Changes => Picked.Count > 0 || Parts.Count > 0;
  }

  private static Plan Plot(
    IWorldAccessor world,
    BlockPos pos,
    bool small,
    out List<BlockPos>? course
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    bool ownCourse =
      CourseIrons.At(blocks, pos)
      is BlockEntityTunnelDoor
        or BlockEntityCupolaFurnace;
    CourseRing? ring = ownCourse ? null : CourseRing.Owned(blocks, pos);
    List<BlockPos>? drawn =
      ownCourse || ring != null ? null : FurnaceCourse.Drawn(blocks, pos);
    if (small && !ownCourse && drawn == null)
      ring ??= CourseRing.At(blocks, pos);
    if (ring != null) {
      CourseIroning.Plan ringed = CourseIroning.Plot(
        world,
        ring,
        pos,
        small ? CourseIron.SmallBand : CourseIron.Band
      );
      course = ringed.Bricks;
      return new(ringed.Swaps, [], ringed.Parts) { Refusal = ringed.Refusal };
    }
    if (small || ownCourse) {
      CourseIron iron = small ? CourseIron.SmallBand : CourseIron.Band;
      course = null;
      Plan lone = new([], [], []);
      if (CourseIrons.At(blocks, pos) is not { } held)
        lone.Refusal = SmallOffRingCode;
      else if (
        held.Asks(pos, iron) is var answer
        && (answer.Refusal != null || PartIronClick.Costs(answer))
      )
        lone.Refusal = answer.Refusal ?? NothingToBandCode;
      else {
        course = [.. held.Course(pos)];
        lone.Parts.Add((held, pos, course));
      }
      return lone;
    }
    if (CourseRing.FreeRefusal(world, pos, CourseIron.Band) is { } joined) {
      course = joined.Course;
      return new([], [], []) { Refusal = joined.Code };
    }
    course = FurnaceCourse.ForIron(
      blocks,
      pos,
      p => InCourse(blocks, p),
      foreign => BrickCourse.Find(pos, p => InCourse(blocks, p) && !foreign(p))
    );
    CourseRect? rect =
      SmokeStackCourse.BaseRect(blocks, pos)
      ?? (course == null ? null : BrickCourse.RectOf(course));
    Plan plan = new([], [], []);
    if (course is not { Count: >= 2 })
      return plan;
    foreach (BlockPos at in course) {
      if (CourseIrons.At(blocks, at) is { } part) {
        if (plan.Parts.Any(p => p.Course.Contains(at)))
          continue;
        if (part.Asks(at, CourseIron.Band).Refusal is { } refusal)
          plan.Refusal = refusal;
        else
          plan.Parts.Add((part, at, part.Course(at)));
        continue;
      }
      Block block = blocks.GetBlock(at);
      if (
        BandedPassthrough.BandedOf(
          block,
          BandedPassthrough.SideOf(blocks, at, block, course)
        ) is { } bandedCode
      ) {
        if (world.GetBlock(bandedCode) is { } swapped)
          plan.Passthroughs.Add((at, swapped));
        continue;
      }
      if (block is BlockBandedBrick { Kind: BandedBrick.Lined } lined) {
        if (
          BlockBandedBrick.IsOpen(
            blocks,
            at,
            CourseIroning.Lettered(lined),
            rect
          ) && CourseIroning.LinedFace(world, lined, false) is { } faced
        )
          plan.Picked.Add((at, faced));
        continue;
      }
      string? brick = BandedBrick.BrickOf(BandedBrick.VanillaPath(block));
      if (brick == null)
        continue;
      (string kind, string side) = BlockBandedBrick.Pick(blocks, at, rect);
      if (kind != BandedBrick.Plain)
        plan.Picked.Add(
          (
            at,
            world.GetBlock(
              new AssetLocation(BandedBrick.Code(kind, brick, side))
            )
          )
        );
    }
    if (!plan.Changes)
      plan.Passthroughs.Clear();
    return plan;
  }

  /// <summary>The cells a click on the brick at <paramref name="pos"/> would band, and for a refused course its bricks; a course with no unbanded brick left lists nothing.</summary>
  /// <param name="small">Whether the band is the small one.</param>
  /// <returns>The cells the band changes, the bricks that take a strap, the passthroughs that swap and the cells of the parts it bands; empty when the click is refused. The bricks of the refused course (the clicked brick for a course wider than <see cref="BrickCourse.Reach"/>) when no brick of it would change, empty when the selected block is no brick of the group or part that carries course iron, or the course holds a banded brick or banded part cell, so that what is left of it is inner bricks that take no strap. A small band off a ring lists the clicked cell as refused.</returns>
  public static (
    IReadOnlyList<BlockPos> Change,
    IReadOnlyList<BlockPos> Refuse
  ) Preview(IWorldAccessor world, BlockPos pos, bool small = false) {
    if (!IsClickable(world.BlockAccessor, pos))
      return ([], []);
    if (
      CourseIrons.At(world.BlockAccessor, pos) is { } part
      && part.Asks(pos, small ? CourseIron.SmallBand : CourseIron.Band)
        is { Refusal: null } answer
      && PartIronClick.Costs(answer)
    )
      return (part.Course(pos), []);
    Plan plan = Plot(world, pos, small, out List<BlockPos>? course);
    if (plan.Changes) {
      List<BlockPos> change =
      [
        .. plan.Picked.Select(c => c.Pos),
        .. plan.Passthroughs.Select(c => c.Pos),
      ];
      if (plan.Parts.Count > 0 && course != null)
        change.AddRange(
          course.Where(p => plan.Parts.Any(part => part.Course.Contains(p)))
        );
      return (change, []);
    }
    List<BlockPos> bricks = course is { Count: > 0 } ? course : [pos];
    if (bricks.Any(p => IsBanded(world.BlockAccessor, p)))
      return ([], []);
    return bricks.Any(p =>
      world.BlockAccessor.GetBlock(p) is BlockBandedBrick
      || BandedBrick.BrickOf(world.BlockAccessor.GetBlock(p).Code.Path) != null
      || CourseIrons.At(world.BlockAccessor, p) != null
    )
      ? ([], bricks)
      : ([], []);
  }

  private static bool IsBanded(IBlockAccessor blocks, BlockPos at) =>
    blocks.GetBlock(at)
      is BlockBandedBrick {
        Kind: not (
            BandedBrick.Lined
            or BandedBrick.LinedCorner
            or BandedBrick.LinedTop
          ),
      }
        or BlockHoopedBrick
    || (
      CourseIrons.At(blocks, at) is { } part
      && part.IronAt(at) != CourseIron.None
    );

  /// <summary>Bands the course holding the brick or part cell at <paramref name="blockSel"/>, paying one band from <paramref name="slot"/> unless <paramref name="free"/> or the course wears that band already; the band in the slot says whether it is the small one. The bricks take their straps, the passthroughs of the course swap to their banded form and a part sets the band of the course.</summary>
  /// <param name="hammered">Whether the player holds the hammer, see <see cref="OffHandHammer.Held"/>; a course that would be banded is refused without it.</param>
  /// <param name="failureCode">Set to the refusal code (a part's own where it refused) when the course cannot be banded, no hammer is held or the hand is empty; empty otherwise.</param>
  /// <returns>True when the course was banded; false when the selected block is no brick of the group or part that carries course iron, or was refused.</returns>
  public static bool TryBand(
    IWorldAccessor world,
    ItemSlot slot,
    BlockSelection blockSel,
    bool free,
    bool hammered,
    out string failureCode
  ) {
    failureCode = "";
    IBlockAccessor blocks = world.BlockAccessor;
    BlockPos pos = blockSel.Position;
    if (!IsClickable(blocks, pos))
      return false;
    bool small = slot.Itemstack?.Collectible is ItemBand { IsSmall: true };
    Plan plan = Plot(world, pos, small, out List<BlockPos>? course);
    if (!plan.Changes) {
      failureCode = plan.Refusal ?? NothingToBandCode;
      return false;
    }
    if (!hammered) {
      failureCode = NoHammerCode;
      return false;
    }
    if (!free && slot.StackSize < 1) {
      failureCode = TooFewCode;
      return false;
    }
    PaidIron.Lay(
      world,
      slot,
      pos,
      small ? CourseIron.SmallBand : CourseIron.Band,
      [
        .. (course ?? [])
          .Concat(plan.Picked.Select(c => c.Pos))
          .Concat(plan.Passthroughs.Select(c => c.Pos))
          .Distinct(),
      ],
      free,
      () => {
        foreach (
          (BlockPos at, Block banded) in plan.Picked.Concat(plan.Passthroughs)
        ) {
          blocks.ExchangeBlock(banded.BlockId, at);
          blocks.MarkBlockDirty(at);
        }
        foreach ((ICourseIron part, BlockPos cell, _) in plan.Parts)
          part.Set(cell, CourseIron.Band);
        CourseJoins.Draw(world, pos);
        CourseRing.Changed(world, pos);
      }
    );
    slot.MarkDirty();
    return true;
  }

  /// <summary>Whether this is the small band, which straps a ring only.</summary>
  public bool IsSmall => Code?.Path == BandItemDefinitions.SmallCode;

  /// <summary>The clicked cell and every cell of the course a band there would strap; the clicked cell alone where the
  /// band is refused.</summary>
  internal static IEnumerable<BlockPos> Changed(
    IWorldAccessor world,
    BlockPos pos,
    bool small
  ) {
    if (!IsClickable(world.BlockAccessor, pos))
      return [pos];
    Plan plan = Plot(world, pos, small, out List<BlockPos>? course);
    return plan.Refusal != null
      ? [pos]
      :
      [
        pos,
        .. course ?? [],
        .. plan.Picked.Concat(plan.Passthroughs).Select(p => p.Pos),
        .. plan.Parts.Select(p => p.Cell),
      ];
  }

  private ExCoursePreview? _preview;

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    if (api is ICoreClientAPI capi)
      _preview = new ExCoursePreview(capi, "iiex:band-preview-" + Code.Path);
  }

  public override void OnHeldIdle(ItemSlot slot, EntityAgent byEntity) {
    base.OnHeldIdle(slot, byEntity);
    if (
      _preview == null
      || (byEntity as EntityPlayer)?.Player is not { } player
    )
      return;
    _preview.Drive(
      player,
      this,
      player.CurrentBlockSelection,
      sel => Preview(byEntity.World, sel.Position, IsSmall)
    );
  }

  /// <summary>Whether the cell at <paramref name="pos"/> is of a course a band reads by neighbours: a laid or banded brick, a pipe passthrough or a part that joins the bricks, in no owner's ring.</summary>
  internal static bool InCourse(IBlockAccessor blocks, BlockPos pos) {
    Block block = blocks.GetBlock(pos);
    return (
        block is BlockBandedBrick
        || BandedBrick.BrickOf(block.Code.Path) != null
        || block is BlockPipePassthrough
        || CourseIrons.JoinsBricks(blocks, pos)
      )
      && CourseRing.Owned(blocks, pos) == null;
  }

  private static bool IsClickable(IBlockAccessor blocks, BlockPos pos) {
    Block block = blocks.GetBlock(pos);
    return block is BlockBandedBrick
      || BandedBrick.BrickOf(block.Code.Path) != null
      || CourseIrons.At(blocks, pos) != null;
  }

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handling
  ) {
    if (blockSel == null) {
      base.OnHeldInteractStart(
        slot,
        byEntity,
        blockSel,
        entitySel,
        firstEvent,
        ref handling
      );
      return;
    }
    if (CourseIrons.At(byEntity.World.BlockAccessor, blockSel.Position) != null) {
      base.OnHeldInteractStart(
        slot,
        byEntity,
        blockSel,
        entitySel,
        firstEvent,
        ref handling
      );
      return;
    }
    if (
      IsClickable(byEntity.World.BlockAccessor, blockSel.Position)
      && HeldPress.Repeats(firstEvent, ref handling)
    )
      return;
    IPlayer? player = (byEntity as EntityPlayer)?.Player;
    if (
      player != null
      && !BrickUnhoop.MayChange(
        byEntity.World,
        player,
        Changed(byEntity.World, blockSel.Position, IsSmall)
      )
    ) {
      handling = EnumHandHandling.PreventDefault;
      return;
    }
    bool free = player?.WorldData.CurrentGameMode == EnumGameMode.Creative;
    if (
      TryBand(
        byEntity.World,
        slot,
        blockSel,
        free,
        OffHandHammer.Held(byEntity, free),
        out string failureCode
      )
    ) {
      handling = EnumHandHandling.PreventDefault;
      _preview?.Clear();
    } else if (failureCode != "") {
      handling = EnumHandHandling.PreventDefault;
      (byEntity.World.Api as ICoreClientAPI)?.TriggerIngameError(
        this,
        failureCode,
        Lang.Get("placefailure-" + failureCode)
      );
    } else
      base.OnHeldInteractStart(
        slot,
        byEntity,
        blockSel,
        entitySel,
        firstEvent,
        ref handling
      );
  }
}
