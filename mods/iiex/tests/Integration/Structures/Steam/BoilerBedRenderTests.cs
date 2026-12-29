using System;
using System.Linq;
using IronIndustryExpanded.Structures.Steam.Boilers;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the coal courses the Cornish boiler draws under its barrel as the charge burns.</summary>
public class BoilerBedRenderTests {
  /// <summary>The element group the art draws the courses under (<c>CoalLayers/L1</c>..<c>L4</c>).</summary>
  private const string Group = "CoalLayers";

  /// <summary>The courses standing in <paramref name="drawn"/>, in the order they are named.</summary>
  private static string[] Courses(string[]? drawn) =>
    [
      .. (drawn ?? []).Where(e =>
        e.StartsWith(Group + "/", StringComparison.Ordinal)
      ),
    ];

  [Fact]
  public void The_construction_stage_raises_the_coal_group_whole() {
    Assert.Contains(Group + "/*", BoilerRig.BuiltElements);
  }

  [Theory]
  [InlineData(16, 4)]
  [InlineData(13, 3)]
  [InlineData(12, 3)]
  [InlineData(8, 2)]
  [InlineData(5, 1)]
  [InlineData(3, 0)]
  public void The_drawn_courses_follow_the_charge(int units, int courses) {
    var rig = new BoilerRig().Raise();
    rig.ChargeBed(BoilerRig.DefaultFuel, units);

    Assert.Equal(
      Enumerable.Range(1, courses).Select(i => $"{Group}/L{i}/*"),
      Courses(rig.Be.DrawnElements())
    );
  }

  [Fact]
  public void An_empty_bed_draws_no_courses_at_all() {
    var rig = new BoilerRig().Raise().EmptyBed();

    string[] drawn = rig.Be.DrawnElements()!;

    Assert.Empty(Courses(drawn));
    Assert.DoesNotContain(Group, drawn);
    Assert.DoesNotContain(Group + "/*", drawn);
  }

  [Fact]
  public void Burning_the_last_unit_away_clears_the_grate() {
    var rig = new BoilerRig().Raise();
    rig.ChargeBed(BoilerRig.DefaultFuel, units: 4);
    Assert.Single(Courses(rig.Be.DrawnElements()));

    rig.Bed.Consume(4);

    Assert.Empty(Courses(rig.Be.DrawnElements()));
  }

  [Fact]
  public void Everything_else_the_stages_raised_is_left_alone() {
    var rig = new BoilerRig().Raise().EmptyBed();

    string[] expected =
    [
      .. BoilerRig.BuiltElements.Where(e =>
        e != Group && !e.StartsWith(Group + "/", StringComparison.Ordinal)
      ),
      BlockEntityBoiler.SafetyValveBlankElements,
    ];

    Assert.Equal(expected, rig.Be.DrawnElements());
  }

  [Fact]
  public void A_grate_no_stage_has_raised_yet_draws_no_coal() {
    string[] firstStage = ["Stage01Bed/*"];
    var rig = new BoilerRig().Raise(firstStage);

    Assert.Equal(
      [.. firstStage, BlockEntityBoiler.SafetyValveBlankElements],
      rig.Be.DrawnElements()
    );
  }
}
