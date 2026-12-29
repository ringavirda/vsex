using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast main's pipe-part items: the units each pour is worth, their remelt value, shapes and diagram.</summary>
public class CastPipePartTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(CastPartItemDefinitions).Assembly;

  private static ExItemDef Def(string code) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code);

  // Fails when a part's units differ from its drawing's ladder-rounded units or stray over 2 percent from its drawn volume at 2.5 u a voxel cubed.
  [Theory]
  [InlineData("straight", 297.5, 750)]
  [InlineData("bend", 261.2, 650)]
  [InlineData("tjunction", 508.7, 1250)]
  [InlineData("xjunction", 579.6, 1450)]
  [InlineData("junction", 714.5, 1800)]
  [InlineData("corner", 505.2, 1250)]
  public void Each_cast_pipe_part_holds_its_drawn_units(
    string shape,
    double voxels,
    int units
  ) {
    int declared = shape switch {
      "straight" => CastPartItemDefinitions.CastPipeStraightUnits,
      "bend" => CastPartItemDefinitions.CastPipeBendUnits,
      "tjunction" => CastPartItemDefinitions.CastPipeTjunctionUnits,
      "xjunction" => CastPartItemDefinitions.CastPipeXjunctionUnits,
      "junction" => CastPartItemDefinitions.CastPipeJunctionUnits,
      _ => CastPartItemDefinitions.CastPipeCornerUnits,
    };

    Assert.Equal(units, declared);
    Assert.InRange(declared / (voxels * 2.5), 0.98, 1.02);
  }

  // Fails when a part carries no materialUnits or a value other than its constant, so the melt gives back another amount.
  [Theory]
  [InlineData("straight", 750)]
  [InlineData("bend", 650)]
  [InlineData("tjunction", 1250)]
  [InlineData("xjunction", 1450)]
  [InlineData("junction", 1800)]
  [InlineData("corner", 1250)]
  public void Cast_pipe_parts_melt_back_their_units(string shape, int units) {
    JToken json = Def($"castpipe-{shape}").ToJson();

    Assert.Equal(units, (int)json["attributes"]!["materialUnits"]!);
    Assert.Equal(1150, (int)json["combustibleProps"]!["meltingPoint"]!);
  }

  // Fails when a part's shape file is missing or its item names another shape.
  [Theory]
  [InlineData("straight")]
  [InlineData("bend")]
  [InlineData("tjunction")]
  [InlineData("xjunction")]
  [InlineData("junction")]
  [InlineData("corner")]
  public void Each_cast_pipe_part_wears_its_own_shape(string shape) {
    Assert.Equal(
      $"iiex:item/castpipe-{shape}",
      (string)Def($"castpipe-{shape}").ToJson()["shape"]!["base"]!
    );
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "item",
          $"castpipe-{shape}.json"
        )
      )
    );
  }

  // Fails when pipe-cast is left out of the diagram's types, so the design table cannot draft it.
  [Fact]
  public void Pipe_cast_diagram_is_a_variant() {
    JToken types = Def("diagram").ToJson()["variantgroups"]!.Single(g =>
      (string)g["code"]! == "type"
    );

    Assert.Contains(
      "pipe-cast",
      types["states"]!.Select(s => (string)s!).ToArray()
    );
  }
}
