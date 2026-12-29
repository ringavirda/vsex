using System;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A banked hearth's fall by the calendar and its saved anchor.</summary>
public class BankCurveTests {
  private const float Tau = 10f;
  private const float Out = 500f;
  private const float Lift = 100f;

  private static HeatBody Hearth(float temperature) {
    var body = new HeatBody { Ambient = 20f };
    body.Set(temperature);
    return body;
  }

  // One read of the curve, put on the hearth as a host does.
  private static float Read(
    BankCurve curve,
    HeatBody body,
    double now,
    float tickHours,
    float liftC = Lift
  ) {
    body.Set(curve.Read(body, now, tickHours, liftC, Tau, Out));
    return body.Temperature;
  }

  [Fact]
  public void FallsByNewtonsLawTowardAmbientPlusTheLift() {
    var curve = new BankCurve();
    // 120 + (1500 - 120) / e
    Assert.Equal(627.6736f, Read(curve, Hearth(1500f), 100, 10f), 3);
    Assert.Equal(Lift, curve.Lift);
  }

  // From 1500 it reaches 500 after 10 ln(1380 / 380) = 12.8967 h, then falls 7.1033 h toward 20.
  [Fact]
  public void UnderTheOutTemperatureTheLiftIsGone() =>
    Assert.Equal(255.9108f, Read(new BankCurve(), Hearth(1500f), 100, 20f), 2);

  [Fact]
  public void OneStepAndAHundredLandOnTheSameTemperature() {
    float once = Read(new BankCurve(), Hearth(1500f), 100, 20f);

    var curve = new BankCurve();
    HeatBody body = Hearth(1500f);
    Read(curve, body, 100, 0f);
    for (int i = 1; i <= 100; i++)
      Read(curve, body, 100 + i * 0.2, 0f);

    Assert.InRange(body.Temperature - once, -1e-3f, 1e-3f);
  }

  [Fact]
  public void TheCalendarGapCountsOverAShorterTick() {
    var curve = new BankCurve();
    HeatBody body = Hearth(1500f);
    Read(curve, body, 100, 1f);
    Read(curve, body, 109, 1f);
    Assert.Equal(627.6736f, body.Temperature, 3);
    Assert.Equal(9f, curve.Gap);
    Assert.Equal(9f, curve.TakeGap());
    Assert.Equal(0f, curve.Gap);
  }

  [Fact]
  public void ANewLiftStartsFromTheLastReading() {
    var curve = new BankCurve();
    HeatBody body = Hearth(1500f);
    float first = Read(curve, body, 100, 5f);
    float second = Read(curve, body, 105, 0f, 0f);
    Assert.Equal((float)(20 + (first - 20) * Math.Exp(-0.5)), second, 3);
    Assert.Equal(0f, curve.Lift);
  }

  [Fact]
  public void AHearthMovedOffItsReadingIsAnchoredAnew() {
    var curve = new BankCurve();
    HeatBody body = Hearth(1500f);
    Read(curve, body, 100, 5f);
    body.Set(1000f);
    Assert.Equal(
      (float)(120 + 880 * Math.Exp(-0.1)),
      Read(curve, body, 300, 1f),
      3
    );
  }

  [Fact]
  public void RestHoldsTheTemperatureTheHostSettlesOn() {
    var curve = new BankCurve();
    HeatBody body = Hearth(1500f);
    Read(curve, body, 100, 5f);
    body.Set(20f);
    curve.Rest(20f);
    // Still anchored at the cut, so the read is on the old curve and not on a hearth at 20.
    Assert.Equal(
      (float)(120 + 1380 * Math.Exp(-0.6)),
      Read(curve, body, 101, 0f),
      3
    );
  }

  [Theory]
  [InlineData(1500, 12.896675)]
  [InlineData(500, 0)]
  [InlineData(300, 0)]
  public void OutHoursRunToTheOutTemperature(double from, double hours) =>
    Assert.Equal(hours, BankCurve.OutHoursFrom(from, 120, Tau, Out), 5);

  [Fact]
  public void SavesItsAnchorUnderTheHostsKey() {
    var curve = new BankCurve();
    HeatBody body = Hearth(1500f);
    Read(curve, body, 100, 5f);

    var state = new ExBlockState();
    curve.Declare(state, "bank");
    var tree = new TreeAttribute();
    state.ToTree(tree);
    ITreeAttribute sub = tree.GetTreeAttribute("bank")!;
    Assert.Equal(1500f, sub.GetFloat("from"));
    Assert.Equal(Lift, sub.GetFloat("lift"));
    Assert.Equal(body.Temperature, sub.GetFloat("reading"));
    Assert.Equal(5.0, sub.GetDouble("hours"));
    Assert.Equal(100.0, sub.GetDouble("seen"));

    var back = new BankCurve();
    var read = new ExBlockState();
    back.Declare(read, "bank");
    read.FromTree(tree, null!);
    Assert.Equal(627.6736f, Read(back, body, 105, 0f), 3);
  }

  [Fact]
  public void ATreeWithoutTheAnchorHoldsNone() {
    var curve = new BankCurve();
    HeatBody body = Hearth(1500f);
    Read(curve, body, 100, 5f);

    var state = new ExBlockState();
    curve.Declare(state, "bank");
    state.FromTree(new TreeAttribute(), null!);
    Assert.Equal(0f, curve.Lift);
    Assert.Equal(
      (float)(120 + (body.Temperature - 120) * Math.Exp(-0.1)),
      Read(curve, body, 500, 1f),
      3
    );
  }
}
