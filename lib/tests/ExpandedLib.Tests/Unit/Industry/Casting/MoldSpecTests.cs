using System;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>The parser of a station entry against the casting machines of a job registry. Files jobs into
/// <see cref="JobRegistry.Shared"/>.</summary>
[Collection("WorldState")]
public class MoldSpecTests : IDisposable {
  public void Dispose() => JobRegistry.Shared.Clear();

  private const string TwoMouldFlask = """
    { "stations": [ { "code": "shutflask", "moulds": ["open", "closed"],
      "name": "test:station", "block": "test:flask", "surface": "exlib:casting/filling",
              "sand": { "base": "test:b", "half": "test:h", "item": "test:sand" } } ] }
    """;

  // Fails when the station lookup reads a fixed list of names in place of the registry.
  [Fact]
  public void A_pattern_naming_a_json_declared_station_parses() {
    JobRegistry registry = CastingTestData.Registry(
      CastingTestData.TestFlaskFile
    );

    bool ok = CastingTestData.TryParse(
      CastingTestData.Mold("testflask"),
      "testflask",
      registry,
      out MoldSpec? spec,
      out string? error
    );

    Assert.True(ok, error);
    Assert.Equal("testflask", spec!.Station);
    Assert.Equal(100, spec.Capacity);
    Assert.Equal(MouldKind.Open, spec.Mould);
  }

  // Fails when the mould is not checked against the kind's list.
  [Fact]
  public void A_closed_mould_at_a_station_that_does_not_take_it_is_refused() {
    JobRegistry registry = CastingTestData.Registry(
      CastingTestData.TestFlaskFile
    );

    bool ok = CastingTestData.TryParse(
      CastingTestData.Mold("testflask", ", \"mould\": \"closed\""),
      "testflask",
      registry,
      out _,
      out string? error
    );

    Assert.False(ok);
    Assert.Contains("'closed'", error);
    Assert.Contains("'testflask'", error);
  }

  [Fact]
  public void A_closed_mould_at_a_station_that_takes_it_parses() {
    JobRegistry registry = CastingTestData.Registry(TwoMouldFlask);

    bool ok = CastingTestData.TryParse(
      CastingTestData.Mold("shutflask", ", \"mould\": \"closed\""),
      "SHUTFLASK",
      registry,
      out MoldSpec? spec,
      out string? error
    );

    Assert.True(ok, error);
    Assert.Equal(MouldKind.Closed, spec!.Mould);
  }

  private const string ThreeBoxPiece = """
    , "cavity": [ [
      { "x1": 1, "y1": 1, "z1": 3, "x2": 3, "y2": 4, "z2": 13 },
      { "x1": 6, "y1": 1, "z1": 3, "x2": 8, "y2": 4, "z2": 13 },
      { "x1": 11, "y1": 1, "z1": 3, "x2": 13, "y2": 4, "z2": 13 }
    ] ]
    """;

  private static MoldSpec Parse(string extra) {
    JobRegistry registry = CastingTestData.Registry(
      CastingTestData.TestFlaskFile
    );
    Assert.True(
      CastingTestData.TryParse(
        CastingTestData.Mold("testflask", extra),
        "testflask",
        registry,
        out MoldSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }

  // Fails when a nested cavity entry is read as three pieces: Pieces and Capacity triple.
  [Fact]
  public void A_piece_of_three_boxes_parses_as_one_piece() {
    MoldSpec spec = Parse(ThreeBoxPiece);

    Assert.Equal(1, spec.Pieces);
    Assert.Equal(100, spec.Capacity);
    Assert.Equal(100, spec.UnitsPerPiece);
    Cuboidf[] boxes = Assert.Single(spec.BoxesPerPiece);
    Assert.Equal([1f, 6f, 11f], boxes.Select(b => b.X1));
    Cuboidf bounds = Assert.Single(spec.Cavity);
    Assert.Equal((1f, 13f), (bounds.X1, bounds.X2));
  }

  private const string Box =
    """{ "x1": 1, "y1": 1, "z1": 3, "x2": 3, "y2": 4, "z2": 13 }""";

  // Fails when a filling with another number of pieces than the entry's is accepted, or the report drops the file,
  // the element or the entry's number.
  [Theory]
  [InlineData(
    $$""", "cavity": [ {{Box}}, {{Box}} ]""",
    "test:shapes/casting/piece.json: element 'Metal/Piece2' is one too many: the pattern says 1 piece"
  )]
  [InlineData(
    $$""", "pieces": 2, "cavity": [ [ {{Box}}, {{Box}} ] ]""",
    "test:shapes/casting/piece.json: element 'Metal/Piece2' is missing: the pattern says 2 pieces"
  )]
  [InlineData(
    $$""", "right": { "cavity": [ {{Box}}, {{Box}} ] }""",
    "right: test:shapes/casting/piece-right.json: element 'Metal/Piece2' is one too many: the pattern says 1 piece"
  )]
  [InlineData(
    """, "right": { "pieces": 2 }""",
    "right: test:shapes/casting/piece-right.json: element 'Metal/Piece2' is missing: the pattern says 2 pieces"
  )]
  public void A_filling_that_disagrees_with_pieces_is_reported(
    string extra,
    string fault
  ) {
    Assert.False(
      CastingTestData.TryParse(
        CastingTestData.Mold("testflask", extra),
        "testflask",
        CastingTestData.Registry(CastingTestData.TestFlaskFile),
        out _,
        out string? error
      )
    );
    Assert.Equal(fault, error);
  }

  // Fails when a one-box declaration gains PieceBoxes or its Cavity box changes.
  [Fact]
  public void A_one_box_piece_keeps_its_cavity_and_declares_no_groups() {
    MoldSpec spec = Parse("");

    Assert.Null(spec.PieceBoxes);
    Assert.Same(
      spec.Cavity[0],
      Assert.Single(Assert.Single(spec.BoxesPerPiece))
    );
  }

  // Fails when an empty piece array is accepted.
  [Fact]
  public void A_piece_with_no_boxes_is_refused() {
    JobRegistry registry = CastingTestData.Registry(
      CastingTestData.TestFlaskFile
    );

    bool ok = CastingTestData.TryParse(
      CastingTestData.Mold("testflask", ", \"cavity\": [ [] ]"),
      "testflask",
      registry,
      out _,
      out string? error
    );

    Assert.False(ok);
    Assert.Contains("'Metal/Piece1' is missing", error);
  }

  // Fails when an entry that still types its boxes is read without them, or the line does not say where they stand now.
  [Theory]
  [InlineData("cavity", false)]
  [InlineData("feeds", false)]
  [InlineData("cavity", true)]
  [InlineData("feeds", true)]
  public void Boxes_in_the_pattern_are_refused(string key, bool right) {
    JsonObject mold = CastingTestData.Mold("testflask");
    var entry = (JObject)mold.Token["stations"]![0]!;
    var typed = new JObject { [key] = new JArray() };
    if (right)
      entry["right"] = typed;
    else
      entry.Merge(typed);

    Assert.False(
      CastingTestData.TryParse(
        mold,
        "testflask",
        CastingTestData.Registry(CastingTestData.TestFlaskFile),
        out _,
        out string? error
      )
    );
    Assert.Equal(
      $"{(right ? "right: " : "")}'{key}' is not read: the boxes of the metal stand in the filling's shape, under its top-level group 'Metal'",
      error
    );
  }

  // Fails when a pattern whose filling has no file, or no metal, is accepted, or the line does not name it.
  [Fact]
  public void A_filling_with_no_file_or_no_metal_is_named() {
    JobRegistry registry = CastingTestData.Registry(
      CastingTestData.TestFlaskFile
    );
    JsonObject mold = CastingTestData.Mold("testflask");

    FillingShapes.Declare("test:casting/piece", null);
    Assert.False(
      CastingTestData.TryParse(
        mold,
        "testflask",
        registry,
        out _,
        out string? missing
      )
    );
    Assert.Equal("the filling 'test:casting/piece' is missing", missing);

    FillingShapes.Declare("test:casting/piece", """{ "elements": [] }""");
    Assert.False(
      CastingTestData.TryParse(
        mold,
        "testflask",
        registry,
        out _,
        out string? empty
      )
    );
    Assert.Contains("element 'Metal' is missing", empty);
  }

  private static MoldSpec CoredSpec(string extra) {
    JobRegistry registry = CastingTestData.Registry(
      CastingTestData.TestFlaskFile
    );
    Assert.True(
      CastingTestData.TryParse(
        CastingTestData.Mold("testflask", extra),
        "testflask",
        registry,
        out MoldSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }

  // Fails when a station entry without a core is refused or reads a core from elsewhere.
  [Fact]
  public void Absent_core_is_uncored() {
    Assert.Null(CoredSpec("").Core);
  }

  // Fails when the core is not read from the station entry.
  [Fact]
  public void A_named_core_is_read() {
    Assert.Equal(
      "test:drycore",
      CoredSpec(", \"core\": \"test:drycore\"").Core
    );
  }

  // Fails when a blank core is taken as a core.
  [Fact]
  public void A_blank_core_is_refused() {
    JobRegistry registry = CastingTestData.Registry(
      CastingTestData.TestFlaskFile
    );

    bool ok = CastingTestData.TryParse(
      CastingTestData.Mold("testflask", ", \"core\": \" \""),
      "testflask",
      registry,
      out _,
      out string? error
    );

    Assert.False(ok);
    Assert.Contains("'core'", error);
  }

  // Fails when the list is not carried onto the spec, or onto its right-fed twin.
  [Fact]
  public void The_metals_are_carried_on_the_spec_and_its_twin() {
    JsonObject mold = CastingTestData.Mold("test:testflask", ", \"right\": {}");
    mold.Token["metals"] = JToken.Parse(
      """["game:ingot-iron", "Iiex:ingot-castiron"]"""
    );
    CastingTestJobs.Press(
      "test:pattern-metals",
      mold.Token,
      CastingTestData.Registry(
        CastingTestData.TestFlaskFile.Replace("testflask", "test:testflask")
      )
    );

    MoldSpec spec = Assert.Single(
      CastingWork.SpecsOf(
        new Item { Code = new AssetLocation("test:pattern-metals") }
      )
    );

    Assert.Equal(["game:ingot-iron", "iiex:ingot-castiron"], spec.Metals);
    Assert.Equal(spec.Metals, spec.Right!.Metals);
  }

  // Fails when a malformed list is read as no list, or its line does not name the field.
  [Theory]
  [InlineData("\"game:ingot-iron\"")]
  [InlineData("[]")]
  [InlineData("[ 3 ]")]
  [InlineData("[ \"ingot-iron\" ]")]
  [InlineData("[ \"game:\" ]")]
  [InlineData("[ \"game:ingot-*\" ]")]
  public void A_malformed_metals_list_is_refused(string metals) {
    Assert.False(
      MoldSpec.TryParseMetals(
        new JsonObject(JToken.Parse(metals)),
        out _,
        out string? error
      )
    );
    Assert.Contains("'metals'", error);
  }
}
