using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The stage a machine flags with OpensPorts is the stage its Fitted predicate turns true at, so the port the stage opens is the one the machine's membership latches on.</summary>
[Collection(IiexWorldCollection.Name)]
public class PortStageGuardTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  public static IEnumerable<object[]> Machines() {
    yield return ["iiex:mpenergy-flywheel-normal-ns"];
    yield return ["iiex:mpenergy-flywheel-large-ns"];
    yield return ["iiex:mpenergy-breastwheel-normal-cream-n"];
    yield return ["iiex:mpenergy-breastwheel-large-cream-n"];
    yield return ["iiex:mpenergy-takeoff-n"];
    yield return ["iiex:forming-bellyhelve-n"];
    yield return ["iiex:forming-shear-n"];
  }

  private static bool Fitted(
    Block block,
    BlockEntity entity,
    string[] stages,
    int completed
  ) {
    entity.Block = block;
    var rcc = new ExRightClickConstructable(entity);
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages = [.. stages.Select(n => new ExConstructionStage { Name = n })],
        CurrentCompletedStage = completed,
      }
    );
    entity.Behaviors.Add(rcc);
    return entity switch {
      BlockEntityFlywheel e => e.AxleFitted,
      BlockEntityBreastWheel e => e.PinionFitted,
      BlockEntityTakeoff e => e.MainFitted,
      BlockEntityBellyHelve e => e.RingFitted,
      BlockEntityShear e => e.ShaftFitted,
      _ => throw new System.InvalidOperationException(entity.GetType().Name),
    };
  }

  private static BlockEntity Entity(string code) =>
    code switch {
      _ when code.Contains("flywheel-large") => new BlockEntityFlywheelLarge(),
      _ when code.Contains("flywheel") => new BlockEntityFlywheel(),
      _ when code.Contains("breastwheel") => new BlockEntityBreastWheel(),
      _ when code.Contains("takeoff") => new BlockEntityTakeoff(),
      _ when code.Contains("bellyhelve") => new BlockEntityBellyHelve(),
      _ => new BlockEntityShear(),
    };

  // Fails when the flywheel's flag stands one stage off the stage its AxleFitted turns true at.
  [Theory]
  [MemberData(nameof(Machines))]
  public void The_flagged_stage_is_the_one_the_fitted_predicate_turns_true_at(
    string code
  ) {
    Block block = shared.World.World.GetBlock(new AssetLocation(code));
    JArray stages = (JArray)
      block
        .BlockEntityBehaviors.First(b => b.Name == "ExRightClickConstructable")
        .properties.Token["stages"]!;
    int opens = Assert.Single(
      stages
        .Select((s, i) => (Stage: s, Index: i))
        .Where(x => (bool?)x.Stage["opensPorts"] == true)
        .Select(x => x.Index)
    );

    string[] names = [.. stages.Select(s => (string)s["name"]!)];
    Assert.False(Fitted(block, Entity(code), names, opens - 1));
    Assert.True(Fitted(block, Entity(code), names, opens));
  }
}
