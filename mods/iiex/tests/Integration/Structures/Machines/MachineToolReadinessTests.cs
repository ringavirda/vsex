using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.Shaper;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The readiness a machine tool's cut is gated on, against its construction.</summary>
[Collection(IiexWorldCollection.Name)]
public class MachineToolReadinessTests(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Fails when a machine tool is ready short of its last stage, or held unready with every stage paid.
  [Theory]
  [InlineData("iiex:forming-lathe-n")]
  [InlineData("iiex:forming-shaper-n")]
  [InlineData("iiex:forming-drillingpress-n")]
  public void A_machine_tool_is_ready_exactly_when_built(string code) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    BlockEntity entity =
      code.Contains("lathe") ? new BlockEntityLathe()
      : code.Contains("shaper") ? new BlockEntityShaper()
      : new BlockEntityDrillingPress();
    var pos = new BlockPos(8, 4, 8);
    _world.Place(pos, block, entity);
    var rcc = new ExRightClickConstructable(entity);
    entity.Behaviors.Add(rcc);
    rcc.Initialize(
      _world.Api,
      block
        .BlockEntityBehaviors.Single(b => b.Name == "ExRightClickConstructable")
        .properties
    );
    int stages = rcc.Construction.Stages.Length;
    Assert.True(stages > 1);

    for (int stage = 0; stage < stages; stage++) {
      rcc.Construction.CurrentCompletedStage = stage;
      Assert.Equal(stage == stages - 1, ProductionReadiness.IsReady(entity));
      Assert.Equal(
        entity is BlockEntityLathe lathe
          ? lathe.IsConstructed
          : ((BlockEntityHeldTool)entity).IsConstructed,
        ProductionReadiness.IsReady(entity)
      );
    }
  }
}
