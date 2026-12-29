using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.CastIron;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the casting catalogue's mass invariant: at every station capacity == pieces * output.materialUnits and one cavity entry per piece.</summary>
[Collection(ItemViewsCollection.Name)]
public class CastMassParityTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  #region Capacity == lanes x the cast item's declared mass

  [Fact]
  public void Every_pattern_holds_exactly_what_its_castings_are_worth() {
    var wrong = new List<string>();

    foreach (string type in PatternItemDefinitions.PatternTypes)
      foreach (MoldSpec spec in MoldsOf(type)) {
        string where = $"{type} at {spec.Station}";

        // Block outputs are skipped: they carry no materialUnits.
        if (spec.Output.Type != EnumItemClass.Item)
          continue;

        int? piece = MaterialUnitsOf(spec.Output.Code);
        if (piece is null) {
          wrong.Add($"{where} -> {spec.Output.Code} declares no materialUnits");
          continue;
        }

        int expected = spec.Pieces * piece.Value;
        if (spec.Capacity != expected)
          wrong.Add(
            $"{where}: capacity {spec.Capacity} but {spec.Pieces} piece(s) x {piece} = {expected}"
          );
        if (spec.BoxesPerPiece.Length != spec.Pieces)
          wrong.Add(
            $"{where}: {spec.BoxesPerPiece.Length} cavity piece(s) for {spec.Pieces} piece(s)"
          );
      }

    Assert.True(
      wrong.Count == 0,
      "pattern capacity and cast mass disagree:\n  "
        + string.Join("\n  ", wrong)
    );
  }

  [Fact]
  // Fails when one of the hearth plates' four boxes is left out of the piece, so a part is poured as sand.
  public void The_hearth_plates_are_one_piece_of_four_boxes() {
    MoldSpec spec = MoldOf("casthollowfirehearthplates");

    Assert.Equal(1, spec.Pieces);
    Cuboidf[] boxes = Assert.Single(spec.BoxesPerPiece);
    Assert.Equal(
      [
        (15f, -11.0625f, 20f, 7.9638f),
        (22f, -11.0625f, 27f, 7.9638f),
        (9.5f, -4.0362f, 13f, 7.9638f),
        (5f, -2.0362f, 7.5f, 7.9638f),
      ],
      boxes.Select(b => (b.X1, b.Z1, b.X2, b.Z2))
    );
  }

  [Fact]
  public void The_parity_check_can_actually_fail() {
    Assert.Null(MaterialUnitsOf(new AssetLocation("iiex:no-such-item")));
    Assert.Equal(
      StructuralCastItemDefinitions.CasingPlateUnits,
      MaterialUnitsOf(new AssetLocation("iiex:castplate-casing"))
    );
    // It must also see through attributesByType, where every variant-grouped mass lives.
    Assert.Equal(
      CastStockItemDefinitions.BilletUnits,
      MaterialUnitsOf(new AssetLocation("iiex:caststock-billet"))
    );
  }

  #endregion

  #region Castings that are their own part

  public static TheoryData<string, int, string, string?> OwnCastings() =>
    new()
    {
      { "cast-breastwheel-centre", 439, "lump", null },
      { "cast-ladlesupport-launder", 328, "lump", null },
      { "cast-flywheel-standardsole", 3465, "plate", null },
    };

  [Theory]
  [MemberData(nameof(OwnCastings))]
  // Fails when a casting's units leave its drawn volume at 2.5 u a voxel cubed, or its view kind or declared slot
  // rotation is another than the one its drawing was gated with.
  public void An_own_casting_declares_its_drawn_units_and_view(
    string code,
    int units,
    string kind,
    string? guiRotation
  ) {
    ExItemDef def = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code);
    JObject json = def.ToJson();
    JToken views = json["attributes"]!["itemViews"]!;

    Assert.Equal(units, (int)json["attributes"]!["materialUnits"]!);
    Assert.Equal(kind, (string?)views["kind"]);
    Assert.Equal(
      guiRotation,
      views["guiRotation"] is JArray r
        ? string.Join(",", r.Select(v => (double)v))
        : null
    );
    Assert.Equal($"iiex:item/{code}", (string?)json["shape"]!["base"]);
  }

  #endregion

  #region Multi-lane patterns

  [Fact]
  public void A_multi_lane_pattern_declares_a_lane_per_output() {
    // Quantity is how a multi-lane pour yields more than one piece.
    Assert.Equal(8, MoldOf("castbillets").Output.Quantity);
    Assert.Equal(6, MoldOf("castblooms").Output.Quantity);
  }

  [Fact]
  // Fails when the flywheel grid pays other than its diagram, two standard and sole kits and three bolt bundles in the placed shape.
  public void The_flywheel_grid_is_diagram_led_and_spends_the_frame() {
    JObject grid = Assert.Single(
      GridsOf("flywheel"),
      g => (string)g["output"]!["code"]! == "iiex:mpenergy-flywheel-normal-ns"
    );

    Assert.Equal(2, GlyphCount(grid, "iiex:cast-flywheel-standardsole"));
    Assert.Equal(3, GlyphCount(grid, "iiex:bolt"));
    // A diagram-crafted recipe is a plan plus a flat bill of materials, never a picture of the product: the plan
    // is the recipe's key and has no cell.
    Assert.Equal(
      "iiex:diagram-mpenergy-flywheel",
      (string)grid["attributes"]!["diagram"]!
    );

    var ingredients = (JObject)grid["ingredients"]!;
    string pattern = (string)grid["ingredientPattern"]!;
    foreach (KeyValuePair<string, JToken?> pair in ingredients)
      Assert.Equal(1, pattern.Count(c => c.ToString() == pair.Key));
  }

  [Theory]
  [InlineData("iiex:diagram-mpenergy-flywheel")]
  public void The_flywheel_diagrams_are_declared_variants(string code) {
    // An undeclared diagram type resolves to nothing and the recipe fails to load without an error.
    Assert.True(
      DefinitionCatalogue.Resolves(
        new JsonItemStack {
          Type = EnumItemClass.Item,
          Code = new AssetLocation(code),
        },
        "iiex",
        Iiex
      )
    );
  }

  #endregion

  #region The cope's castings

  [Theory]
  [InlineData("sideeast", 607, 2, 0, 0)]
  [InlineData("west", 1222, 1, 0, 0)]
  [InlineData("sidemiddle", 320, 0, 2, 2)]
  [InlineData("endnorth", 490, 0, 1, 1)]
  [InlineData("endsouth", 340, 0, 1, 1)]
  [InlineData("bar", 123, 0, 4, 4)]
  [InlineData("hinge", 12, 0, 2, 0)]
  [InlineData("anchor", 4, 0, 2, 2)]
  // Fails when a cope part's mass changes in its item and its pattern together: the parity check above reads one off the other.
  public void A_cope_part_weighs_its_drawing_at_two_and_a_half_units_a_voxel(
    string part,
    int units,
    int longPieces,
    int floorPieces,
    int pitPieces
  ) {
    Assert.Equal(
      units,
      MaterialUnitsOf(new AssetLocation($"iiex:cast-longflask-cope{part}"))
    );
    foreach (
      (string station, int pieces) in new[]
      {
        ("longflask", longPieces),
        ("floorflask", floorPieces),
        ("pitflask", pitPieces),
      }
    )
      if (pieces > 0)
        Assert.Equal(
          pieces * units,
          MoldsOf($"castlongflaskcope{part}")
            .Single(s => s.Station == $"iiex:{station}")
            .Capacity
        );
      else
        Assert.DoesNotContain(
          MoldsOf($"castlongflaskcope{part}"),
          s => s.Station == $"iiex:{station}"
        );
  }

  #endregion

  #region The drag's castings

  [Theory]
  [InlineData("side", 143.33, 358, 1)]
  [InlineData("cornerl", 163.51, 409, 1)]
  [InlineData("cornerr", 163.51, 409, 1)]
  [InlineData("endnorth", 146.72, 367, 1)]
  [InlineData("endsouth", 146.72, 367, 1)]
  [InlineData("bar", 25.0, 63, 4)]
  // Fails when a drag part's mass drifts from its drawn volume at two and a half units a voxel (rounded half up), in the item and its floor-flask pattern together.
  public void A_drag_part_weighs_its_drawing_at_two_and_a_half_units_a_voxel(
    string part,
    double voxels,
    int units,
    int pieces
  ) {
    Assert.Equal(units, (int)System.Math.Floor(voxels * 2.5 + 0.5));
    Assert.Equal(
      units,
      MaterialUnitsOf(new AssetLocation($"iiex:cast-longflask-drag{part}"))
    );
    Assert.Equal(
      pieces * units,
      MoldsOf($"castlongflaskdrag{part}")
        .Single(s => s.Station == "iiex:floorflask")
        .Capacity
    );
  }

  #endregion

  #region The ladle's standards

  [Theory]
  [InlineData("ladle-standard", "castladlestandard", 415.6, 1039, 2)]
  [InlineData(
    "ladlesupport-standard",
    "castladlesupportstandard",
    539.6,
    1349,
    1
  )]
  // Fails when a ladle standard's mass drifts from its drawn volume at two and a half units a voxel (rounded half up), in the item and its long-flask pattern together.
  public void A_ladle_standard_weighs_its_drawing_at_two_and_a_half_units_a_voxel(
    string part,
    string type,
    double voxels,
    int units,
    int pieces
  ) {
    Assert.Equal(units, (int)System.Math.Floor(voxels * 2.5 + 0.5));
    Assert.Equal(
      units,
      MaterialUnitsOf(new AssetLocation($"iiex:cast-{part}"))
    );
    Assert.Equal(
      pieces * units,
      MoldsOf(type).Single(s => s.Station == "iiex:longflask").Capacity
    );
  }

  #endregion

  #region The flywheel's castings

  [Theory]
  [InlineData("standardsole", 3465, 1, 190, "longflask")]
  [InlineData("spoke", 1390, 3, 0, "longflask")]
  [InlineData("boss", 1162, 5, 0, "longflask")]
  // Fails when a part's mass or its pour's head changes in the item and the pattern together: the parity check above reads one off the other.
  public void A_flywheel_part_weighs_its_drawing_and_pours_with_its_share(
    string part,
    int units,
    int pieces,
    int share,
    string size
  ) {
    Assert.Equal(
      units,
      MaterialUnitsOf(new AssetLocation($"iiex:cast-flywheel-{part}"))
    );
    MoldSpec spec = MoldsOf($"castflywheel{part}")
      .Single(m => m.Station == $"iiex:{size}");
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(share, spec.Share);
  }

  #endregion

  #region The large flywheel's castings

  [Theory]
  [InlineData("pedestal", 3585, 1, 90, "longflask")]
  [InlineData("bearer", 2020, 2, 400, "longflask")]
  [InlineData("endframe", 2615, 1, 220, "longflask")]
  [InlineData("arm", 1512, 4, 0, "longflask")]
  [InlineData("rim", 5059, 2, 0, "longflask")]
  [InlineData("boss", 4879, 1, 0, "floorflask")]
  // Fails when a part's mass or its pour's head changes in the item and the pattern together: the parity check above reads one off the other.
  public void A_large_flywheel_part_weighs_its_drawing_and_pours_with_its_share(
    string part,
    int units,
    int pieces,
    int share,
    string size
  ) {
    Assert.Equal(
      units,
      MaterialUnitsOf(new AssetLocation($"iiex:cast-flywheellarge-{part}"))
    );
    MoldSpec spec = MoldsOf($"castflywheellarge{part}")
      .Single(m => m.Station == $"iiex:{size}");
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(share, spec.Share);
  }

  #endregion

  #region The belly helve's castings

  [Theory]
  [InlineData("helve", 2302, 1, 133)]
  [InlineData("standard", 502, 3, 213)]
  [InlineData("camring", 583, 5, 283)]
  // Fails when a part's mass or its pour's head changes in the item and the pattern together: the parity check above reads one off the other.
  public void A_belly_helve_part_weighs_its_drawing_and_pours_with_its_share(
    string part,
    int units,
    int pieces,
    int share
  ) {
    Assert.Equal(
      units,
      MaterialUnitsOf(new AssetLocation($"iiex:cast-bellyhelve-{part}"))
    );
    MoldSpec spec = MoldsOf($"castbellyhelve{part}")
      .Single(m => m.Station == "iiex:longflask");
    Assert.Equal("iiex:longflask", spec.Station);
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(share, spec.Share);
  }

  [Fact]
  // Fails when the beam's units or its share change in the item and the pattern apart from the drawing: 452.4 vx3 at 2.5 u is 1131, 94 vx3 of head is 235.
  public void The_beam_weighs_its_drawing_and_pours_one_with_its_share() {
    Assert.Equal(1131, MaterialUnitsOf(new AssetLocation("iiex:castbeam")));
    MoldSpec spec = MoldsOf("castbeam")
      .Single(m => m.Station == "iiex:longflask");
    Assert.Equal("iiex:longflask", spec.Station);
    Assert.Equal(1131, spec.Capacity);
    Assert.Equal(235, spec.Share);
  }

  #endregion

  #region Reading the defs

  /// <summary>The first station's spec the casting jobs give a pattern of <paramref name="type"/>.</summary>
  private static MoldSpec MoldOf(string type) => MoldsOf(type)[0];

  /// <summary>Every station's spec the casting jobs give a pattern of <paramref name="type"/>.</summary>
  private static IReadOnlyList<MoldSpec> MoldsOf(string type) =>
    CastingJobSpecs.Of(type);

  /// <summary>The <c>materialUnits</c> the itemtype behind <paramref name="code"/> declares, or null if no def claims that code.</summary>
  private static int? MaterialUnitsOf(AssetLocation code) {
    foreach (
      ExItemDef def in DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExItemDef>()
    ) {
      if (def.Domain != code.Domain)
        continue;
      // The def's own code is the stem; concrete codes extend it with `-state` suffixes.
      if (code.Path != def.Code && !code.Path.StartsWith(def.Code + "-"))
        continue;

      JObject json = def.ToJson();
      if (json["attributes"]?["materialUnits"] is { } flat)
        return (int)flat;

      if (json["attributesByType"] is JObject byType)
        foreach (KeyValuePair<string, JToken?> pair in byType)
          if (
            WildcardUtil.Match(new AssetLocation(def.Domain, pair.Key), code)
            && pair.Value?["materialUnits"] is { } units
          )
            return (int)units;
    }

    return null;
  }

  /// <summary>The grid recipes of the named iiex recipe def, in emit order.</summary>
  private static IReadOnlyList<JObject> GridsOf(string code) {
    ExRecipeDef def = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExRecipeDef>()
      .Single(d => d.Code == code);

    return [.. ((JArray)def.ToJson()).Cast<JObject>()];
  }

  /// <summary>How many cells of <paramref name="grid"/>'s pattern spend <paramref name="itemCode"/> -
  /// glyph occurrences times that glyph's per-cell quantity.</summary>
  private static int GlyphCount(JObject grid, string itemCode) {
    var ingredients = (JObject)grid["ingredients"]!;
    string pattern = (string)grid["ingredientPattern"]!;
    int total = 0;

    foreach (KeyValuePair<string, JToken?> pair in ingredients) {
      if ((string?)pair.Value?["code"] != itemCode)
        continue;
      int per = (int?)pair.Value?["quantity"] ?? 1;
      total += pattern.Count(c => c.ToString() == pair.Key) * per;
    }

    return total;
  }

  #endregion
}
