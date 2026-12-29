namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>What the long flask's drag holds as an impression.</summary>
public enum ImpressionKind {
  /// <summary>No pattern has been pressed.</summary>
  None,

  /// <summary>An open pattern's impression.</summary>
  Open,

  /// <summary>A closed pattern's impression, struck to the parting.</summary>
  Closed,
}

/// <summary>The state of the metal in the long flask.</summary>
public enum MetalState {
  /// <summary>No metal is in the flask.</summary>
  None,

  /// <summary>Poured and still liquid.</summary>
  Liquid,

  /// <summary>Poured and cooled past the hardened threshold.</summary>
  Hardened,
}

/// <summary>What the player holds when clicking the long flask.</summary>
public enum HeldKind {
  /// <summary>Nothing.</summary>
  Empty,

  /// <summary>Green sand.</summary>
  Sand,

  /// <summary>A pattern cast open.</summary>
  OpenPattern,

  /// <summary>A pattern cast closed.</summary>
  ClosedPattern,

  /// <summary>A hammer.</summary>
  Hammer,

  /// <summary>The cope's castings, bolts and iron rod.</summary>
  CopeParts,

  /// <summary>Anything else.</summary>
  Other,
}

/// <summary>The box of the long flask a click lands on.</summary>
public enum CopeBox {
  /// <summary>A drag cell's sand surface.</summary>
  Cell,

  /// <summary>The cope: its top when closed, its face when open.</summary>
  Cope,

  /// <summary>One of the cope's cramps.</summary>
  Cramp,

  /// <summary>The flask's body.</summary>
  Body,
}

/// <summary>What a click on the long flask resolves to: one action of the cycle, or the refusal that stops it.</summary>
public enum CopeAction {
  /// <summary>Nothing to do - fall through to the default block interaction.</summary>
  None,

  /// <summary>Step 0: pay the cope's stage and place its fillers.</summary>
  Fit,

  /// <summary>Step 1: ram green sand into the drag.</summary>
  RamSand,

  /// <summary>Step 2: press a pattern into the drag for the first time.</summary>
  Imprint,

  /// <summary>Step 2b: press the pattern again, bedding one more piece.</summary>
  Press,

  /// <summary>Step 3: close the cope.</summary>
  Close,

  /// <summary>Step 4: ram green sand into the closed cope.</summary>
  RamCope,

  /// <summary>Step 5: drive a cramp's wedge.</summary>
  Wedge,

  /// <summary>Step 8: knock a cramp's wedge out.</summary>
  Unwedge,

  /// <summary>Step 9: lift the cope open.</summary>
  Lift,

  /// <summary>Step 10: shake out the casting.</summary>
  Harvest,

  /// <summary>A closed pattern with no cope fitted (<c>iiex-longflask-needscope</c>).</summary>
  NeedsCope,

  /// <summary>Any pattern with the cope closed (<c>iiex-longflask-copeclosed</c>).</summary>
  CopeClosed,

  /// <summary>Fitting with a cell taken (<c>iiex-longflask-copeblocked</c>).</summary>
  CopeBlocked,

  /// <summary>Closing over open work (<c>iiex-longflask-openwork</c>).</summary>
  OpenWork,

  /// <summary>Closing over a drag with no closed piece bedded (<c>iiex-longflask-nopattern</c>).</summary>
  NoPattern,

  /// <summary>Ramming or wedging the cope while it is open (<c>iiex-longflask-closefirst</c>).</summary>
  CloseFirst,

  /// <summary>Ramming a drag that holds a closed piece (<c>exlib-sandstation-bedded</c>).</summary>
  Bedded,

  /// <summary>Lifting the cope while it is wedged (<c>iiex-longflask-wedged</c>).</summary>
  Wedged,

  /// <summary>Shaking out with the cope closed (<c>iiex-longflask-liftfirst</c>).</summary>
  LiftFirst,

  /// <summary>Shaking out while the metal is still liquid (<c>exlib-sandstation-toohot</c>).</summary>
  TooHot,

  /// <summary>Lifting the cope while the metal is still liquid (<c>iiex-longflask-lifthot</c>).</summary>
  LiftHot,

  /// <summary>Knocking a wedge out while the metal is still liquid (<c>iiex-longflask-unwedgehot</c>).</summary>
  UnwedgeHot,
}

/// <summary>The long flask's state a click is judged against.</summary>
/// <param name="Sand">The drag cell's sand level.</param>
/// <param name="Impression">The drag's impression.</param>
/// <param name="Pieces">Pieces bedded into the impression.</param>
/// <param name="Fitted">The cope's stage is paid.</param>
/// <param name="Open">The cope is thrown back; meaningful only when <paramref name="Fitted"/>.</param>
/// <param name="CopeSand">The cope's sand level.</param>
/// <param name="Wedged">Both cramps are driven.</param>
/// <param name="Metal">The metal in the flask.</param>
/// <param name="CellsFree">All 15 fillers of the cope stage can be placed.</param>
/// <param name="CrampDriven">The cramp a cramp click lands on is driven; read only for a click on a cramp.</param>
public readonly record struct CopeState(
  SandLevel Sand,
  ImpressionKind Impression,
  int Pieces,
  bool Fitted,
  bool Open,
  SandLevel CopeSand,
  bool Wedged,
  MetalState Metal,
  bool CellsFree,
  bool CrampDriven = false
);

/// <summary>
/// The long flask's cope cycle as a pure function, callable without a world. The drag-only verbs resolve
/// as <see cref="ExpandedLib.Industry.Casting.SandStationLogic.Decide"/> does.
/// </summary>
public static class CopeLogic {
  /// <summary>The lang code of a refusal, or <c>null</c> when <paramref name="action"/> is not one.</summary>
  public static string? RefusalCode(CopeAction action) =>
    action switch {
      CopeAction.NeedsCope => "iiex-longflask-needscope",
      CopeAction.CopeClosed => "iiex-longflask-copeclosed",
      CopeAction.CopeBlocked => "iiex-longflask-copeblocked",
      CopeAction.OpenWork => "iiex-longflask-openwork",
      CopeAction.NoPattern => "iiex-longflask-nopattern",
      CopeAction.CloseFirst => "iiex-longflask-closefirst",
      CopeAction.Bedded => "exlib-sandstation-bedded",
      CopeAction.Wedged => "iiex-longflask-wedged",
      CopeAction.LiftFirst => "iiex-longflask-liftfirst",
      CopeAction.TooHot => "exlib-sandstation-toohot",
      CopeAction.LiftHot => "iiex-longflask-lifthot",
      CopeAction.UnwedgeHot => "iiex-longflask-unwedgehot",
      _ => null,
    };

  /// <summary>Resolves a right-click on a box of the long flask into the one action it performs.</summary>
  /// <param name="state">The flask's state.</param>
  /// <param name="held">What the player holds.</param>
  /// <param name="box">The box clicked.</param>
  public static CopeAction Decide(CopeState state, HeldKind held, CopeBox box) {
    bool closed = state.Fitted && !state.Open;
    bool hasMetal = state.Metal != MetalState.None;

    switch (box) {
      case CopeBox.Body:
        if (held != HeldKind.CopeParts || state.Fitted)
          return CopeAction.None;
        return state.CellsFree ? CopeAction.Fit : CopeAction.CopeBlocked;

      case CopeBox.Cell:
        if (hasMetal) {
          if (held != HeldKind.Empty)
            return CopeAction.None;
          if (closed)
            return CopeAction.LiftFirst;
          return state.Metal == MetalState.Hardened
            ? CopeAction.Harvest
            : CopeAction.TooHot;
        }
        switch (held) {
          case HeldKind.Sand:
            if (state.Impression == ImpressionKind.Closed)
              return CopeAction.Bedded;
            return state.Sand != SandLevel.Full
              ? CopeAction.RamSand
              : CopeAction.None;
          case HeldKind.OpenPattern:
          case HeldKind.ClosedPattern:
            return DecidePattern(state, held, closed);
          default:
            return CopeAction.None;
        }

      case CopeBox.Cope:
        if (!state.Fitted)
          return CopeAction.None;
        if (held is HeldKind.OpenPattern or HeldKind.ClosedPattern)
          return closed ? CopeAction.CopeClosed : CopeAction.None;
        if (held == HeldKind.Empty && state.Open)
          return DecideClose(state);
        if (held == HeldKind.Empty)
          return DecideLift(state);
        if (held == HeldKind.Sand) {
          if (state.Open)
            return CopeAction.CloseFirst;
          return state.CopeSand != SandLevel.Full && !hasMetal
            ? CopeAction.RamCope
            : CopeAction.None;
        }
        return CopeAction.None;

      case CopeBox.Cramp:
        if (!state.Fitted || held != HeldKind.Hammer)
          return CopeAction.None;
        if (state.Open)
          return CopeAction.CloseFirst;
        if (!state.CrampDriven)
          return CopeAction.Wedge;
        return state.Metal == MetalState.Liquid
          ? CopeAction.UnwedgeHot
          : CopeAction.Unwedge;

      default:
        return CopeAction.None;
    }
  }

  private static CopeAction DecidePattern(
    CopeState state,
    HeldKind held,
    bool closed
  ) {
    if (closed)
      return CopeAction.CopeClosed;
    if (held == HeldKind.ClosedPattern) {
      if (!state.Fitted)
        return CopeAction.NeedsCope;
      if (
        state.Impression == ImpressionKind.None
        && state.Sand == SandLevel.Full
      )
        return CopeAction.Imprint;
      if (state.Impression == ImpressionKind.Closed)
        return CopeAction.Press;
      return CopeAction.None;
    }
    if (state.Sand != SandLevel.Full)
      return CopeAction.None;
    return state.Impression switch {
      ImpressionKind.None => CopeAction.Imprint,
      ImpressionKind.Open => CopeAction.Press,
      _ => CopeAction.None,
    };
  }

  private static CopeAction DecideClose(CopeState state) {
    if (state.Impression == ImpressionKind.Open)
      return CopeAction.OpenWork;
    if (state.Impression != ImpressionKind.Closed || state.Pieces < 1)
      return CopeAction.NoPattern;
    return CopeAction.Close;
  }

  private static CopeAction DecideLift(CopeState state) {
    if (state.Wedged)
      return CopeAction.Wedged;
    return state.Metal == MetalState.Liquid
      ? CopeAction.LiftHot
      : CopeAction.Lift;
  }
}
