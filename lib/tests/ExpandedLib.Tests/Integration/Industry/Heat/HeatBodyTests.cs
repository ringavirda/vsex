using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A hot body's temperature laws, its ambient read and its saved key.</summary>
public class HeatBodyTests {
  private sealed class Host : BlockEntity { }

  private static HeatBody At(float temperature, float ambient = 20f) {
    var body = new HeatBody { Ambient = ambient };
    body.Set(temperature);
    return body;
  }

  private static IWorldAccessor WorldAt(float temperature) {
    var world = Substitute.For<IWorldAccessor>();
    var blocks = Substitute.For<IBlockAccessor>();
    blocks
      .GetClimateAt(Arg.Any<BlockPos>(), EnumGetClimateMode.NowValues)
      .Returns(new ClimateCondition { Temperature = temperature });
    world.BlockAccessor.Returns(blocks);
    return world;
  }

  [Theory]
  [InlineData(100f, 1000f, 340f)]
  [InlineData(900f, 1000f, 1000f)]
  [InlineData(1000f, 100f, 850f)]
  [InlineData(200f, 100f, 100f)]
  [InlineData(500f, 500f, 500f)]
  public void ChaseRisesAtOneRateAndFallsAtTheOther(
    float from,
    float target,
    float expected
  ) {
    HeatBody body = At(from);
    body.Chase(target, 480f, 300f, 0.5f);
    Assert.Equal(expected, body.Temperature);
  }

  [Theory]
  [InlineData(1000f, 760f)]
  [InlineData(100f, 20f)]
  [InlineData(-30f, 20f)]
  public void CoolFallsTowardAmbientAndNeverStandsUnderIt(
    float from,
    float expected
  ) {
    HeatBody body = At(from);
    body.Cool(480f, 0.5f);
    Assert.Equal(expected, body.Temperature);
  }

  [Fact]
  public void RaiseKeepsTheHigherOfTheTwo() {
    HeatBody body = At(300f);
    body.Raise(700f);
    Assert.Equal(700f, body.Temperature);
    body.Raise(500f);
    Assert.Equal(700f, body.Temperature);
  }

  [Fact]
  public void ReadAmbientTakesTheClimateNow() {
    var api = Substitute.For<ICoreAPI>();
    IWorldAccessor world = WorldAt(-10f);
    api.World.Returns(world);
    var host = new Host { Api = api, Pos = new BlockPos(1, 2, 3) };
    var body = new HeatBody();

    Assert.Equal(-10f, body.ReadAmbient(host, 7f));
    Assert.Equal(-10f, body.Ambient);
    Assert.Equal(-10f, HeatBody.AmbientAt(world, host.Pos, 7f));
  }

  [Fact]
  public void ReadAmbientFallsBackWithoutAWorldOrAClimate() {
    var host = new Host { Pos = new BlockPos(1, 2, 3) };
    var body = new HeatBody();

    Assert.Equal(7f, body.ReadAmbient(host, 7f));
    Assert.Equal(7f, body.Ambient);
    var world = Substitute.For<IWorldAccessor>();
    world.BlockAccessor.Returns(Substitute.For<IBlockAccessor>());
    Assert.Equal(7f, HeatBody.AmbientAt(world, host.Pos, 7f));
  }

  [Fact]
  public void SavesOneFloatUnderTheHostsKey() {
    var state = new ExBlockState();
    At(432f).Declare(state, "hearthTemp");
    var tree = new TreeAttribute();
    state.ToTree(tree);
    Assert.Equal(432f, tree.GetFloat("hearthTemp"));

    HeatBody back = At(0f);
    var read = new ExBlockState();
    back.Declare(read, "hearthTemp");
    read.FromTree(tree, null!);
    Assert.Equal(432f, back.Temperature);
    read.FromTree(new TreeAttribute(), null!);
    Assert.Equal(20f, back.Temperature);
  }

  private static HeatBody Reload(HeatBody body, TreeAttribute tree) {
    var state = new ExBlockState();
    body.Declare(state, "internalTemp");
    state.ToTree(tree);
    var back = new HeatBody { Ambient = body.Ambient };
    var read = new ExBlockState();
    back.Declare(read, "internalTemp");
    read.FromTree(tree, null!);
    return back;
  }

  [Theory]
  [InlineData(-10f)]
  [InlineData(35f)]
  public void ABodyNeverHeatedStandsAtTheAirAndSavesNothing(float air) {
    var body = new HeatBody { Ambient = air };
    body.Cool(480f, 0.5f);
    body.Chase(air, 480f, 300f, 0.5f);
    var tree = new TreeAttribute();
    HeatBody back = Reload(body, tree);

    Assert.Equal(air, body.Temperature);
    Assert.False(tree.HasAttribute("internalTemp"));
    Assert.Equal(air, back.Temperature);
    back.Ambient = air - 5f;
    Assert.Equal(air - 5f, back.Temperature);
  }

  [Fact]
  public void AHeatedBodyKeepsItsHeatThroughASave() {
    HeatBody back = Reload(At(300f, -10f), new TreeAttribute());

    Assert.Equal(300f, back.Temperature);
  }

  [Fact]
  public void AResetBodyFollowsTheAirAndSavesNothing() {
    HeatBody body = At(300f, -10f);
    body.Reset();
    var tree = new TreeAttribute();
    Reload(body, tree);

    Assert.Equal(-10f, body.Temperature);
    Assert.False(tree.HasAttribute("internalTemp"));
  }

  [Fact]
  public void ASavedTwentyLoadsAsTwentyInAnyAir() {
    var tree = new TreeAttribute();
    tree.SetFloat("internalTemp", 20f);
    var body = new HeatBody { Ambient = -10f };
    var read = new ExBlockState();
    body.Declare(read, "internalTemp");
    read.FromTree(tree, null!);

    Assert.Equal(20f, body.Temperature);
  }
}
