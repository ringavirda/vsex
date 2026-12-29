using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flask guards' own logic, run over small inputs: each check rejects an input the other checks accept.</summary>
public class FlaskGuardLogicTests : IDisposable {
  private readonly string _dir = Path.Combine(
    Path.GetTempPath(),
    "flaskguards-" + Guid.NewGuid().ToString("N")
  );

  public void Dispose() {
    if (Directory.Exists(_dir))
      Directory.Delete(_dir, true);
  }

  #region Provenance

  private static FlaskShapeProvenanceGuards.PatternType Type(string name) =>
    new(
      name,
      TestMolds.Mold(
        "iiex:" + name,
        100,
        [
          TestMolds.At(
            "floorflask",
            $"iiex:casting/floorflask-filling-{name}",
            1
          ),
        ]
      ),
      null
    );

  private string Write(string rel, string text) {
    string path = Path.Combine(_dir, "shapes", rel);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
    return path;
  }

  private static string Sha(string path) =>
    Convert
      .ToHexString(SHA256.HashData(File.ReadAllBytes(path)))
      .ToLowerInvariant();

  private string Rows(params (string Path, string Sha)[] rows) {
    string file = Path.Combine(_dir, "runtime-provenance.jsonl");
    File.WriteAllLines(
      file,
      rows.Select(r =>
        new JObject {
          ["path"] = r.Path,
          ["sha256"] = r.Sha,
          ["from"] = "x",
        }.ToString(Newtonsoft.Json.Formatting.None)
      )
    );
    return file;
  }

  private IReadOnlyList<string> Run(
    string rows,
    Dictionary<string, string[]> listed,
    params string[] types
  ) => RunKept(rows, listed, [], types);

  private IReadOnlyList<string> RunKept(
    string rows,
    Dictionary<string, string[]> listed,
    string[] kept,
    params string[] types
  ) =>
    FlaskShapeProvenanceGuards.Ungenerated(
      Path.Combine(_dir, "shapes"),
      rows,
      listed,
      [.. types.Select(Type)],
      kept
    );

  private string Both(string type) {
    Write($"item/pattern-{type}.json", "p");
    return Write($"casting/floorflask-filling-{type}.json", "f");
  }

  // Fails when the row's sha is not compared with the file's bytes.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Ungenerated)
  )]
  public void A_generated_filling_edited_by_a_byte_is_refused() {
    string filling = Both("castx");
    string pattern = Path.Combine(_dir, "shapes", "item", "pattern-castx.json");
    string rows = Rows(
      ("iiex/shapes/casting/floorflask-filling-castx.json", Sha(filling)),
      ("iiex/shapes/item/pattern-castx.json", Sha(pattern))
    );
    Assert.Empty(Run(rows, [], "castx"));

    File.WriteAllText(filling, "g");

    string fault = Assert.Single(Run(rows, [], "castx"));
    Assert.Contains("casting/floorflask-filling-castx.json", fault);
  }

  // Fails when a file with no row is excused whatever its type, or a listed type excuses no file.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Ungenerated)
  )]
  public void A_file_with_no_row_passes_only_for_a_listed_type() {
    Both("castx");
    string rows = Rows();

    Assert.Equal(2, Run(rows, [], "castx").Count);
    Assert.Empty(Run(rows, new() { ["family"] = ["castx"] }, "castx"));
    Assert.Equal(
      2,
      Run(rows, new() { ["family"] = ["casty"] }, "castx", "casty").Count
    );
  }

  // Fails when a listed type whose files are all generated is left on the list.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Ungenerated)
  )]
  public void A_listed_type_that_is_generated_is_refused() {
    string filling = Both("castx");
    string pattern = Path.Combine(_dir, "shapes", "item", "pattern-castx.json");
    string rows = Rows(
      ("casting/floorflask-filling-castx.json", Sha(filling)),
      ("item/pattern-castx.json", Sha(pattern))
    );

    string fault = Assert.Single(
      Run(rows, new() { ["family"] = ["castx"] }, "castx")
    );
    Assert.Contains("castx: generated, remove it", fault);
  }

  // Fails when a station's right shape, or the cope of a closed station's right shape, is left with no owner.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Ungenerated)
  )]
  public void The_right_shapes_and_their_copes_belong_to_the_type_with_the_right_entry() {
    object right = TestMolds.Right(exposure: 1.6f);
    var type = new FlaskShapeProvenanceGuards.PatternType(
      "castx",
      TestMolds.Mold(
        "iiex:castx",
        100,
        [
          TestMolds.At(
            "floorflask",
            "iiex:casting/floorflask-filling-castx",
            1,
            right: right
          ),
          TestMolds.Closed(
            "iiex:casting/longflask-filling-castx",
            1,
            0,
            right: right
          ),
        ]
      ),
      null
    );
    foreach (
      string rel in new[]
      {
        "casting/floorflask-filling-castx.json",
        "casting/floorflask-filling-castx-right.json",
        "casting/longflask-filling-castx.json",
        "casting/longflask-filling-castx-right.json",
        "casting/longflask-cope-filling-castx.json",
        "casting/longflask-cope-filling-castx-right.json",
      }
    )
      Write(rel, "f");
    Write("item/pattern-castx.json", "p");

    Assert.Empty(
      FlaskShapeProvenanceGuards.Ungenerated(
        Path.Combine(_dir, "shapes"),
        Rows(),
        new Dictionary<string, string[]> { ["family"] = ["castx"] },
        [type],
        []
      )
    );
  }

  // Fails when a listed name that is no pattern type is accepted.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Ungenerated)
  )]
  public void A_listed_name_that_is_no_pattern_type_is_refused() {
    Both("castx");

    string fault = Assert.Single(
      Run(Rows(), new() { ["family"] = ["castx", "castz"] }, "castx")
    );
    Assert.Contains(
      "castz: listed as not generated, and not a pattern type",
      fault
    );
  }

  // Fails when a kept shape is excused though a type owns it or it is gone.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Ungenerated)
  )]
  public void A_kept_drawn_shape_passes_only_while_it_is_there_and_owned_by_no_type() {
    Both("castx");
    Write("casting/smallflask-filling-axle.json", "o");
    var listed = new Dictionary<string, string[]> { ["family"] = ["castx"] };

    Assert.Empty(
      RunKept(Rows(), listed, ["casting/smallflask-filling-axle.json"], "castx")
    );
    Assert.Contains(
      "casting/smallflask-filling-gone.json: listed as kept and not on disk",
      Assert.Single(
        RunKept(
          Rows(),
          listed,
          [
            "casting/smallflask-filling-axle.json",
            "casting/smallflask-filling-gone.json",
          ],
          "castx"
        )
      )
    );
    Assert.Contains(
      "casting/floorflask-filling-castx.json: owned by castx, remove it from the kept list",
      Assert.Single(
        RunKept(
          Rows(),
          listed,
          [
            "casting/smallflask-filling-axle.json",
            "casting/floorflask-filling-castx.json",
          ],
          "castx"
        )
      )
    );
  }

  // Fails when a flask filling no mold entry names is skipped.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Ungenerated)
  )]
  public void A_flask_filling_no_type_owns_is_refused() {
    Both("castx");
    Write("casting/floorflask-filling-orphan.json", "o");

    string fault = Assert.Single(
      Run(Rows(), new() { ["family"] = ["castx"] }, "castx")
    );
    Assert.Contains(
      "casting/floorflask-filling-orphan.json: no pattern type owns it",
      fault
    );
  }

  // Fails when the base and half fillings are checked, or a pattern's loose piece, which no pattern type ships, is taken for a pattern.
  [Fact]
  public void Base_and_half_fillings_are_not_checked_and_a_loose_piece_is_owned_by_no_type() {
    Both("castx");
    Write("casting/floorflask-filling-base.json", "b");
    Write("casting/floorflask-filling-half.json", "h");
    Write("item/pattern-castx-loose2.json", "l");

    string[] faults = [.. Run(Rows(), [], "castx")];

    Assert.Equal(3, faults.Length);
    Assert.DoesNotContain(
      faults,
      f => f.Contains("base") || f.Contains("half")
    );
    Assert.Contains(
      faults,
      f =>
        f.StartsWith("item/pattern-castx-loose2.json: no pattern type owns it")
    );
  }

  #endregion

  #region Record agreement

  // Types the metal of the mold's one station as FillingBoxes types a drawn one; the right's only where the entry has a right.
  private static JToken Typed(
    JToken mold,
    string cavity,
    string feeds = "[]",
    string rightCavity = "[]",
    string rightFeeds = "[]"
  ) {
    JToken station = mold["stations"]!.Single();
    station["cavity"] = JArray.Parse(cavity);
    station["feeds"] = JArray.Parse(feeds);
    if (station["right"] is { } right) {
      right["cavity"] = JArray.Parse(rightCavity);
      right["feeds"] = JArray.Parse(rightFeeds);
    }
    return mold;
  }

  private static JToken Mold(
    int pieces = 2,
    string? core = null,
    int units = 100
  ) =>
    Typed(
      TestMolds.Mold(
        "iiex:castx",
        units,
        [
          TestMolds.At(
            "floorflask",
            "iiex:casting/floorflask-filling-castx",
            pieces,
            share: 20,
            core: core,
            exposure: 1.5f
          ),
        ]
      ),
      "[ [1,2,3,4,5,6], [7,2,3,10,5,6] ]"
    );

  private static JObject Pour() =>
    JObject.Parse(
      """
      { "station": "floor", "mould": "open", "pattern": "pattern-castx",
        "pieces": [ { "at": [] }, { "at": [] } ], "cores": [], "fill": "chain",
        "units": { "perPiece": 100, "share": 20 },
        "cavity": [ [1,2,3,4,5,6], [7,2,3,10,5,6] ], "exposure": 1.5,
        "job": { "count": 2, "for": "x" }, "fit": 3, "wall": "west" }
      """
    );

  private static IReadOnlyList<string> Differ(
    JToken mold,
    JObject pour,
    string name = "floorflask-filling-castx"
  ) => FlaskShapeProvenanceGuards.Disagreements("castx", mold, [(name, pour)]);

  // Fails when the comparison of mold and record drops a field the cases below change.
  [Fact]
  public void A_mold_that_follows_its_record_agrees() =>
    Assert.Empty(Differ(Mold(), Pour()));

  // Fails when the cavity tolerance is wider than 1e-4 or the cavity is not compared.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Disagreements)
  )]
  public void A_cavity_off_by_more_than_a_tenth_of_a_thousandth_is_refused() {
    JObject near = Pour();
    near["cavity"] = JArray.Parse("[ [1.00005,2,3,4,5,6], [7,2,3,10,5,6] ]");
    JObject off = Pour();
    off["cavity"] = JArray.Parse("[ [1,2,3,4,5,6], [7,2,3,10,5,6.001] ]");

    Assert.Empty(Differ(Mold(), near));
    Assert.Contains("cavity", Assert.Single(Differ(Mold(), off)));
  }

  // Fails when a kit piece, an array of bodies, is read as one box or its bodies are not compared.
  [Fact]
  public void A_kit_piece_agrees_body_by_body() {
    JToken kit = Typed(
      TestMolds.Mold(
        "iiex:castx",
        100,
        [
          TestMolds.At(
            "floorflask",
            "iiex:casting/floorflask-filling-castx",
            1,
            exposure: 1.5f
          ),
        ]
      ),
      "[ [ [1,2,3,4,5,6], [7,2,3,10,5,6] ] ]"
    );
    JObject pour = Pour();
    pour["pieces"] = JArray.Parse("[ { \"at\": [] } ]");
    pour["job"] = JObject.Parse("{ \"count\": 1, \"for\": \"x\" }");
    pour["units"] = JObject.Parse("{ \"perPiece\": 100, \"share\": 0 }");
    pour["cavity"] = JArray.Parse("[ [ [1,2,3,4,5,6], [7,2,3,10,5,6] ] ]");

    Assert.Empty(Differ(kit, pour));

    pour["cavity"] = JArray.Parse("[ [ [1,2,3,4,5,6], [7,2,3,10,5,7] ] ]");
    Assert.Contains("cavity", Assert.Single(Differ(kit, pour)));

    pour["cavity"] = JArray.Parse("[ [ [1,2,3,4,5,6] ] ]");
    Assert.Contains("cavity", Assert.Single(Differ(kit, pour)));
  }

  // Fails when the named pour field is not compared: each case changes that one field only.
  [Theory]
  [InlineData("fill", "\"rows\"", "fill")]
  [InlineData("units", "{ \"perPiece\": 100, \"share\": 21 }", "share")]
  [InlineData("units", "{ \"perPiece\": 99, \"share\": 20 }", "units")]
  [InlineData("exposure", "1.6", "exposure")]
  [InlineData("cores", "[ { \"item\": \"iiex:c\", \"at\": [] } ]", "core")]
  public void A_field_of_the_record_that_the_mold_does_not_follow_is_refused(
    string field,
    string json,
    string named
  ) {
    JObject pour = Pour();
    pour[field] = JToken.Parse(json);

    Assert.Contains(named, Assert.Single(Differ(Mold(), pour)));
  }

  // Fails when a mold core with no cores in the record is read as agreeing.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Disagreements)
  )]
  public void A_mold_core_the_record_lacks_is_refused() =>
    Assert.Contains(
      "core",
      Assert.Single(Differ(Mold(core: "iiex:c"), Pour()))
    );

  // Fails when the pieces a job or fit gives are not compared with the pieces laid and the mold's.
  [Fact]
  public void Pieces_follow_the_job_count_the_fit_and_the_laid_pieces() {
    Assert.Contains("pieces", Assert.Single(Differ(Mold(pieces: 3), Pour())));

    JObject shortJob = Pour();
    shortJob["job"] = JObject.Parse("{ \"count\": 1, \"for\": \"x\" }");
    Assert.Contains("laid", Assert.Single(Differ(Mold(), shortJob)));

    JObject smallFit = Pour();
    smallFit["fit"] = 1;
    Assert.Contains("laid", Assert.Single(Differ(Mold(), smallFit)));
  }

  // Fails when stock is held to a count, or a set no flask lays whole to its whole count.
  [Fact]
  public void Stock_casts_its_fit_and_a_set_of_several_pours_casts_the_fit() {
    JObject stock = Pour();
    stock["job"] = JObject.Parse("{ \"stock\": true }");
    stock["fit"] = 2;
    JObject several = Pour();
    several["job"] = JObject.Parse("{ \"count\": 5, \"for\": \"x\" }");
    several["fit"] = 2;

    Assert.Empty(Differ(Mold(), stock));
    Assert.Empty(Differ(Mold(), several));

    stock["fit"] = 3;
    Assert.Contains("laid", Assert.Single(Differ(Mold(), stock)));
  }

  // Fails when a record with no job and fit passes, or an old-format pour is read as agreeing.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Disagreements)
  )]
  public void A_record_with_no_job_is_refused() {
    JObject pour = Pour();
    pour.Remove("job");
    pour.Remove("fit");

    Assert.Contains("no job and fit", Assert.Single(Differ(Mold(), pour)));
  }

  // Fails when the shape name or the stations of the two sides are not matched.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Disagreements)
  )]
  public void A_shape_name_or_a_station_on_one_side_only_is_refused() {
    Assert.Contains(
      "shape",
      Assert.Single(Differ(Mold(), Pour(), "floorflask-filling-other"))
    );

    JObject pit = Pour();
    pit["station"] = "pit";
    string[] faults = [.. Differ(Mold(), pit)];
    Assert.Contains(
      faults,
      f => f.Contains("floorflask/open: mold entry with no record")
    );
    Assert.Contains(
      faults,
      f => f.Contains("pitflask/open: record with no mold entry")
    );
  }

  private static JToken FedMold(bool withRight = true) =>
    Typed(
      TestMolds.Mold(
        "iiex:castx",
        100,
        [
          TestMolds.At(
            "floorflask",
            "iiex:casting/floorflask-filling-castx",
            2,
            share: 20,
            exposure: 1.5f,
            right: withRight ? TestMolds.Right(exposure: 1.6f) : null
          ),
        ]
      ),
      "[ [1,2,3,4,5,6], [7,2,3,10,5,6] ]",
      """
      [ { "kind": "tap", "boxes": [[7,12,12,9,14,14]] },
        { "kind": "runner", "boxes": [[7,13,-4,9,14,12]] },
        { "kind": "gate", "boxes": [[9,13.5,6,10,14,7]], "into": 2 } ]
      """,
      "[ [3,2,3,6,5,6], [9,2,3,12,5,6] ]",
      """
      [ { "kind": "tap", "boxes": [[23,12,12,25,14,14]] },
        { "kind": "gate", "boxes": [[21,13.5,6,23,14,7]], "into": 2 } ]
      """
    );

  private static JObject FedPour() {
    JObject pour = Pour();
    pour["feeds"] = JArray.Parse(
      """
      [ { "name": "Tap", "kind": "tap", "boxes": [[7,12,12,9,14,14]] },
        { "name": "Runner1", "kind": "runner", "boxes": [[7,13,-4,9,14,12]] },
        { "name": "Gate1", "kind": "gate", "boxes": [[9,13.5,6,10,14,7]], "into": 2 },
        { "name": "Head1", "kind": "head", "pattern": ["Head"], "into": 1 } ]
      """
    );
    return pour;
  }

  private static JObject FedRightPour() {
    JObject pour = FedPour();
    pour["side"] = "right";
    pour["cavity"] = JArray.Parse("[ [3,2,3,6,5,6], [9,2,3,12,5,6] ]");
    pour["exposure"] = 1.6;
    pour["feeds"] = JArray.Parse(
      """
      [ { "name": "Tap", "kind": "tap", "boxes": [[23,12,12,25,14,14]] },
        { "name": "Gate1", "kind": "gate", "boxes": [[21,13.5,6,23,14,7]], "into": 2 } ]
      """
    );
    return pour;
  }

  private static IReadOnlyList<string> DifferBoth(
    JToken mold,
    JObject left,
    JObject? right,
    string rightName = "floorflask-filling-castx-right"
  ) =>
    FlaskShapeProvenanceGuards.Disagreements(
      "castx",
      mold,
      right is null
        ? [("floorflask-filling-castx", left)]
        : [("floorflask-filling-castx", left), (rightName, right)]
    );

  // Fails when a mold that charges one of two records a unit apart is refused, or one whose records lie further apart
  // passes (mutant: the spread of 1 dropped).
  [Theory]
  [InlineData(101, true)]
  [InlineData(99, true)]
  [InlineData(102, false)]
  public void A_mold_charges_one_of_two_records_a_unit_apart(
    int right,
    bool agrees
  ) {
    JObject other = FedRightPour();
    other["units"]!["perPiece"] = right;

    Assert.Equal(agrees, DifferBoth(FedMold(), FedPour(), other).Count == 0);
  }

  // Fails when a kept type is compared with its record instead of its kept units.
  [Theory]
  [InlineData(927, true)]
  [InlineData(100, false)]
  public void A_kept_type_holds_its_kept_units(int units, bool agrees) =>
    Assert.Equal(
      agrees,
      FlaskShapeProvenanceGuards
        .Disagreements(
          "casttakeoffpitwheel",
          Mold(units: units),
          [("floorflask-filling-castx", Pour())]
        )
        .Count == 0
    );

  // Fails when feeds, or the head of a record, make a mold that follows its record disagree.
  [Fact]
  public void A_mold_whose_feeds_and_right_side_follow_its_records_agrees() =>
    Assert.Empty(DifferBoth(FedMold(), FedPour(), FedRightPour()));

  // Fails when the feeds are not compared: each case changes one thing of the first gate or the record's list.
  [Theory]
  [InlineData("kind", "\"runner\"", "feed 2")]
  [InlineData("into", "1", "feed 2")]
  [InlineData("boxes", "[[9,13.5,6,10.001,14,7]]", "feed 2")]
  public void A_feed_the_mold_does_not_follow_is_refused(
    string field,
    string json,
    string named
  ) {
    JObject pour = FedPour();
    pour["feeds"]![2]![field] = JToken.Parse(json);

    Assert.Contains(
      named,
      Assert.Single(DifferBoth(FedMold(withRight: false), pour, null))
    );
  }

  // Fails when a cut within the tolerance counts as different, or the cuts are not counted.
  [Fact]
  public void A_feed_off_by_less_than_a_tenth_of_a_thousandth_agrees_and_a_missing_one_is_refused() {
    JObject near = FedPour();
    near["feeds"]![2]!["boxes"] = JArray.Parse("[[9,13.5,6,10.00005,14,7]]");
    Assert.Empty(DifferBoth(FedMold(withRight: false), near, null));

    JObject fewer = FedPour();
    ((JArray)fewer["feeds"]!).RemoveAt(1);
    Assert.Contains(
      "feeds 3 cuts, record 2",
      Assert.Single(DifferBoth(FedMold(withRight: false), fewer, null))
    );

    JObject bare = Pour();
    Assert.Contains(
      "feeds 3 cuts, record 0",
      Assert.Single(DifferBoth(FedMold(withRight: false), bare, null))
    );
  }

  // Fails when the right side is read as the left's twin: each case changes the right record or the right entry alone.
  [Fact]
  public void A_right_record_is_compared_with_the_right_entry_by_its_side() {
    JObject cavity = FedRightPour();
    cavity["cavity"] = JArray.Parse("[ [3,2,3,6,5,6], [9,2,3,12,5,7] ]");
    JObject feed = FedRightPour();
    feed["feeds"]![0]!["boxes"] = JArray.Parse("[[23,12,12,25,14,15]]");
    JObject exposure = FedRightPour();
    exposure["exposure"] = 1.5;

    Assert.Contains(
      "floorflask/open/right: cavity",
      Assert.Single(DifferBoth(FedMold(), FedPour(), cavity))
    );
    Assert.Contains(
      "floorflask/open/right: feed 0",
      Assert.Single(DifferBoth(FedMold(), FedPour(), feed))
    );
    Assert.Contains(
      "floorflask/open/right: exposure",
      Assert.Single(DifferBoth(FedMold(), FedPour(), exposure))
    );
  }

  // Fails when a right record with no right entry, or a right entry with no right record, is let through, or the left
  // record is held to the right's values.
  [Fact]
  [PlantedDefect(
    typeof(FlaskShapeProvenanceGuards),
    nameof(FlaskShapeProvenanceGuards.Disagreements)
  )]
  public void A_right_side_on_one_side_only_is_refused() {
    Assert.Contains(
      "floorflask/open/right: record with no mold entry",
      Assert.Single(
        DifferBoth(FedMold(withRight: false), FedPour(), FedRightPour())
      )
    );
    Assert.Contains(
      "floorflask/open/right: mold entry with no record",
      Assert.Single(DifferBoth(FedMold(), FedPour(), null))
    );
  }

  // Fails when the right filling's shape is held to the left's name, or the left's to a name that is not its own.
  [Fact]
  public void The_right_entry_shares_the_left_shape_and_the_right_record_is_named_for_it() {
    Assert.Contains(
      "floorflask/open/right: shape",
      Assert.Single(
        DifferBoth(
          FedMold(),
          FedPour(),
          FedRightPour(),
          "floorflask-filling-castx-other"
        )
      )
    );
  }

  #endregion

  #region Taps

  private static JObject Stations(
    string tap = "[7,13.6,9,15.6]",
    string pitTap2 = "[2,7,4,9]",
    string longTap2 = "[7,-63.6,9,-61.6]"
  ) =>
    JObject.Parse(
      $$"""
      { "floor": { "sandFrom": [2,2,-14], "sandTo": [30,14,14], "tap": [7,12,9,14] },
        "pit": { "sandFrom": [2,-14,-14], "sandTo": [30,14,14], "tap": [7,12,9,14], "tap2": {{pitTap2}} },
        "long": { "sandFrom": [2,-11.6,-63.6], "sandTo": [30,0.4,15.6], "tap": {{tap}}, "tap2": {{longTap2}} } }
      """
    );

  private static IReadOnlyList<LaunderFace> Faces(string station) =>
    station switch {
      "floor" => [new(new Vec3i(0, 0, 0), BlockFacing.SOUTH)],
      "pit" =>
      [
        new(new Vec3i(0, 0, 0), BlockFacing.SOUTH),
        new(new Vec3i(0, 0, 0), BlockFacing.WEST),
      ],
      _ =>
      [
        new(new Vec3i(0, 0, 0), BlockFacing.SOUTH),
        new(new Vec3i(0, 0, -64 / 16), BlockFacing.NORTH),
      ],
    };

  private static IReadOnlyList<string> Taps(
    JObject stations,
    params string[] notWritten
  ) => FlaskTapFaceGuards.Disagreements(stations, Faces, notWritten);

  // Fails when the tap check rejects rows that sit at the faces.
  [Fact]
  public void Taps_at_the_declared_faces_agree() =>
    Assert.Empty(Taps(Stations()));

  // Fails when a tap inside its cell on another edge than the face's is accepted.
  [Fact]
  [PlantedDefect(
    typeof(FlaskTapFaceGuards),
    nameof(FlaskTapFaceGuards.Disagreements)
  )]
  public void A_tap_on_the_wrong_edge_of_the_face_cell_is_refused() =>
    Assert.Contains(
      "not on the west edge",
      Assert.Single(Taps(Stations(pitTap2: "[3,7,5,9]")))
    );

  // Fails when the tap is held to the cell's edge instead of the sand's, so a tap in the rim is accepted.
  [Fact]
  [PlantedDefect(
    typeof(FlaskTapFaceGuards),
    nameof(FlaskTapFaceGuards.Disagreements)
  )]
  public void A_tap_at_the_cell_edge_past_the_sand_is_refused() =>
    Assert.Contains(
      "not on the south edge",
      Assert.Single(Taps(Stations(tap: "[7,14,9,16]")))
    );

  // Fails when a tap on the face's edge but outside the face's cell is accepted.
  [Fact]
  [PlantedDefect(
    typeof(FlaskTapFaceGuards),
    nameof(FlaskTapFaceGuards.Disagreements)
  )]
  public void A_tap_outside_the_face_cell_is_refused() =>
    Assert.Contains(
      "outside the cell",
      Assert.Single(Taps(Stations(pitTap2: "[2,20,4,22]")))
    );

  // Fails when a tap at the first face's place stands for the second face's cell.
  [Fact]
  [PlantedDefect(
    typeof(FlaskTapFaceGuards),
    nameof(FlaskTapFaceGuards.Disagreements)
  )]
  public void The_second_tap_is_held_to_the_second_faces_cell() =>
    Assert.Contains(
      "long.tap2",
      Assert.Single(Taps(Stations(longTap2: "[7,13.6,9,15.6]")))
    );

  // Fails when a second tap on a one-face block is accepted.
  [Fact]
  [PlantedDefect(
    typeof(FlaskTapFaceGuards),
    nameof(FlaskTapFaceGuards.Disagreements)
  )]
  public void A_second_tap_on_a_one_face_block_is_refused() {
    JObject stations = Stations();
    stations["floor"]!["tap2"] = JArray.Parse("[0,9,2,11]");

    Assert.Contains(
      "floor.tap2: the block declares 1 launder faces",
      Assert.Single(Taps(stations))
    );
  }

  // Fails when a declared face with no tap is accepted at a station not on the list, or a listed station with taps is accepted.
  [Fact]
  [PlantedDefect(
    typeof(FlaskTapFaceGuards),
    nameof(FlaskTapFaceGuards.Disagreements)
  )]
  public void A_face_with_no_tap_passes_only_at_a_listed_station() {
    JObject bare = Stations();
    bare["pit"] = new JObject();
    JObject partly = Stations();
    ((JObject)partly["pit"]!).Remove("tap2");

    Assert.Equal(2, Taps(bare).Count);
    Assert.Empty(Taps(bare, "pit"));
    Assert.Contains(
      "pit: no tap2 for launder face 1",
      Assert.Single(Taps(partly))
    );
    Assert.Contains("pit: carries a tap", Assert.Single(Taps(partly, "pit")));
  }

  #endregion
}
