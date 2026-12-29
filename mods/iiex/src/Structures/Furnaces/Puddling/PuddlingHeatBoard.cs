using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The puddling hearth's heat board: the steps of a heat in the order they are worked, and which one the
/// bed stands at.</summary>
public static class PuddlingHeatBoard {
  /// <summary>A step of the heat; <see cref="RakeOut"/> follows only a bath that has set.</summary>
  public enum Step {
    Casing,
    Fettle,
    Charge,
    Light,
    MeltDown,
    Boil,
    Nature,
    Rabble,
    Draw,
    Tap,
    RakeOut,
  }

  private static readonly BoardStep[] Heat =
  [
    new(IiexLang.PuddlingboardCasing, IiexLang.PuddlingboardToolCasing),
    new(IiexLang.PuddlingboardFettle, IiexLang.PuddlingboardToolFettle),
    new(IiexLang.PuddlingboardCharge, IiexLang.PuddlingboardToolCharge),
    new(IiexLang.PuddlingboardLight, IiexLang.PuddlingboardToolLight),
    new(
      IiexLang.PuddlingboardMeltdown,
      null,
      IiexLang.PuddlingboardWaitMeltdown
    ),
    new(IiexLang.PuddlingboardBoil, IiexLang.PuddlingboardToolRabble),
    new(IiexLang.PuddlingboardNature, IiexLang.PuddlingboardToolRabble),
    new(IiexLang.PuddlingboardRabble, IiexLang.PuddlingboardToolRabble),
    new(IiexLang.PuddlingboardDraw, IiexLang.PuddlingboardToolDraw),
    new(IiexLang.PuddlingboardTap, IiexLang.PuddlingboardToolTap),
  ];

  private static readonly BoardStep[] Frozen =
  [
    .. Heat,
    new(IiexLang.PuddlingboardRakeout, IiexLang.PuddlingboardToolRakeout),
  ];

  /// <summary>The step <paramref name="bed"/> stands at. A standing bath reads from its boil: set solid it is broken
  /// out, boiling down to <see cref="PuddlingHearthLayout.BoilDroppingCarbon"/> it is the boil, then it comes to
  /// nature, is rabbled into balls while any are left, has its balls drawn and is tapped. Without one the casing is
  /// fitted while a cell is owed, then the bed is fettled, charged to every place, the fire lit and the charge melted down.</summary>
  /// <param name="bed">The hearth's bed.</param>
  /// <param name="lit">Whether the furnace's fire is burning.</param>
  /// <param name="cased">Whether every casing cell of the furnace is fitted.</param>
  public static Step StepOf(PuddlingHearth bed, bool lit, bool cased) {
    if (bed.HasBath)
      return bed.IsFrozen ? Step.RakeOut
        : !bed.AtNature
          ? bed.Carbon >= PuddlingHearthLayout.BoilDroppingCarbon ? Step.Boil
            : Step.Nature
        : bed.BallsRemaining > 0 ? Step.Rabble
        : bed.BallsOnBed > 0 ? Step.Draw
        : Step.Tap;
    return !cased ? Step.Casing
      : bed.NeedsFettle ? Step.Fettle
      : bed.MeltProgress > 0f ? Step.MeltDown
      : !bed.IsFullyCharged ? Step.Charge
      : !lit ? Step.Light
      : Step.MeltDown;
  }

  /// <summary>Appends the heat board for <paramref name="step"/>: with <paramref name="full"/>, the title and the
  /// heat's steps with the step marked, the break-out line following the heat's only when it is the step; without,
  /// the step alone and its tool or what it waits on. A bath that needs the rabble adds the line saying so, without
  /// <paramref name="full"/> in the tool line's place.</summary>
  /// <param name="sb">The block info being written.</param>
  /// <param name="step">The step the bed stands at.</param>
  /// <param name="full">Whether the player looks at the board's own box.</param>
  /// <param name="rabbleNow">Whether the bath has gone unworked and is settling.</param>
  /// <param name="toolKey">Lang key of the tool named for the step in place of its own; null keeps the step's.</param>
  public static void Append(
    StringBuilder sb,
    Step step,
    bool full,
    bool rabbleNow = false,
    string? toolKey = null
  ) {
    IReadOnlyList<BoardStep> steps = step == Step.RakeOut ? Frozen : Heat;
    if (toolKey != null)
      steps =
      [
        .. steps.Select(
          (s, i) => i == (int)step ? s with { ToolKey = toolKey } : s
        ),
      ];
    if (full) {
      SequenceBoard.Append(sb, IiexLang.PuddlingboardTitle, steps, (int)step);
      if (rabbleNow)
        sb.AppendLine(Lang.Get(IiexLang.PuddlingboardRabblenow));
      return;
    }
    BoardStep now = steps[(int)step];
    sb.Append(Lang.Get(IiexLang.SequenceboardCurrent))
      .AppendLine(Lang.Get(now.StepKey));
    if (now.ToolKey != null && !rabbleNow)
      sb.AppendLine(
        Lang.Get(IiexLang.PuddlingboardNext, Lang.Get(now.ToolKey))
      );
    if (now.ConditionKey != null)
      sb.AppendLine(Lang.Get(now.ConditionKey));
    if (rabbleNow)
      sb.AppendLine(Lang.Get(IiexLang.PuddlingboardRabblenow));
  }
}
