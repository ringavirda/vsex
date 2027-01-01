using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// Fits casing iron on the puddling furnace's stack foot: the plates and bolts of the clicked wall's head course, from
/// any cell of that wall, which turn every plain cell of the wall but the floor's as well, then the buckstay lengths of the clicked
/// cell's column. A laid cell is exchanged for the block of its kind, which carries the fit in its code.
/// </summary>
internal static class StackFootFit {
  private const int Missing = -2;
  private const int Laid = -1;

  private readonly record struct Cell(
    StackFoot.Row Row,
    BlockPos Pos,
    int At,
    string Brick,
    bool Lined
  );

  private readonly record struct Plan(
    List<Cell> Course,
    string Fit,
    string FailureCode,
    object[]? Args = null
  );

  /// <summary>The furnace whose stack foot has a cell at <paramref name="pos"/> and that cell's row.</summary>
  /// <returns>Null when no puddling furnace owns a foot cell there.</returns>
  public static (BlockEntityPuddlingFurnace Furnace, StackFoot.Row Row)? CellAt(
    IWorldAccessor world,
    BlockPos pos
  ) {
    BlockEntityPuddlingFurnace? furnace =
      BlockEntityMultiblockStructure.FindAnchorOwning<BlockEntityPuddlingFurnace>(
        world,
        pos,
        4,
        2,
        0
      );
    if (furnace == null)
      return null;
    StackFoot.Row? row = StackFoot.Rows.FirstOrDefault(r =>
      furnace.FootCellPos(r).Equals(pos)
    );
    return row == null ? null : (furnace, row);
  }

  private static Cell Read(
    IWorldAccessor world,
    BlockEntityPuddlingFurnace furnace,
    StackFoot.Row row
  ) {
    BlockPos pos = furnace.FootCellPos(row);
    return
      StackFoot.Read(
        world.BlockAccessor.GetBlock(pos),
        row,
        furnace.FootSide(row),
        furnace.FootKind(row)
      )
        is { } held
      ? new(row, pos, held.At, held.Brick, held.Lined)
      : new(row, pos, Missing, "", false);
  }

  private static List<Cell> Cells(
    IWorldAccessor world,
    BlockEntityPuddlingFurnace furnace
  ) => [.. StackFoot.Rows.Select(row => Read(world, furnace, row))];

  private static string[] CommonHeld(List<Cell> cells) =>
    StackFoot.CommonHeld(
      cells.Select(c =>
        c.At == Missing
          ? null
          : (StackFoot.Held?)new StackFoot.Held(c.At, c.Brick, c.Lined)
      )
    );

  // An empty cell of a wall counts, whatever brick it will hold.
  private static bool Turns(Cell cell) =>
    !cell.Row.Floor
    && (cell.At == Missing || StackFoot.Turns(cell.Row.Kind, cell.Brick));

  private static bool DrawsPlates(StackFoot.Row row) =>
    StackFoot.KindOf(row.Kind).ReachableFits[0] == FurnaceCasing.PlatesFit;

  private static bool DrawsStay(StackFoot.Row row) =>
    StackFoot.KindOf(row.Kind).Stay;

  private static bool Paid(StackFoot.Row row) =>
    StackFoot.KindOf(row.Kind).Plates > 0;

  private static bool HoldsStay(Cell cell) =>
    DrawsStay(cell.Row)
    && cell.At >= 0
    && StackFoot.KindOf(cell.Row.Kind).ReachableFits[cell.At]
      == FurnaceCasing.StayFit;

  private static Plan Plot(
    BlockEntityPuddlingFurnace furnace,
    List<Cell> cells,
    StackFoot.Row clicked,
    CasingIron iron
  ) {
    if (iron == CasingIron.Rod)
      return new([], "", CasingFit.NoneCode);
    if (iron == CasingIron.Plates) {
      List<Cell> paid =
      [
        .. cells.Where(c => Paid(c.Row) && c.Row.Side == clicked.Side),
      ];
      if (paid.Count == 0)
        return new([], "", CasingFit.NoneCode);
      // A plain cell laid again under fitted plates turns for no iron.
      List<Cell> bare =
      [
        .. paid.Where(c => c.At < 0),
        .. cells.Where(c =>
          DrawsPlates(c.Row)
          && Turns(c)
          && !Paid(c.Row)
          && c.Row.Side == clicked.Side
          && c.At < 0
        ),
      ];
      return bare.Count == 0
        ? new([], "", CasingFit.DoneCode)
        : new(bare, FurnaceCasing.PlatesFit, "");
    }
    List<Cell> stay =
    [
      .. cells.Where(c =>
        DrawsStay(c.Row)
        && c.Row.Side == clicked.Side
        && c.Row.Cell.X == clicked.Cell.X
        && c.Row.Cell.Z == clicked.Cell.Z
      ),
    ];
    if (stay.Count == 0)
      return new([], "", CasingFit.NoneCode);
    if (stay.All(HoldsStay))
      return new([], "", CasingFit.DoneCode);
    if (!stay.Any(c => DrawsPlates(c.Row) && Turns(c) && c.At < 0))
      return new(
        [.. stay.Where(c => !HoldsStay(c))],
        FurnaceCasing.StayFit,
        ""
      );
    return new(
      [.. stay.Where(c => !HoldsStay(c))],
      FurnaceCasing.StayFit,
      CasingFit.PlatesFirstCode,
      CasingFit.PlatesFirstArgs(
        furnace.FootSide(clicked),
        cells.Count(c =>
          DrawsPlates(c.Row)
          && Turns(c)
          && c.Row.Side == clicked.Side
          && c.At < 0
        )
      )
    );
  }

  private static int Cost(Cell cell, string fit) =>
    fit == FurnaceCasing.PlatesFit ? StackFoot.KindOf(cell.Row.Kind).Plates : 1;

  // The plot of a click with its refusal; the cells stay in the course of a refused one.
  private static Plan Judge(
    BlockEntityPuddlingFurnace furnace,
    List<Cell> cells,
    StackFoot.Row clicked,
    CasingIron iron,
    int available,
    int bolts,
    bool wrench
  ) {
    Plan plan = Plot(furnace, cells, clicked, iron);
    if (iron == CasingIron.Rod)
      return plan;
    if (!furnace.IsConstructed || plan.Course.Any(c => c.At == Missing))
      return new(plan.Course, plan.Fit, CasingFit.UnbuiltCode);
    if (CommonHeld(cells) is { Length: > 1 } bricks)
      return new(
        plan.Course,
        plan.Fit,
        CasingFit.TwoBricksCode,
        CasingFit.TwoBricksArgs(bricks[0])
      );
    if (!wrench)
      return new(plan.Course, plan.Fit, CasingFit.WrenchCode);
    if (plan.FailureCode != "")
      return plan;
    long cost = plan.Course.Sum(c => (long)Cost(c, plan.Fit));
    long fastening = plan.Course.Sum(c =>
      (long)StackFoot.KindOf(c.Row.Kind).BoltsOf(plan.Fit)
    );
    return cost <= available && fastening <= bolts
      ? plan
      : new(
        plan.Course,
        plan.Fit,
        CasingFit.TooFewCode,
        CasingFit.TooFewArgs(cost, fastening, available, bolts)
      );
  }

  /// <summary>The cells a click with <paramref name="iron"/> on the foot cell at <paramref name="pos"/> would turn, or those it is refused for.</summary>
  /// <param name="available">How many of the iron the hand holds; <see cref="int.MaxValue"/> when the fit is free.</param>
  /// <param name="bolts">How many bolts are carried; <see cref="int.MaxValue"/> when the fit is free.</param>
  /// <param name="wrench">Whether the off hand holds a wrench; true when the fit is free.</param>
  /// <returns>The cells the click turns, empty when it is refused; the cells of a refused click. Both empty when no furnace owns a foot cell at <paramref name="pos"/> or nothing there lacks the iron.</returns>
  public static (
    IReadOnlyList<BlockPos> Change,
    IReadOnlyList<BlockPos> Refuse
  ) Preview(
    IWorldAccessor world,
    BlockPos pos,
    CasingIron iron,
    int available,
    int bolts,
    bool wrench
  ) {
    if (CellAt(world, pos) is not var (furnace, row))
      return ([], []);
    Plan plan = Judge(
      furnace,
      Cells(world, furnace),
      row,
      iron,
      available,
      bolts,
      wrench
    );
    BlockPos[] course = [.. plan.Course.Select(c => c.Pos)];
    return plan.FailureCode == "" ? (course, []) : ([], course);
  }

  /// <summary>Whether a puddling furnace owns <paramref name="pos"/> as a foot cell.</summary>
  public static bool IsFootCell(IWorldAccessor world, BlockPos pos) =>
    CellAt(world, pos) != null;

  /// <summary>Fits <paramref name="slot"/>'s iron on the course or buckstay of the stack foot the cell at <paramref name="blockSel"/> belongs to; see <see cref="CasingFit.TryFit"/>.</summary>
  /// <returns>True when the cells were turned; false when no furnace owns the clicked cell or the click was refused, <paramref name="failureCode"/> naming the refusal.</returns>
  public static bool TryFit(
    IWorldAccessor world,
    ItemSlot slot,
    IPlayer? player,
    BlockSelection blockSel,
    bool free,
    out string failureCode,
    out object[] failureArgs
  ) {
    failureCode = "";
    failureArgs = [];
    if (CasingFit.IronOf(slot.Itemstack) is not { } iron)
      return false;
    if (CellAt(world, blockSel.Position) is not var (furnace, row))
      return false;
    Plan plan = Judge(
      furnace,
      Cells(world, furnace),
      row,
      iron,
      free ? int.MaxValue : slot.StackSize,
      free || player == null
        ? int.MaxValue
        : CasingFit.Carried(player, CasingFit.BoltCode),
      free || CasingFit.HoldsWrench(player)
    );
    if (plan.FailureCode != "") {
      failureCode = plan.FailureCode;
      failureArgs = plan.Args ?? [];
      return false;
    }
    // The casing takes the place of a band or a hoop, which drops once no brick of its course wears it.
    List<PaidIron.Course> worn = PaidIron.Read(
      world,
      plan.Course.Select(c => c.Pos)
    );
    foreach (Cell cell in plan.Course)
      Exchange(world, furnace, cell, plan.Fit);
    PaidIron.Settle(world, worn, blockSel.Position, !free);
    if (!free) {
      slot.TakeOut(plan.Course.Sum(c => Cost(c, plan.Fit)));
      CasingFit.TakeCarried(
        player!,
        CasingFit.BoltCode,
        plan.Course.Sum(c => StackFoot.KindOf(c.Row.Kind).BoltsOf(plan.Fit))
      );
      ItemSlot wrench = player!.Entity.LeftHandItemSlot;
      wrench.Itemstack.Collectible.DamageItem(world, player.Entity, wrench, 1);
    }
    slot.MarkDirty();
    furnace.CasingChanged();
    return true;
  }

  private static void Exchange(
    IWorldAccessor world,
    BlockEntityPuddlingFurnace furnace,
    Cell cell,
    string fit
  ) {
    // A refractory brick in a wall cell is its own lining and takes the unlined form.
    string kind = furnace.FootKind(cell.Row);
    if (cell.Lined && !BandedBrick.RefractoryBricks.Contains(cell.Brick))
      kind += StackFoot.LinedSuffix;
    Block block = world.GetBlock(
      new AssetLocation(
        StackFoot.CodeFor(kind, furnace.FootSide(cell.Row), fit, cell.Brick)
      )
    );
    world.BlockAccessor.SetBlock(block.BlockId, cell.Pos);
  }
}
