using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's castings, their patterns, core and fillings.</summary>
public class ShaperCastingTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  // Pattern type to the casting it pours, the units one piece holds and its flask.
  private static readonly Dictionary<
    string,
    (string Code, int Units, string Flask)
  > Parts = new() {
    ["castshaperframe"] = ("cast-shaper-frame", 1918, "longflask"),
    ["castshaperways"] = ("cast-shaper-ways", 743, "longflask"),
    ["castshaperrocker"] = ("cast-shaper-rocker", 187, "longflask"),
    ["castshaperram"] = ("cast-shaper-ram", 1515, "longflask"),
    ["castshapertoolhead"] = ("cast-shaper-toolhead", 374, "longflask"),
    ["castshaperstandard"] = ("cast-shaper-standard", 2514, "pitflask"),
    ["castshapertable"] = ("cast-shaper-table", 1200, "pitflask"),
  };

  private static readonly string[] Flasks =
  [
    "longflask",
    "smallflask",
    "pitflask",
  ];

  public static TheoryData<string> PatternTypes() {
    var data = new TheoryData<string>();
    foreach (string type in Parts.Keys)
      data.Add(type);
    return data;
  }

  private static MoldSpec Spec(string type, string size) {
    JToken pattern = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == "pattern")
      .ToJson();
    var byType = new Vintagestory.API.Datastructures.JsonObject(
      pattern["attributesByType"]!
    );

    Assert.True(
      CastingJobSeeds.TryFor(type, size, out MoldSpec? spec, out string? error),
      $"{type}: {error}"
    );
    return spec!;
  }

  private static string Assets(string folder) =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes", folder);

  // Fails when a casting's pattern is cast at another flask than its drawing's, or at a second one, or the long flask
  // casting is not closed under the cope with a filling for both halves shipped.
  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Each_casting_has_its_flask(string type) {
    (string code, _, string flask) = Parts[type];

    foreach (string other in Flasks)
      Assert.Equal(
        other == flask,
        CastingJobSpecs.PatternTypesAt(other).Contains(type)
      );
    MoldSpec spec = Spec(type, flask);
    Assert.Equal($"iiex:{code}", spec.Output.Code.ToString());
    Assert.Equal(1, spec.Output.Quantity);
    Assert.Equal(
      flask == "longflask" ? MouldKind.Closed : MouldKind.Open,
      spec.Mould
    );
    Assert.True(
      File.Exists(
        Path.Combine(Assets("casting"), $"{flask}-filling-{type}.json")
      )
    );
    if (flask == "longflask")
      Assert.True(
        File.Exists(
          Path.Combine(Assets("casting"), $"longflask-cope-filling-{type}.json")
        )
      );
  }

  // Fails when a casting's units leave the volume its shipped item shape draws at 2.5 units a cubic voxel by more than
  // 3%, or its itemtype and its pattern hold other units than each other.
  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Units_follow_the_drawn_volume(string type) {
    (string code, int units, string flask) = Parts[type];

    double drawn =
      DrawnFootprint.UnionVolume(
        Path.Combine(Assets("item"), $"{code}.json"),
        0.05f
      ) * 2.5;
    JToken item = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code)
      .ToJson();

    Assert.InRange(units, drawn * 0.97, drawn * 1.03);
    Assert.Equal(units, (int)item["attributes"]!["materialUnits"]!);
    Assert.Equal(units, Spec(type, flask).UnitsPerPiece);
  }

  // Fails when a shaper pattern is carved from any diagram but the shaper's.
  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Patterns_are_carved_from_the_shaper_diagram(string type) =>
    Assert.Equal(["shaper"], DiagramItemDefinitions.PatternDiagrams(type));

  // Fails when the ram is cast without its dry core, or any other shaper casting is cast around one.
  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Only_the_ram_is_cast_around_a_core(string type) =>
    Assert.Equal(
      type == "castshaperram" ? "iiex:drysandcore-castshaperram" : null,
      Spec(type, Parts[type].Flask).Core
    );

  // Fails when the pit castings pour without the head's metal the drawing's pour record holds.
  [Theory]
  [InlineData("castshaperstandard", 607)]
  [InlineData("castshapertable", 375)]
  public void The_pit_castings_hold_their_heads_share(string type, int share) =>
    Assert.Equal(share, Spec(type, "pitflask").Share);

  // Fails when the toolhead kit loses the swivel, the slide or the clapper from its drawing or its fill boxes, or is not
  // poured closed in the long flask as one piece of all three.
  [Fact]
  public void The_toolhead_kit_is_one_closed_pour_of_three_parts() {
    MoldSpec spec = Spec("castshapertoolhead", "longflask");
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(Assets("item"), "cast-shaper-toolhead.json")
      )
    );

    Assert.Equal(MouldKind.Closed, spec.Mould);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(374, spec.Capacity);
    Assert.Equal(3, spec.PieceBoxes![0].Length);
    Assert.Equal(
      ["Clapper", "Slide", "Swivel"],
      shape["elements"]!.Select(e => (string)e["name"]!).Order()
    );
  }
}
