using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The structural castings outside the beam and bracket families melt again as cast iron parts.</summary>
public class StructuralScrapTests {
  [Theory]
  [InlineData("castplate-chequer")]
  [InlineData("castplate-casing")]
  [InlineData("castwallbox")]
  [InlineData("cast-wallbox-main")]
  [InlineData("castbearingblock")]
  [InlineData("castcouplingbox")]
  [InlineData("caststanchion")]
  [InlineData("castbuckstay")]
  [InlineData("castgratebar")]
  [InlineData("castiron-grating")]
  [InlineData("castiron-gratestairs-north")]
  [InlineData("castflange-round")]
  [InlineData("castflange-square")]
  [InlineData("castcolumn-round-base")]
  [InlineData("castcolumn-round-shaft")]
  [InlineData("castcolumn-round-head")]
  [InlineData("castcolumn-square-base")]
  [InlineData("castcolumn-square-shaft")]
  [InlineData("castcolumn-square-head")]
  [InlineData("castiron-column-round-base")]
  [InlineData("castiron-column-round-shaft")]
  [InlineData("castiron-column-round-head")]
  [InlineData("castiron-column-square-base")]
  [InlineData("castiron-column-square-shaft")]
  [InlineData("castiron-column-square-head")]
  // Fails when a structural casting is no cast iron part (mutant: drop the `Lower` of castings or of fitted pieces from Derive).
  public void The_structural_castings_are_cast_parts(string code) {
    Assert.True(CastIronParts.UnitsOf($"iiex:{code}") > 0);
  }
}
