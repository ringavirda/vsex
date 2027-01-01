using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.Structures.Furnaces;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins Rankine's head, the mass it moves and the air factor it gives.</summary>
public class StackDraughtTests {
  #region Rankine's rule

  private const float PuddlingFlueM2 = 0.372f;

  private static StackDraughtRates Rates => BlockEntityFurnaceCore.DraughtRates;

  [Fact]
  public void Head_is_linear_in_height() {
    float one = StackDraught.HeadPa(1, 1470.8f, 20f, Rates);

    Assert.Equal(107.2f, StackDraught.HeadPa(11, 1470.8f, 20f, Rates), 0.2f);
    Assert.Equal(11 * one, StackDraught.HeadPa(11, 1470.8f, 20f, Rates), 0.01f);
  }

  [Fact]
  public void A_stack_at_the_airs_heat_draws_nothing() {
    Assert.Equal(0f, StackDraught.HeadPa(11, 20f, 20f, Rates));
    Assert.Equal(
      0f,
      StackDraught.FuelKgPerHour(11, 20f, 20f, PuddlingFlueM2, 15f, 12f, Rates)
    );
  }

  [Fact]
  public void The_digests_puddling_row() {
    Assert.Equal(67.3f, StackDraught.HeadPa(10.97f, 317.8f, 10f, Rates), 0.3f);
    Assert.Equal(
      128f,
      StackDraught.FuelKgPerHour(
        10.97f,
        317.8f,
        10f,
        0.3716f,
        17.07f,
        12f,
        Rates
      ),
      1f
    );
  }

  [Fact]
  public void Mass_through_the_stack_peaks_near_25_over_12() {
    float At(float gasC) =>
      StackDraught.FuelKgPerHour(
        11,
        gasC,
        20f,
        PuddlingFlueM2,
        15f,
        12f,
        Rates
      );

    Assert.True(At(338f) > At(200f), $"338 C {At(338f)}, 200 C {At(200f)}");
    Assert.True(At(338f) > At(600f), $"338 C {At(338f)}, 600 C {At(600f)}");
  }

  [Fact]
  public void A_deep_bed_burns_less() {
    float flueLength = 15f;
    float fl =
      IiexValues.FlueFriction
      * flueLength
      / ((float)Math.Sqrt(PuddlingFlueM2) / 4f);
    float shallow = StackDraught.FuelKgPerHour(
      11,
      1470.8f,
      20f,
      PuddlingFlueM2,
      flueLength,
      12f,
      Rates
    );
    float deep = StackDraught.FuelKgPerHour(
      11,
      1470.8f,
      20f,
      PuddlingFlueM2,
      flueLength,
      60f,
      Rates
    );

    float expected = (float)Math.Sqrt((13f + fl) / (61f + fl));
    Assert.Equal(expected, deep / shallow, expected * 0.005f);
  }

  [Fact]
  public void The_puddling_stack_draws_over_its_need() {
    float w = StackDraught.FuelKgPerHour(
      11,
      1470.8f,
      20f,
      PuddlingFlueM2,
      15f,
      12f,
      Rates
    );

    Assert.Equal(94.7f, w, 0.5f);
    Assert.True(w > IiexValues.PuddlingFiringKgPerHour);
  }

  [Fact]
  public void Air_factor_caps_at_the_top() {
    Assert.Equal(0.74738f, StackDraught.AirFactor(1.5f, Rates), 5);
    Assert.Equal(0.37369f, StackDraught.AirFactor(0.5f, Rates), 5);
    Assert.Equal(0f, StackDraught.AirFactor(-1f, Rates), 5);
  }

  #endregion

  #region Several flues on one bore

  private const float FlueSideM = 11f / 16f;

  private static StackBore Bore(int courses) =>
    new(courses + 1.75f, 1f, FlueSideM);

  private static float KgPerHour(float kgPerSecond) =>
    kgPerSecond / StackDraught.GasKgPerSecond(1f, Rates);

  private static StackInlet Boiler(float own, float shared, float turn = 1f) =>
    new(
      288f,
      0.96f,
      12f + turn,
      24f + own,
      shared,
      MostKgPerSecond: StackDraught.GasKgPerSecond(134f, Rates)
    );

  // One boiler at the front and `sides` boilers on each side run, the farthest first.
  private static int[] BoilersBurn(int courses, float airC, params int[] sides) {
    StackRun[] runs = [new(1, 0f), .. sides.Select(n => new StackRun(n, 1f))];
    StackInlet[] inlets =
    [
      Boiler(0f, 0f, 0f),
      .. sides.SelectMany(n =>
        Enumerable.Range(0, n).Reverse().Select(i => Boiler(1.5f, 2.5f + 3 * i))
      ),
    ];
    var flows = new float[inlets.Length];
    StackDraught.MixedGasC(Bore(courses), airC, 0.012f, runs, inlets, flows);
    return [.. flows.Select(f => (int)MathF.Round(KgPerHour(f)))];
  }

  [Theory]
  [InlineData(15f, new int[0], new[] { 134 })]
  [InlineData(30f, new int[0], new[] { 134 })]
  [InlineData(15f, new[] { 1 }, new[] { 134, 134 })]
  [InlineData(15f, new[] { 1, 1 }, new[] { 134, 134, 134 })]
  [InlineData(30f, new[] { 1, 1 }, new[] { 134, 129, 129 })]
  [InlineData(15f, new[] { 2, 1 }, new[] { 134, 117, 118, 130 })]
  [InlineData(30f, new[] { 2, 1 }, new[] { 133, 110, 111, 123 })]
  [InlineData(15f, new[] { 2, 2 }, new[] { 133, 111, 112, 111, 112 })]
  [InlineData(30f, new[] { 2, 2 }, new[] { 126, 105, 106, 105, 106 })]
  [InlineData(15f, new[] { 3, 3 }, new[] { 124, 89, 89, 92, 89, 89, 92 })]
  [InlineData(30f, new[] { 3, 3 }, new[] { 117, 84, 84, 87, 84, 84, 87 })]
  // Fails when a run loses nothing in its shared flue, or in its turn into the bore.
  public void Boilers_on_eight_courses_burn_what_the_chimney_leaves_them(
    float airC,
    int[] sides,
    int[] kgPerHour
  ) => Assert.Equal(kgPerHour, BoilersBurn(8, airC, sides));

  [Theory]
  [InlineData(8, 111, 105)]
  [InlineData(10, 121, 114)]
  [InlineData(12, 131, 123)]
  [InlineData(13, 134, 127)]
  [InlineData(14, 134, 131)]
  [InlineData(16, 134, 134)]
  // Fails when the height does not reach the head.
  public void The_least_of_five_boilers_burns_more_with_every_course(
    int courses,
    int at15,
    int at30
  ) {
    Assert.Equal(at15, BoilersBurn(courses, 15f, 2, 2).Min());
    Assert.Equal(at30, BoilersBurn(courses, 30f, 2, 2).Min());
  }

  [Theory]
  [InlineData(8, 0.56, 0.65)]
  [InlineData(12, 0.62, 0.73)]
  [InlineData(16, 0.67, 0.80)]
  // Fails when a hood's air is not warmed by its fire, or the forges' gas is reckoned lighter than air.
  public void A_hollow_fire_beside_hoods_gets_more_the_higher_the_stack(
    int courses,
    double least,
    double most
  ) {
    Assert.Equal(least, Share(1, 27f), 1e-9);
    Assert.Equal(most, Share(2, 54f), 1e-9);

    double Share(int hoodsASide, float kw) {
      IEnumerable<StackInlet> hoods = Enumerable
        .Range(0, hoodsASide)
        .Reverse()
        .Select(i => new StackInlet(0f, 1f, 3.6f, 1.5f, 5f + 3 * i, kw));
      StackInlet[] inlets =
      [
        .. hoods,
        .. hoods,
        new(300f, 1f, 0f, 2f, 0f, FixedKgPerSecond: 0.55f),
      ];
      float gasC = StackDraught.MixedGasC(
        Bore(courses),
        15f,
        0.012f,
        [new(hoodsASide, 1f), new(hoodsASide, 1f), new(1, 1f)],
        inlets,
        new float[inlets.Length]
      );
      return Math.Round(
        Math.Sqrt(StackDraught.HeadPa(courses + 2, gasC, 20f, Rates) / 55),
        2
      );
    }
  }

  [Fact]
  // Fails when cold air takes no part in the mixture.
  public void Cold_air_takes_draught_from_a_lit_boiler() {
    var flows = new float[2];
    float gasC = StackDraught.MixedGasC(
      Bore(8),
      15f,
      0.012f,
      [new(1, 0f), new(1, 1f)],
      [Boiler(0f, 0f, 0f), new(15f, 0.96f, 13f, 25.5f, 2.5f)],
      flows
    );

    Assert.Equal(134f, gasC, 1f);
    Assert.Equal(116f, KgPerHour(flows[0]), 1f);
  }

  [Fact]
  // Fails when an empty bore divides by its flow, or nearer inlets first are taken.
  public void An_empty_bore_holds_the_outside_air_and_a_run_begins_at_its_far_end() {
    Assert.Equal(
      15f,
      StackDraught.MixedGasC(Bore(8), 15f, 0.012f, [new(0, 1f)], [], [])
    );
    Assert.Throws<ArgumentException>(() =>
      StackDraught.MixedGasC(
        Bore(8),
        15f,
        0.012f,
        [new(2, 1f)],
        [Boiler(0f, 2f), Boiler(0f, 5f)],
        new float[2]
      )
    );
  }

  [Fact]
  // Fails when the reckoning allocates.
  public void Sharing_the_draught_allocates_nothing() {
    StackRun[] runs = [new(2, 1f)];
    StackInlet[] inlets = [Boiler(1f, 5f), new(0f, 1f, 3.6f, 1f, 2f, 40f)];
    var flows = new float[2];
    StackDraught.MixedGasC(Bore(8), 15f, 0.012f, runs, inlets, flows);

    long before = GC.GetAllocatedBytesForCurrentThread();
    StackDraught.MixedGasC(Bore(8), 15f, 0.012f, runs, inlets, flows);

    Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
  }

  #endregion
}
