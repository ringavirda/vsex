using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's ten castings, the patterns that pour them and the diagrams those carve under.</summary>
public class HollowFireCastingTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  // Part to the flask it pours in, the units one piece holds, the head's share and whether the drawn shape has a turned element.
  private static readonly Dictionary<
    string,
    (string Flask, int Units, int Share, bool Turned)
  > Parts = new() {
    ["upright"] = ("longflask", 185, 0, false),
    ["frame"] = ("longflask", 630, 0, false),
    ["roofplate"] = ("longflask", 675, 0, false),
    ["hearthplates"] = ("floorflask", 410, 0, false),
    ["front"] = ("longflask", 1860, 0, false),
    ["doorpost"] = ("longflask", 120, 0, true),
    ["reducer"] = ("pitflask", 535, 190, true),
    ["nozzle"] = ("pitflask", 255, 65, true),
    ["tueiron"] = ("pitflask", 185, 5, true),
    ["cock"] = ("pitflask", 185, 55, true),
  };

  // The castings of several parts poured in one mould, to their parts in the drawing.
  private static readonly Dictionary<string, string[]> Kits = new() {
    ["hearthplates"] =
    [
      "FirePlate1",
      "FirePlate2",
      "RecessLintel",
      "CleanLintel",
    ],
    ["frame"] =
    [
      "Lintel",
      "ForePlate",
      "Bracket1",
      "Bracket2",
      "DoorFrame",
      "DoorLeaf",
      "DoorShield",
    ],
    ["front"] = ["FrontPlate", "DoorGuides"],
  };

  private static readonly string[] Air =
  [
    "reducer",
    "nozzle",
    "tueiron",
    "cock",
  ];

  public static TheoryData<string> PartNames() {
    var data = new TheoryData<string>();
    foreach (string part in Parts.Keys)
      data.Add(part);
    return data;
  }

  public static TheoryData<string> PitParts() {
    var data = new TheoryData<string>();
    foreach (string part in Air)
      data.Add(part);
    return data;
  }

  private static MoldSpec Mold(string part) =>
    CastingJobSeeds.For($"casthollowfire{part}", Parts[part].Flask);

  private static string Shapes(string folder, string name) =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes", folder, $"{name}.json");

  // Fails when a casting's units differ from the volume of its shipped item shape at 2.5 units a cubic voxel, to 5 half up, or
  // when its pattern pours another quantity than the units and the head's share.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Hollow_fire_castings_pay_their_drawn_volume(string part) {
    (_, int units, int share, bool turned) = Parts[part];

    float volume = DrawnFootprint.UnionVolume(
      Shapes("item", $"cast-hollowfire-{part}"),
      turned ? 0.05f : 0.1f
    );
    int drawn = 5 * (int)System.Math.Floor(volume * 2.5 / 5 + 0.5);
    MoldSpec spec = Mold(part);

    // A turned part is sampled and a kit sums parts each rounded to 5, so both read within one 5-unit step.
    int step = turned || Kits.ContainsKey(part) ? 5 : 0;
    Assert.InRange(units, drawn - step, drawn + step);
    Assert.Equal(units * spec.Pieces, spec.Capacity);
    Assert.Equal(share, spec.Share);
    JToken item = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == $"cast-hollowfire-{part}")
      .ToJson();
    Assert.Equal(units, (int)item["attributes"]!["materialUnits"]!);
  }

  // Fails when a casting lacks its pattern, its item or filling shapes, its pattern pours another item or in another flask, or the
  // closed door post lacks the cope filling its drag's name derives.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Every_hollow_fire_casting_has_a_pattern_and_a_filling(string part) {
    MoldSpec spec = Mold(part);

    Assert.Equal($"iiex:cast-hollowfire-{part}", spec.Output.Code.ToString());
    Assert.Equal($"iiex:{Parts[part].Flask}", spec.Station);
    string filling = spec.Shape.Replace("iiex:casting/", "");
    Assert.Equal(
      Parts[part].Flask == "smallflask"
        ? $"smallflask-filling-casthollowfire{part}"
        : $"{Parts[part].Flask}-filling-casthollowfire{part}",
      filling
    );
    Assert.True(File.Exists(Shapes("casting", filling)), $"{filling}.json");
    if (part == "doorpost")
      Assert.True(
        File.Exists(
          Shapes("casting", filling.Replace("-filling-", "-cope-filling-"))
        ),
        "doorpost cope filling"
      );
    Assert.True(File.Exists(Shapes("item", $"pattern-casthollowfire{part}")));
    Assert.True(File.Exists(Shapes("item", $"cast-hollowfire-{part}")));
    Assert.Equal(
      part == "doorpost" ? MouldKind.Closed : MouldKind.Open,
      spec.Mould
    );
  }

  public static TheoryData<string> KitParts() {
    var data = new TheoryData<string>();
    foreach (string part in Kits.Keys)
      data.Add(part);
    return data;
  }

  // Fails when a kit's drawing loses or gains a part, or its pour gives more than the one kit or leaves a part without a fill
  // box, with the canal at either side.
  [Theory]
  [MemberData(nameof(KitParts))]
  public void A_kit_is_one_pour_of_all_its_parts(string part) {
    JObject shape = JObject.Parse(
      File.ReadAllText(Shapes("item", $"cast-hollowfire-{part}"))
    );
    Assert.Equal(
      Kits[part],
      shape["elements"]!.Select(e => (string)e["name"]!)
    );
    JToken station = FillingBoxes.Of(
      CastingJobSpecs
        .Molds()
        .Single(m => m.Type == $"casthollowfire{part}")
        .Mold
    )["stations"]!.Single();

    Assert.Equal(1, (int)station["pieces"]!);
    foreach (JToken side in new[] { station, station["right"]! })
      Assert.True(
        Assert.Single((JArray)side["cavity"]!).Count() >= Kits[part].Length,
        $"{part}: fewer boxes than parts"
      );
  }

  // Fails when a tuyere part loses its dry core or its head's share, or pours a number of pieces other than one.
  [Theory]
  [MemberData(nameof(PitParts))]
  public void The_air_castings_cast_on_end_around_their_dry_core(string part) {
    MoldSpec spec = Mold(part);

    Assert.Equal($"iiex:drysandcore-casthollowfire{part}", spec.Core);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(Parts[part].Units, spec.Capacity);
    Assert.Equal(Parts[part].Share, spec.Share);
    Assert.Contains($"casthollowfire{part}", CoreItemDefinitions.Kinds);
  }

  // Fails when a pattern carves under a diagram other than its own: the six castings of the fire and the doorway under
  // furnace-hollowfire, the four of the air under furnace-hollowfireair.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_pattern_carves_from_the_diagram_of_its_system(string part) {
    Assert.Equal(
      Air.Contains(part) ? ["furnace-hollowfireair"] : ["furnace-hollowfire"],
      DiagramItemDefinitions.PatternDiagrams($"casthollowfire{part}")
    );
  }

  private static string Pictogram(string file) =>
    Path.Combine(RepoPaths.Assets("iiex"), "textures", "item", "diagram", file);

  // Fails when the fire's diagram has no texture of its own.
  [Fact]
  public void The_fire_diagram_ships_its_pictogram() {
    Assert.True(File.Exists(Pictogram("diag-furnace-hollowfire.png")));
  }

  // Fails when the air diagram's texture is missing or differs from the sha256 below.
  [Fact]
  public void The_air_diagram_ships_the_pinned_pictogram() {
    string path = Pictogram("diag-furnace-hollowfireair.png");

    Assert.True(File.Exists(path));
    Assert.Equal(
      "780edf2709efd585478e4ce4fd243a763b866cd15ec23ec1be084fc5e98a287c",
      System
        .Convert.ToHexString(
          System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))
        )
        .ToLowerInvariant()
    );
  }
}
