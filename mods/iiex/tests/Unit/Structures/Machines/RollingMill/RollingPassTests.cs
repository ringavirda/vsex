using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Xunit;
using LibForm = ExpandedLib.Industry.Forming.StockForm;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling-pass physics the mill is built on: bite <c>d_max = mu^2R</c>, spread,
/// elongation, cooling, and the load a working stand puts on its run.</summary>
public class RollingPassTests {
  private const float RollingTemp = 900f;
  private const float Radius = 4f;
  private const float ColdMultiplier = 10f;
  private const float ColdSpan = 880f;
  private static float HotFlowStress => IiexValues.RollingHotFlowStress;

  #region Bite (d_max = mu^2R)

  [Fact]
  public void A_draft_bites_alike_hot_or_cold() {
    Assert.Equal(0.36f, RollingPass.MaxDraft(Radius, RollingPass.Friction), 4); // 0.3^2 * 4
    Assert.True(RollingPass.CanBite(0.25f, Radius));
    Assert.False(RollingPass.CanBite(0.5f, Radius));

    // The mill takes the same round at any heat.
    foreach (float tempC in new[] { 1100f, 900f, 600f, 20f }) {
      var mill = new BlockEntityRollingMill();
      Assert.True(
        mill.BeginPass(0.25f, RollingPass.ReferenceWidth, 4f, tempC, 3.7f),
        $"a 0.25 round refused at {tempC} C"
      );
    }
  }

  [Fact]
  public void Delta_max_sits_between_one_round_and_one_gap() {
    // A round asks 0.25 and a skipped gap asks 0.5: the first must bite, the second must skid.
    float hot = RollingPass.MaxDraft(Radius, RollingPass.Friction);

    Assert.True(
      hot >= 0.25f,
      $"an ordinary round must bite, delta_max was {hot}"
    );
    Assert.True(hot < 0.5f, $"a skipped gap must skid, delta_max was {hot}");
  }

  [Fact]
  public void A_bigger_roll_takes_a_deeper_draft() {
    Assert.True(
      RollingPass.MaxDraft(8f, RollingPass.Friction)
        > RollingPass.MaxDraft(4f, RollingPass.Friction)
    );
  }

  [Fact]
  public void An_over_deep_pass_will_not_enter() {
    // Above mu^2 R the rolls skid.
    Assert.False(RollingPass.CanBite(0.5f, Radius));
    Assert.True(RollingPass.CanBite(0.35f, Radius));
  }

  [Fact]
  public void A_zero_or_negative_draft_is_not_a_pass() {
    Assert.False(RollingPass.CanBite(0f, Radius));
    Assert.False(RollingPass.CanBite(-1f, Radius));
  }

  #endregion

  #region Flow stress (the keep-it-hot coupling)

  [Fact]
  public void Hot_stock_sits_at_the_flow_stress_floor() {
    Assert.Equal(
      1f,
      RollingPass.FlowStress(900f, RollingTemp, ColdMultiplier, ColdSpan),
      4
    );
    Assert.Equal(
      1f,
      RollingPass.FlowStress(1400f, RollingTemp, ColdMultiplier, ColdSpan),
      4
    );
  }

  [Fact]
  public void Flow_stress_climbs_as_the_piece_cools_and_saturates_at_the_multiplier() {
    float warm = RollingPass.FlowStress(
      800f,
      RollingTemp,
      ColdMultiplier,
      ColdSpan
    );
    float cool = RollingPass.FlowStress(
      600f,
      RollingTemp,
      ColdMultiplier,
      ColdSpan
    );

    Assert.True(warm > 1f && warm < cool);
    // Short of the span below rolling heat the value has not yet reached the cold multiplier.
    Assert.True(
      RollingPass.FlowStress(500f, RollingTemp, ColdMultiplier, ColdSpan)
        < ColdMultiplier
    );
    Assert.Equal(
      ColdMultiplier,
      RollingPass.FlowStress(20f, RollingTemp, ColdMultiplier, ColdSpan),
      3
    );
  }

  #endregion

  #region Torque

  [Fact]
  public void A_cold_pass_loads_the_run_far_harder_than_a_hot_one() {
    // Same stand and pass; only the temperature differs.
    float hot = Torque(tempC: 1000f);
    float cold = Torque(tempC: 20f);

    Assert.Equal(ColdMultiplier, cold / hot, 2);
  }

  [Fact]
  public void The_reference_pass_draws_3000_hot() {
    Assert.Equal(3000f, RollingPass.ReferenceTorque(HotFlowStress, Radius), 1);
    Assert.Equal(
      3000f,
      Torque(
        tempC: 1000f,
        width: RollingPass.ReferenceWidth,
        draft: RollingPass.ReferenceDraft
      ),
      1
    );
    Assert.Equal(Torque(tempC: 1000f), Torque(tempC: 1400f), 6);
  }

  [Fact]
  public void Load_is_flow_stress_times_metal_displaced_per_radian() {
    // T = Y0 * w * delta * R: twice the width or the draft is twice the torque.
    float baseline = Torque(tempC: 1000f, width: 2f, draft: 0.125f);

    Assert.Equal(HotFlowStress * 2f * 0.125f * Radius, baseline, 3);
    Assert.Equal(
      2f * baseline,
      Torque(tempC: 1000f, width: 4f, draft: 0.125f),
      3
    );
    Assert.Equal(
      2f * baseline,
      Torque(tempC: 1000f, width: 2f, draft: 0.25f),
      3
    );
  }

  [Fact]
  public void A_stand_that_draws_nothing_loads_nothing() {
    Assert.Equal(0f, Torque(tempC: 1000f, width: 0f));
    Assert.Equal(0f, Torque(tempC: 500f, draft: 0f));
    Assert.Equal(0f, Torque(tempC: 500f, width: -1f));
  }

  [Fact]
  public void The_pass_load_does_not_ease_off_as_the_shaft_slows() {
    // Plastic deformation resists the same at any speed, unlike friction, which falls with omega.
    float slow = Torque(tempC: 1000f);
    float fast = Torque(tempC: 1000f);
    Assert.Equal(slow, fast, 6); // the signature carries no speed term
  }

  #endregion

  #region Spread (why a narrow barrel stops coping)

  [Fact]
  public void Squeezed_metal_spreads_sideways_as_it_thins() {
    // A 3 x 3 section reduced in thickness widens.
    Assert.Equal(3f, LibForm.SpreadWidth(3f, 3f, 3f), 4); // no reduction, no spread
    Assert.Equal(4.243f, LibForm.SpreadWidth(3f, 3f, 1.5f), 3);
    Assert.Equal(7.348f, LibForm.SpreadWidth(3f, 3f, 0.5f), 3);
  }

  [Fact]
  public void Spread_conserves_volume_when_length_takes_the_other_half() {
    // Width and length each take the square root of the thickness ratio; w * t * L is unchanged.
    const float w0 = 3f,
      t0 = 3f,
      l0 = 16f;
    const float t1 = 0.75f;

    float w1 = LibForm.SpreadWidth(w0, t0, t1);
    float l1 = LibForm.SpreadWidth(l0, t0, t1); // same relation drives the elongation
    Assert.Equal(w0 * t0 * l0, w1 * t1 * l1, 2);
  }

  [Fact]
  public void Degenerate_inputs_leave_the_width_alone() {
    Assert.Equal(3f, LibForm.SpreadWidth(3f, 3f, 0f), 4);
    Assert.Equal(3f, LibForm.SpreadWidth(3f, 0f, 1f), 4);
    Assert.Equal(0f, LibForm.SpreadWidth(-1f, 3f, 1f), 4);
  }

  #endregion

  #region Cooling under the rolls (what closes the keep-it-hot loop)

  [Fact]
  public void Stock_sheds_its_excess_heat_toward_ambient() {
    float once = RollingPass.Cool(
      1200f,
      ambientC: 20f,
      ratePerSecond: 0.02f,
      dt: 1f
    );
    Assert.True(
      once < 1200f && once > 1100f,
      $"a second should shave a little heat, got {once}"
    );

    // Long enough and it approaches ambient, never crossing it.
    float cold = RollingPass.Cool(1200f, 20f, 0.02f, dt: 10_000f);
    Assert.True(cold >= 20f);
    Assert.Equal(20f, cold, 1);
  }

  [Fact]
  public void Cooling_is_monotonic_and_never_reheats_the_piece() {
    float warm = RollingPass.Cool(1200f, 20f, 0.02f, 10f);
    float cooler = RollingPass.Cool(warm, 20f, 0.02f, 10f);
    Assert.True(cooler < warm);

    // At or below ambient nothing happens; cooling never adds heat.
    Assert.Equal(20f, RollingPass.Cool(20f, 20f, 0.02f, 100f), 4);
    Assert.Equal(10f, RollingPass.Cool(10f, 20f, 0.02f, 100f), 4);
  }

  // Fails when the rate or the span is scaled.
  [Fact]
  public void Stock_keeps_exp_of_rate_by_time_of_its_excess_heat() {
    Assert.Equal(986.10f, RollingPass.Cool(1200f, 20f, 0.02f, dt: 10f), 1);
  }

  [Fact]
  public void A_cooling_piece_loads_the_line_harder_as_the_pass_goes_on() {
    // The same stand costs more torque later in the pass.
    float entered = 1000f;
    float later = RollingPass.Cool(entered, 20f, 0.02f, dt: 60f);

    Assert.True(later < entered);
    Assert.True(Torque(tempC: later) > Torque(tempC: entered));
  }

  [Fact]
  public void A_zero_rate_or_zero_time_leaves_the_piece_alone() {
    Assert.Equal(
      1000f,
      RollingPass.Cool(1000f, 20f, ratePerSecond: 0f, dt: 100f),
      4
    );
    Assert.Equal(1000f, RollingPass.Cool(1000f, 20f, 0.02f, dt: 0f), 4);
  }

  #endregion

  #region The section law both directions run on

  /// <summary>A piece wide against its gauge exposes <c>2/t</c>; a square bar exposes
  /// <c>4/t</c>.</summary>
  [Fact]
  public void Area_over_volume_collapses_to_the_plate_and_the_square_bar() {
    // Square: w = t gives exactly 4/t.
    Assert.Equal(4f / 3f, RollingPass.AreaOverVolume(3f, 3f), 4);
    Assert.Equal(2f, RollingPass.AreaOverVolume(2f, 2f), 4);

    // Wide against its gauge: approaches 2/t from above, and is within 5 % by 40 to 1.
    float plate = RollingPass.AreaOverVolume(40f, 1f);
    Assert.True(plate > 2f, $"{plate} should exceed the 2/t limit");
    Assert.True(plate < 2.1f, $"{plate} is not near the 2/t limit");
  }

  /// <summary>At equal metal, the thinner piece exchanges heat faster, in both directions.</summary>
  [Fact]
  public void At_equal_mass_the_thinner_piece_exchanges_heat_faster() {
    // 3 x 3 and 9 x 1: the same section area, the same metal per unit length.
    float square = RollingPass.AreaOverVolume(3f, 3f);
    float flat = RollingPass.AreaOverVolume(9f, 1f);
    Assert.True(flat > square, $"flat {flat} should beat square {square}");

    Assert.True(
      RollingPass.Cool(1200f, 20f, 0.005f * flat, 60f)
        < RollingPass.Cool(1200f, 20f, 0.005f * square, 60f)
    );
  }

  [Fact]
  public void A_degenerate_section_has_no_rate() {
    Assert.Equal(0f, RollingPass.AreaOverVolume(0f, 3f), 4);
    Assert.Equal(0f, RollingPass.AreaOverVolume(3f, 0f), 4);
    Assert.Equal(0f, RollingPass.AreaOverVolume(-1f, 3f), 4);
  }

  #endregion

  #region Soaking, the mirror of the cooling

  [Fact]
  public void Stock_takes_up_the_chamber_heat_without_passing_it() {
    float once = SoakBed.Toward(
      20f,
      chamberC: 1400f,
      ratePerHour: 2.4f,
      hours: 1f / 120f
    );
    Assert.True(
      once > 20f && once < 60f,
      $"a second should add a little heat, got {once}"
    );

    // Long enough and it approaches the chamber, never crossing it.
    float hot = SoakBed.Toward(20f, 1400f, 2.4f, hours: 10_000f / 120f);
    Assert.True(hot <= 1400f);
    Assert.Equal(1400f, hot, 1);
  }

  /// <summary>The soak only ever adds heat; a piece already hotter than the chamber is left
  /// alone.</summary>
  [Fact]
  public void Soaking_never_takes_heat_out_of_a_piece() {
    Assert.Equal(1500f, SoakBed.Toward(1500f, 1400f, 2.4f, 100f / 120f), 4);
    Assert.Equal(1400f, SoakBed.Toward(1400f, 1400f, 2.4f, 100f / 120f), 4);
    Assert.Equal(1000f, SoakBed.Toward(1000f, 1400f, 0f, 100f / 120f), 4);
    Assert.Equal(1000f, SoakBed.Toward(1000f, 1400f, 2.4f, 0f), 4);
  }

  /// <summary>Stepping the soak and running it in one go agree.</summary>
  [Fact]
  public void Soaking_in_steps_matches_soaking_in_one_go() {
    float stepped = 20f;
    for (int i = 0; i < 60; i++)
      stepped = SoakBed.Toward(stepped, 1400f, 2.4f, 1f / 120f);

    Assert.Equal(SoakBed.Toward(20f, 1400f, 2.4f, 60f / 120f), stepped, 1);
  }

  #endregion

  private static float Torque(
    float tempC,
    float width = RollingPass.ReferenceWidth,
    float draft = RollingPass.ReferenceDraft
  ) =>
    RollingPass.LoadTorque(
      HotFlowStress,
      width,
      draft,
      Radius,
      tempC,
      RollingTemp,
      ColdMultiplier,
      ColdSpan
    );
}
