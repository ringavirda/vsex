using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;

/// <summary>The iron a click fits on the puddling furnace's casing, in the order the ironwork goes up.</summary>
public enum CasingIron {
  /// <summary>The casing plates of a cell still plain brick.</summary>
  Plates,

  /// <summary>The buckstay length of a plated cell.</summary>
  Stay,

  /// <summary>The tie-rod piece of a cell holding every earlier iron its kind draws.</summary>
  Rod,
}

/// <summary>A part of the puddling furnace that holds casing cells.</summary>
public interface ICasingPart {
  /// <summary>The fit states of the part's cells.</summary>
  PartCasing Casing { get; }

  /// <summary>Whether the part's own construction is complete.</summary>
  bool IsConstructed { get; }

  /// <summary>The world cell of a row of the part, turned with the structure.</summary>
  BlockPos CellPos(PuddlingCasingLayout.Row row);

  /// <summary>The wall of a row of the part, <c>n</c>, <c>e</c>, <c>s</c> or <c>w</c>, turned with the structure.</summary>
  string FaceOf(PuddlingCasingLayout.Row row);

  /// <summary>Saves and redraws the part after its fits changed.</summary>
  void CasingChanged();
}

/// <summary>
/// Fits casing iron on the puddling furnace's cased cells: plates go on the clicked cell's course, a buckstay length on
/// its buckstay, a band on its tie-rod. Every cell of that set ready for the held iron, nearest first, is fitted while the
/// stack and the carried bolts pay it; a tie-rod's nuts are paid once for the rod, not at each end cell.
/// </summary>
public static class CasingFit {
  /// <summary>The refusal code for a course whose cells all hold the iron already, resolved through <c>placefailure-</c>.</summary>
  public const string DoneCode = "iiex-casingdone";

  /// <summary>The refusal code for a stack or a set of carried bolts that pays no cell of the course that is ready for the iron, resolved through <c>placefailure-</c> with <see cref="TooFewArgs"/>.</summary>
  public const string TooFewCode = "iiex-casingtoofew";

  /// <summary>The refusal code for a course whose cells that draw the iron are all bare, resolved through <c>placefailure-</c> with the wall's name and the count of its cells that lack plates.</summary>
  public const string PlatesFirstCode = "iiex-casingplatesfirst";

  /// <summary>The refusal code for a course whose cells that draw a rod are plated and lack their buckstay length, resolved through <c>placefailure-</c>.</summary>
  public const string StaysFirstCode = "iiex-casingstaysfirst";

  /// <summary>The refusal code for a course no cell of which draws the iron, resolved through <c>placefailure-</c>.</summary>
  public const string NoneCode = "iiex-casingnone";

  /// <summary>The refusal code for a player with no wrench in the off hand, resolved through <c>placefailure-</c>.</summary>
  public const string WrenchCode = "iiex-casingwrench";

  /// <summary>The refusal code for a part whose own construction is unfinished, resolved through <c>placefailure-</c>. A click refused with it is left to the part's construction.</summary>
  public const string UnbuiltCode = "iiex-casingunbuilt";

  /// <summary>The refusal code for a stack foot laid in two common bricks, resolved through <c>placefailure-</c> with <see cref="TwoBricksArgs"/>.</summary>
  public const string TwoBricksCode = "iiex-casingtwobricks";

  /// <summary>The code of the bolt every fit is fastened with.</summary>
  public const string BoltCode = "iiex:bolt";

  /// <summary>The casing iron a stack is.</summary>
  /// <returns>The iron, or null for an empty slot or any item that is no casing iron.</returns>
  public static CasingIron? IronOf(ItemStack? stack) =>
    stack?.Collectible?.Code?.ToString() switch {
      "iiex:castplate-casing" => CasingIron.Plates,
      "iiex:castbuckstay" => CasingIron.Stay,
      "iiex:band" => CasingIron.Rod,
      _ => null,
    };

  /// <summary>The code of the item a cell pays to reach a fit state.</summary>
  /// <param name="fit">An element of <see cref="FurnaceCasing.Fits"/>.</param>
  public static string CodeOf(string fit) =>
    fit switch {
      FurnaceCasing.StayFit => "iiex:castbuckstay",
      FurnaceCasing.RodFit => "iiex:band",
      _ => "iiex:castplate-casing",
    };

  private static string FitOf(CasingIron iron) =>
    iron switch {
      CasingIron.Stay => FurnaceCasing.StayFit,
      CasingIron.Rod => FurnaceCasing.RodFit,
      _ => FurnaceCasing.PlatesFit,
    };

  private readonly record struct Fit(
    PuddlingCasingLayout.Row Row,
    string Next,
    int Cost,
    int Bolts
  );

  private readonly record struct Plan(
    List<Fit> Picked,
    string FailureCode,
    List<PuddlingCasingLayout.Row> Refuse,
    object[]? Args = null
  );

  /// <summary>The placeholder values of the <see cref="TooFewCode"/> refusal.</summary>
  /// <param name="needIron">How many of the iron the piece takes.</param>
  /// <param name="needBolts">How many bolts the piece takes.</param>
  /// <param name="haveIron">How many of the iron the hand holds.</param>
  /// <param name="haveBolts">How many bolts are carried.</param>
  /// <returns>The values in order: iron needed, bolts needed, iron held, bolts carried.</returns>
  internal static object[] TooFewArgs(
    long needIron,
    long needBolts,
    long haveIron,
    long haveBolts
  ) => [needIron, needBolts, haveIron, haveBolts];

  /// <summary>The values <see cref="TwoBricksCode"/>'s line takes for a foot mostly laid in <paramref name="brick"/>,
  /// an element of <see cref="StackFoot.CommonBricks"/>.</summary>
  internal static object[] TwoBricksArgs(string brick) =>
    [Lang.Get("iiex:puddling-footbrick-" + brick)];

  /// <summary>The placeholder values of the <see cref="PlatesFirstCode"/> refusal.</summary>
  /// <param name="face">The wall, <c>n</c>, <c>e</c>, <c>s</c> or <c>w</c>, in the world.</param>
  /// <param name="bare">How many cells of the wall still lack plates.</param>
  /// <returns>The values in order: the wall's localised name, the count.</returns>
  internal static object[] PlatesFirstArgs(string face, int bare) =>
    [
      Lang.Get(
        "iiex:casing-face-"
          + face switch
          {
            "e" => "east",
            "s" => "south",
            "w" => "west",
            _ => "north",
          }
      ),
      bare,
    ];

  private static ICasingPart? PartAt(IWorldAccessor world, BlockPos pos) {
    BlockEntity? entity = world.BlockAccessor.GetBlockEntity(pos);
    if (entity is BlockEntityStructureFiller { Principal: { } principal })
      entity = world.BlockAccessor.GetBlockEntity(principal);
    return entity as ICasingPart;
  }

  /// <summary>The part that holds the cell at <paramref name="pos"/>, whether the cell is the part's principal or one of its fillers.</summary>
  /// <returns>The part and the row of the cell; null when no puddling furnace part has a cased cell there.</returns>
  public static (ICasingPart Part, PuddlingCasingLayout.Row Row)? CellAt(
    IWorldAccessor world,
    BlockPos pos
  ) {
    if (PartAt(world, pos) is not { } part)
      return null;
    PuddlingCasingLayout.Row? row = part.Casing.Rows.FirstOrDefault(r =>
      part.CellPos(r).Equals(pos)
    );
    return row == null ? null : (part, row);
  }

  private static int Squared(Vec3i a, Vec3i b) =>
    (a.X - b.X) * (a.X - b.X)
    + (a.Y - b.Y) * (a.Y - b.Y)
    + (a.Z - b.Z) * (a.Z - b.Z);

  private static bool Shares(
    PuddlingCasingLayout.Row row,
    PuddlingCasingLayout.Row clicked,
    CasingIron iron
  ) =>
    iron switch {
      CasingIron.Stay => row.Side == clicked.Side
        && row.Cell.X == clicked.Cell.X
        && row.Cell.Z == clicked.Cell.Z,
      CasingIron.Rod => row.Cell.X == clicked.Cell.X
        && row.Cell.Y == clicked.Cell.Y,
      _ => row.Side == clicked.Side && row.Cell.Y == clicked.Cell.Y,
    };

  private static Plan Plot(
    ICasingPart part,
    PuddlingCasingLayout.Row clicked,
    CasingIron iron,
    int available,
    int bolts
  ) {
    string target = FitOf(iron);
    List<Fit> ready = [];
    List<PuddlingCasingLayout.Row> refused = [];
    bool drawn = false;
    bool lacking = false;
    string refusal = "";
    string face = "";
    foreach (
      PuddlingCasingLayout.Row row in part
        .Casing.Rows.Where(r => Shares(r, clicked, iron))
        .OrderBy(r => Squared(r.Cell, clicked.Cell))
    ) {
      string[] reach = FurnaceCasing.KindOf(row.Kind).ReachableFits;
      int goal = Array.IndexOf(reach, target);
      if (goal < 0)
        continue;
      drawn = true;
      string fit = part.Casing.FitOf(row);
      int at = fit == "" ? -1 : Array.IndexOf(reach, fit);
      if (at >= goal)
        continue;
      lacking = true;
      if (at < goal - 1) {
        refused.Add(row);
        if (refusal == "") {
          refusal =
            reach[at + 1] == FurnaceCasing.PlatesFit
              ? PlatesFirstCode
              : StaysFirstCode;
          face = part.FaceOf(row);
        }
        continue;
      }
      FurnaceCasing.Kind kind = FurnaceCasing.KindOf(row.Kind);
      ready.Add(
        new(
          row,
          target,
          target == FurnaceCasing.PlatesFit ? kind.Plates : 1,
          kind.BoltsOf(target)
        )
      );
    }
    object[]? bare = null;
    if (refusal == PlatesFirstCode)
      bare = PlatesFirstArgs(
        face,
        part.Casing.Rows.Count(r =>
          part.FaceOf(r) == face
          && FurnaceCasing.KindOf(r.Kind).ReachableFits[0]
            == FurnaceCasing.PlatesFit
          && part.Casing.FitOf(r) == ""
        )
      );
    if (!drawn)
      return new([], NoneCode, []);
    if (ready.Count == 0)
      return new([], lacking ? refusal : DoneCode, refused, bare);
    if (iron == CasingIron.Rod && ready.Count > 0) {
      int nuts = ready.Max(c => c.Bolts);
      ready = [.. ready.Select((c, i) => c with { Bolts = i == 0 ? nuts : 0 })];
    }
    if (iron != CasingIron.Plates) {
      if (refused.Count > 0)
        return new([], refusal, refused, bare);
      long needIron = ready.Sum(c => (long)c.Cost);
      long needBolts = ready.Sum(c => (long)c.Bolts);
      bool pays = needIron <= available && needBolts <= bolts;
      return new(
        pays ? ready : [],
        pays ? "" : TooFewCode,
        pays ? refused : [.. ready.Select(c => c.Row)],
        pays ? null : TooFewArgs(needIron, needBolts, available, bolts)
      );
    }
    Fit nearest = ready[0];
    long haveIron = available;
    long haveBolts = bolts;
    List<Fit> picked = [];
    foreach (Fit cell in ready)
      if (cell.Cost <= available && cell.Bolts <= bolts) {
        picked.Add(cell);
        available -= cell.Cost;
        bolts -= cell.Bolts;
      }
    return new(
      picked,
      picked.Count == 0 ? TooFewCode : "",
      picked.Count == 0 ? [.. refused, .. ready.Select(c => c.Row)] : refused,
      picked.Count == 0
        ? TooFewArgs(nearest.Cost, nearest.Bolts, haveIron, haveBolts)
        : null
    );
  }

  // Nearest cell by distance; cells at the same distance keep the order of the part's rows.
  private static PuddlingCasingLayout.Row? Lacking(
    ICasingPart part,
    BlockPos pos,
    CasingIron iron
  ) {
    string target = FitOf(iron);
    return part
      .Casing.Rows.Where(r => {
        string[] reach = FurnaceCasing.KindOf(r.Kind).ReachableFits;
        string fit = part.Casing.FitOf(r);
        return Array.IndexOf(reach, target) is var goal
          && goal >= 0
          && (fit == "" ? -1 : Array.IndexOf(reach, fit)) < goal;
      })
      .OrderBy(r => part.CellPos(r).DistanceTo(pos))
      .FirstOrDefault();
  }

  /// <summary>Whether <paramref name="pos"/> is a cell of a puddling furnace part or its stack foot, the only blocks a casing click claims.</summary>
  public static bool IsCasingCell(IWorldAccessor world, BlockPos pos) =>
    PartAt(world, pos) != null || StackFootFit.IsFootCell(world, pos);

  /// <summary>The cells a click with <paramref name="iron"/> would fit, aimed at <paramref name="pos"/>, and the cells it is refused for.</summary>
  /// <remarks>A cased cell takes its own course, buckstay or tie-rod; any other cell of a puddling furnace part takes the set of the nearest cased cell of the part still lacking the iron, as <see cref="TryFit"/> fits it.</remarks>
  /// <param name="available">How many of the iron the hand holds; <see cref="int.MaxValue"/> when the fit is free.</param>
  /// <param name="bolts">How many bolts are carried; <see cref="int.MaxValue"/> when the fit is free.</param>
  /// <param name="wrench">Whether the off hand holds a wrench; true when the fit is free.</param>
  /// <returns>The world cells <see cref="TryFit"/> would fit, empty when the click is refused; the cells of the set that lack an earlier iron of their kind, or every cell of a click refused for another reason. Both empty when no puddling furnace part or stack foot has <paramref name="pos"/> as a cell, or when the part has no cell lacking the iron.</returns>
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
    ICasingPart part;
    PuddlingCasingLayout.Row row;
    if (CellAt(world, pos) is var (cased, caseRow))
      (part, row) = (cased, caseRow);
    else if (StackFootFit.IsFootCell(world, pos))
      return StackFootFit.Preview(world, pos, iron, available, bolts, wrench);
    else if (
      PartAt(world, pos) is { } held
      && Lacking(held, pos, iron) is { } next
    )
      (part, row) = (held, next);
    else
      return ([], []);
    Plan plan = Plot(part, row, iron, available, bolts);
    BlockPos[] picked = [.. plan.Picked.Select(c => part.CellPos(c.Row))];
    BlockPos[] refused = [.. plan.Refuse.Select(part.CellPos)];
    return part.IsConstructed && wrench
      ? (picked, refused)
      : ([], [.. picked, .. refused]);
  }

  /// <summary>The number of items of <paramref name="code"/> in the player's hotbar and backpack.</summary>
  public static int Carried(IPlayer player, string code) =>
    CarriedSlots(player).Where(s => IsItem(s, code)).Sum(s => s.StackSize);

  private static bool IsItem(ItemSlot slot, string code) =>
    slot.Itemstack?.Collectible.Code is { } found && found.ToString() == code;

  internal static IEnumerable<ItemSlot> CarriedSlots(IPlayer player) {
    IPlayerInventoryManager manager = player.InventoryManager;
    foreach (
      IInventory? inventory in new[]
      {
        manager.GetHotbarInventory(),
        manager.GetOwnInventory(GlobalConstants.backpackInvClassName),
      }
    )
      if (inventory != null)
        foreach (ItemSlot slot in inventory)
          yield return slot;
  }

  internal static void TakeCarried(IPlayer player, string code, int count) {
    foreach (ItemSlot slot in CarriedSlots(player)) {
      if (count == 0)
        return;
      if (!IsItem(slot, code))
        continue;
      count -= slot.TakeOut(count).StackSize;
      slot.MarkDirty();
    }
  }

  internal static bool HoldsWrench(IPlayer? player) =>
    player?.Entity?.LeftHandItemSlot?.Itemstack?.Collectible?.Code is { } code
    && WildcardUtil.Match(StageTools.Wrench, code.ToString());

  /// <summary>Fits <paramref name="slot"/>'s iron on the course, buckstay or tie-rod holding the cased cell at <paramref name="blockSel"/>, paying iron from <paramref name="slot"/> and bolts from what <paramref name="player"/> carries unless <paramref name="free"/>, and wearing the off-hand wrench one durability for the click.</summary>
  /// <param name="slot">The slot holding the iron; its stack pays each fitted cell its drawn count.</param>
  /// <param name="player">The fitting player; null fits nothing unless <paramref name="free"/>.</param>
  /// <param name="blockSel">The clicked block; the click falls through to vanilla unless a puddling furnace part or its stack foot has it as a cell. A cell that takes no casing fits the set of the nearest cased cell of its part lacking the iron, as <see cref="Preview"/> tints it.</param>
  /// <param name="free">Whether the fit costs nothing and needs no wrench.</param>
  /// <param name="failureCode">Set to the refusal code when the click belongs to the casing and fits nothing; empty otherwise.</param>
  /// <param name="failureArgs">Set to the placeholder values of the refusal for <see cref="TooFewCode"/> (<see cref="TooFewArgs"/>) and <see cref="PlatesFirstCode"/> (<see cref="PlatesFirstArgs"/>); empty for any other.</param>
  /// <returns>True when at least one cell was fitted; false when no part has the clicked cell or the click was refused. A buckstay or a band fits its whole set or nothing.</returns>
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
    if (IronOf(slot.Itemstack) is not { } iron)
      return false;
    ICasingPart? part;
    PuddlingCasingLayout.Row? row;
    if (CellAt(world, blockSel.Position) is var (cased, caseRow))
      (part, row) = (cased, caseRow);
    else if (StackFootFit.IsFootCell(world, blockSel.Position))
      return StackFootFit.TryFit(
        world,
        slot,
        player,
        blockSel,
        free,
        out failureCode,
        out failureArgs
      );
    else if ((part = PartAt(world, blockSel.Position)) == null)
      return false;
    else
      row = Lacking(part, blockSel.Position, iron);
    if (!part.IsConstructed) {
      failureCode = UnbuiltCode;
      return false;
    }
    if (!free && !HoldsWrench(player)) {
      failureCode = WrenchCode;
      return false;
    }
    if (row == null) {
      failureCode = DoneCode;
      return false;
    }
    Plan plan = Plot(
      part,
      row,
      iron,
      free ? int.MaxValue : slot.StackSize,
      free || player == null ? int.MaxValue : Carried(player, BoltCode)
    );
    if (plan.FailureCode != "") {
      failureCode = plan.FailureCode;
      failureArgs = plan.Args ?? [];
      return false;
    }
    foreach (Fit fit in plan.Picked) {
      part.Casing.Set(fit.Row, fit.Next);
      if (free)
        continue;
      slot.TakeOut(fit.Cost);
      TakeCarried(player!, BoltCode, fit.Bolts);
    }
    if (!free) {
      ItemSlot wrench = player!.Entity.LeftHandItemSlot;
      wrench.Itemstack.Collectible.DamageItem(world, player.Entity, wrench, 1);
    }
    slot.MarkDirty();
    part.CasingChanged();
    return true;
  }
}
