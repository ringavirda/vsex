using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using NSubstitute;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where a firebox furnace's chamber settles on the draught its own stack gives.</summary>
internal static class DraughtSettle {
  /// <summary>The air factor the furnace's draught gives at <paramref name="gasC"/>.</summary>
  /// <param name="be">A firebox or shaft furnace.</param>
  /// <param name="gasC">Heat of the gas in the stack, in degrees C.</param>
  /// <param name="heightM">Stack height in m.</param>
  public static float Natural(
    object be,
    float gasC,
    float heightM,
    bool damperOpen = true,
    bool venting = false
  ) =>
    (float)
      ReflectionHelpers.Invoke(
        be,
        "NaturalDraughtAt",
        gasC,
        heightM,
        damperOpen,
        venting
      )!;

  /// <summary>The chamber heat in degrees C the furnace settles at with a full firebox: the balance's process
  /// temperature fed back as the gas heat until it moves less than 0.01 C.</summary>
  /// <param name="be">A firebox furnace.</param>
  /// <param name="heightM">Stack height in m.</param>
  public static float Settles(
    object be,
    float heightM,
    bool damperOpen = true,
    bool venting = false
  ) {
    int units = (int)ReflectionHelpers.GetProperty(be, "ChargeCapacityUnits")!;
    float ambient = (float)ReflectionHelpers.GetProperty(be, "_ambientTemp")!;
    float heat = (float)ReflectionHelpers.GetProperty(be, "IgnitionTemp")!;
    bool converged = false;
    for (int i = 0; i < 2000 && !converged; i++) {
      var hb = (HeatBalance)
        ReflectionHelpers.Invoke(
          be,
          "ComputeHeatBalanceAt",
          new BurdenMix(0f, 0f, units),
          0f,
          ambient,
          units,
          Natural(be, heat, heightM, damperOpen, venting)
        )!;
      float moved = System.Math.Abs(hb.TProcess - heat);
      heat = hb.TProcess;
      converged = moved < 0.01f;
    }
    Assert.True(converged, "the settle did not converge in 2000 steps");
    return heat;
  }

  /// <summary>The arguments the furnace's HUD gave the translation service for <paramref name="key"/>, or
  /// null when it read no such line.</summary>
  /// <param name="be">A furnace; its <c>AppendHeatExtras</c> is run.</param>
  /// <param name="key">The full lang key, with its mod prefix.</param>
  public static object[]? Readout(
    object be,
    string key,
    string method = "AppendHeatExtras"
  ) {
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();
    ReflectionHelpers.Invoke(be, method, new System.Text.StringBuilder());
    return TestLang
      .Service.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "Get")
      .Select(c => c.GetArguments())
      .Where(a => (string?)a[0] == key)
      .Select(a => (object[])a[1]!)
      .FirstOrDefault();
  }
}
