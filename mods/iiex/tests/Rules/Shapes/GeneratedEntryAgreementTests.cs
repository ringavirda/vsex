using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;
using static IronIndustryExpanded.Tests.TestMolds;

namespace IronIndustryExpanded.Tests;

/// <summary>Station entries printed by the generator script for fixtures in <c>tests/Data/pourfeeds</c>, held to those records by
/// <see cref="FlaskShapeProvenanceGuards.Disagreements"/>: the text compiles and carries the feeds and the right side as the
/// records have them.</summary>
public class GeneratedEntryAgreementTests {
  private const string FloorFlask = "floorflask";
  private const string LongFlask = "longflask";

  private static JObject Fixture(string file) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Mod("iiex"), "tests", "Data", "pourfeeds", file)
      )
    );

  private static string Name(JObject fixture) =>
    ((string)fixture["shape"]!).Replace("-proposed.json", "");

  /// <summary>The disagreements between an entry the generator printed and the two records it was made from.</summary>
  /// <param name="part">The fixture prefix of the part: the files <c>{part}-left.json</c> and <c>{part}-right.json</c> in <c>tests/Data/pourfeeds</c>.</param>
  /// <param name="entry">The entry text compiled as a mold station.</param>
  /// <param name="units">The units the mold charges.</param>
  /// <returns>One line per difference, as <see cref="FlaskShapeProvenanceGuards.Disagreements"/> names them; empty when the entry agrees.</returns>
  public static IReadOnlyList<string> Faults(
    string part,
    object entry,
    int units
  ) {
    JObject left = Fixture(part + "-left.json");
    JObject right = Fixture(part + "-right.json");
    JToken mold = FillingBoxes.Of(Mold("iiex:castx", units, [entry]));
    Premise.NotEmpty((JArray)mold["stations"]![0]!["feeds"]!, "left feeds");
    Premise.NotEmpty(
      (JArray)mold["stations"]![0]!["right"]!["feeds"]!,
      "right feeds"
    );

    return FlaskShapeProvenanceGuards.Disagreements(
      "castx",
      mold,
      [
        (Name(left), (JObject)left["pour"]!),
        (Name(right), (JObject)right["pour"]!),
      ]
    );
  }

  // Fails when a mold that charges 50 units more than its records pour passes as agreeing (mutant: Faults returns an
  // empty list).
  [Fact]
  [PlantedDefect(typeof(GeneratedEntryAgreementTests), nameof(Faults))]
  public void An_entry_charging_other_units_than_its_records_is_named() {
    Assert.Empty(Faults("long-castslab", LongSlab(), 5400));
    Assert.Contains(
      Faults("long-castslab", LongSlab(), 5450),
      f => f.Contains("units 5450")
    );
  }

  // Fails when the entry text entry.py prints for the part does not agree with the two records it was made from.
  [Fact]
  public void FloorGrateBars_prints_an_entry_that_agrees_with_its_records() =>
    Assert.Empty(Faults("floor-castgratebars", FloorGrateBars(), 155));

  // Fails when the entry text entry.py prints for the part does not agree with the two records it was made from.
  [Fact]
  public void LongSlab_prints_an_entry_that_agrees_with_its_records() =>
    Assert.Empty(Faults("long-castslab", LongSlab(), 5400));

  // Fails when the entry text entry.py prints for the part does not agree with the two records it was made from.
  [Fact]
  public void ClosedFlywheelStandard_prints_an_entry_that_agrees_with_its_records() {
    const string part = "long-castflywheelstandard";
    // No shipped filling has this name: the records' own metal stands in its place.
    var records = new JObject {
      ["shape"] = "iiex:casting/longflask-filling-castflywheelstandard",
      ["right"] = Metal((JObject)Fixture(part + "-right.json")["pour"]!),
    };
    records.Merge(Metal((JObject)Fixture(part + "-left.json")["pour"]!));
    TestFillings.Declare(new JObject { ["stations"] = new JArray(records) });

    Assert.Empty(Faults(part, ClosedFlywheelStandard(), 2745));
  }

  private static JObject Metal(JObject pour) =>
    new() {
      ["cavity"] = new JArray(
        pour["cavity"]!.Select(b => new JObject(
          new[] { "x1", "y1", "z1", "x2", "y2", "z2" }.Select(
            (k, i) => new JProperty(k, b[i])
          )
        ))
      ),
      ["feeds"] = pour["feeds"]!.DeepClone(),
    };

  private static object FloorGrateBars() =>
    At(
      FloorFlask,
      "iiex:casting/floorflask-filling-castgratebars",
      4,
      exposure: 2.4839f
    );

  private static object LongSlab() =>
    At(
      LongFlask,
      "iiex:casting/longflask-filling-castslab",
      1,
      exposure: 0.7111f
    );

  private static object ClosedFlywheelStandard() =>
    Closed(
      "iiex:casting/longflask-filling-castflywheelstandard",
      1,
      190,
      exposure: 2.0734f
    );
}
