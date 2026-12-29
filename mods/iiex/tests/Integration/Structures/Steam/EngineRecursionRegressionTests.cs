using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Regression cover for the engine's production tick.</summary>
public class EngineRecursionRegressionTests {
  /// <summary>A constructed machine's production tick must not stack-overflow.</summary>
  [Fact]
  public void Constructed_engine_tick_does_not_recurse() {
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var eng = new EngineFixture(scene, new BlockPos(0, 8, 0), loaded: true);
    scene.Build();
    eng.SetInletPressure(3f);

    scene.Step(); // recursion guard for network-port resolution

    Assert.True(eng.Engine.AvailablePower > 0f);
  }
}
