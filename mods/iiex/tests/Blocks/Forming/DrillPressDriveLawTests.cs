using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drive law over the drill press, which has no animator: judged from its motion parts, with a lip
/// turned against its shaft and a drive left still planted on the real machine.</summary>
[Collection(HarmonyCollection.Name)]
public class DrillPressDriveLawTests {
  private static DriveLaw.Walked Walk(Type? entity) {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards
        .Defs.Value.OfType<ExBlockDef>()
        .Where(d =>
          new[] { "forming/drillingpress", "mpenergy/shaft" }.Any(path =>
            DefinitionGoldens
              .RelativePath(d)
              .EndsWith($"blocktypes/{path}.json")
          )
        ),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare,
      BlockLawGuards.Defs.Value.OfType<ExItemDef>()
    );
    if (entity != null)
      world.RegisterClass("iiex.BlockEntityDrillingPress", entity);
    MpRunAngles.For(world.ClientApi);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:forming-drillingpress-n")
    );
    var findings = new List<string>();
    BlockLaws.EntityCase step = InteractionLaw.StandUp(
      world,
      block,
      new BlockLaws.Sites().Next(),
      BlockLaws.Solid(world),
      null,
      findings
    )!;
    Assert.IsType(entity ?? typeof(BlockEntityDrillingPress), step.Entity);
    var construction = step.Entity!.GetBehavior<ExRightClickConstructable>();
    StructureBreaks.Pay(
      world,
      step.At,
      block,
      construction,
      construction.Construction.Stages.Length - 1,
      StructureBreaks.Payment.CreativeWithCtrl,
      []
    );
    DrivePorts.Port port = Assert.Single(
      DrivePorts.Stand(
        world,
        step.At,
        axis => new AssetLocation(
          $"iiex:mpenergy-shaft-main-{(axis == EnumAxis.X ? "we" : "ns")}"
        ),
        findings,
        "drill"
      )
    );
    Assert.Empty(findings);
    world.Networks.ListenerTick(world.Accessor, 1f);
    return DriveLaw.Judge(world, step.Entity, "drill", [port]);
  }

  // Fails when the press is not judged from its motion parts.
  [Fact]
  public void The_press_is_judged_from_its_motion_parts_and_passes() {
    DriveLaw.Walked walked = Walk(null);

    Assert.Empty(walked.Findings);
    Assert.Equal(["drill north"], walked.Lips!);
    Assert.Contains("Shaft2", walked.Elements);
    Assert.Contains("Spindle", walked.Elements);
  }

  // Fails when a lip turning against its shaft is not found through the motion parts.
  [Fact]
  public void A_press_turned_against_its_shaft_is_a_finding() {
    DriveLaw.Walked walked = Walk(typeof(Against));

    Assert.Contains(
      walked.Findings,
      f =>
        f.StartsWith("drill draws its north port's lip ")
        && f.Contains(" rad off the half its shaft leaves")
    );
  }

  // Fails when a drive that stands still passes.
  [Fact]
  public void A_press_whose_drive_stands_still_is_a_finding() {
    DriveLaw.Walked walked = Walk(typeof(Still));

    Assert.Empty(walked.Elements);
    Assert.Contains(
      walked.Findings,
      f =>
        f.StartsWith(
          "drill north port's lip is drawn at a constant angle while its run turns "
        )
    );
  }

  private abstract class Planted : BlockEntityDrillingPress {
    protected MotionState At(double angle) =>
      DrawnClips(
        (float)angle,
        ((BlockFilledMegastructure)Block).StructureAngle,
        ClipFrames(HeldToolPose.Cycle),
        Motion
      );
  }

  private sealed class Against : Planted {
    protected override MotionState DrawnMotion() => At(-DriveAngleRad);
  }

  private sealed class Still : Planted {
    protected override MotionState DrawnMotion() => At(0d);
  }
}
