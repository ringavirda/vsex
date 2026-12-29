using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The nail plate: a plate bar cut in two at the shear, each a quarter thick and 25 u.</summary>
public class NailPlateShearTests {
  [Fact]
  public void Nail_plate_is_a_quarter_thick() {
    string shape = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "item",
      "rolled-nailplate.json"
    );

    (float width, float thickness, float length) = ShapeExtents.Of(shape);

    Assert.Equal(4f, width, 3);
    Assert.Equal(0.25f, thickness, 3);
    Assert.Equal(10f, length, 3);
    Assert.Equal(
      width * thickness * length * 2.5,
      RolledItemDefinitions.UnitsOf("nailplate"),
      3
    );
  }

  [Fact]
  public void Plate_bar_cuts_into_two_nail_plates() {
    StrokeJob job = ShearStationTests
      .Cuts()
      .Single(j => j.Input == "iiex:platebar");

    Assert.Equal("iiex:nailplate", job.Output);
    Assert.Equal(2, job.Count);
    Assert.Equal(
      RolledItemDefinitions.UnitsOf("platebar"),
      job.Count * RolledItemDefinitions.UnitsOf("nailplate")
    );
  }

  // Fails when the shaft key's cut leaves the small square (a cut from the heading rod's input, or a count
  // that is not two).
  [Fact]
  public void The_shear_cuts_two_shaft_keys_from_a_small_square() {
    StrokeJob job = ShearStationTests
      .Cuts()
      .Single(j => j.Output == "iiex:shaftkey");

    Assert.Equal("iiex:smallsquare", job.Input);
    Assert.Equal(2, job.Count);
  }

  [Fact]
  public void No_shear_job_takes_the_vanilla_plate() {
    Assert.DoesNotContain(
      ShearStationTests.Cuts(),
      j => j.Input == "game:metalplate-iron"
    );
  }
}
