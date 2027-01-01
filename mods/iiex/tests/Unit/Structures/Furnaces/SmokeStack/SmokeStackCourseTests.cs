using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using Xunit;

namespace IronIndustryExpanded.Tests.Blocks.Furnaces;

/// <summary>Which irons go over and under each other in a smoke stack's shaft.</summary>
public class SmokeStackCourseTests {
  // Fails when a row of SmokeStackCourse.Joins is dropped or answers with another code.
  [Theory]
  [InlineData("SmallBand", "None", "None", null)]
  [InlineData("SmallBand", "Band", "None", null)]
  [InlineData("SmallBand", "Hoop", "None", null)]
  [InlineData("SmallBand", "SmallBand", "SmallBand", null)]
  [InlineData("SmallBand", "ThinHoop", "None", "iiex-stack-round")]
  [InlineData("SmallBand", "None", "ThinHoop", "iiex-stack-round")]
  [InlineData("SmallBand", "None", "Band", "iiex-stack-wideabove")]
  [InlineData("SmallBand", "None", "Hoop", "iiex-stack-wideabove")]
  [InlineData("ThinHoop", "None", "None", null)]
  [InlineData("ThinHoop", "Band", "None", null)]
  [InlineData("ThinHoop", "Hoop", "ThinHoop", null)]
  [InlineData("ThinHoop", "SmallBand", "None", "iiex-stack-square")]
  [InlineData("ThinHoop", "None", "SmallBand", "iiex-stack-square")]
  [InlineData("ThinHoop", "None", "Hoop", "iiex-stack-wideabove")]
  [InlineData("Band", "None", "ThinHoop", null)]
  [InlineData("Band", "Band", "SmallBand", null)]
  [InlineData("Band", "SmallBand", "None", "iiex-stack-wideonband")]
  [InlineData("Band", "ThinHoop", "None", "iiex-stack-wideonhoop")]
  [InlineData("Band", "Hoop", "None", "iiex-stack-widehooped")]
  [InlineData("Band", "None", "Hoop", "iiex-stack-widehooped")]
  [InlineData("Hoop", "Hoop", "ThinHoop", null)]
  [InlineData("Hoop", "Hoop", "SmallBand", null)]
  [InlineData("Hoop", "SmallBand", "None", "iiex-stack-wideonband")]
  [InlineData("Hoop", "ThinHoop", "None", "iiex-stack-wideonhoop")]
  [InlineData("Hoop", "Band", "None", "iiex-stack-widebanded")]
  [InlineData("Hoop", "None", "Band", "iiex-stack-widebanded")]
  public void An_iron_goes_by_the_nearest_below_and_above(
    string iron,
    string below,
    string above,
    string? refusal
  ) =>
    Assert.Equal(
      refusal,
      SmokeStackCourse.Joins(
        System.Enum.Parse<CourseIron>(iron),
        System.Enum.Parse<CourseIron>(below),
        System.Enum.Parse<CourseIron>(above)
      )
    );
}
