using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The drive law's key count over every block a main shaft joins: a keyed joint draws one key.</summary>
[Collection(HarmonyCollection.Name)]
public class JointKeyTests(ITestOutputHelper output) {
  private static AssetLocation MainShaft(EnumAxis axis) =>
    new(
      "iiex:mpenergy-shaft-main-"
        + axis switch {
          EnumAxis.X => "we",
          EnumAxis.Y => "ud",
          _ => "ns",
        }
    );

  private static TestWorld World(params string[] files) =>
    BlockLaws.Stand(
      BlockLawGuards
        .Defs.Value.OfType<ExBlockDef>()
        .Where(d =>
          files
            .Append("mpenergy/shaft")
            .Any(path =>
              DefinitionGoldens
                .RelativePath(d)
                .EndsWith($"blocktypes/{path}.json")
            )
        ),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare,
      BlockLawGuards.Defs.Value.OfType<ExItemDef>()
    );

  private DriveLaw.Walked[] Walk(
    TestWorld world,
    System.Func<Block, bool> walks
  ) {
    MpRunAngles.For(world.ClientApi);
    Block solid = BlockLaws.Solid(world);
    var sites = new BlockLaws.Sites();
    var walked = new List<DriveLaw.Walked>();
    foreach (
      Block block in BlockLaws
        .Blocktypes(world, "iiex")
        .SelectMany(type => type)
        .Where(walks)
    ) {
      var findings = new List<string>();
      string code = block.Code.ToString();
      BlockLaws.EntityCase step = InteractionLaw.StandUp(
        world,
        block,
        sites.Next(),
        solid,
        null,
        findings
      )!;
      if (
        step.Entity!.GetBehavior<ExpandedLib.Blocks.ExRightClickConstructable>() is { IsComplete: false } construction
      )
        StructureBreaks.Pay(
          world,
          step.At,
          block,
          construction,
          construction.Construction.Stages.Length - 1,
          StructureBreaks.Payment.CreativeWithCtrl,
          []
        );
      List<DrivePorts.Port> ports = DrivePorts.Stand(
        world,
        step.At,
        MainShaft,
        findings,
        code
      );
      world.Networks.ListenerTick(world.Accessor, 1f);
      Assert.Empty(findings);
      walked.Add(DriveLaw.Judge(world, step.Entity, code, ports));
      output.WriteLine(
        $"{code}: {string.Join(", ", walked[^1].Keys ?? [])} | {string.Join("; ", walked[^1].Findings)}"
      );
    }
    return [.. walked];
  }

  // The ud shaft stands on the ground, so it has one free end.
  // Fails when a joint draws two keys or none (mutant: ShaftEnds.End keys the S end of a joined pair too).
  [Theory]
  [InlineData("mpenergy/shaft", 5)]
  [InlineData("forming/bellyhelve", 8)]
  [InlineData("forming/boltcutter", 4)]
  [InlineData("forming/drillingpress", 4)]
  [InlineData("forming/lathe", 4)]
  [InlineData("forming/lathemirror", 4)]
  [InlineData("forming/nailcutter", 4)]
  [InlineData("forming/nailcuttermirror", 4)]
  [InlineData("forming/riveter", 8)]
  [InlineData("forming/rollingmill", 8)]
  [InlineData("forming/shaper", 4)]
  [InlineData("forming/shapermirror", 4)]
  [InlineData("forming/shear", 8)]
  [InlineData("forming/shearmirror", 8)]
  [InlineData("mpenergy/breastwheel", 4)]
  [InlineData("mpenergy/breastwheelmirror", 4)]
  [InlineData("mpenergy/breastwheellarge", 4)]
  [InlineData("mpenergy/breastwheellargemirror", 4)]
  [InlineData("mpenergy/flywheel", 4)]
  [InlineData("mpenergy/flywheellarge", 4)]
  [InlineData("mpenergy/takeoff", 8)]
  [InlineData("mpenergy/bevel", 5)]
  [InlineData("mpenergy/disengagingcoupling", 16)]
  [InlineData("mpenergy/shaftlinegear", 15)]
  [InlineData("mpenergy/shaftpulley", 10)]
  [InlineData("mpenergy/wallboxmain/brick", 45)]
  public void A_keyed_joint_draws_one_key(string file, int joints) {
    using TestWorld world = World(file);
    bool shaft = file == "mpenergy/shaft";

    DriveLaw.Walked[] walked = Walk(
      world,
      block => block.Code.Path.StartsWith("mpenergy-shaft-main-") == shaft
    );

    Assert.Empty(walked.SelectMany(w => w.Findings));
    Assert.Equal(joints, walked.Sum(w => w.Keys?.Count ?? 0));
  }

  // Fails when the law passes a joint whose two sides both draw a key, or neither (mutant: DrivePorts.JudgeKey returns
  // null).
  [Theory]
  [InlineData(typeof(BothEnds), "draws a second key at its ")]
  [InlineData(typeof(NoEnds), "has no key drawn at its ")]
  public void A_joint_with_two_keys_or_none_is_a_finding(
    Type entity,
    string finding
  ) {
    using TestWorld world = World();
    world.RegisterClass("iiex.BlockEntityCastIronShaft", entity);

    DriveLaw.Walked[] walked = Walk(
      world,
      block => block.Code.Equals(MainShaft(EnumAxis.Z))
    );

    Assert.Contains(Assert.Single(walked).Findings, f => f.Contains(finding));
  }

  private sealed class BothEnds : BlockEntityCastIronShaft {
    protected override IReadOnlyList<TurningPart> EndParts(ICoreAPI api) =>
      ShaftEnds.Parts(api, Block, 4);
  }

  private sealed class NoEnds : BlockEntityCastIronShaft {
    protected override IReadOnlyList<TurningPart> EndParts(ICoreAPI api) =>
      ShaftEnds.Parts(api, Block, 0);
  }
}
