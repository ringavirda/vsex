using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Generators.Tests;

public class StockTests {
  private static string Cube(
    string name,
    string from,
    string to,
    string kids = ""
  ) =>
    $$"""{ "name": "{{name}}", "from": {{from}}, "to": {{to}}, {{kids}} "faces": { {{string.Join(
      ", ",
      new[] { "north", "east", "south", "west", "up", "down" }.Select(f => $"\"{f}\": {{ \"texture\": \"#cast-iron1\" }}")
    )}} } }""";

  private static readonly string Seat = Cube(
    "Seat",
    "[3, 3, 0]",
    "[5, 4, 8]",
    $$""" "children": [ {{Cube("SeatTurn", "[0, 1, 0]", "[1, 2, 1]")}} ], """
  );

  private static readonly string Drawing = $$"""
    { "elements": [ { "name": "Root", "from": [0, 0, 0], "to": [1, 1, 1], "children": [
      {{Cube("Left", "[0, 0, 0]", "[3, 4, 8]")}},
      {{Cube("Right", "[5, 0, 0]", "[8, 4, 8]")}},
      {{Seat}}
    ] } ] }
    """;

  private const string Record = """
    { "schema": 1,
      "elements": { "Left": { "stage": "cast", "role": "cast" }, "Right": { "stage": "cast", "role": "cast" },
                    "Seat": { "stage": "cast", "role": "cast" }, "SeatTurn": { "stage": "cast", "role": "cast" } },
      "features": { "slot": { "elements": ["Left"], "origin": "planed", "faces": ["Left/east"], "step": "plane" },
                    "seatface": { "elements": ["Seat"], "origin": "planed", "faces": ["Seat/up"], "step": "plane" },
                    "other": { "elements": ["Right"], "origin": "planed", "faces": ["Right/west"], "step": "plane" },
                    "bore": { "elements": ["Left"], "origin": "drilled", "step": "drill", "faces": ["Left/up"],
                              "hole": { "axis": "y", "centre": [1, 0, 1], "radius": 0.5, "depth": 4 } } } }
    """;

  private const string Lie =
    """{ "x": { "axis": "x", "offset": 8 }, "y": { "axis": "y", "offset": 4 }, "z": { "axis": "z", "offset": -30 } }""";

  private const string Slot =
    """{ "feature": "slot", "box": [3, 0, 0, 5, 3, 8] }""";

  private const string Blank = "blank";
  private const string Casting = "casting";

  private static GenContext Ctx(
    string drawing = null!,
    string record = null!
  ) =>
    new(
      Fx.Settings,
      (shape, sha) =>
        new ResolvedSource(
          Reader.Read(drawing ?? Drawing),
          PartRecord.Read(record ?? Record),
          Provenance.Sha256Of(drawing ?? Drawing)
        ),
      null,
      null,
      code =>
        JObject.Parse(
          BlankFile(Slot.Replace("}", """, "covers": ["Seat"] }"""))
        )
    );

  private static string BlankFile(string stock) =>
    $$"""
      { "blank": "castslab", "size": [8, 4, 8], "station": "long", "lie": {{Lie}},
        "form": { "shape": "d.json", "sha": "0000000", "groups": ["Root"] },
        "stock": [ {{stock}} ] }
      """;

  private static JObject Entry(
    string kind,
    string stock,
    string cuts,
    string step
  ) {
    string worked =
      $$""" "worked": [ { "item": "slab-planed", "steps": [ { "step": "{{step}}", "cuts": [{{cuts}}] } ] } ] """;
    return JObject.Parse(
      kind == Blank
        ? BlankFile(stock).Replace("\"stock\":", worked + ", \"stock\":")
        : $$"""
        { "machine": "planer", "source": { "shape": "d.json", "sha": "0000000" }, "users": [],
          "castings": [ { "item": "cast-planer-slab", "source": { "groups": ["Root"] },
                          "station": "long", "lie": {{Lie}}, {{worked}}, "stock": [ {{stock}} ] } ] }
        """
    );
  }

  private static (Shape Cast, Shape Pattern, GenOutput Worked) Run(
    string kind,
    string stock,
    string cuts = "\"slot\"",
    string step = "plane"
  ) {
    string code = kind == Blank ? "castslab" : "cast-planer-slab";
    GenResult r = new CastGen().Run(Ctx(), Entry(kind, stock, cuts, step));
    Assert.Empty(r.Questions);
    return (
      r.Outputs.Single(o => o.Name == code).Shape,
      r.Outputs.Single(o => o.Name == "pattern-" + code).Shape,
      r.Outputs.Single(o => o.Name == "slab-planed")
    );
  }

  private static IEnumerable<Element> Flat(IEnumerable<Element> elements) =>
    elements.SelectMany(e => e.Children.Count > 0 ? Flat(e.Children) : [e]);

  private static List<string> Names(Shape s) =>
    [.. Flat(s.Elements).Select(e => e.Name!)];

  private static double MaxX(Shape s, string prefix) =>
    Flat(s.Elements)
      .Where(e => e.Name!.StartsWith(prefix, StringComparison.Ordinal))
      .Max(e => e.To![0]);

  [Theory]
  [InlineData(Blank)]
  [InlineData(Casting)]
  public void Stock_is_in_the_cast_and_the_pattern_and_gone_from_the_worked_item(
    string kind
  ) {
    (Shape cast, Shape pattern, GenOutput worked) = Run(kind, Slot);

    Assert.Contains(Names(cast), n => n.StartsWith("slot_stock"));
    Assert.Contains(Names(pattern), n => n.StartsWith("slot_stock"));
    Assert.DoesNotContain(Names(worked.Shape), n => n.Contains("_stock"));
    Assert.DoesNotContain(
      worked.Record.Elements.Keys,
      n => n.Contains("_stock")
    );
    Assert.Contains("Left", Names(worked.Shape));
  }

  [Fact]
  public void Every_box_of_the_cut_feature_goes_and_another_features_stays() {
    string stock =
      Slot
      + """, { "feature": "slot", "box": [3, 4, 2, 5, 5, 3] }, { "feature": "other", "box": [3, 4, 5, 5, 5, 6] }""";

    (Shape cast, _, GenOutput worked) = Run(Blank, stock);

    Assert.Contains("slot_stock2", Names(cast));
    Assert.DoesNotContain(Names(worked.Shape), n => n.StartsWith("slot_stock"));
    Assert.Contains("other_stock", Names(worked.Shape));
  }

  [Fact]
  public void A_drill_step_cuts_the_stock_of_its_hole() {
    (Shape cast, _, GenOutput worked) = Run(
      Blank,
      """{ "feature": "bore", "box": [3, 4, 2, 5, 5, 3] }""",
      "\"bore\"",
      "drill"
    );

    Assert.Contains("bore_stock", Names(cast));
    Assert.DoesNotContain("bore_stock", Names(worked.Shape));
  }

  [Theory]
  [InlineData(Blank)]
  [InlineData(Casting)]
  public void A_named_face_of_the_stock_carries_the_allowance_out(string kind) {
    string faced = Slot.Replace("}", """, "faces": ["east"] }""");

    (Shape cast, Shape pattern, _) = Run(kind, faced);
    (Shape bare, _, _) = Run(kind, Slot);

    Fx.Near(5.125, MaxX(cast, "slot_stock"));
    Fx.Near(5.125, MaxX(pattern, "slot_stock"));
    Fx.Near(5, MaxX(bare, "slot_stock"));
  }

  [Theory]
  [InlineData(Blank)]
  [InlineData(Casting)]
  public void A_covered_group_leaves_the_cast_and_the_pattern_and_stays_worked(
    string kind
  ) {
    string covering = Slot.Replace("}", """, "covers": ["Seat"] }""");

    (Shape cast, Shape pattern, GenOutput worked) = Run(kind, covering);

    Assert.DoesNotContain(Names(cast), n => n.StartsWith("Seat"));
    Assert.DoesNotContain(Names(pattern), n => n.StartsWith("Seat"));
    Assert.Contains("Seat", Names(worked.Shape));
    Assert.Contains("SeatTurn", Names(worked.Shape));
  }

  [Fact]
  public void A_machine_user_of_a_blank_sees_the_form_without_the_covered_group() {
    JObject machine = JObject.Parse(
      """
      { "machine": "planer", "source": { "shape": "d.json", "sha": "0000000" },
        "users": [ { "blank": "castslab", "groups": ["Root"],
                     "worked": { "item": "planer-slab", "from": "castslab",
                                 "steps": [ { "step": "plane", "cuts": ["slot"] } ] } } ] }
      """
    );

    GenResult r = new CastGen().Run(Ctx(), machine);

    List<string> form = Names(
      r.Inputs.Single(i => i.Name == "castslab-form").Shape
    );
    Assert.Contains("slot_stock", form);
    Assert.DoesNotContain(form, n => n.StartsWith("Seat"));
  }

  [Fact]
  public void Each_group_of_a_casting_keeps_its_leaves_when_an_earlier_group_loses_one() {
    JObject machine = JObject.Parse(
      $$"""
      { "machine": "planer", "source": { "shape": "d.json", "sha": "0000000" }, "users": [],
        "castings": [ { "item": "cast-planer-slab", "station": "long", "lie": {{Lie}},
          "groups": [ { "groups": ["Root/Seat"] }, { "groups": ["Root/Left"] } ],
          "stock": [ { "feature": "slot", "box": [3, 0, 0, 5, 3, 8], "covers": ["SeatTurn"] } ] } ] }
      """
    );

    GenResult r = new CastGen().Run(Ctx(), machine);

    Shape cast = r.Outputs.Single(o => o.Name == "cast-planer-slab").Shape;
    Assert.Equal(
      ["Left", "slot_stock"],
      cast.Elements.Single(e => e.Name == "LeftGroup")
        .Children.Select(e => e.Name)
    );
  }

  [Fact]
  public void A_stock_naming_no_feature_is_refused() {
    var e = Assert.Throws<CastGenException>(() =>
      Run(Blank, """{ "feature": "nothing", "box": [3, 0, 0, 5, 3, 8] }""")
    );
    Assert.Contains("nothing", e.Message);
  }

  [Fact]
  public void A_cover_reaching_no_cast_leaf_is_refused() {
    var e = Assert.Throws<CastGenException>(() =>
      Run(Blank, Slot.Replace("}", """, "covers": ["Nowhere"] }"""))
    );
    Assert.Contains("Nowhere", e.Message);
  }

  [Theory]
  [InlineData(Blank)]
  [InlineData(Casting)]
  public void A_covered_group_a_cut_feature_faces_is_not_named_by_the_forms_cut_step(
    string kind
  ) {
    string covering = Slot.Replace("}", """, "covers": ["Seat"] }""");
    JObject entry = Entry(kind, covering, "\"slot\", \"seatface\"", "plane");

    GenResult r = new CastGen().Run(Ctx(), entry);

    Assert.Empty(r.Questions);
    GenInput form = r.Inputs.Single(i => i.Name.EndsWith("-form"));
    List<string> faces =
    [
      .. form.Record.Steps.Single(s => s.Id == "cut").Faces,
    ];
    Assert.Contains("Left/east", faces);
    Assert.DoesNotContain(faces, f => f.StartsWith("Seat/"));
  }

  [Fact]
  public void A_split_stock_leaf_does_not_survive_a_chained_worked_item() {
    const string drawing = """
      { "elements": [ { "name": "Root", "from": [0, 0, 0], "to": [1, 1, 1], "children": [
        {{LEFT}}, {{RIGHT}}
      ] } ] }
      """;
    string tall = drawing
      .Replace("{{LEFT}}", Cube("Left", "[0, 0, 0]", "[3, 4, 40]"))
      .Replace("{{RIGHT}}", Cube("Right", "[5, 0, 0]", "[8, 4, 40]"));
    const string record = """
      { "schema": 1,
        "elements": { "Left": { "stage": "cast", "role": "cast" }, "Right": { "stage": "cast", "role": "cast" } },
        "features": { "slot": { "elements": ["Left"], "origin": "planed", "faces": ["Left/east"], "step": "plane" },
                      "other": { "elements": ["Right"], "origin": "planed", "faces": ["Right/east"], "step": "plane" } } }
      """;
    var entry = JObject.Parse(
      """
      { "blank": "castslab", "size": [8, 4, 40],
        "form": { "shape": "d.json", "sha": "0000000", "groups": ["Root"] },
        "worked": [ { "item": "first", "steps": [ { "step": "plane", "cuts": ["other"] } ] },
                    { "item": "second", "from": "first", "steps": [ { "step": "plane", "cuts": ["slot"] } ] } ],
        "stock": [ { "feature": "slot", "box": [3, 0, 0, 5, 3, 40] } ] }
      """
    );

    GenResult r = new CastGen().Run(Ctx(tall, record), entry);

    Assert.Empty(r.Questions);
    Assert.Contains(
      Names(r.Outputs.Single(o => o.Name == "first").Shape),
      n => n.StartsWith("slot_stock")
    );
    Assert.DoesNotContain(
      Names(r.Outputs.Single(o => o.Name == "second").Shape),
      n => n.Contains("_stock")
    );
  }
}
