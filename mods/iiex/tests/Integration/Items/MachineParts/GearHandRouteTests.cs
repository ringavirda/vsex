using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every gear blank's machine step has a vice route from the same input to the same output, and a
/// line gear's eye is cut only on the drilling machine, so its hand route starts at the drilled blank.</summary>
[Collection(SharedIiex.Name)]
public class GearHandRouteTests(SharedIiex shared) {
  private const string Machine = "iiex:workbench-vice";

  private static readonly (
    string? Step,
    string Input,
    string Output,
    string Route
  )[] Chain =
  [
    (
      "drill",
      "iiex:castgearblankpinion",
      "iiex:gearblanksmall-drilled",
      "iiex:workbench-vice/drilled-pinion-blank"
    ),
    (
      "slot",
      "iiex:gearblanksmall-drilled",
      "iiex:pinion",
      "iiex:workbench-vice/pinion-from-the-drilled-blank"
    ),
    (
      "drill",
      "iiex:castgearblankspur",
      "iiex:gearblankspur-drilled",
      "iiex:workbench-vice/drilled-spur-gear-blank"
    ),
    (
      "slot",
      "iiex:gearblankspur-drilled",
      "iiex:spurgear",
      "iiex:workbench-vice/spur-gear-from-the-drilled-blank"
    ),
    (
      "drill",
      "iiex:castgearblankbevel",
      "iiex:gearblankbevel-bored",
      "iiex:workbench-vice/bored-bevel-gear-blank"
    ),
    (
      "turn",
      "iiex:gearblankbevel-bored",
      "iiex:gearblankbevel-turned",
      "iiex:workbench-vice/turned-bevel-gear-blank"
    ),
    (
      "slot",
      "iiex:gearblankbevel-turned",
      "iiex:bevelgear",
      "iiex:workbench-vice/bevel-gear-from-the-turned-blank"
    ),
    (
      "slot",
      "iiex:linegearblank-11-drilled",
      "iiex:linegear-11-main",
      "iiex:workbench-vice/line-gear-11-from-the-drilled-blank"
    ),
    (
      "slot",
      "iiex:linegearblank-16-drilled",
      "iiex:linegear-16-main",
      "iiex:workbench-vice/line-gear-16-from-the-drilled-blank"
    ),
    (
      "drill",
      "iiex:castlinegearblank-11",
      "iiex:linegearblank-11-drilled",
      "iiex:workbench-vice/drilled-line-gear-11-blank"
    ),
    (
      "drill",
      "iiex:castlinegearblank-16",
      "iiex:linegearblank-16-drilled",
      "iiex:workbench-vice/drilled-line-gear-16-blank"
    ),
    (
      null,
      "iiex:castlinegearblank-21",
      "iiex:linegearblank-21-drilled",
      "iiex:workbench-vice/drilled-line-gear-21-blank"
    ),
    (
      "slot",
      "iiex:linegearblank-21-drilled",
      "iiex:linegear-21-main",
      "iiex:workbench-vice/line-gear-21-from-the-drilled-blank"
    ),
  ];

  private static double Seconds(CraftSequence sequence) =>
    sequence.Steps.Where(s => s.Cuts).Sum(s => s.Hits * Stroke(s.Tool!));

  private static double Stroke(string tool) =>
    CraftSequenceRegistry.Shared.ToolDefault(tool)!.Stroke;

  // Fails when a gear route's job takes another input or gives another output than its id says.
  [Fact]
  public void Each_gear_route_takes_its_blank_and_gives_its_piece() {
    _ = shared.World;
    foreach (var (_, input, output, name) in Chain) {
      Job route = JobRegistry.Shared.Find(name)!;
      Assert.Equal(output, Assert.Single(route.Outputs).Code);
      Assert.Equal([input], route.Inputs.Select(i => i.Code).Distinct());
    }
  }

  // Fails when a gear route's craft sequence is missing from the vice file or holds no cutting step.
  [Fact]
  public void Each_gear_route_has_a_vice_sequence_of_cuts() {
    _ = shared.World;
    foreach (var (_, _, _, name) in Chain) {
      CraftSequence? sequence = CraftSequenceRegistry.Shared.Sequence(
        Machine,
        name
      );
      Assert.True(sequence != null, name);
      Assert.Contains(sequence!.Steps, s => s.Cuts);
    }
  }

  // Fails when a cast gear blank has a vice route other than its chain's first step, or none: every vice blank
  // finishes to exactly one part.
  [Fact]
  public void Each_cast_gear_blank_has_one_vice_route_the_chains_first_step() {
    _ = shared.World;
    foreach (var (_, input, _, name) in Chain.Where(c => c.Step != null)) {
      if (
        !input.StartsWith("iiex:castgearblank", System.StringComparison.Ordinal)
      )
        continue;
      string[] routes =
      [
        .. JobRegistry
          .Shared.JobsOf(Machine)
          .Where(j => j.Inputs.Any(i => i.Code == input))
          .Select(j => j.Id),
      ];
      Assert.Equal([name], routes);
    }
  }

  // Fails when a line gear's vice route from its drilled blank cuts for other than 2.5 seconds a tooth.
  [Theory]
  [InlineData(16, 24)]
  [InlineData(11, 16)]
  [InlineData(21, 32)]
  public void A_line_gear_is_cut_by_hand_at_2_5_seconds_a_tooth(
    int wheel,
    int teeth
  ) {
    _ = shared.World;
    CraftSequence sequence = CraftSequenceRegistry.Shared.Sequence(
      Machine,
      $"iiex:line gear {wheel} from the drilled blank (on the top)"
    )!;
    Assert.Equal(teeth * 2.5, Seconds(sequence), 0.5);
  }

  // Fails when a gear blank's machine step gives another output than its vice route, or a blank gains a
  // machine step with no vice route (the cast line gear blanks are drilled on the machine only).
  [Fact]
  public void Each_machine_step_on_a_gear_blank_has_a_vice_route_to_its_output() {
    _ = shared.World;
    foreach (var (step, input, output, _) in Chain.Where(c => c.Step != null)) {
      MachiningJob job = TestCuts.Shipped.All.Single(j =>
        j.Matches(step!, input)
      );
      Assert.Equal(output, job.Output);
    }
    string[] gearInputs =
    [
      .. Chain.Select(c => c.Input),
      "iiex:gearblankbevel-bored",
      "iiex:castlinegearblank-11",
      "iiex:castlinegearblank-16",
    ];
    Assert.Empty(
      TestCuts
        .Shipped.All.Where(j =>
          j.Input.Contains("gearblank") && !gearInputs.Contains(j.Input)
        )
        .Select(j => j.Input)
    );
  }
}
