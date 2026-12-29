using System;
using System.Linq;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Metals;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.Machines.Stock;

/// <summary>A piece of stock part-way through a rolling schedule. Carried on the item stack, since a
/// two-high stand cannot be fed backwards and the piece is walked back around between passes.</summary>
/// <param name="Form">The stock form, which supplies the base dimensions and how it spreads.</param>
/// <param name="Thickness">The gauge of the whole piece.</param>
/// <param name="Gap">The gap this piece is half way through. Zero for a piece standing between gaps.</param>
/// <param name="Family">The roller family that last worked this piece, or null for one never rolled.</param>
/// <param name="Cropped">Crops already taken out of this piece, counted up from zero.</param>
/// <param name="Welded">Whether the bars of a pile are welded into one piece. Always true for a form that is not a
/// pile; a pile as laid is unwelded and the first pass that takes welds it.</param>
public sealed record WorkPiece(
  StockForm Form,
  float Thickness,
  float Gap,
  string? Family = null,
  int Cropped = 0,
  bool Welded = true
) {
  /// <summary>Feeds the piece needs to reach a gap: one for the half-step, one for the gap.</summary>
  public const int FeedsPerGap = RollingWork.FeedsPerGap;

  private const string FormKey = "stockForm";
  private const string ThicknessKey = "stockThickness";
  private const string GapKey = "stockGap";
  private const string FamilyKey = "rollerFamily";
  private const string CroppedKey = "stockCropped";
  private const string WeldedKey = "welded";

  // The pre-two-round form: a thickness per side and a turn flag per side.
  private const string LegacyStripsKey = "stripThickness";
  private const string LegacyTurnedKey = "stripTurned";

  /// <summary>A fresh piece off the helve, at the form's as-shingled thickness.</summary>
  public static WorkPiece Fresh(StockForm form) =>
    new(form, form.BaseThickness, 0f, Welded: !form.IsPile);

  /// <summary>Whether a feed at <paramref name="gap"/> is a welding pass: the piece is an unwelded pile already at that
  /// gauge, so the rolls close its bars and take nothing off.</summary>
  public bool WeldsAt(float gap) =>
    Form.IsPile
    && !Welded
    && ExpandedLib.Catalogues.ProcessRoute.SameThickness(Thickness, gap);

  /// <summary>Feeds a fresh piece of <paramref name="form"/> takes at a rung of <paramref name="gap"/>: one at the
  /// form's own gauge, where a pile is welded, else <see cref="FeedsPerGap"/>.</summary>
  public static int FeedsAt(StockForm form, float gap) =>
    RollingWork.FeedsAt(form, gap);

  /// <summary>The gauge a round fed at <paramref name="gap"/> lands on: the half-step for a piece meeting
  /// that gap, the gap itself for one that has already taken the half-step.</summary>
  public float RoundTarget(float gap) =>
    ExpandedLib.Catalogues.ProcessRoute.SameThickness(Gap, gap)
      ? gap
      : (Thickness + gap) / 2f;

  /// <summary>The piece after one feed at <paramref name="gap"/>: the half-step to it for a piece meeting
  /// that gap, the gap itself for one that has already taken the half-step.</summary>
  public WorkPiece Feed(float gap) {
    float target = RoundTarget(gap);
    return this with {
      Thickness = target,
      Gap = ExpandedLib.Catalogues.ProcessRoute.SameThickness(target, gap)
        ? 0f
        : gap,
      Welded = true,
    };
  }

  #region Cropping

  /// <summary>Whether any of this piece has already been cut off it.</summary>
  public bool IsPartCropped => Cropped > 0;

  /// <summary>How many more products a job yielding <paramref name="count"/> can still take out of this
  /// piece.</summary>
  public int CropsLeft(int count) => Math.Max(0, count - Cropped);

  /// <summary>The cuts a shear still makes in this piece for a job yielding <paramref name="count"/>: one a product,
  /// the last cut taking the final two together.</summary>
  /// <returns>0 when nothing is left to take.</returns>
  public int CutsLeft(int count) =>
    IsSpent(count) ? 0 : Math.Max(1, CropsLeft(count) - 1);

  /// <summary>Whether a job yielding <paramref name="count"/> has nothing left to take.</summary>
  public bool IsSpent(int count) => CropsLeft(count) <= 0;

  /// <summary>The piece after one product has been cut off it, or unchanged when there was nothing left to
  /// take. Only the tally moves; a crop does not touch the gauge.</summary>
  public WorkPiece Crop(int count) =>
    IsSpent(count) ? this : this with { Cropped = Cropped + 1 };

  #endregion

  /// <summary>Width the piece reaches at <paramref name="thickness"/>, capped at the form's ceiling, spread as
  /// a set of <paramref name="family"/> spreads it; the family that last worked the piece when null.</summary>
  public float WidthAt(float thickness, string? family = null) =>
    Form.WidthAt(thickness, family ?? Family);

  /// <summary>The whole piece's width at its current gauge.</summary>
  public float Width => WidthAt(Thickness);

  /// <summary>How far the piece runs through the rolls at <paramref name="thickness"/>, spread as a set of
  /// <paramref name="family"/> spreads it; the family that last worked the piece when null.</summary>
  public float LengthAt(float thickness, string? family = null) =>
    Form.EntryLengthOn(family ?? Family)
    * RollingPass.LengthMultiplier(
      Form.EntryWidthOn(family ?? Family),
      Form.BaseThickness,
      thickness,
      WidthAt(thickness, family)
    );

  /// <summary>The whole piece's length at its current gauge.</summary>
  public float Length => LengthAt(Thickness);

  #region Stack round-trip

  /// <summary>Reads the piece off a stack, or null when the stack is not stock at all. Falls back to the
  /// item type's own form when the stack tree carries none, for fresh stock off the crafting grid.</summary>
  public static WorkPiece? FromStack(ItemStack? stack) {
    ITreeAttribute? tree = stack?.Attributes;
    if (tree == null)
      return null;

    string? formName =
      tree.GetString(FormKey)
      ?? stack!.Collectible?.Attributes?[FormKey]?.AsString();
    if (
      formName == null
      || !StockFormRegistry.Shared.TryGet(formName, out StockForm? form)
    )
      return null;

    if (tree[ThicknessKey] is not FloatAttribute thickness)
      return FromLegacyStack(tree, form!);

    return new WorkPiece(
      form!,
      thickness.value,
      tree.GetFloat(GapKey),
      tree.GetString(FamilyKey),
      // Absent on every piece rolled before there was a shear, which reads as uncropped.
      tree.GetInt(CroppedKey),
      // Absent on a piece never saved with it: a pile reads as laid, any other form as whole.
      tree.GetBool(WeldedKey, !form!.IsPile)
    );
  }

  // A piece rolled under the per-side model reads as its least-worked side.
  private static WorkPiece FromLegacyStack(ITreeAttribute tree, StockForm form) {
    float[]? strips = (tree[LegacyStripsKey] as FloatArrayAttribute)?.value;
    return strips is not { Length: > 0 }
      ? Fresh(form)
      : new WorkPiece(form, strips.Max(), 0f, tree.GetString(FamilyKey));
  }

  /// <summary>The stack a machine should see for <paramref name="offered"/>: itself when already a work piece
  /// or not admitted feedstock, otherwise the stock item it enters as, at the same heat.</summary>
  public static ItemStack? Admit(IWorldAccessor world, ItemStack? offered) {
    if (offered == null || FromStack(offered) != null)
      return offered;

    if (
      StockFormRegistry.Shared.EntersAs(offered.Collectible?.Code?.ToString())
        is not { } entersAs
      || world.GetItem(new AssetLocation(entersAs)) is not { } item
    )
      return offered;

    // Stock stack size is 1; one piece is taken per offer.
    var admitted = new ItemStack(item);
    admitted.Collectible.SetTemperature(
      world,
      admitted,
      offered.Collectible!.GetTemperature(world, offered)
    );
    Grades.Carry(offered, admitted);
    CarryStrokes(offered, admitted);
    MarkEntered(admitted);
    return admitted;
  }

  /// <summary>The stack a piece leaves a machine's deck as: the item it was admitted from when it was never rolled or
  /// cropped, otherwise itself.</summary>
  /// <param name="world">The world that resolves the item.</param>
  /// <param name="leaving">The stack taken off the deck.</param>
  /// <returns>A new stack at the same heat, grade and bench strokes, or <paramref name="leaving"/> unchanged when it
  /// is not a work piece, has been worked or entered as no admitted item.</returns>
  public static ItemStack Release(IWorldAccessor world, ItemStack leaving) {
    if (
      FromStack(leaving) is not { Family: null, Cropped: 0 }
      || StockFormRegistry.Shared.LeavesAs(
        leaving.Collectible?.Code?.ToString()
      )
        is not { } offered
      || world.GetItem(new AssetLocation(offered)) is not { } item
    )
      return leaving;

    var released = new ItemStack(item, leaving.StackSize);
    released.Collectible.SetTemperature(
      world,
      released,
      leaving.Collectible!.GetTemperature(world, leaving)
    );
    Grades.Carry(leaving, released);
    CarryStrokes(leaving, released);
    return released;
  }

  /// <summary>Copies the strokes a fastener bench has worked on <paramref name="from"/> onto
  /// <paramref name="to"/>; nothing when it has none.</summary>
  public static void CarryStrokes(ItemStack from, ItemStack to) {
    int done = from.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey);
    if (done > 0)
      to.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, done);
  }

  /// <summary>Marks a pile that enters the mill as feedstock, such as vanilla's rod, as already welded. Does
  /// nothing to a stack that is not a pile.</summary>
  public static void MarkEntered(ItemStack admitted) {
    if (FromStack(admitted) is { Form.IsPile: true } pile)
      (pile with { Welded = true }).ToStack(admitted);
  }

  /// <summary>Writes this piece onto a stack, replacing any state already there.</summary>
  public void ToStack(ItemStack stack) {
    stack.Attributes.SetString(FormKey, Form.Name);
    stack.Attributes.SetFloat(ThicknessKey, Thickness);
    stack.Attributes.SetFloat(GapKey, Gap);
    if (Family != null)
      stack.Attributes.SetString(FamilyKey, Family);
    else
      stack.Attributes.RemoveAttribute(FamilyKey);

    // Removed, not written as 0: an uncropped piece carries no crop state at all.
    stack.Attributes.SetBool(WeldedKey, Welded);

    if (Cropped > 0)
      stack.Attributes.SetInt(CroppedKey, Cropped);
    else
      stack.Attributes.RemoveAttribute(CroppedKey);

    // One-way: the per-side keys are never written again.
    stack.Attributes.RemoveAttribute(LegacyStripsKey);
    stack.Attributes.RemoveAttribute(LegacyTurnedKey);
  }

  #endregion
}
