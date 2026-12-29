using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Generators.Tests;

internal static class LayFx {
  public static string Cube(string name, string from, string to) =>
    $$"""{ "name": "{{name}}", "from": {{from}}, "to": {{to}}, "faces": { {{string.Join(
      ", ",
      new[] { "north", "east", "south", "west", "up", "down" }.Select(f => $"\"{f}\": {{ \"texture\": \"#cast-iron1\" }}")
    )}} } }""";

  public const string FormDrawing = """
    { "elements": [ { "name": "Root", "from": [0, 0, 0], "to": [1, 1, 1], "children": [
      { "name": "Base", "from": [0, 0, 0], "to": [16, 4, 16], "faces": { "up": { "texture": "#cast-iron1" }, "east": { "texture": "#cast-iron1" }, "south": { "texture": "#cast-iron1" }, "west": { "texture": "#cast-iron1" }, "north": { "texture": "#cast-iron1" }, "down": { "texture": "#cast-iron1" } } }
    ] } ] }
    """;

  public const string FormRecord = """
    { "schema": 1, "elements": { "Base": { "stage": "cast", "role": "cast" } } }
    """;

  public static GenContext Ctx(
    string drawing,
    string record,
    string formRecord = FormRecord
  ) =>
    new(
      Fx.Settings,
      (shape, sha) => {
        (string s, string r) = shape switch {
          "b.json" => (FormDrawing, formRecord),
          "m.json" => (drawing, record),
          _ => throw new InvalidOperationException(shape),
        };
        return new ResolvedSource(
          Reader.Read(s),
          PartRecord.Read(r),
          Provenance.Sha256Of(s)
        );
      },
      null,
      null,
      code =>
        JObject.Parse(
          $$"""
          { "blank": "{{code}}", "size": [16, 4, 16], "cutFaces": [],
            "form": { "shape": "b.json", "sha": "0000000", "groups": ["Root"] } }
          """
        )
    );

  public static JObject Machine(
    string castings = "",
    string users = "",
    string joined = ""
  ) =>
    JObject.Parse(
      $$"""
      { "machine": "bed", "source": { "shape": "m.json", "sha": "0000000" },
        "users": [ {{users}} ], "joined": [ {{joined}} ], "castings": [ {{castings}} ] }
      """
    );

  public static string Lie(
    string x,
    double ox,
    string y,
    double oy,
    string z,
    double oz
  ) =>
    $$"""{ "x": { "axis": "{{x}}", "offset": {{ox}} }, "y": { "axis": "{{y}}", "offset": {{oy}} }, "z": { "axis": "{{z}}", "offset": {{oz}} } }""";

  public static readonly string Floor = Lie("x", 13, "y", 10, "z", -3);

  public static Element Named(GenOutput o, string name) =>
    o.Shape.Elements.SingleOrDefault(e => e.Name == name)
    ?? throw new InvalidOperationException(
      $"{name} not in {string.Join(", ", o.Shape.Elements.Select(e => e.Name))}"
    );
}

public class JoinedRunTests {
  private static readonly string Drawing = $$"""
    { "elements": [ { "name": "Root", "from": [0, 0, 0], "to": [1, 1, 1], "children": [
      {{LayFx.Cube("Sec1", "[0, 0, 0]", "[16, 4, 16]")}},
      {{LayFx.Cube("Sec2", "[16, 0, 0]", "[32, 4, 16]")}},
      {{LayFx.Cube("Sec3", "[32, 0, 0]", "[48, 4, 16]")}},
      {{LayFx.Cube("Sec4", "[48, 0, 0]", "[64, 4, 16]")}},
      {{LayFx.Cube("Sec5", "[64, 0, 0]", "[80, 4, 16]")}},
      {{LayFx.Cube("Seat", "[2, 3, 2]", "[14, 4, 14]")}},
      {{LayFx.Cube("Holes", "[20, 0, 4]", "[24, 4, 8]")}}
    ] } ] }
    """;

  private const string Record = """
    { "schema": 1,
      "elements": { "Sec1": { "stage": "cast" }, "Sec2": { "stage": "cast" }, "Sec3": { "stage": "cast" },
                    "Sec4": { "stage": "cast" }, "Sec5": { "stage": "cast" },
                    "Seat": { "stage": "worked" }, "Holes": { "stage": "worked" } },
      "features": { "seat": { "elements": ["Seat"], "origin": "planed", "faces": ["Seat/up"], "step": "plane" },
                    "holes": { "elements": ["Holes"], "origin": "drilled", "faces": ["Holes/up"], "step": "drill",
                                 "hole": { "axis": "y", "centre": [22, 4, 6], "depth": -4, "radius": 1.5 } } } }
    """;

  private static string User(int i) =>
    $$"""
      { "blank": "castbedsection", "groups": ["Root"], "window": [{{16
        * i}}, 0, 0, {{16 * i + 16}}, 4, 16],
        "at": { "offset": [{{-16 * i}}, 0, 0] },
        "worked": { "item": "bed-sec{{i + 1}}", "steps": ["plane"] } }
      """;

  private static GenResult Run(string joined) =>
    new CastGen().Run(
      LayFx.Ctx(Drawing, Record),
      LayFx.Machine(
        users: string.Join(",", Enumerable.Range(0, 5).Select(User)),
        joined: joined
      )
    );

  private const string Bed = """
    { "item": "bed-joined", "from": ["bed-sec1", "bed-sec2", "bed-sec3", "bed-sec4", "bed-sec5"],
      "steps": [ { "step": "plane", "features": ["seat"] }, { "step": "drill", "features": ["holes"] } ] }
    """;

  [Fact]
  public void Joined_bed_has_its_seat_work() {
    GenResult r = Run(Bed);

    Assert.Empty(r.Questions);
    GenOutput bed = r.Outputs.Single(o => o.Name == "bed-joined");
    Assert.Equal(["worked", "item"], bed.Kinds);
    Assert.Equal(["plane", "drill"], bed.Record.Steps.Select(s => s.Id));
    Assert.Equal("planer", bed.Record.Steps[0].Tool);
    Assert.Equal("drillpress", bed.Record.Steps[1].Tool);
    Assert.Equal("worked", bed.Record.Elements["Seat"].Stage);
    Assert.Equal(
      "#cast-iron-turned1",
      LayFx.Named(bed, "Seat").Faces.Single(kv => kv.Key == "up").Value.Texture
    );
    Assert.Equal("worked", bed.Record.Elements["Holes"].Stage);
    Assert.Equal(["Holes/up"], bed.Record.Steps[1].Faces);
    Assert.Equal(
      "#cast-iron-turned1",
      LayFx.Named(bed, "Holes").Faces.Single(kv => kv.Key == "up").Value.Texture
    );
    Box bounds = BlankResult
      .Union(
        bed.Shape.Elements.Select(e => new Box(
          new Vec3(e.From![0], e.From[1], e.From[2]),
          new Vec3(e.To![0], e.To[1], e.To[2])
        ))
      )!
      .Value;
    Assert.Equal(80, bounds.Hi.X - bounds.Lo.X, 1e-9);
    Assert.Contains(r.Outputs, o => o.Name == "bed-sec3");
  }

  [Fact]
  public void Joined_item_keeps_only_its_features() {
    string record = Record.Replace(
      "\"features\": {",
      "\"features\": { \"far\": { \"elements\": [\"Sec4\"], \"origin\": \"planed\", \"faces\": [\"Sec4/up\"], \"step\": \"plane\" },"
    );
    var spec = LayFx.Machine(
      users: User(0) + "," + User(1),
      joined: """
      { "item": "bed-joined", "from": ["bed-sec1", "bed-sec2"],
        "steps": [ { "step": "plane", "features": ["seat"] } ] }
      """
    );

    GenResult r = new CastGen().Run(LayFx.Ctx(Drawing, record), spec);

    GenOutput bed = r.Outputs.Single(o => o.Name == "bed-joined");
    GenInput placed = r.Inputs.Single(i => i.Name == "bed-joined-placed");
    Assert.Contains("seat", bed.Record.Features.Keys);
    Assert.DoesNotContain("far", bed.Record.Features.Keys);
    Assert.Contains("seat", placed.Record.Features.Keys);
    Assert.DoesNotContain("far", placed.Record.Features.Keys);
  }

  [Fact]
  public void A_joined_item_keeps_the_work_its_sections_cut() {
    const string ways = """
      { "schema": 1, "elements": { "Base": { "stage": "cast", "role": "cast" } },
        "features": { "ways": { "elements": ["Base"], "origin": "cast", "faces": ["Base/up"], "step": "plane" } } }
      """;
    string worked(int i) =>
      User(i)
        .Replace(
          "\"steps\": [\"plane\"]",
          "\"steps\": [ { \"step\": \"plane\", \"cuts\": [\"ways\"] } ]"
        );
    var spec = LayFx.Machine(
      users: worked(0) + "," + worked(1),
      joined: """
      { "item": "bed-joined", "from": ["bed-sec1", "bed-sec2"],
        "steps": [ { "step": "plane", "features": ["seat"] } ] }
      """
    );

    GenResult r = new CastGen().Run(LayFx.Ctx(Drawing, Record, ways), spec);

    GenOutput section = r.Outputs.Single(o => o.Name == "bed-sec2");
    GenOutput bed = r.Outputs.Single(o => o.Name == "bed-joined");
    Assert.Equal(
      "#cast-iron-turned1",
      LayFx
        .Named(section, "Base")
        .Faces.Single(kv => kv.Key == "up")
        .Value.Texture
    );
    Element[] tops =
    [
      .. bed.Shape.Elements.Where(e => e.Name != "Seat" && e.To![1] == 4),
    ];
    Assert.True(tops.Length >= 2);
    Assert.All(
      tops,
      e =>
        Assert.Equal(
          "#cast-iron-turned1",
          e.Faces.Single(kv => kv.Key == "up").Value.Texture
        )
    );
    Assert.Equal(32, tops.Max(e => e.To![0]) - tops.Min(e => e.From![0]));
  }

  [Fact]
  public void A_joined_section_with_an_open_question_gives_no_item() {
    string untagged = Drawing.Replace(
      LayFx.Cube("Holes", "[20, 0, 4]", "[24, 4, 8]"),
      LayFx.Cube("Holes", "[20, 0, 4]", "[24, 4, 8]")
        + ", "
        + LayFx.Cube("Mystery", "[1, 1, 1]", "[2, 2, 2]")
    );
    GenResult r = new CastGen().Run(
      LayFx.Ctx(untagged, Record),
      LayFx.Machine(
        users: string.Join(",", Enumerable.Range(0, 5).Select(User)),
        joined: Bed
      )
    );

    Assert.Contains(r.Questions, q => q.Feature == "Mystery");
    Assert.DoesNotContain(r.Outputs, o => o.Name == "bed-joined");
  }
}

public class PourRunTests {
  private static readonly string Drawing = $$"""
    { "elements": [ { "name": "Root", "from": [0, 0, 0], "to": [1, 1, 1], "children": [
      {{LayFx.Cube("Bit", "[0, 0, 0]", "[6, 4, 6]")}},
      {{LayFx.Cube("Cav", "[2, 0, 2]", "[4, 4, 4]")}}
    ] } ] }
    """;

  private const string Record = """
    { "schema": 1,
      "elements": { "Bit": { "stage": "cast" }, "Cav": { "stage": "cast" } },
      "features": { "cav": { "elements": ["Cav"], "origin": "cored" } } }
    """;

  private static string Casting(int count, string station, string extra = "") =>
    $$"""
      { "item": "cast-bed-bit", "source": { "groups": ["Root/Bit"] }, "perPour": {{count}},
        "station": "{{station}}", "lie": {{LayFx.Floor}} {{extra}} }
      """;

  private static GenResult Run(string casting, string groups = "Root/Bit") =>
    new CastGen().Run(
      LayFx.Ctx(Drawing, Record),
      LayFx.Machine(casting.Replace("Root/Bit", groups))
    );

  private static readonly ICheck[] Gates =
  [
    new Impression(),
    new Flood(),
    new Capacity(),
    new Fit(),
    new Runner(),
    new Pieces(),
    new Feeding(),
    new Pit(),
    new Parting(),
    new Draw(),
    new Role(),
    new Split(),
    new Facecheck(),
  ];

  private static List<string> Failing(GenResult r, Settings? settings = null) {
    GenOutput filling = r.Outputs.Single(o => o.Kinds.Contains("filling"));
    var input = new CheckInput(
      filling.Shape,
      Record: filling.Record,
      Settings: settings ?? Fx.Settings,
      Cast: r.Outputs.Single(o => o.Name == "cast-bed-bit").Shape,
      Pattern: r.Outputs.Single(o => o.Name == "pattern-cast-bed-bit").Shape,
      Parting: (double?)filling.Record.Carried["draw"]?["parting"]
    );
    CheckInput drawn = input with {
      Shape = r.Inputs.Single(i => i.Name == "cast-bed-bit-draw").Shape,
    };
    return
    [
      .. Gates
        .Where(g => Selection.Applies(g, input))
        .Select(g => (g, res: g.Run(g.Id == "draw" ? drawn : input)))
        .Where(x => x.res.ExitCode != 0)
        .Select(x => $"{x.g.Id}: {string.Join(" | ", x.res.Lines.Take(4))}"),
    ];
  }

  [Fact]
  public void A_pour_lays_every_piece() {
    GenResult r = Run(Casting(2, "floor"));

    GenOutput filling = r.Outputs.Single(o => o.Kinds.Contains("filling"));
    JToken pour = filling.Record.Carried["pour"]!;
    Assert.Equal(2, ((JArray)pour["pieces"]!).Count);
    Assert.Equal("south", (string?)pour["order"]);
    Assert.Contains(filling.Shape.Elements, e => e.Name == "Piece1");
    Assert.Contains(filling.Shape.Elements, e => e.Name == "Piece2");
    Assert.Empty(Failing(r));
    GenInput draw = Assert.Single(r.Inputs, i => i.Name == "cast-bed-bit-draw");
    Assert.Equal(2, draw.Shape.Elements.Count);
  }

  [Fact]
  public void Across_lays_a_pour_in_columns_row_by_row() {
    GenResult r = Run(Straddling(4, 2));

    GenOutput filling = r.Outputs.Single(o => o.Kinds.Contains("filling"));
    var at = ((JArray)filling.Record.Carried["pour"]!["pieces"]!)
      .Select(p => (X: (double)p["at"]![3]!, Z: (double)p["at"]![11]!))
      .ToList();
    Assert.Equal([(11, -3), (19, -3), (11, -11), (19, -11)], at);
    Assert.Equal("pairs2", (string?)filling.Record.Carried["pour"]!["order"]);
    Assert.Empty(Failing(r));
  }

  [Theory]
  [InlineData("3")]
  [InlineData("0")]
  [InlineData("-1")]
  [InlineData("1.5")]
  public void An_across_that_is_not_one_or_two_is_refused(string across) {
    var e = Assert.Throws<SpecException>(() =>
      Run(Casting(2, "floor", $$""", "across": {{across}}"""))
    );
    Assert.Contains($"across {across} is not 1 or 2", e.Message);
  }

  private const string Taps =
    "\"tap\": [7, 13.6, 9, 15.6], \"tap2\": [7, -63.6, 9, -61.6], \"tapDepth\": 2";

  private static Settings Flask(string taps) =>
    Settings.Read(
      File.ReadAllText(
          Path.Combine(AppContext.BaseDirectory, "fixtures", "settings.json")
        )
        .Replace(
          "\"stations\": {",
          "\"stations\": { \"parted\": { \"sandFrom\": [2, -14, -63.6], \"sandTo\": [30, -2, 15.6], "
            + "\"floor\": -14, \"parting\": -8, \"margin\": 1, \"runnerX\": [15, 17], \"runnerDepth\": 1, \"gateAcross\": 1, "
            + "\"sprue\": [7, 10, 9, 12], \"ladleUnits\": 2.5, \"risers\": {}"
            + taps
            + " },"
        )
    );

  // The checks seed a pour from a drop or an inlet; a drop on the south tap stands in for one.
  private static Settings Checked(string taps = Taps) =>
    Flask(", " + taps + ", \"drop\": [7, -4, 13.6, 9, -2, 15.6]");

  private static GenResult RunParted(
    int count,
    string extra,
    double x = 11,
    string taps = Taps,
    double y = -6,
    double z = -3
  ) {
    GenContext ctx = LayFx.Ctx(Drawing, Record);
    return new CastGen().Run(
      new GenContext(
        Flask(taps == "" ? "" : ", " + taps),
        ctx.Resolve,
        null,
        null,
        ctx.Blank
      ),
      LayFx.Machine(
        Casting(count, "parted", extra)
          .Replace(LayFx.Floor, LayFx.Lie("x", x, "y", y, "z", z))
      )
    );
  }

  private static List<(string Name, double[] Box)> FeedsOf(GenResult r) =>
    [
      .. r
        .Outputs.Single(o => o.Name == "partedflask-filling-cast-bed-bit")
        .Record.Carried["pour"]!["feeds"]!.Select(f =>
        (
          (string)f["name"]!,
          f["boxes"]![0]!.Select(n => Math.Round((double)n, 4)).ToArray()
        )
      ),
    ];

  [Fact]
  public void An_open_casting_in_a_parted_flask_pours_from_both_taps() {
    GenResult r = RunParted(2, """, "open": true""");

    GenOutput filling = r.Outputs.Single(o => o.Kinds.Contains("filling"));
    JToken pour = filling.Record.Carried["pour"]!;
    Assert.Equal("open", (string?)pour["mould"]);
    Assert.Null(pour["pair"]);
    Assert.Equal(-2.0, (double)filling.Record.Carried["draw"]!["parting"]!);
    List<(string Name, double[] Box)> feeds = FeedsOf(r);
    Assert.Equal(
      ["Tap", "Tap2", "Runner1", "Gate1", "Gate2"],
      feeds.Select(f => f.Name)
    );
    Assert.Equal([7.0, -4, 13.6, 9, -2, 15.6], feeds[0].Box);
    Assert.Equal([7.0, -4, -63.6, 9, -2, -61.6], feeds[1].Box);
    Assert.Equal([7.0, -3, -61.6, 9, -2, 13.6], feeds[2].Box);
    Assert.Equal(9, feeds[3].Box[0]);
    Assert.Empty(Failing(r, Checked()));
  }

  [Theory]
  [InlineData(false, 2)]
  [InlineData(true, 2)]
  [InlineData(false, 4)]
  public void Across_in_a_parted_flask_gates_the_far_column_from_the_near_one(
    bool east,
    int count
  ) {
    string taps = east
      ? "\"tap\": [23, 13.6, 25, 15.6], \"tap2\": [23, -63.6, 25, -61.6], \"tapDepth\": 2"
      : Taps;
    GenResult r = RunParted(
      count,
      """, "open": true, "across": 2""",
      east ? 7 : 11,
      taps
    );

    List<(string Name, double[] Box)> gates =
    [
      .. FeedsOf(r).Where(f => f.Name.StartsWith("Gate")),
    ];
    Assert.Equal(count, gates.Count);
    Assert.All(gates, g => Assert.Equal(1, g.Box[5] - g.Box[2]));
    double[] ends = [.. gates.Select(g => east ? g.Box[3] : g.Box[0])];
    Assert.Equal(count / 2, ends.Count(e => e == (east ? 23 : 9)));
    string tap = east ? "23, -4, 13.6, 25" : "7, -4, 13.6, 9";
    Assert.Empty(
      Failing(r, Flask(", " + taps + $", \"drop\": [{tap}, -2, 15.6]"))
    );
  }

  private const string OneTap = "\"tap\": [7, 12, 9, 14], \"tapDepth\": 2";

  private static Settings Tapped(string fields) =>
    Settings.Read(
      File.ReadAllText(
          Path.Combine(AppContext.BaseDirectory, "fixtures", "settings.json")
        )
        .Replace(
          "\"stations\": {",
          "\"stations\": { \"tapped\": { \"sandFrom\": [2, 2, -14], \"sandTo\": [30, 14, 14], \"floor\": 2, "
            + "\"margin\": 1, \"runnerX\": [15, 17], \"runnerDepth\": 1, \"gateAcross\": 1, \"ladleUnits\": 2.5, \"risers\": {}, "
            + fields
            + " },"
        )
    );

  private static GenResult RunTapped(
    string fields,
    double x = 13,
    double z = -3
  ) {
    GenContext ctx = LayFx.Ctx(Drawing, Record);
    return new CastGen().Run(
      new GenContext(Tapped(fields), ctx.Resolve, null, null, ctx.Blank),
      LayFx.Machine(
        Casting(2, "tapped")
          .Replace(LayFx.Floor, LayFx.Lie("x", x, "y", 10, "z", z))
      )
    );
  }

  private static GenOutput TappedFilling(GenResult r) =>
    r.Outputs.Single(o => o.Name == "tappedflask-filling-cast-bed-bit");

  [Fact]
  public void An_open_casting_pours_from_the_one_tap_of_a_station_with_no_drop() {
    GenResult r = RunTapped(OneTap);

    JToken[] feeds = [.. TappedFilling(r).Record.Carried["pour"]!["feeds"]!];
    Assert.Equal(
      ["Tap", "Runner1", "Gate2"],
      feeds.Select(f => (string)f["name"]!)
    );
    Assert.Equal(
      [7.0, 12, 12, 9, 14, 14],
      feeds[0]["boxes"]![0]!.Select(n => (double)n)
    );
    double[] runner = [.. feeds[1]["boxes"]![0]!.Select(n => (double)n)];
    Assert.Equal([7.0, 9, 12], [runner[0], runner[3], runner[5]]);
    Assert.Empty(
      Failing(r, Tapped(OneTap + ", \"drop\": [7, 12, 12, 9, 14, 14]"))
    );
  }

  [Theory]
  [InlineData("\"tap\": [7, 12, 9, 14]", 13, -3, "has no tapDepth")]
  [InlineData(OneTap, 7, 6, "of the tap")]
  public void A_pour_from_one_tap_that_cannot_be_laid_is_refused(
    string fields,
    double x,
    double z,
    string message
  ) {
    var e = Assert.Throws<CastGenException>(() => RunTapped(fields, x, z));
    Assert.Contains(message, e.Message);
  }

  [Fact]
  public void The_one_tap_is_part_of_the_fillings_input_hash() {
    string Hash(string fields) => TappedFilling(RunTapped(fields)).InputHash;

    Assert.NotEqual(
      Hash(OneTap),
      Hash("\"tap\": [7, 12, 9, 14], \"tapDepth\": 1")
    );
  }

  [Fact]
  public void A_piece_past_the_runners_end_is_gated_round_the_corner() {
    GenResult r = RunParted(
      1,
      """, "open": true""",
      taps: Taps.Replace("-63.6, 9, -61.6", "-20, 9, -18"),
      z: -30
    );

    JToken gate = r
      .Outputs.Single(o => o.Name == "partedflask-filling-cast-bed-bit")
      .Record.Carried["pour"]!["feeds"]!.Single(f =>
      (string?)f["name"] == "Gate1"
    );
    Assert.Equal(2, ((JArray)gate["boxes"]!).Count);
  }

  [Fact]
  public void Only_the_poured_station_gives_up_its_roof_margin() {
    var cube = new Element {
      Name = "Body",
      From = [0, 0, 0],
      To = [6, 4, 6],
    };
    Leaf[] piece = [new("Body", "Body", "Body", cube)];

    double Room(string poured) =>
      StationFit
        .Run(Fx.Settings, "item", [piece], poured, true)
        .Rows.Single(x => x.Station == "long")
        .Room[1];

    Assert.Equal(11, Room("long"));
    Assert.Equal(10, Room("floor"));
  }

  [Fact]
  public void Without_open_a_parted_flask_pours_under_a_cope() {
    GenResult r = RunParted(1, """, "open": false""", y: -10);

    Assert.Contains(
      r.Outputs,
      o => o.Name == "partedflask-cope-filling-cast-bed-bit"
    );
  }

  [Theory]
  [InlineData("\"tap2\": [7, -63.6, 9, -61.6], \"tapDepth\": 2", "no tap,")]
  [InlineData("\"tap\": [7, 13.6, 9, 15.6], \"tapDepth\": 2", "no tap2,")]
  [InlineData(
    "\"tap\": [7, 13.6, 9, 15.6], \"tap2\": [7, -63.6, 9, -61.6]",
    "no tapDepth,"
  )]
  public void A_parted_flask_without_a_tap_field_refuses_an_open_pour(
    string taps,
    string message
  ) {
    var e = Assert.Throws<CastGenException>(() =>
      RunParted(1, """, "open": true""", taps: taps)
    );
    Assert.Contains(message, e.Message);
  }

  [Fact]
  public void A_piece_on_the_open_runner_is_refused() {
    var e = Assert.Throws<CastGenException>(() =>
      RunParted(1, """, "open": true""", x: 9.5)
    );
    Assert.Contains("of the taps or the runner", e.Message);
  }

  [Fact]
  public void Open_with_a_parting_is_refused() {
    var e = Assert.Throws<SpecException>(() =>
      RunParted(1, """, "open": true, "parting": -8""")
    );
    Assert.Contains("cannot both be given", e.Message);
  }

  [Fact]
  public void An_open_that_is_not_a_boolean_is_refused() {
    var e = Assert.Throws<SpecException>(() => RunParted(1, """, "open": 1"""));
    Assert.Contains("is not true or false", e.Message);
  }

  [Fact]
  public void A_moved_tap_changes_the_input_hash_of_an_open_pour() {
    string Hash(string taps) =>
      RunParted(1, """, "open": true""", taps: taps)
        .Outputs.Single(o => o.Kinds.Contains("filling"))
        .InputHash;

    Assert.NotEqual(
      Hash(Taps),
      Hash(Taps.Replace("\"tapDepth\": 2", "\"tapDepth\": 1.5"))
    );
  }

  private static string Straddling(int count, int across) =>
    Casting(count, "floor", $$""", "across": {{across}}""")
      .Replace(LayFx.Floor, LayFx.Lie("x", 11, "y", 10, "z", -3));

  [Fact]
  public void A_count_is_the_bill_and_lays_one_piece() {
    GenResult r = Run(
      $$"""
      { "item": "cast-bed-bit", "source": { "groups": ["Root/Bit"] }, "count": 4,
        "station": "floor", "lie": {{LayFx.Floor}} }
      """
    );

    GenOutput filling = r.Outputs.Single(o => o.Kinds.Contains("filling"));
    Assert.Single((JArray)filling.Record.Carried["pour"]!["pieces"]!);
  }

  [Fact]
  public void A_pour_of_one_piece_has_no_piece_groups() {
    GenResult r = Run(Casting(1, "floor"));

    GenOutput filling = r.Outputs.Single(o => o.Kinds.Contains("filling"));
    Assert.Single((JArray)filling.Record.Carried["pour"]!["pieces"]!);
    Assert.Equal("one", (string?)filling.Record.Carried["pour"]!["order"]);
    Assert.DoesNotContain(filling.Shape.Elements, e => e.Name == "Piece1");
  }

  [Fact]
  public void A_pour_of_two_pieces_with_cores_is_refused() {
    var e = Assert.Throws<CastGenException>(() =>
      Run(
        Casting(
          2,
          "floor",
          """, "cores": [ { "feature": "cav", "print": 2 } ]"""
        ),
        "Root/Bit\", \"Root/Cav"
      )
    );
    Assert.Contains("cores", e.Message);
  }

  [Fact]
  public void Pieces_that_overrun_the_station_are_refused() {
    var e = Assert.Throws<CastGenException>(() => Run(Casting(4, "floor")));
    Assert.Contains("Piece", e.Message);
  }
}

public class KitLieRunTests {
  private static readonly string Drawing = $$"""
    { "elements": [ { "name": "Root", "from": [0, 0, 0], "to": [1, 1, 1], "children": [
      {{LayFx.Cube("A", "[0, 0, 0]", "[6, 4, 2]")}},
      {{LayFx.Cube("B", "[8, 0, 0]", "[16, 4, 2]")}},
      {{LayFx.Cube("Cav", "[1, 1, 0]", "[2, 2, 2]")}}
    ] } ] }
    """;

  private const string Record = """
    { "schema": 1,
      "elements": { "A": { "stage": "cast" }, "B": { "stage": "cast" }, "Cav": { "stage": "cast" } },
      "features": { "cav": { "elements": ["Cav"], "origin": "cored" } } }
    """;

  private static readonly string Turned = LayFx.Lie("z", 13, "y", 10, "-x", 15);

  private static string Kit(string extra = "", string a = "Root/A") =>
    $$"""
      { "item": "cast-bed-kit", "station": "floor", {{extra}}
        "groups": [ { "groups": ["{{a}}"], "lie": {{LayFx.Floor}} }, { "groups": ["Root/B"], "lie": {{Turned}} } ] }
      """;

  [Fact]
  public void Kit_groups_keep_their_own_lie() {
    GenResult r = new CastGen().Run(
      LayFx.Ctx(Drawing, Record),
      LayFx.Machine(Kit())
    );

    GenOutput filling = r.Outputs.Single(o =>
      o.Name == "floorflask-filling-cast-bed-kit"
    );
    bool Sand(double x, double y, double z) =>
      filling.Shape.Elements.Any(e =>
        e.Name!.StartsWith("Sand")
        && x > e.From![0]
        && x < e.To![0]
        && y > e.From[1]
        && y < e.To[1]
        && z > e.From[2]
        && z < e.To[2]
      );
    Assert.False(Sand(16, 12, -2));
    Assert.False(Sand(14, 12, 3));
    Assert.True(Sand(16, 12, 3));
  }

  private static (double[] From, double[] To) Extent(Element e) =>
    (e.From!, e.To!);

  [Fact]
  public void A_piled_casting_rests_each_loose_piece_on_the_largest() {
    GenResult r = new CastGen().Run(
      LayFx.Ctx(Drawing, Record),
      LayFx.Machine(
        $$"""
        { "item": "cast-bed-kit", "station": "floor", "pile": true, "lie": {{LayFx.Floor}},
          "source": { "groups": ["Root/A", "Root/B"] } }
        """
      )
    );

    GenOutput item = r.Outputs.Single(o => o.Name == "cast-bed-kit");
    Element[] boxes = [.. Flat(item.Shape.Elements)];
    var (aFrom, aTo) = Extent(boxes.Single(e => e.Name == "A"));
    var (bFrom, bTo) = Extent(boxes.Single(e => e.Name == "B"));
    Assert.Equal(bTo[1], aFrom[1], 4);
    Assert.Equal(bFrom[0] + bTo[0], aFrom[0] + aTo[0], 4);
    Assert.Equal(bFrom[2] + bTo[2], aFrom[2] + aTo[2], 4);
    GenInput draw = Assert.Single(r.Inputs, i => i.Name == "cast-bed-kit-draw");
    Assert.Equal(
      2,
      Flat(draw.Shape.Elements).Select(e => e.From![0]).Distinct().Count()
    );
  }

  private static IEnumerable<Element> Flat(IEnumerable<Element> es) =>
    es.SelectMany(e =>
      Flat(e.Children ?? []).Prepend(e).Where(x => x.Faces.Count > 0)
    );

  [Fact]
  public void A_pile_that_is_not_a_boolean_is_refused() {
    var e = Assert.Throws<SpecException>(() =>
      new CastGen().Run(
        LayFx.Ctx(Drawing, Record),
        LayFx.Machine(Kit(""" "pile": 1, """))
      )
    );
    Assert.Contains("is not true or false", e.Message);
  }

  [Fact]
  public void A_kit_of_groups_that_lie_differently_with_cores_is_refused() {
    var e = Assert.Throws<CastGenException>(() =>
      new CastGen().Run(
        LayFx.Ctx(Drawing, Record),
        LayFx.Machine(
          Kit(""" "cores": [ { "feature": "cav", "print": 2 } ], """, "Root/A")
            .Replace("[\"Root/A\"]", "[\"Root/A\", \"Root/Cav\"]")
        )
      )
    );
    Assert.Contains("share one lie", e.Message);
  }
}
