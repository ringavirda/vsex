using System;
using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.Later;
using IronIndustryExpanded.Structures.Machines.Lathe;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The five machine tools' kinds as iiex declares them in <c>config/jobmachines</c>: their steps
/// in the order the host picks by, the figures of the machining digest and the blocks they take.</summary>
[Collection(SharedIiex.Name)]
public class MachineKindTests(SharedIiex shared) {
  private MachineKind Kind(string code) {
    _ = shared.World;
    Assert.True(TestKinds.TryGet(code, out MachineKind? kind));
    return kind!;
  }

  // Fails when a kind file's step is renamed, dropped or reordered: the five kinds are read by code, each
  // with its steps in declaration order.
  [Fact]
  public void The_five_kinds_load_with_their_steps_in_order() {
    _ = shared.World;
    Assert.Equal(
      [
        "iiex:boringmachine",
        "iiex:drillpress",
        "iiex:lathe",
        "iiex:planer",
        "iiex:shaper",
      ],
      TestKinds
        .All.Where(k => k.Code.StartsWith("iiex:", StringComparison.Ordinal))
        .Select(k => k.Code)
        .Order()
    );
    Assert.Equal(
      ["turn", "bore"],
      Kind("iiex:lathe").Steps.Select(s => s.Step)
    );
    Assert.Equal(
      ["bore"],
      Kind("iiex:boringmachine").Steps.Select(s => s.Step)
    );
    Assert.Equal(["drill"], Kind("iiex:drillpress").Steps.Select(s => s.Step));
    Assert.Equal(
      ["plane", "slot"],
      Kind("iiex:planer").Steps.Select(s => s.Step)
    );
    Assert.Equal(
      ["slot", "plane"],
      Kind("iiex:shaper").Steps.Select(s => s.Step)
    );
  }

  // Fails when a power, motion, envelope, fixture flag or rated speed moves off the digest's figure.
  [Fact]
  public void The_kinds_carry_the_digests_figures() {
    (string Code, string Step, CutMotion Motion, float Power)[] rows =
    [
      ("iiex:lathe", "turn", CutMotion.Rotary, 822f),
      ("iiex:lathe", "bore", CutMotion.Rotary, 822f),
      ("iiex:boringmachine", "bore", CutMotion.Rotary, 1620f),
      ("iiex:drillpress", "drill", CutMotion.Rotary, 360f),
      ("iiex:planer", "plane", CutMotion.Reciprocating, 780f),
      ("iiex:planer", "slot", CutMotion.Reciprocating, 780f),
      ("iiex:shaper", "slot", CutMotion.Reciprocating, 570f),
      ("iiex:shaper", "plane", CutMotion.Reciprocating, 570f),
    ];
    foreach ((string code, string step, CutMotion motion, float power) in rows) {
      MachineKindStep s = Kind(code).StepOf(step)!;
      Assert.Equal(motion, s.Motion);
      Assert.Equal(power, s.Power);
      Assert.Equal(
        code == "iiex:drillpress" ? 10.7f : 5f,
        Kind(code).RatedSpeed
      );
    }
    Assert.Equal(
      new MachineEnvelope(19.5f, 45f),
      Kind("iiex:lathe").StepOf("turn")!.Envelope
    );
    Assert.Equal(
      new MachineEnvelope(20f, 24f),
      Kind("iiex:boringmachine").StepOf("bore")!.Envelope
    );
    Assert.Equal(
      new MachineEnvelope(18f, 24f),
      Kind("iiex:drillpress").StepOf("drill")!.Envelope
    );
  }

  // Fails when the lathe's reach between centres falls short of the 43.6-long roll blank.
  [Fact]
  public void Roll_blank_fits_the_turn_envelope() {
    const float rollBlankLength = 43.6f;
    MachineKind lathe = Kind("iiex:lathe");

    Assert.True(lathe.StepOf("turn")!.Envelope!.Length >= rollBlankLength);
    Assert.True(lathe.StepOf("bore")!.Envelope!.Length >= rollBlankLength);
  }

  // Fails when a machine file's blocks miss its machine or take in another's.
  [Fact]
  public void Each_machine_block_is_of_its_kind() {
    var blocks = shared.World.World.Blocks;
    (Type Block, string Kind)[] pairs =
    [
      (typeof(BlockLathe), "iiex:lathe"),
      (typeof(BlockHorizontalBoringMachine), "iiex:boringmachine"),
      (typeof(BlockDrillingPress), "iiex:drillpress"),
      (typeof(BlockPlaner), "iiex:planer"),
    ];
    foreach ((Type type, string expected) in pairs)
      Assert.Equal(
        [expected],
        blocks
          .Where(b => b.GetType() == type)
          .Select(b => MachineKind.Of(b)?.Code)
          .Distinct()
      );
    Assert.Equal(
      ["iiex:shaper"],
      blocks
        .Where(b => b.Code.Path.StartsWith("forming-shaper-"))
        .Select(b => MachineKind.Of(b)?.Code)
        .Distinct()
    );
  }

  // Fails when iiex's machining catalogue breaks one of the checks.
  [Fact]
  public void The_machining_checks_find_nothing() {
    TestWorld world = shared.World;
    Assert.Empty(MachiningChecks.Offered());
    Assert.Empty(MachiningChecks.Riding(world));
    Assert.Empty(MachiningChecks.Envelopes(world));
    Assert.Empty(MachiningChecks.CuttingsMass(world));
  }
}
