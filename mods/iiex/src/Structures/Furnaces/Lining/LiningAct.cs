using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Helpers;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Lining;

/// <summary>The trowel's act on a <see cref="LiningCourse"/>: one click lines every bare brick of the course,
/// paid from the hotbar and the backpack with refractory brick, lowest tier first, and mortar. A course an
/// <see cref="ILinedPart"/> keeps is lined on the part. A vanilla common
/// brick other than fire brick on a corner of the course becomes its plain banded brick, unpaid.</summary>
internal static class LiningAct {
  /// <summary>The refusal code for a course with a cell that holds no brick the act can line, resolved through
  /// <c>placefailure-</c>.</summary>
  public const string GapCode = "iiex-lining-gap";

  /// <summary>The refusal code for a course with no bare brick, resolved through <c>placefailure-</c>.</summary>
  public const string DoneCode = "iiex-lining-done";

  /// <summary>The refusal code for a level that takes no lining, resolved through <c>placefailure-</c>.</summary>
  public const string NoneCode = "iiex-lining-none";

  /// <summary>The refusal code for too little brick or mortar carried, resolved through <c>placefailure-</c>;
  /// its line takes the course's bricks and mortar.</summary>
  public const string ShortCode = "iiex-lining-short";

  internal const string MortarCode = "game:mortar";

  // Lowest tier first: the order they are paid in.
  internal static readonly string[] BrickCodes =
  [
    "game:refractorybrick-fired-tier1",
    "game:refractorybrick-fired-tier2",
    "game:refractorybrick-fired-tier3",
  ];

  private static readonly AssetLocation LaidSound = new(
    "game:sounds/block/ceramicplace"
  );

  /// <summary>What a click on a course would do.</summary>
  /// <param name="Course">The clicked course.</param>
  /// <param name="Changes">The bare cells and the block each becomes; a cell of a part keeps the block it
  /// holds.</param>
  /// <param name="Gaps">The cells that stop the course being lined.</param>
  /// <param name="Bricks">The refractory bricks <paramref name="Changes"/> costs.</param>
  /// <param name="Mortar">The mortar <paramref name="Changes"/> costs.</param>
  internal sealed record LiningPlan(
    LiningCourse Course,
    IReadOnlyList<(BlockPos Pos, Block Lined)> Changes,
    IReadOnlyList<BlockPos> Gaps,
    int Bricks,
    int Mortar
  );

  /// <summary>What the trowel would do at <paramref name="pos"/>.</summary>
  /// <returns>Null when the click is not the trowel's: no brick and no part with a course there, or a brick of no lining course and no
  /// level that refuses.</returns>
  public static LiningPlan? Plan(IWorldAccessor world, BlockPos pos) {
    IBlockAccessor blocks = world.BlockAccessor;
    LiningCourse? found = IsBrick(blocks.GetBlock(pos))
      ? LiningCourse.At(blocks, pos)
      : LiningCourse.OfPart(blocks, pos);
    if (found is not { } course)
      return null;
    List<(LiningCell Cell, Block Lined)> changes = [];
    List<BlockPos> gaps = [];
    foreach (LiningCell cell in course.Cells) {
      Block block = blocks.GetBlock(cell.Pos);
      if (course.Part is { } part) {
        if (!part.IsLined(course.Y))
          changes.Add((cell, block));
        continue;
      }
      if (LiningCourse.IsLining(block))
        continue;
      if (
        LinedOf(world, cell, block, course.Furnace.TakesHooped) is { } lined
        && Takes(course.Furnace, lined)
      )
        changes.Add((cell, lined));
      else
        gaps.Add(cell.Pos);
    }
    (int bricks, int mortar) =
      changes.Count == 0
        ? (0, 0)
        : course.Furnace.Bill([.. changes.Select(c => c.Cell)]);
    return new LiningPlan(
      course,
      [.. changes.Select(c => (c.Cell.Pos, c.Lined))],
      gaps,
      bricks,
      mortar
    );
  }

  /// <summary>Why <paramref name="player"/> cannot do <paramref name="plan"/>, asked in this order: the level,
  /// a gap, nothing bare, a land claim on a cell to change, too little carried.</summary>
  /// <returns>A refusal code; empty for a land claim, which the game words itself; null when the course can be
  /// lined.</returns>
  public static string? Refusal(
    IWorldAccessor world,
    IPlayer player,
    LiningPlan plan
  ) {
    if (!plan.Course.Takes)
      return NoneCode;
    if (plan.Gaps.Count > 0)
      return plan.Course.Furnace.Refusals + "-gap";
    if (plan.Changes.Count == 0)
      return plan.Course.Furnace.Refusals + "-done";
    if (
      !plan.Changes.All(c =>
        world.Claims.TryAccess(player, c.Pos, EnumBlockAccessFlags.BuildOrBreak)
      )
    )
      return "";
    return Affords(player, plan) ? null : ShortCode;
  }

  /// <summary>The line a refusal shows.</summary>
  /// <param name="code">A refusal code of this class.</param>
  /// <param name="plan">The refused plan.</param>
  public static string Line(string code, LiningPlan plan) =>
    Lang.Get("placefailure-" + code, plan.Bricks, plan.Mortar);

  /// <summary>Lines the course at <paramref name="pos"/>; server only. In survival it takes the course's brick
  /// and mortar from <paramref name="player"/> and one durability from the tool in the active slot.</summary>
  /// <param name="failure">Set to <see cref="Refusal"/>'s code when the course was refused; empty
  /// otherwise.</param>
  /// <returns>True when the course was lined; false with nothing changed or taken otherwise.</returns>
  public static bool TryLine(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos,
    out string failure
  ) {
    failure = "";
    if (world.Side != EnumAppSide.Server || Plan(world, pos) is not { } plan)
      return false;
    if (Refusal(world, player, plan) is { } refusal) {
      failure = refusal;
      return false;
    }
    List<(BlockPos Pos, Block? Plain)> corners = Corners(world, player, plan);
    if (plan.Course.Part is { } part)
      part.Line(plan.Course.Y);
    else
      foreach ((BlockPos at, Block lined) in plan.Changes)
        Put(world, at, lined);
    foreach ((BlockPos at, Block? plain) in corners)
      if (plain != null)
        Put(world, at, plain);
    if (!IsFree(player)) {
      Pay(player, plan);
      ItemSlot? slot = player.InventoryManager.ActiveHotbarSlot;
      slot?.Itemstack?.Collectible.DamageItem(world, player.Entity, slot, 1);
    }
    ExSounds.Play(world.Api, pos, LaidSound);
    return true;
  }

  /// <summary>Turns a vanilla brick on a lining corner that both linings beside it stand on into its plain banded
  /// brick, as <see cref="TryLine"/> does; server only. Asks no land claim.</summary>
  /// <param name="pos">Any cell; nothing happens off a corner a hearth claims, see
  /// <see cref="LiningCourse.CornerAt"/>.</param>
  public static void CloseCorner(IWorldAccessor world, BlockPos pos) {
    if (
      world.Side != EnumAppSide.Server
      || LiningCourse.CornerAt(world.Side, pos) is not var (first, second)
    )
      return;
    IBlockAccessor blocks = world.BlockAccessor;
    if (
      LiningCourse.IsLining(blocks.GetBlock(pos.AddCopy(first)))
      && LiningCourse.IsLining(blocks.GetBlock(pos.AddCopy(second)))
      && PlainOf(world, blocks.GetBlock(pos)) is { } plain
    )
      Put(world, pos, plain);
  }

  /// <summary>The cells to tint for <paramref name="player"/> aiming at <paramref name="pos"/>.</summary>
  /// <returns>The bare cells and the corners the click would close as change; with a gap or too little carried,
  /// those and the gaps as refused instead. Both empty when nothing is bare and no cell is a gap, or the click is
  /// not the trowel's.</returns>
  public static (
    IReadOnlyList<BlockPos> Change,
    IReadOnlyList<BlockPos> Refuse
  ) Preview(IWorldAccessor world, IPlayer player, BlockPos pos) {
    if (Plan(world, pos) is not { } plan)
      return ([], []);
    List<BlockPos> tinted =
    [
      .. plan.Changes.Select(c => c.Pos),
      .. Corners(world, player, plan).Select(c => c.Pos),
    ];
    if (plan.Gaps.Count > 0)
      return ([], [.. tinted, .. plan.Gaps]);
    return Affords(player, plan) ? (tinted, []) : ([], tinted);
  }

  // The corners of the course the plan closes; Plain is null where the brick there is drawn closed as it is.
  private static List<(BlockPos Pos, Block? Plain)> Corners(
    IWorldAccessor world,
    IPlayer player,
    LiningPlan plan
  ) {
    List<(BlockPos Pos, Block? Plain)> corners = [];
    if (plan.Changes.Count == 0)
      return corners;
    IBlockAccessor blocks = world.BlockAccessor;
    HashSet<BlockPos> changed = [.. plan.Changes.Select(c => c.Pos)];
    // A foot is one course over two levels.
    HashSet<BlockPos> course = [.. plan.Course.Cells.Select(c => c.Pos)];
    bool Stands(BlockPos at) => LiningCourse.IsLining(blocks.GetBlock(at));
    foreach (
      (Vec3i at, BlockFacing first, BlockFacing second) in plan.Course
        .Furnace
        .Corners
    ) {
      BlockPos pos = plan.Course.Hearth.AddCopy(at.X, at.Y, at.Z);
      BlockPos a = pos.AddCopy(first);
      BlockPos b = pos.AddCopy(second);
      if (!course.Contains(a) && !course.Contains(b))
        continue;
      if (!(Stands(a) || changed.Contains(a)))
        continue;
      if (!(Stands(b) || changed.Contains(b)))
        continue;
      Block block = blocks.GetBlock(pos);
      if (PlainOf(world, block) is { } plain) {
        if (
          world.Claims.TestAccess(
            player,
            pos,
            EnumBlockAccessFlags.BuildOrBreak
          ) == EnumWorldAccessResponse.Granted
        )
          corners.Add((pos, plain));
      } else if (IsDrawnClosed(block) && !(Stands(a) && Stands(b)))
        corners.Add((pos, null));
    }
    return corners;
  }

  // The plain banded brick a vanilla brick on a corner becomes; null where it keeps its brick.
  private static Block? PlainOf(IWorldAccessor world, Block block) =>
    BandedBrick.BrickOf(block.Code.Path) is { } brick
    && brick != "fire"
    && BandedBrick.CommonBricks.Contains(brick)
      ? world.GetBlock(
        new AssetLocation(BandedBrick.Code(BandedBrick.Plain, brick, "n"))
      )
      : null;

  // The banded and hooped bricks LiningCornerMesh closes.
  private static bool IsDrawnClosed(Block block) =>
    block switch {
      BlockBandedBrick banded => !BandedBrick.IsLined(banded.Kind)
        && !BandedBrick.RefractoryBricks.Contains(banded.Brick),
      BlockHoopedBrick hooped => hooped.Kind != HoopedBrick.LinedFace
        && !BandedBrick.RefractoryBricks.Contains(hooped.Brick),
      _ => false,
    };

  private static void Put(IWorldAccessor world, BlockPos pos, Block block) {
    world.BlockAccessor.ExchangeBlock(block.BlockId, pos);
    world.BlockAccessor.MarkBlockDirty(pos);
  }

  private static bool IsBrick(Block block) =>
    block is BlockBandedBrick or BlockHoopedBrick or BlockStackFoot
    || LiningCourse.IsLining(block)
    || BandedBrick.BrickOf(block.Code.Path) != null;

  private static bool Takes(LiningFurnace furnace, Block lined) =>
    furnace.Bricks is not { } bricks
    || lined is not BlockBandedBrick banded
    || bricks.Contains(banded.Brick);

  // The block a bare cell's brick becomes; null for a gap. Only a common brick has a lined block.
  private static Block? LinedOf(
    IWorldAccessor world,
    LiningCell cell,
    Block block,
    bool takesHooped
  ) {
    string? code = block switch {
      BlockStackFoot foot => StackFoot.CodeFor(
        foot.Kind + StackFoot.LinedSuffix,
        foot.Side,
        foot.Fit,
        foot.Brick
      ),
      BlockHoopedBrick hooped => takesHooped && hooped.Kind == HoopedBrick.Face
        ? HoopedBrick.Code(HoopedBrick.LinedFace, hooped.Brick, cell.Side)
        : null,
      BlockBandedBrick banded => BandedBrick.Code(
        cell.Outward && cell.Kind == BandedBrick.Lined
          ? BandedBrick.LinedFace
          : cell.Kind,
        banded.Brick,
        cell.Side
      ),
      _ => BandedBrick.BrickOf(block.Code.Path) is { } brick
        ? BandedBrick.Code(cell.Kind, brick, cell.Side)
        : null,
    };
    return code == null ? null : world.GetBlock(new AssetLocation(code));
  }

  private static bool IsFree(IPlayer player) =>
    player.WorldData.CurrentGameMode == EnumGameMode.Creative;

  private static bool Affords(IPlayer player, LiningPlan plan) =>
    IsFree(player)
    || BrickCodes.Sum(c => Carried(player, c)) >= plan.Bricks
      && Carried(player, MortarCode) >= plan.Mortar;

  private static void Pay(IPlayer player, LiningPlan plan) {
    int need = plan.Bricks;
    foreach (string code in BrickCodes) {
      int taken = Math.Min(need, Carried(player, code));
      Take(player, code, taken);
      need -= taken;
    }
    Take(player, MortarCode, plan.Mortar);
  }

  private static int Carried(IPlayer player, string code) =>
    Pack(player, code).Sum(s => s.StackSize);

  private static void Take(IPlayer player, string code, int count) {
    foreach (ItemSlot slot in Pack(player, code)) {
      if (count == 0)
        return;
      count -= slot.TakeOut(count).StackSize;
      slot.MarkDirty();
    }
  }

  // The hotbar's and the backpack's slots holding the item, the off hand left out.
  private static List<ItemSlot> Pack(IPlayer player, string code) =>
    [
      .. CasingFit
        .CarriedSlots(player)
        .Where(s =>
          s != player.InventoryManager.OffhandHotbarSlot
          && s.Itemstack?.Collectible.Code?.ToString() == code
        ),
    ];
}
