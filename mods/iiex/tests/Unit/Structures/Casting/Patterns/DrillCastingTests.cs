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

/// <summary>The drilling press's castings, their patterns, cores and fillings.</summary>
public class DrillCastingTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  // Pattern type to the casting it pours, the units one piece holds and its flask.
  private static readonly Dictionary<
    string,
    (string Code, int Units, string Flask)
  > Parts = new() {
    ["castdrillpresstie"] = ("cast-drillpress-tie", 109, "longflask"),
    ["castdrillpresscolumn"] = ("cast-drillpress-column", 2283, "longflask"),
    ["castdrillpresstable"] = ("cast-drillpress-table", 1016, "longflask"),
    ["castdrillpresshead"] = ("cast-drillpress-head", 1470, "pitflask"),
    ["castdrillpressheadfittings"] = (
      "cast-drillpress-headfittings",
      1370,
      "floorflask"
    ),
    ["castdrillpresssleeve"] = ("cast-drillpress-sleeve", 490, "longflask"),
    ["castdrillpressheadcone"] = (
      "cast-drillpress-headcone",
      633,
      "smallflask"
    ),
    ["castdrillpressbasecone"] = (
      "cast-drillpress-basecone",
      438,
      "smallflask"
    ),
    ["castdrillpressbrackets"] = (
      "cast-drillpress-brackets",
      101,
      "smallflask"
    ),
  };

  private static readonly string[] Flasks =
  [
    "longflask",
    "floorflask",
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

  // Fails when a drilling press pattern is carved from any diagram but the drilling press's.
  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Patterns_are_carved_from_the_drilling_press_diagram(
    string type
  ) =>
    Assert.Equal(
      ["drillingpress"],
      DiagramItemDefinitions.PatternDiagrams(type)
    );

  // Fails when the column or the head is cast without its dry core, or any other drill casting is cast around one.
  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Only_the_column_and_the_head_are_cast_around_a_core(
    string type
  ) =>
    Assert.Equal(
      type is "castdrillpresscolumn" or "castdrillpresshead"
        ? $"iiex:drysandcore-{type}"
        : null,
      Spec(type, Parts[type].Flask).Core
    );

  // Fails when the head pours without the metal its pit pour's head holds.
  [Fact]
  public void The_head_holds_its_pit_share() =>
    Assert.Equal(503, Spec("castdrillpresshead", "pitflask").Share);

  // Fails when the head fittings kit loses the head frame or the upper bearing from its drawing or its fill boxes, or is
  // not poured open as one piece.
  [Fact]
  public void The_head_fittings_kit_is_one_open_pour_of_two_parts() {
    MoldSpec spec = Spec("castdrillpressheadfittings", "floorflask");
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(Assets("item"), "cast-drillpress-headfittings.json")
      )
    );

    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(1370, spec.Capacity);
    Assert.Equal(2, spec.PieceBoxes![0].Length);
    Assert.Equal(
      ["HeadFrame", "UpperBearing"],
      shape["elements"]!.Select(e => (string)e["name"]!).Order()
    );
  }
}
