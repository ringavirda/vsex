using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>What a retort furnace, with no stack of its own, reads to the player.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class RetortFurnaceTests {
  // Fails when the retort reads the firebox line, which carries a stack height of 0 m.
  [Fact]
  public void The_retort_reads_its_column() {
    var oven = new BlockEntityCokeOven();
    Stand(
      oven,
      BlockCokeOvenCore.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-cokeovencore",
      "north"
    );

    object[]? column = DraughtSettle.Readout(
      oven,
      "iiex:bf-info-draught-column"
    );

    Assert.Equal(new object[] { 50 }, column);
    Assert.Null(DraughtSettle.Readout(oven, "iiex:bf-info-draught"));
  }

  // Fails when a retort keeps the core's fuel-or-blast stall line for every cause, or reads the damper before the vent.
  [Theory]
  [InlineData(true, true, "bf-info-heatstall-venting")]
  [InlineData(false, false, "bf-info-heatstall-damped")]
  [InlineData(true, false, "bf-info-heatstall-venting")]
  [InlineData(false, true, "bf-info-heatstall-fuel")]
  public void A_stalled_retort_names_what_holds_it_down(
    bool venting,
    bool damperOpen,
    string line
  ) {
    var oven = new StateOven { VentingNow = venting, DamperNow = damperOpen };

    var keys = (HeatBalanceLedgerKeys)
      ReflectionHelpers.GetProperty(oven, "LedgerKeys")!;

    Assert.Equal("iiex:" + line, keys.HeatStall);
  }

  private sealed class StateOven : BlockEntityCokeOven {
    public bool VentingNow { get; init; }
    public bool DamperNow { get; init; }
    protected override bool Venting => VentingNow;
    protected override bool DamperOpen => DamperNow;
  }

  // Fails when a retort with a charge prints a melt verdict (mutant: the shaft-furnace guard out of
  // AppendChargeVerdict), which a retort has no melt line for.
  [Fact]
  public void A_charged_retort_prints_no_melt_verdict() {
    var oven = new BlockEntityCokeOven();
    Stand(
      oven,
      BlockCokeOvenCore.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-cokeovencore",
      "north"
    );
    ReflectionHelpers.SetField(oven, "_cachedMixCount", 1);
    var sb = new System.Text.StringBuilder();

    oven.AppendShaftChargeInfo(sb);

    Assert.DoesNotContain("bf-info-chargemelts", sb.ToString());
    Assert.DoesNotContain("bf-info-chargechills", sb.ToString());
  }
}
