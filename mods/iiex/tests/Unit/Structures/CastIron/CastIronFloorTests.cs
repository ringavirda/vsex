using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The iron floor's joining recipe and the chequer plate's casting.</summary>
public class CastIronFloorTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static IReadOnlyList<JObject> FloorGrids() =>
    [
      .. (
        (JArray)
          DefinitionGoldens
            .Collect("iiex", Iiex)
            .OfType<ExRecipeDef>()
            .Single(d => d.Code == "castironfloor")
            .ToJson()
      ).Cast<JObject>(),
    ];

  [Fact]
  // Fails when a floor recipe takes one chequer plate.
  public void The_floor_recipe_takes_two_chequer_plates() {
    IReadOnlyList<JObject> grids = FloorGrids();

    Assert.Equal(4, grids.Count);
    foreach (JObject grid in grids) {
      var plates = (JObject)grid["ingredients"]!["P"]!;
      Assert.Equal("iiex:castplate-chequer", (string)plates["code"]!);
      Assert.Equal(2, (int)plates["quantity"]!);
    }
  }

  [Fact]
  // Fails when the floor recipe takes its brick as a block again, or a brick count or kind changes.
  public void The_floor_recipe_takes_bricks_of_each_kind_the_bill_names() {
    (string Code, int Quantity)[] bricks =
    [
      .. FloorGrids()
        .Select(g =>
          (
            (string)g["ingredients"]!["B"]!["code"]!,
            (int)g["ingredients"]!["B"]!["quantity"]!
          )
        ),
    ];

    Assert.Equal(
      [
        ("game:burnedbrick-*", 2),
        ("game:burnedbrick-fire", 2),
        ("game:refractorybrick-fired-*", 2),
        ("iiex:slagbrick", 4),
      ],
      bricks
    );
    Assert.Equal(
      [
        "castiron-floor-{brick}",
        "castiron-floor-fire",
        "castiron-floor-fire",
        "castiron-floor-slag",
      ],
      FloorGrids().Select(g => ((string)g["output"]!["code"]!)[5..])
    );
  }

  [Fact]
  // Fails when a floor recipe loses its mortar or its bolt bundle.
  public void The_floor_recipe_takes_mortar_and_a_bolt_bundle() {
    foreach (JObject grid in FloorGrids()) {
      var ingredients = (JObject)grid["ingredients"]!;
      Assert.Equal("game:mortar", (string)ingredients["M"]!["code"]!);
      Assert.Equal(1, (int)ingredients["M"]!["quantity"]!);
      Assert.Equal("iiex:bolt", (string)ingredients["T"]!["code"]!);
      Assert.Equal(1, (int)ingredients["T"]!["quantity"]!);
    }
  }

  [Fact]
  // Fails when the chequer pattern's output quantity is 1.
  public void The_chequer_plate_filling_yields_two_plates_worth_its_mass() {
    MoldSpec spec = ChequerMold();

    Assert.Equal(2, spec.Output.Quantity);
    Assert.Equal(2, spec.Cavity.Length);
    Assert.Equal(582, spec.Capacity);
    Assert.Equal("iiex:floorflask", spec.Station);
  }

  [Fact]
  // Fails when the cavity boxes are the old 16 x 8 boxes, not the drawing's two pockets.
  public void The_chequer_cavities_are_the_drawings_two_pockets() {
    Cuboidf[] cavity = ChequerMold().Cavity;

    Assert.Equal(
      [(10f, 17.5f), (21.5f, 29f)],
      cavity.Select(c => (c.X1, c.X2))
    );
    Assert.All(
      cavity,
      c => {
        Assert.Equal((-7.75f, 7.75f), (c.Z1, c.Z2));
        Assert.Equal((13f, 14f), (c.Y1, c.Y2));
      }
    );
  }

  private static MoldSpec ChequerMold() {
    Assert.True(
      CastingJobSeeds.TryFor(
        "castchequerplates",
        "floorflask",
        out MoldSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }
}
