using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>
/// A wrought hoop, driven with a hammer in the off hand: hoops the outline of a rectangle course, or the eight cells of an owner's ring.
/// Round a cold blast furnace a course is the cells its layout draws at that height, and no brick beside them.
/// An outward lined side takes it and keeps the lining. Doors and passthroughs stay; a part with course iron answers for its cells, see <see cref="ICourseIron"/>.
/// </summary>
[ItemRegister]
public class ItemHoop : Item {
  /// <summary>The refusal code for a course that is no rectangle of 2 x 2 or more, or is wider than <see cref="BrickCourse.Reach"/>, resolved through <c>placefailure-</c>.</summary>
  public const string NothingToHoopCode = "iiex-hoopnothing";

  /// <summary>The refusal code for a course whose outline is hooped already, resolved through <c>placefailure-</c>.</summary>
  public const string AlreadyHoopedCode = "iiex-hoopdone";

  /// <summary>The refusal code for an off hand that holds no hammer, resolved through <c>placefailure-</c>.</summary>
  public const string NoHammerCode = "iiex-hoopnohammer";

  /// <summary>The refusal code for an empty hand, resolved through <c>placefailure-</c>.</summary>
  public const string TooFewCode = "iiex-hooptoofew";

  /// <summary>Whether this is the thin hoop, which makes the thin hooped kinds.</summary>
  public bool Thin => Code.Path == HoopItemDefinitions.ThinCode;

  private readonly record struct Plan(
    List<(BlockPos Pos, Block Hooped)> Picked,
    List<(
      ICourseIron Part,
      BlockPos Cell,
      IReadOnlyList<BlockPos> Course
    )> Parts,
    List<BlockPos> Refuse,
    string FailureCode
  ) {
    /// <summary>The cells of the course the plan is for.</summary>
    public IReadOnlyList<BlockPos> Course { get; init; } = [];
  }

  private static bool IsFitting(IBlockAccessor blocks, BlockPos pos) =>
    BlockHoopedBrick.IsDoorCell(blocks, pos);

  private static bool IsCourseBrick(IBlockAccessor blocks, BlockPos pos) =>
    BlockHoopedBrick.BrickAt(blocks, pos) != null
    || blocks.GetBlock(pos)
      is BlockBandedBrick {
        Kind: BandedBrick.Lined or BandedBrick.LinedCorner,
      };

  private static bool IsClickable(IBlockAccessor blocks, BlockPos pos) =>
    IsCourseBrick(blocks, pos) || CourseIrons.At(blocks, pos) != null;

  private static Plan Plot(IWorldAccessor world, BlockPos pos, bool thin) {
    IBlockAccessor blocks = world.BlockAccessor;
    CourseIron iron = thin ? CourseIron.ThinHoop : CourseIron.Hoop;
    if (CourseRing.Owned(blocks, pos) is { } ring) {
      CourseIroning.Plan ringed = CourseIroning.Plot(world, ring, pos, iron);
      if (ringed.Refusal is { } refused)
        return new([], [], ringed.Bricks, refused);
      return ringed.Swaps.Count == 0 && ringed.Parts.Count == 0
        ? new([], [], [], AlreadyHoopedCode)
        : new(ringed.Swaps, ringed.Parts, [], "") { Course = ringed.Bricks };
    }
    if (CourseIrons.At(blocks, pos)?.Asks(pos, iron).Refusal is { } held)
      return new([], [], [pos], held);
    if (CourseIrons.At(blocks, pos) is { } own && PartIronClick.IsCupola(own))
      return PartIronClick.Costs(own.Asks(pos, iron))
        ? new([], [], [], NothingToHoopCode)
        : new([], [(own, pos, own.Course(pos))], [], "");
    if (CourseRing.FreeRefusal(world, pos, iron) is { } joined)
      return new([], [], joined.Course, joined.Code);
    List<BlockPos>? course = FurnaceCourse.ForIron(
      blocks,
      pos,
      p =>
        IsCourseBrick(blocks, p) || BlockHoopedBrick.IsFittingCell(blocks, p),
      foreign =>
        BlockHoopedBrick.CourseOf(
          blocks,
          pos,
          p => IsCourseBrick(blocks, p),
          foreign
        )
    );
    List<BlockPos>? outline =
      course == null
        ? null
        : BrickCourse.Outline(course, p => IsFitting(blocks, p));
    if (outline == null)
      return new(
        [],
        [],
        course == null ? [pos] : BrickCourse.Breaks(course),
        NothingToHoopCode
      );
    List<BlockPos> clinker =
    [
      .. course!.Where(p =>
        blocks.GetBlock(p)
          is BlockBandedBrick { Kind: BandedBrick.Lined, Brick: "clinkerrough" }
      ),
    ];
    if (clinker.Count > 0)
      return new([], [], clinker, CourseIroning.ClinkerCode);
    CourseRect rect = new(
      outline.Min(p => p.X),
      outline.Min(p => p.Z),
      outline.Max(p => p.X),
      outline.Max(p => p.Z)
    );
    List<(BlockPos Pos, Block Hooped)> picked = [];
    List<(
      ICourseIron Part,
      BlockPos Cell,
      IReadOnlyList<BlockPos> Course
    )> parts = [];
    foreach (BlockPos at in outline) {
      if (CourseIrons.At(blocks, at) is { } part) {
        if (
          !parts.Any(p => p.Course.Contains(at))
          && part.Asks(at, iron).Refusal == null
        )
          parts.Add((part, at, part.Course(at)));
        continue;
      }
      if (BlockHoopedBrick.IsFittingCell(blocks, at))
        continue;
      Block current = blocks.GetBlock(at);
      if (current is BlockBandedBrick { Kind: not BandedBrick.Plain } lined) {
        if (
          lined.Kind == BandedBrick.Lined
          && BlockHoopedBrick.IsOpen(
            blocks,
            at.AddCopy(CourseIroning.Lettered(lined)),
            rect
          )
          && CourseIroning.LinedFace(world, lined, true) is { } faced
        )
          picked.Add((at, faced));
        continue;
      }
      if (
        current is BlockHoopedBrick hooped
        && (
          HoopedBrick.IsThin(hooped.Kind) != thin
          || !HoopedBrick.IsPicked(hooped.Kind)
        )
      )
        continue;
      (string kind, string side) = BlockHoopedBrick.Pick(
        blocks,
        at,
        thin,
        rect
      );
      Block next = world.GetBlock(
        new AssetLocation(
          HoopedBrick.Code(kind, BlockHoopedBrick.BrickAt(blocks, at)!, side)
        )
      );
      if (next.BlockId == current.BlockId)
        continue;
      picked.Add((at, next));
    }
    if (picked.Count == 0 && parts.Count == 0)
      return new([], [], [], AlreadyHoopedCode);
    return new(picked, parts, [], "") { Course = course! };
  }

  /// <summary>The cells a click on the brick at <paramref name="pos"/> would hoop, and for a refused course the bricks that break its outline.</summary>
  /// <param name="thin">Whether the hoop makes the thin hooped kinds.</param>
  /// <returns>The cells the hoop changes, empty when the click is refused; the bricks that stop the course short of a rectangle outline (the clicked brick for a course wider than <see cref="BrickCourse.Reach"/>), the rough clinker that refuses the course, the ring or part cell its owner or part refuses, empty otherwise or when the selected block is no brick.</returns>
  public static (
    IReadOnlyList<BlockPos> Change,
    IReadOnlyList<BlockPos> Refuse
  ) Preview(IWorldAccessor world, BlockPos pos, bool thin) {
    if (!IsClickable(world.BlockAccessor, pos))
      return ([], []);
    if (
      CourseIrons.At(world.BlockAccessor, pos) is { } part
      && part.Asks(pos, thin ? CourseIron.ThinHoop : CourseIron.Hoop)
        is { Refusal: null } answer
      && PartIronClick.Costs(answer)
    )
      return (part.Course(pos), []);
    Plan plan = Plot(world, pos, thin);
    return (
      plan.FailureCode == ""
        ?
        [
          .. plan.Picked.Select(c => c.Pos),
          .. plan.Parts.SelectMany(p => p.Course),
        ]
        : [],
      plan.Refuse
    );
  }

  /// <summary>Hoops the course holding the brick at <paramref name="blockSel"/>, paying one hoop from <paramref name="slot"/> unless <paramref name="free"/> or the course wears that hoop already.</summary>
  /// <param name="thin">Whether the hoop makes the thin hooped kinds.</param>
  /// <param name="hammered">Whether the player holds the hammer, see <see cref="OffHandHammer.Held"/>; a course that would be hooped is refused without it.</param>
  /// <param name="failureCode">Set to the refusal code (an owner's or a part's own where it refused) when the course cannot be hooped, no hammer is held or the hand is empty; empty otherwise.</param>
  /// <returns>True when the course was hooped; false when the selected block is no brick of the course or part that carries course iron, or was refused.</returns>
  public static bool TryHoop(
    IWorldAccessor world,
    ItemSlot slot,
    BlockSelection blockSel,
    bool thin,
    bool free,
    bool hammered,
    out string failureCode
  ) {
    failureCode = "";
    IBlockAccessor blocks = world.BlockAccessor;
    BlockPos pos = blockSel.Position;
    if (!IsClickable(blocks, pos))
      return false;
    Plan plan = Plot(world, pos, thin);
    if (plan.FailureCode != "") {
      failureCode = plan.FailureCode;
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
    CourseIron iron = thin ? CourseIron.ThinHoop : CourseIron.Hoop;
    PaidIron.Lay(
      world,
      slot,
      pos,
      iron,
      [
        .. plan
          .Course.Concat(plan.Picked.Select(c => c.Pos))
          .Concat(plan.Parts.SelectMany(p => p.Course))
          .Distinct(),
      ],
      free,
      () => {
        foreach ((BlockPos at, Block hooped) in plan.Picked) {
          blocks.ExchangeBlock(hooped.BlockId, at);
          blocks.MarkBlockDirty(at);
        }
        foreach ((ICourseIron part, BlockPos cell, _) in plan.Parts)
          part.Set(cell, iron);
        CourseJoins.Draw(world, pos);
        CourseRing.Changed(world, pos);
      }
    );
    slot.MarkDirty();
    return true;
  }

  /// <summary>The clicked cell and every cell of the course a hoop there would ring; the clicked cell alone where the
  /// hoop is refused.</summary>
  internal static IEnumerable<BlockPos> Changed(
    IWorldAccessor world,
    BlockPos pos,
    bool thin
  ) {
    if (!IsClickable(world.BlockAccessor, pos))
      return [pos];
    Plan plan = Plot(world, pos, thin);
    return
    [
      pos,
      .. plan.Course,
      .. plan.Picked.Select(p => p.Pos),
      .. plan.Parts.Select(p => p.Cell),
    ];
  }

  private ExCoursePreview? _preview;

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    if (api is ICoreClientAPI capi)
      _preview = new ExCoursePreview(capi, "iiex:hoop-preview-" + Code.Path);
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
      sel => Preview(byEntity.World, sel.Position, Thin)
    );
  }

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handling
  ) {
    if (
      blockSel == null
      || CourseIrons.At(byEntity.World.BlockAccessor, blockSel.Position) != null
    ) {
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
        Changed(byEntity.World, blockSel.Position, Thin)
      )
    ) {
      handling = EnumHandHandling.PreventDefault;
      return;
    }
    bool free = player?.WorldData.CurrentGameMode == EnumGameMode.Creative;
    if (
      TryHoop(
        byEntity.World,
        slot,
        blockSel,
        Thin,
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
    }
  }
}
