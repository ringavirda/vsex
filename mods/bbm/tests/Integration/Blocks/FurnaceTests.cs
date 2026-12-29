using System;
using System.IO;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The blower on a breast wheel blowing a cold blast furnace, and the figures its handbook page
/// gives.</summary>
public class FurnaceTests : LoadedTest {
  private const float M3PerRad = 0.1246f;
  private const float Efficiency = 0.625f;

  // The furnace's blast intake, taking from the main as its hearth does.
  private sealed class Tuyeres : BlockEntity;

  [Fact]
  public void One_stream_on_a_breast_wheel_gives_a_charcoal_furnace_its_wind() {
    var rig = new DriveTests.Rig(World, driven: false);
    var wheel = rig.Wheel();
    var intake = new Tuyeres();
    World.Place(
      new BlockPos(90, 10, 90),
      World.World.GetBlock(new AssetLocation("game:rock-granite"))!,
      intake
    );
    World.Attach(intake);
    var air = new AirPort(intake);
    float k = IiexValues.BfBlastDemandKCharcoal;

    float taken = 0f;
    for (int second = 0; second < 600; second++) {
      World.Tick();
      World.AdvanceBlockEntityTime(1000);
      float litres = air.Take([rig.PipePos!], k, 1f).Litres;
      if (second >= 540)
        taken += litres;
    }

    float windLps = taken / 60f;
    float gaugeKPa = BlastMain.GaugeKPa(rig.Pipes, 2f);
    float loadNm = rig.LoadNm;
    // 13.2 turns a minute of the crank: the whole of the furnace's wind on one stream.
    Assert.Equal(515f, windLps, 5f);
    Assert.True(windLps >= IiexValues.BfBlastNeedCharcoal);
    Assert.Equal(rig.Speed * M3PerRad * 1000f, windLps, 0.01f * windLps);
    Assert.Equal(2.75f, gaugeKPa, 0.05f);
    Assert.Equal(k * MathF.Pow(windLps / 1000f, 2f), gaugeKPa, 0.05f);
    Assert.Equal(gaugeKPa * 1000f * M3PerRad / Efficiency, loadNm, 1f);
    // The blower's torque, one main shaft cell and the wheel's own journal friction.
    Assert.Equal(1013f, wheel.PortLoadNm, 15f);
    Assert.True(wheel.PortLoadNm < wheel.MostTorqueNm);
  }

  [Fact]
  public void The_handbook_page_gives_the_figures_the_blower_runs_at() {
    var rig = new DriveTests.Rig(World, radS: 30f * GameMath.TWOPI / 60f);
    rig.Turn();
    double windLps = rig.Blown();
    for (int i = 0; i < 5; i++)
      rig.BlowerTick();
    float gaugeKPa = BlastOperatingPoint.GaugeKPa(rig.Pipes.State!.Pressure);

    string page = File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("bbm"),
          "assets/bbm/handbook/en/01-blower.vtml"
        )
      )
      .ReplaceLineEndings(" ");
    Assert.Equal(390, windLps, 2.0);
    Assert.Contains("At 30 turns a minute", page);
    Assert.Contains("about 390 litres of air a second", page);
    Assert.Equal(6.9f, gaugeKPa, 0.01f);
    Assert.Contains("6.9 kPa", page);
    Assert.Equal(1380f, rig.LoadNm, 5f);
    Assert.Contains("about 1,380 N*m", page);
  }
}
