using IronIndustryExpanded.Structures.Casting.Beds;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the long flask's cope cycle: one row per action and per refusal, each with an input only its own guard rejects.</summary>
public class CopeLogicTests {
  // Fitted, thrown back, a full empty drag and nothing poured.
  private static readonly CopeState Ready = new(
    SandLevel.Full,
    ImpressionKind.None,
    0,
    true,
    true,
    SandLevel.Empty,
    false,
    MetalState.None,
    true
  );

  // Closed over a struck drag with one closed piece bedded.
  private static readonly CopeState Shut = Ready with {
    Sand = SandLevel.Half,
    Impression = ImpressionKind.Closed,
    Pieces = 1,
    Open = false,
  };

  private static CopeAction Act(CopeState s, HeldKind h, CopeBox b) =>
    CopeLogic.Decide(s, h, b);

  #region Actions

  [Fact]
  public void Parts_on_the_body_fit_the_cope() {
    CopeState unfitted = Ready with { Fitted = false };
    Assert.Equal(
      CopeAction.Fit,
      Act(unfitted, HeldKind.CopeParts, CopeBox.Body)
    );
  }

  [Fact]
  public void Parts_on_a_fitted_cope_do_nothing() {
    Assert.Equal(CopeAction.None, Act(Ready, HeldKind.CopeParts, CopeBox.Body));
  }

  [Fact]
  public void Other_things_on_the_body_do_nothing() {
    CopeState unfitted = Ready with { Fitted = false };
    Assert.Equal(CopeAction.None, Act(unfitted, HeldKind.Other, CopeBox.Body));
  }

  [Fact]
  public void Sand_rams_a_short_drag() {
    CopeState bare = Ready with { Sand = SandLevel.Empty };
    Assert.Equal(CopeAction.RamSand, Act(bare, HeldKind.Sand, CopeBox.Cell));
  }

  [Fact]
  public void Sand_on_a_full_drag_does_nothing() {
    Assert.Equal(CopeAction.None, Act(Ready, HeldKind.Sand, CopeBox.Cell));
  }

  [Fact]
  public void An_open_pattern_imprints_a_full_drag() {
    Assert.Equal(
      CopeAction.Imprint,
      Act(Ready, HeldKind.OpenPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void An_open_pattern_presses_an_open_impression() {
    CopeState opened = Ready with {
      Impression = ImpressionKind.Open,
      Pieces = 1,
    };
    Assert.Equal(
      CopeAction.Press,
      Act(opened, HeldKind.OpenPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void An_open_pattern_on_a_struck_drag_does_nothing() {
    Assert.Equal(
      CopeAction.None,
      Act(Shut with { Open = true }, HeldKind.OpenPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void An_open_pattern_on_a_bare_drag_does_nothing() {
    CopeState bare = Ready with { Sand = SandLevel.Empty };
    Assert.Equal(
      CopeAction.None,
      Act(bare, HeldKind.OpenPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void A_closed_pattern_imprints_a_full_drag() {
    Assert.Equal(
      CopeAction.Imprint,
      Act(Ready, HeldKind.ClosedPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void A_closed_pattern_on_a_bare_drag_does_nothing() {
    CopeState bare = Ready with { Sand = SandLevel.Empty };
    Assert.Equal(
      CopeAction.None,
      Act(bare, HeldKind.ClosedPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void A_closed_pattern_presses_a_struck_drag() {
    Assert.Equal(
      CopeAction.Press,
      Act(Shut with { Open = true }, HeldKind.ClosedPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void A_closed_pattern_on_an_open_impression_does_nothing() {
    CopeState opened = Ready with {
      Impression = ImpressionKind.Open,
      Pieces = 1,
    };
    Assert.Equal(
      CopeAction.None,
      Act(opened, HeldKind.ClosedPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void An_empty_hand_closes_the_cope_over_a_bedded_piece() {
    Assert.Equal(
      CopeAction.Close,
      Act(Shut with { Open = true }, HeldKind.Empty, CopeBox.Cope)
    );
  }

  [Fact]
  public void Sand_rams_the_closed_cope() {
    Assert.Equal(CopeAction.RamCope, Act(Shut, HeldKind.Sand, CopeBox.Cope));
  }

  [Fact]
  public void Sand_on_a_rammed_cope_does_nothing() {
    CopeState rammed = Shut with { CopeSand = SandLevel.Full };
    Assert.Equal(CopeAction.None, Act(rammed, HeldKind.Sand, CopeBox.Cope));
  }

  [Fact]
  public void Sand_on_a_poured_cope_does_nothing() {
    CopeState poured = Shut with { Metal = MetalState.Liquid, Wedged = true };
    Assert.Equal(CopeAction.None, Act(poured, HeldKind.Sand, CopeBox.Cope));
  }

  [Fact]
  public void A_hammer_wedges_the_closed_cramps() {
    Assert.Equal(CopeAction.Wedge, Act(Shut, HeldKind.Hammer, CopeBox.Cramp));
  }

  [Fact]
  public void A_hammer_knocks_the_wedges_out_once_cold() {
    CopeState cold = Shut with {
      Wedged = true,
      CrampDriven = true,
      Metal = MetalState.Hardened,
    };
    Assert.Equal(CopeAction.Unwedge, Act(cold, HeldKind.Hammer, CopeBox.Cramp));
  }

  [Fact]
  public void Anything_but_a_hammer_on_a_cramp_does_nothing() {
    Assert.Equal(CopeAction.None, Act(Shut, HeldKind.Sand, CopeBox.Cramp));
  }

  [Fact]
  public void A_cramp_or_cope_of_an_unfitted_flask_does_nothing() {
    CopeState unfitted = Ready with { Fitted = false };
    Assert.Equal(
      CopeAction.None,
      Act(unfitted, HeldKind.Hammer, CopeBox.Cramp)
    );
    Assert.Equal(CopeAction.None, Act(unfitted, HeldKind.Empty, CopeBox.Cope));
  }

  [Fact]
  public void An_empty_hand_lifts_an_unwedged_cope() {
    CopeState cold = Shut with { Metal = MetalState.Hardened };
    Assert.Equal(CopeAction.Lift, Act(cold, HeldKind.Empty, CopeBox.Cope));
  }

  [Fact]
  public void An_empty_hand_shakes_out_a_hardened_casting() {
    CopeState cold = Shut with { Open = true, Metal = MetalState.Hardened };
    Assert.Equal(CopeAction.Harvest, Act(cold, HeldKind.Empty, CopeBox.Cell));
  }

  [Fact]
  public void Anything_in_hand_over_metal_does_nothing() {
    CopeState cold = Shut with { Open = true, Metal = MetalState.Hardened };
    Assert.Equal(CopeAction.None, Act(cold, HeldKind.Sand, CopeBox.Cell));
  }

  #endregion

  #region Refusals

  [Fact]
  public void A_closed_pattern_with_no_cope_is_refused() {
    CopeState unfitted = Ready with { Fitted = false };
    Assert.Equal(
      CopeAction.NeedsCope,
      Act(unfitted, HeldKind.ClosedPattern, CopeBox.Cell)
    );
  }

  [Fact]
  public void An_open_pattern_with_no_cope_is_not_refused() {
    CopeState unfitted = Ready with { Fitted = false };
    Assert.Equal(
      CopeAction.Imprint,
      Act(unfitted, HeldKind.OpenPattern, CopeBox.Cell)
    );
  }

  [Theory]
  [InlineData(HeldKind.OpenPattern)]
  [InlineData(HeldKind.ClosedPattern)]
  public void Any_pattern_under_a_closed_cope_is_refused(HeldKind pattern) {
    Assert.Equal(CopeAction.CopeClosed, Act(Shut, pattern, CopeBox.Cell));
  }

  [Fact]
  public void Fitting_with_a_cell_taken_is_refused() {
    CopeState taken = Ready with { Fitted = false, CellsFree = false };
    Assert.Equal(
      CopeAction.CopeBlocked,
      Act(taken, HeldKind.CopeParts, CopeBox.Body)
    );
  }

  [Fact]
  public void Closing_over_open_work_is_refused() {
    CopeState opened = Ready with {
      Impression = ImpressionKind.Open,
      Pieces = 1,
    };
    Assert.Equal(
      CopeAction.OpenWork,
      Act(opened, HeldKind.Empty, CopeBox.Cope)
    );
  }

  [Fact]
  public void Closing_over_a_drag_with_no_impression_is_refused() {
    CopeState bare = Ready with { Pieces = 1 };
    Assert.Equal(CopeAction.NoPattern, Act(bare, HeldKind.Empty, CopeBox.Cope));
  }

  [Fact]
  public void Closing_over_an_impression_with_no_piece_bedded_is_refused() {
    CopeState none = Shut with { Open = true, Pieces = 0 };
    Assert.Equal(CopeAction.NoPattern, Act(none, HeldKind.Empty, CopeBox.Cope));
  }

  [Fact]
  public void Ramming_the_open_cope_is_refused() {
    Assert.Equal(
      CopeAction.CloseFirst,
      Act(Shut with { Open = true }, HeldKind.Sand, CopeBox.Cope)
    );
  }

  [Fact]
  public void Wedging_the_open_cope_is_refused() {
    Assert.Equal(
      CopeAction.CloseFirst,
      Act(Shut with { Open = true }, HeldKind.Hammer, CopeBox.Cramp)
    );
  }

  [Fact]
  public void Ramming_a_drag_that_holds_a_closed_piece_is_refused() {
    Assert.Equal(
      CopeAction.Bedded,
      Act(Shut with { Open = true }, HeldKind.Sand, CopeBox.Cell)
    );
  }

  [Fact]
  public void Lifting_a_wedged_cope_is_refused() {
    CopeState wedged = Shut with { Wedged = true, Metal = MetalState.Hardened };
    Assert.Equal(CopeAction.Wedged, Act(wedged, HeldKind.Empty, CopeBox.Cope));
  }

  [Fact]
  public void Lifting_over_liquid_metal_is_refused() {
    CopeState liquid = Shut with { Metal = MetalState.Liquid };
    Assert.Equal(CopeAction.LiftHot, Act(liquid, HeldKind.Empty, CopeBox.Cope));
  }

  [Fact]
  public void Knocking_the_wedges_out_over_liquid_metal_is_refused() {
    CopeState liquid = Shut with {
      Wedged = true,
      CrampDriven = true,
      Metal = MetalState.Liquid,
    };
    Assert.Equal(
      CopeAction.UnwedgeHot,
      Act(liquid, HeldKind.Hammer, CopeBox.Cramp)
    );
  }

  [Fact]
  public void Shaking_out_with_the_cope_closed_is_refused() {
    CopeState cold = Shut with { Metal = MetalState.Hardened };
    Assert.Equal(CopeAction.LiftFirst, Act(cold, HeldKind.Empty, CopeBox.Cell));
  }

  [Fact]
  public void Shaking_out_a_liquid_casting_is_refused() {
    CopeState liquid = Shut with { Open = true, Metal = MetalState.Liquid };
    Assert.Equal(CopeAction.TooHot, Act(liquid, HeldKind.Empty, CopeBox.Cell));
  }

  [Theory]
  [InlineData(CopeAction.NeedsCope, "iiex-longflask-needscope")]
  [InlineData(CopeAction.CopeClosed, "iiex-longflask-copeclosed")]
  [InlineData(CopeAction.CopeBlocked, "iiex-longflask-copeblocked")]
  [InlineData(CopeAction.OpenWork, "iiex-longflask-openwork")]
  [InlineData(CopeAction.NoPattern, "iiex-longflask-nopattern")]
  [InlineData(CopeAction.CloseFirst, "iiex-longflask-closefirst")]
  [InlineData(CopeAction.Bedded, "exlib-sandstation-bedded")]
  [InlineData(CopeAction.Wedged, "iiex-longflask-wedged")]
  [InlineData(CopeAction.LiftFirst, "iiex-longflask-liftfirst")]
  [InlineData(CopeAction.TooHot, "exlib-sandstation-toohot")]
  [InlineData(CopeAction.LiftHot, "iiex-longflask-lifthot")]
  [InlineData(CopeAction.UnwedgeHot, "iiex-longflask-unwedgehot")]
  public void Each_refusal_names_its_lang_code(CopeAction action, string code) {
    Assert.Equal(code, CopeLogic.RefusalCode(action));
  }

  [Fact]
  public void An_action_names_no_lang_code() {
    Assert.Null(CopeLogic.RefusalCode(CopeAction.Lift));
  }

  #endregion
}
